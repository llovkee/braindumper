# Architektura systemu braindumper

Dokument opisuje kompletną architekturę `braindumper`: backend .NET 9 (Clean Architecture), lokalną bazę SQLite WAL + FTS5 + RRF, Vault Markdown v2, hybrydowy routing LLM, wtyczki akcji poziomu 3b, workery w tle, Minimal API z SSE oraz klienta React PWA.

## Przegląd komponentów i przepływ danych

Solucja `braindumper.sln` stosuje Clean Architecture z kierunkiem zależności do wewnątrz ku warstwie `Braindumper.Domain`. Kompozycję kontenera DI realizują `WebApplicationBuilderExtensions.AddBraindumperApi`, `DependencyInjection.AddBraindumperApplication` i `DependencyInjection.AddBraindumperInfrastructure`.

```mermaid
flowchart TD
    Pwa["src/client-pwa (React 19, Vite PWA, IndexedDB, SSE, Web Speech)"]
    Api["Braindumper.Api (Minimal API, SSE, ProblemDetails, ForwardedHeaders, wwwroot)"]
    App["Braindumper.Application (Pipeline, Surfacing, Adaptation, Actions)"]
    Infra["Braindumper.Infrastructure (SQLite, Vault v2, AI, Plugins, Workers)"]
    Domain["Braindumper.Domain (Thoughts, Actions, Adaptation, Common)"]

    Sqlite[("SQLite WAL + FTS5 (data/braindumper.db)")]
    Vault[("Vault Markdown v2 (SHA-256, data/vault)")]
    Ollama["Lokalna Ollama (gemma4:e4b, nomic-embed-text)"]
    OpenAi["Opcjonalne OpenAI API (gpt-4o-mini)"]
    Plugins["Wtyczki 3b (.ics/CalDAV, OS/WebPush, Webhook, LocalScript)"]

    Pwa -->|HTTP JSON / SSE| Api
    Api --> App
    Api --> Infra
    Api --> Domain
    Infra --> App
    Infra --> Domain
    App --> Domain

    Infra --> Sqlite
    Infra --> Vault
    Infra --> Ollama
    Infra -. "opcjonalny routing per LlmStage" .-> OpenAi
    Infra --> Plugins
```

### Pełny przepływ przetwarzania zrzutu i pętla adaptacji

```mermaid
sequenceDiagram
    participant Pwa as Klient PWA (OfflineDumpQueue)
    participant Api as Braindumper.Api (DumpEndpoints)
    participant Signal as DumpProcessingSignal (Channel)
    participant Worker as DumpProcessingWorker
    participant Pipeline as CognitivePipeline
    participant Search as HybridSemanticSearchService
    participant Llm as HybridLlmGateway
    participant Vault as SandboxVaultFileSystem
    participant Sqlite as Repozytoria SQLite WAL
    participant Autonomy as AutonomyPolicyEngine
    participant Exec as ActionExecutionService
    participant Sse as SseRealtimeEventPublisher

    Pwa->>Api: POST /api/dumps (CreateDumpRequest + ClientGeneratedId)
    Api->>Sqlite: AddAsync (ThoughtDump: Queued)
    Api->>Signal: NotifyDumpQueuedAsync (dumpId)
    Api->>Sse: PublishAsync (dump.queued)
    Api-->>Pwa: 202 Accepted (CreateDumpResponse)

    Signal->>Worker: WaitForDumpsAsync (dumpId)
    Worker->>Pipeline: ProcessDumpAsync (dumpId)
    Pipeline->>Llm: Step 1 Decompose (LlmStage.Decompose)
    Pipeline->>Sqlite: Step 2 GetProfileAsync
    Pipeline->>Llm: Step 2 GenerateEmbeddingAsync
    Pipeline->>Search: Step 2 SearchHybridAsync (FTS5 + Cosine + RRF, topK=5)
    Pipeline->>Llm: Step 3 Enrich (LlmStage.Enrich, Level 0+1)
    Pipeline->>Vault: Step 4 WriteNoteAtomicAsync / AppendToNoteAtomicAsync
    Pipeline->>Sqlite: Step 4 UpsertAsync (ThoughtAtom, AtomLink, Embedding)
    Pipeline->>Llm: Step 5 ActionPlanning (LlmStage.ActionPlanning, Level 3b)
    Pipeline->>Autonomy: Step 5 ProposeAsync / RuleManagementService.ProposeUpsertAsync
    alt Poziom Auto lub NotifyAfter
        Autonomy->>Exec: ExecuteApprovedAsync (IActionPlugin)
    else Poziom RequireApproval
        Autonomy->>Sse: PublishAsync (action.proposed)
    end
    Pipeline->>Sqlite: UpdateAsync (Processed), AppendEventAsync, SaveCurrentStateAsync
    Pipeline->>Sse: PublishAsync (dump.processed)
```

## Granice odpowiedzialności modułów

### Projekty w repozytorium

| Moduł | Odpowiedzialność |
| --- | --- |
| `src/Braindumper.Domain` | Encje, obiekty wartości, enumy, logika SM-2, polityki autonomii i `Result<T>` (zero zależności zewnętrznych) |
| `src/Braindumper.Application` | `CognitivePipeline` (5 kroków), `SurfacingEngine`, `AutonomyPolicyEngine`, `ActionExecutionService`, `RuleManagementService`, `ProfileSynthesisService`, `CognitiveStateEstimator`, kontrakty i opcje |
| `src/Braindumper.Infrastructure` | Repozytoria SQLite WAL + FTS5 + RRF, `SandboxVaultFileSystem`, `HybridLlmGateway`, wtyczki akcji 3b, 3 workery w tle, `InMemoryRealtimeEventPublisher`, `DependencyInjection` |
| `src/Braindumper.Api` | Minimal API (6 grup endpointów), `SseRealtimeEventPublisher`, `BraindumperStartupInitializer`, `ApiResultMapper`, `GlobalExceptionHandler`, `ForwardedHeaders`, CORS i serwowanie statycznego `wwwroot` |
| `src/client-pwa` | Aplikacja React 19 + TypeScript + Vite PWA: `CaptureView`, `SurfaceView`, `ActionsView`, `ProfileVaultView`, `OfflineDumpQueue` (IndexedDB), `SseClient` i `useVoiceCapture` |
| `tests/Braindumper.UnitTests` | Testy jednostkowe domeny, aplikacji i infrastruktury (`xunit`, `NSubstitute`) |
| `tests/Braindumper.IntegrationTests` | Testy integracyjne API i przepływów end-to-end (`Microsoft.AspNetCore.Mvc.Testing`) |

### Podział komponentów w `Braindumper.Application`

| Obszar | Klasy | Rola |
| --- | --- | --- |
| `Pipeline` | `CognitivePipeline`, `AtomDecompositionStep`, `AtomEnrichmentStep`, `AtomPersistenceStep`, `ActionPlanningStep`, `CognitivePromptBuilder`, `VaultAtomFormatter` | 5-etapowy potok: `Decompose`, `Contextualize`, `Enrich` (Level 0+1), `Persist & Link`, `Plan Actions` (Level 3b) |
| `Surfacing` | `SurfacingEngine`, `SurfacingScorer` | Dobór do `5` zadań (`2` w trybie `Overwhelmed`) i do `3` powtórek SM-2 według energii i tarcia |
| `Actions` | `AutonomyPolicyEngine`, `ActionExecutionService`, `ActionExecutionAuditHelper` | Egzekwowanie polityk autonomii, walidacja i wykonanie wtyczek oraz rejestracja decyzji |
| `Adaptation` | `CognitiveStateEstimator`, `ProfileSynthesisService`, `BehavioralEventAnalyzer`, `AvoidedTopicsAnalyzer`, `RuleManagementService`, `RuleExportFormatter` | Estymacja przeciążenia poznawczego, lokalna synteza 3 cech behawioralnych, wersjonowanie i rollback reguł |

### Warstwa `Braindumper.Api` i klient PWA (`src/client-pwa`)

- **Start i seed reguł (`BraindumperStartupInitializer`):** Wywołuje `SqliteSchemaInitializer.InitializeAsync`, a następnie idempotentnie zapisuje trzy domyślne reguły startowe (`Mikrokroki przy wysokim tarciu`, `Ochrona przed przeciazeniem`, `Zachowanie sygnalu emocjonalnego`).
- **Routing i middleware (`Program.cs`, `WebApplicationBuilderExtensions`):** Rejestruje `UseForwardedHeaders()` (dla `127.0.0.1`, `::1` i podsieci Tailscale `100.64.0.0/10`), `GlobalExceptionHandler`, CORS (`ApiCorsOptions`), pliki statyczne (`wwwroot`), sześć modułów endpointów (`DumpEndpoints`, `SurfaceEndpoints`, `ActionEndpoints`, `ProfileEndpoints`, `VaultEndpoints`, `EventsEndpoints`), fallback `404` dla `/api/{**path}` oraz fallback SPA na `index.html`.
- **Strumień SSE (`SseRealtimeEventPublisher`):** `Braindumper.Api` rejestruje `SseRealtimeEventPublisher` jako `IRealtimeEventPublisher` przed `AddBraindumperInfrastructure` (które używa `TryAddSingleton` z `InMemoryRealtimeEventPublisher` jako fallbackiem dla testów). Kanał per subskrybent ma pojemność `256` zdarzeń z trybem `DropOldest`.
- **Klient PWA (`src/client-pwa`):** Skrypt `scripts/build-all.sh` testuje i buduje aplikację Vite PWA (`vite-plugin-pwa`, Workbox `sw.js`, `manifest.webmanifest`) i kopiuje `dist/` do `src/Braindumper.Api/wwwroot/`. `OfflineDumpQueue` zapisuje zrzuty offline w IndexedDB (`braindumper-offline-db`, magazyn `pending_dumps`) z automatyczną synchronizacją po zdarzeniu `online`. `SseClient` nasłuchuje `/api/events` z wykładniczym ponawianiem połączenia (`1500 ms` do `30000 ms`).

## Warstwa danych: SQLite WAL, FTS5 i RRF

### Konfiguracja połączeń i schemat

Klasa `SqliteConnectionFactory` otwiera połączenia z pragma `PRAGMA foreign_keys = ON` oraz `PRAGMA busy_timeout = <BusyTimeoutMs>` (domyślnie `5000` ms). Dla baz plikowych z `DatabaseOptions.EnableWal = true` ustawia `PRAGMA journal_mode = WAL` i `PRAGMA synchronous = NORMAL`.

Klasa `SqliteSchemaInitializer` wykonuje idempotentnie w jednej transakcji instrukcje DDL z `SqliteSchemaSql` i `SqliteSchemaAdaptationSql`:

| Tabela / Obiekt | Rola | Kluczowe indeksy i triggery |
| --- | --- | --- |
| `thought_dumps` | Kolejka zrzutów WAL i stan ponowień | Unikalny częściowy indeks na `client_generated_id`, indeks `(status, captured_at)` |
| `thought_atoms` | Atomy myśli, metadane poznawcze, stan SM-2 i `VaultLocation` | Indeksy `source_dump_id`, `(lifecycle_state, updated_at)`, `sm2_next_review_at` |
| `atoms_fts` | Wirtualna tabela FTS5 (`unicode61 remove_diacritics 2`) | Triggery `trg_thought_atoms_ai`, `trg_thought_atoms_au`, `trg_thought_atoms_ad` |
| `atom_embeddings` | Wektory `float[]` jako `BLOB` z `model_name` i `dimensions` | Klucz obcy `atom_id` z `ON DELETE CASCADE` |
| `atom_links` | Graf powiązań między atomami (`RelatesTo`, `Blocks`, `Elaborates`, `DuplicateOf`) | Unikalny indeks `(source_atom_id, target_atom_id, link_type)` |
| `adaptation_rules`, `adaptation_rule_versions` | Jawne reguły użytkownika i pełna historia wersji | Unikalny `name COLLATE NOCASE` oraz `(rule_id, version)` |
| `behavioral_events`, `inferred_traits`, `cognitive_states` | Dziennik zdarzeń, wnioskowane cechy i historia stanu poznawczego | Indeks `occurred_at DESC`, unikalny `trait_key`, indeks `(updated_at DESC, id DESC)` |
| `action_proposals`, `autonomy_policies` | Propozycje akcji z audytem oraz polityki per `ActionType` | Indeks `(status, created_at DESC)`, klucz główny `action_type` |
| `push_subscriptions` | Subskrypcje Web Push (endpoint, `p256dh`, `auth`) | Unikalny `endpoint` |

### Wyszukiwanie hybrydowe (`HybridSemanticSearchService` i `HybridSearchScoring`)

1. **Ścieżka leksykalna (FTS5 BM25):** `BuildSafeFts5MatchQuery` wydobywa do `16` unikalnych tokenów alfanumerycznych i buduje zapytanie `"token"* OR ...`. Zapytanie stosuje wagi `bm25(atoms_fts, 0.0, 3.0, 1.5, 2.0, 1.0, 1.0)` (kolejno: `atom_id`, `title`, `normalized_content`, `tags`, `micro_step`, `mnemonic_cue`) i pomija atomy w stanie `Archived`.
2. **Ścieżka wektorowa (Cosine):** `SearchVectorAsync` filtruje `atom_embeddings` po `dimensions` i odrzuca `Archived` oraz wyniki z podobieństwem cosinusowym `<= 0.0`.
3. **Fuzja Reciprocal Rank Fusion (RRF):** `FuseWithRrf` łączy obie listy (pula kandydatów `max(topK * 4, 20)`) wzorem `score = suma(1.0 / (60.0 + rank))` (`DefaultRrfK = 60.0`) i sortuje malejąco po `CombinedScore`, `VectorScore` i `LexicalScore`.

## Vault Markdown v2 z weryfikacją SHA-256

Warstwa Vault składa się z klas `SandboxVaultFileSystem`, `VaultPathGuard`, `VaultAtomicFileOperations`, `VaultMarkdownFormatter` oraz `VaultAtomFormatter`:

- **Izolacja ścieżek (`VaultPathGuard`):** Odrzuca ścieżki puste, zakorzenione (`/`, `\`, `~`, `:`), segmenty `.` i `..`, dostęp do katalogu `.system/` w zwykłych operacjach oraz dowiązania symboliczne wychodzące poza `VaultOptions.RootPath` (`vault.symlink_escape`). Eksport reguł (`WriteSystemRuleExportAsync`) przyjmuje wyłącznie prostą nazwę pliku `.md` wewnątrz `VaultOptions.RulesSubdirectory` (`.system/rules`).
- **Atomowy zapis i blokady (`VaultAtomicFileOperations`):** Zapisuje pliki w kodowaniu UTF-8 bez BOM (`Utf8NoBom`) do pliku tymczasowego `<path>.<guid>.tmp` i podmienia plik docelowy przez `File.Move(..., overwrite: true)`. `SandboxVaultFileSystem` serializuje dostęp per kanoniczna ścieżka za pomocą `SemaphoreSlim(1, 1)`.
- **Optymistyczne blokowanie SHA-256:** `ComputeContentHash` wylicza skrót SHA-256 w formacie szesnastkowym (małe litery). Przekazanie `expectedExistingHash` do `WriteNoteAtomicAsync` uruchamia `VerifyExpectedHashAsync` i zwraca `Error.Conflict("vault.hash_mismatch", ...)` przy zewnętrznej modyfikacji pliku.
- **Konwencja plików (`VaultAtomFormatter`):** Osobne notatki trafiają do `tasks/`, `knowledge/`, `ideas/`, `problems/`, `events/`, `meta-rules/` jako `<slug>-<shortId>.md`. Refleksje (`AtomKind.Reflection`) dopisują sekcje do dziennika `journal/yyyy-MM-dd.md`. Format zawiera frontmatter YAML, kotwicę `<!-- atom:<guid> -->`, wywołania mikrokroków/mnemotechnik oraz wikilinki `[[Tytuł]]`.

## Hybrydowy routing LLM (`HybridLlmGateway`)

Klasy `HybridLlmClientFactory` i `HybridLlmGateway` integrują `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`):

- **Routing etapów:** `ResolveProviderForStage` mapuje `LlmStage` (`Decompose`, `Enrich`, `ActionPlanning`, `ProfileSynthesis`) na `Ollama` lub `OpenAI` według sekcji `Ai:Routing` z `AiOptions`. Embeddingi używają dostawcy z `Ai:DefaultProvider`.
- **Konfiguracja dostawców:** `Ollama` korzysta z `OllamaApiClient` (`Endpoint`, `ChatModel`, `EmbeddingModel`). `OpenAI` wymaga `Providers:OpenAI:Enabled = true` oraz zmiennej środowiskowej `BRAINDUMPER_OPENAI_KEY` (opcjonalny adres endpointu z `BRAINDUMPER_OPENAI_ENDPOINT`).
- **Automatyczny fallback:** Błąd, timeout lub brak konfiguracji dostawcy `OpenAI` w czacie, embeddingach lub sondowaniu `IsAvailableAsync` automatycznie przełącza wywołanie na lokalną `Ollama`.
- **Ekstrakcja i naprawa JSON:** `LlmJsonExtractor` usuwa bloki markdown ` ``` ` i wycina zbalansowany obiekt `{...}` lub tablicę `[...]`. Przy błędzie deserializacji `TryRepairJsonAsync` wysyła prośbę o naprawę JSON do `Math.Clamp(MaxJsonRepairAttempts, 0, 3)` razy.
- **Limity czasu:** Każde wywołanie LLM działa pod `CancellationTokenSource` z timeoutem `Math.Clamp(RequestTimeoutSeconds, 5, 600)` s (domyślnie `90` s).

## Silnik autonomii i wtyczki akcji poziomu 3b

`AutonomyPolicyEngine` ocenia `ActionType` względem tabeli `autonomy_policies` i deleguje wykonanie do `ActionExecutionService`. Dla `ActionType.UpsertAdaptationRule` silnik wymusza zawsze `RequireApproval` (chyba że typ ma poziom `Disabled`) i odrzuca ustawienie `Auto`/`NotifyAfter` błędem `autonomy.meta_rule_requires_approval`.

`ActionPluginRegistry` rejestruje cztery wtyczki zewnętrzne poziomu 3b (wszystkie bez OAuth, z domyślnym poziomem `RequireApproval`):

| Wtyczka | `ActionType` | Mechanizm i zabezpieczenia |
| --- | --- | --- |
| `CalendarActionPlugin` | `CreateCalendarEvent` | Generuje plik `.ics` (`IcsEventBuilder`, domyślny czas `30 min`, maks. `1440 min`) atomowo w `.system/calendar` z kontrolą path traversal. Opcjonalny `PUT` przez `CalDavEventUploader` (timeout `15s`, Basic Auth z `BRAINDUMPER_CALDAV_PASSWORD`). |
| `OsNotificationPlugin` | `SendNotification` | Uruchamia `notify-send` przez `SafeProcessRunner` (timeout `5s`, bezpieczna degradacja headless) oraz wysyła Web Push przez `WebPushDispatcher` (HTTPS, `TTL: 3600`, timeout `10s`, VAPID z `BRAINDUMPER_VAPID_PRIVATE_KEY`, kasowanie subskrypcji po `404`/`410`). |
| `WebhookActionPlugin` | `CallWebhook` | Akceptuje wyłącznie nazwy z białej listy `ActionPluginsOptions.AllowedWebhooks` i metody `POST`/`PUT`/`PATCH`/`GET`. Nagłówek autoryzacji pobiera ze zmiennej `AuthHeaderValueEnv`. Timeout `[1, 120]` s, przycinanie odpowiedzi do `1024` znaków. |
| `LocalScriptPlugin` | `RunLocalScript` | Wczytuje białą listę z `.system/scripts/manifest.json` (`ScriptManifestValidator`). Waliduje nazwę regexem `^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$`, blokuje ucieczkę z katalogu skryptów, sprawdza parametry (`MaxLength`, `Pattern` z timeoutem `200ms`, zakaz `\0`/`\r`/`\n`). `SafeProcessRunner` uruchamia proces bez powłoki (`UseShellExecute = false`, `ArgumentList`) i zabija drzewo procesów po przekroczeniu `[1, 300]` s. |

Akcje `ActionType.UpsertAdaptationRule` wykonuje bezpośrednio `ActionExecutionService` przez `RuleManagementService.ApplyApprovedUpsertAsync` (zapis wersji w SQLite + eksport Markdown do `.system/rules`).

## Workery w tle

`DependencyInjection.AddBraindumperInfrastructure` rejestruje trzy usługi `BackgroundService`:

| Komponent | Harmonogram / Wyzwalacz | Zachowanie |
| --- | --- | --- |
| `DumpProcessingWorker` | Start aplikacji + kanał `DumpProcessingSignal` (`Channel<Guid>`) | Inicjalizuje schemat SQLite, wznawia do `100` nieprzetworzonych zrzutów (`RecoverPendingDumpsAsync`), uruchamia `ICognitivePipeline.ProcessDumpAsync` w izolowanym zakresie DI i ponawia błędy `ExternalFailure`/`Unexpected` do `3` razy z wykładniczym opóźnieniem (`2s * 2^(retryCount - 1)`). |
| `SurfacingSchedulerWorker` | `PeriodicTimer` co `SchedulerIntervalMinutes` (`15 min`, zakres `[1, 1440]`) | Buduje `SurfacingPlan`, wylicza odcisk palca planu (`BuildPlanFingerprint`) i publikuje `surface.refreshed` przy zmianie lub po upływie `60 min` (`MinimumRepublishCooldown`). |
| `ProfileSynthesisWorker` | `PeriodicTimer` co `SchedulerIntervalMinutes` (zakres `[1, 60]`) | Uruchamia `IProfileSynthesisService.SynthesizeAsync`, gdy liczba przetworzonych zrzutów osiągnie `ProfileSynthesisDumpInterval` (`15`) lub upłynie `6 godzin` (`PeriodicFallbackInterval`). |

## Niezmienniki domenowe

Warstwa `Braindumper.Domain` wymusza niezmienniki przez metody fabryczne `Create` oraz kontrolowane mutatory zwracające `Result` lub `Result<T>`:

- **`Result` / `Result<T>`:** `IsSuccess == true` wymaga `Error == Error.None`; `IsSuccess == false` wymaga błędu innego niż `Error.None`; dostęp do `Value` przy błędzie rzuca `InvalidOperationException`.
- **`ThoughtDump`:** Wymaga niepustego `RawContent`, ustawia domyślny kanał `"pwa"`, blokuje powrót ze stanu `Processed` do `Processing`/`Queued` oraz zwiększa `RetryCount` przy `MarkFailed`.
- **`ThoughtAtom`:** Wymaga `SourceDumpId`, `Title`, `NormalizedContent` i `CognitiveMetadata`; automatycznie inicjalizuje SM-2 dla `AtomKind.Knowledge`; normalizuje tagi do małych liter; blokuje `Complete` dla `Archived` i `Defer` dla `Completed`/`Archived`; ustawia `HasChronicAvoidanceSignal` przy `DeferCount >= 3`.
- **`CognitiveMetadata` i `SpacedRepetitionState`:** `EmotionalValence` w `[-1.0, 1.0]`, `Arousal` w `[0.0, 1.0]`, `IsOverwhelmSignal` przy `ActivationFriction.High` lub `EmotionalValence <= -0.5 && Arousal >= 0.7`. SM-2 wymusza `quality` w `[0, 5]`, `EaseFactor >= 1.3` (domyślnie `2.5`) i reset przy `quality < 3`.
- **`VaultLocation` i `AtomLink`:** `VaultLocation` blokuje ścieżki puste, bezwzględne, znak `\0` oraz segmenty `.` i `..`. `AtomLink` blokuje samo-połączenia i wymaga `Confidence` w `[0.0, 1.0]`.
- **`ActionProposal` i `AutonomyPolicy`:** Odrzuca tworzenie przy `AutonomyLevel.Disabled`; `Approve`/`Reject` tylko ze stanu `PendingApproval`; `MarkExecuted`/`MarkFailed` tylko z `Approved`; `MarkRolledBack` tylko z `Executed`; domyślny poziom to `RequireApproval`; `SuggestedUpgradeAvailable` po `>= 5` zatwierdzeniach i `0` odrzuceniach (z wyłączeniem `UpsertAdaptationRule`).
- **`AdaptationRule`, `BehavioralTrait`, `CognitiveStateSnapshot`:** Wersjonowanie monotoniczne `Version >= 1`; `RestoreFromVersion` wymaga zgodnego `RuleId`; stany `Pinned` i `Dismissed` chronią cechę przed `RefreshInference`; `IsOverwhelmed` przy `EnergyLevel.Overwhelmed` lub `OverloadScore >= 0.75`.

## Powiązana dokumentacja

- [Dokumentacja API (REST i SSE)](API.md)
- [Mechanizmy psychologiczne w kodzie](PSYCHOLOGY.md)
- [Publikacja HTTPS przez Tailscale](TAILSCALE.md)
- [ADR-001: Architektura Clean Slate](adr/001-clean-slate-architecture.md)
- [ADR-002: Hybrydowa brama AI i kolejka WAL 202 Accepted](adr/002-hybrid-ai-and-wal.md)
- [ADR-003: Poziomy autonomii, AutonomyPolicyEngine i akcje bez OAuth](adr/003-autonomy-and-actions-without-oauth.md)
