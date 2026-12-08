# Architektura systemu braindumper

`braindumper` to lokalny system w `.NET 10` i React PWA. Backend stosuje architekturę warstwową z kierunkiem zależności ku `Braindumper.Domain`. Kontener DI komponują `WebApplicationBuilderExtensions.AddBraindumperApi`, `DependencyInjection.AddBraindumperApplication` oraz `DependencyInjection.AddBraindumperInfrastructure`.

## Przegląd komponentów i przepływ danych

```mermaid
flowchart TD
    Pwa["src/client-pwa (React 19, Vite PWA, IndexedDB, SSE, Web Speech)"]
    Api["Braindumper.Api (Minimal API, SSE, ProblemDetails, ForwardedHeaders, wwwroot)"]
    App["Braindumper.Application (Pipeline, Surfacing, Adaptation, Actions)"]
    Infra["Braindumper.Infrastructure (SQLite, Vault, AI, Plugins, Workers)"]
    Domain["Braindumper.Domain (Thoughts, Actions, Adaptation, Common)"]

    Sqlite[("SQLite WAL + FTS5 (data/braindumper.db)")]
    Vault[("Vault Markdown (SHA-256, data/vault)")]
    Ollama["Lokalna Ollama (gemma4:e4b, nomic-embed-text)"]
    OpenAi["Opcjonalne OpenAI API (gpt-4o-mini)"]
    Plugins["Wtyczki akcji (.ics/CalDAV, OS/WebPush, Webhook, LocalScript)"]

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
    Infra -. "routing per LlmStage" .-> OpenAi
    Infra --> Plugins
```

### Przepływ przetwarzania zrzutu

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
    Pipeline->>Llm: Krok 1 Decompose (LlmStage.Decompose)
    Pipeline->>Sqlite: Krok 2 GetProfileAsync
    Pipeline->>Llm: Krok 2 GenerateEmbeddingAsync
    Pipeline->>Search: Krok 2 SearchHybridAsync (FTS5 + Cosine + RRF, topK=5)
    Pipeline->>Llm: Krok 3 Enrich (LlmStage.Enrich)
    Pipeline->>Vault: Krok 4 WriteNoteAtomicAsync / AppendToNoteAtomicAsync
    Pipeline->>Sqlite: Krok 4 UpsertAsync (ThoughtAtom, AtomLink, Embedding)
    Pipeline->>Llm: Krok 5 ActionPlanning (LlmStage.ActionPlanning)
    Pipeline->>Autonomy: Krok 5 ProposeAsync / RuleManagementService.ProposeUpsertAsync
    alt Poziom Auto lub NotifyAfter
        Autonomy->>Exec: ExecuteApprovedAsync (IActionPlugin)
    else Poziom RequireApproval
        Autonomy->>Sse: PublishAsync (action.proposed)
    end
    Pipeline->>Sqlite: UpdateAsync (Processed), AppendEventAsync, SaveCurrentStateAsync
    Pipeline->>Sse: PublishAsync (dump.processed)
```

## Granice odpowiedzialności modułów

### Projekty w solucji `braindumper.sln`

| Moduł | Odpowiedzialność |
| --- | --- |
| `src/Braindumper.Domain` | Encje, obiekty wartości, wyliczenia, SM-2, polityki autonomii, `Result<T>`. Brak zależności zewnętrznych. |
| `src/Braindumper.Application` | `CognitivePipeline` (5 kroków), `SurfacingEngine`, `AutonomyPolicyEngine`, `ActionExecutionService`, `RuleManagementService`, `ProfileSynthesisService`, `CognitiveStateEstimator`, kontrakty i opcje. |
| `src/Braindumper.Infrastructure` | Repozytoria SQLite WAL + FTS5 + RRF, `SandboxVaultFileSystem`, `HybridLlmGateway`, wtyczki akcji, 3 workery w tle, `InMemoryRealtimeEventPublisher`, `DependencyInjection`. |
| `src/Braindumper.Api` | Minimal API (6 grup endpointów), `SseRealtimeEventPublisher`, `BraindumperStartupInitializer`, `ApiResultMapper`, `GlobalExceptionHandler`, `ForwardedHeaders`, CORS, serwowanie `wwwroot`. |
| `src/client-pwa` | Aplikacja React 19 + TypeScript + Vite PWA: 4 zakładki (`Zrzut`, `Teraz`, `Akcje`, `Baza`), 6 motywów (`Obsidian`, `Papier`, `Nord`, `Gruvbox`, `Mocha`, `Tusz`), `OfflineDumpQueue` (IndexedDB), `SseClient`, `useVoiceCapture`. |
| `tests/Braindumper.UnitTests` | Testy jednostkowe domeny, aplikacji i infrastruktury (`xunit`, `NSubstitute`). |
| `tests/Braindumper.IntegrationTests` | Testy integracyjne API i przepływów end-to-end (`Microsoft.AspNetCore.Mvc.Testing`). |

### Komponenty w `Braindumper.Application`

| Obszar | Klasy | Rola |
| --- | --- | --- |
| `Pipeline` | `CognitivePipeline`, `AtomDecompositionStep`, `AtomEnrichmentStep`, `AtomPersistenceStep`, `ActionPlanningStep`, `CognitivePromptBuilder`, `VaultAtomFormatter` | 5-etapowy potok: dekompozycja, kontekstualizacja, wzbogacanie, zapis i linkowanie, planowanie akcji. |
| `Surfacing` | `SurfacingEngine`, `SurfacingScorer` | Dobór do `5` zadań (`2` w trybie `Overwhelmed`) oraz do `3` powtórek SM-2 według energii i tarcia. |
| `Actions` | `AutonomyPolicyEngine`, `ActionExecutionService`, `ActionAuditRecorder` | Ocena polityk autonomii, walidacja i wykonanie wtyczek, zapis liczników i zdarzeń audytowych. |
| `Adaptation` | `CognitiveStateEstimator`, `ProfileSynthesisService`, `BehavioralEventAnalyzer`, `AvoidedTopicsAnalyzer`, `BehavioralEventPayloadParser`, `RuleManagementService`, `AdaptationRuleValidator`, `RuleExportFormatter` | Estymacja `OverloadScore`, synteza 3 cech behawioralnych, wersjonowanie i rollback reguł. |

### Warstwa `Braindumper.Api` i klient PWA (`src/client-pwa`)

- **Start i reguły domyślne (`BraindumperStartupInitializer`):** Wywołuje `SqliteSchemaInitializer.InitializeAsync`, a potem idempotentnie tworzy 3 reguły startowe: `Mikrokroki przy wysokim tarciu`, `Ochrona przed przeciążeniem`, `Zachowanie sygnału emocjonalnego`.
- **Middleware i routing (`Program.cs`, `WebApplicationBuilderExtensions`):** Rejestruje `UseForwardedHeaders()` (`127.0.0.1`, `::1`, `100.64.0.0/10`), `GlobalExceptionHandler`, CORS (`ApiCorsOptions`), pliki statyczne (`wwwroot`), 6 modułów endpointów (`DumpEndpoints`, `SurfaceEndpoints`, `ActionEndpoints`, `ProfileEndpoints`, `VaultEndpoints`, `EventsEndpoints`), fallback `404` dla `/api/{**path}` oraz fallback SPA na `index.html`.
- **Strumień SSE (`SseRealtimeEventPublisher`):** `Braindumper.Api` rejestruje `SseRealtimeEventPublisher` jako `IRealtimeEventPublisher` przed wywołaniem `AddBraindumperInfrastructure` (które rejestruje `InMemoryRealtimeEventPublisher` przez `TryAddSingleton` jako fallback testowy). Kanał subskrybenta ma pojemność `256` zdarzeń z polityką `DropOldest`.
- **Klient PWA (`src/client-pwa`):** Skrypt `scripts/build-all.sh` uruchamia `typecheck`, testy Vitest i budowę Vite PWA (`vite-plugin-pwa`, Workbox `sw.js`, `manifest.webmanifest`), a następnie kopiuje `dist/` do `src/Braindumper.Api/wwwroot/`.
- **Widoki i motywy PWA:** `AppNavigation` obsługuje 4 zakładki: `Zrzut` (`CaptureView`), `Teraz` (`SurfaceView`), `Akcje` (`ActionsView`) oraz `Baza` (`WorkspaceView` z podzakładkami `Notatki`, `Reguły`, `Cechy`). Hook `useTheme` przełącza 6 motywów (`Obsidian`, `Papier`, `Nord`, `Gruvbox`, `Mocha`, `Tusz`) i zapisuje wybór w `localStorage` pod kluczem `braindumper-theme`.
- **Tryb offline i strumień zdarzeń:** `OfflineDumpQueue` buforuje zrzuty w IndexedDB (`braindumper-offline-db`, magazyn `pending_dumps`) i wysyła je automatycznie po zdarzeniu `online`. `SseClient` utrzymuje połączenie z `/api/events` z wykładniczym ponawianiem (`1500 ms` do `30000 ms`).

## Warstwa danych: SQLite WAL, FTS5 i RRF

### Konfiguracja połączeń i schemat

`SqliteConnectionFactory` otwiera każde połączenie z `PRAGMA foreign_keys = ON` oraz `PRAGMA busy_timeout = <BusyTimeoutMs>` (domyślnie `5000` ms). Dla baz plikowych z `DatabaseOptions.EnableWal = true` ustawia `PRAGMA journal_mode = WAL` i `PRAGMA synchronous = NORMAL`.

`SqliteSchemaInitializer` wykonuje idempotentnie w jednej transakcji instrukcje DDL z `SqliteCoreSchema` i `SqliteAdaptationSchema`.

| Tabela / Obiekt | Rola | Kluczowe indeksy i triggery |
| --- | --- | --- |
| `thought_dumps` | Kolejka zrzutów WAL i licznik ponowień | Unikalny częściowy indeks na `client_generated_id`, indeks `(status, captured_at)` |
| `thought_atoms` | Atomy myśli, metadane, stan SM-2 i `VaultLocation` | Indeksy `source_dump_id`, `(lifecycle_state, updated_at)`, `sm2_next_review_at` |
| `atoms_fts` | Wirtualna tabela FTS5 (`unicode61 remove_diacritics 2`) | Triggery `trg_thought_atoms_ai`, `trg_thought_atoms_au`, `trg_thought_atoms_ad` |
| `atom_embeddings` | Wektory `float[]` jako `BLOB` z `model_name` i `dimensions` | Klucz obcy `atom_id` z `ON DELETE CASCADE` |
| `atom_links` | Graf powiązań (`RelatesTo`, `Blocks`, `Elaborates`, `DuplicateOf`) | Unikalny indeks `(source_atom_id, target_atom_id, link_type)` |
| `adaptation_rules`, `adaptation_rule_versions` | Reguły adaptacyjne i historia wersji | Unikalny `name COLLATE NOCASE` oraz `(rule_id, version)` |
| `behavioral_events`, `inferred_traits`, `cognitive_states` | Dziennik zdarzeń, wywnioskowane cechy i historia stanu | Indeks `occurred_at DESC`, unikalny `trait_key`, indeks `(updated_at DESC, id DESC)` |
| `action_proposals`, `autonomy_policies` | Propozycje akcji z audytem oraz polityki per `ActionType` | Indeks `(status, created_at DESC)`, klucz główny `action_type` |
| `push_subscriptions` | Subskrypcje Web Push (`endpoint`, `p256dh`, `auth`) | Unikalny `endpoint` |

### Wyszukiwanie hybrydowe (`HybridSemanticSearchService` i `HybridSearchScoring`)

1. **Ścieżka leksykalna (FTS5 BM25):** `BuildSafeFts5MatchQuery` wydobywa do `16` unikalnych tokenów alfanumerycznych i buduje zapytanie `"token"* OR ...`. Zapytanie używa wag `bm25(atoms_fts, 0.0, 3.0, 1.5, 2.0, 1.0, 1.0)` (dla kolumn `atom_id`, `title`, `normalized_content`, `tags`, `micro_step`, `mnemonic_cue`) i pomija atomy `Archived`.
2. **Ścieżka wektorowa (Cosine):** `SearchVectorAsync` filtruje `atom_embeddings` po `dimensions`, odrzuca `Archived` i pomija wyniki z podobieństwem cosinusowym `<= 0.0`.
3. **Fuzja Reciprocal Rank Fusion (RRF):** `FuseWithRrf` pobiera pulę `max(topK * 4, 20)` kandydatów i sumuje wkład `1.0 / (60.0 + rank)` (`DefaultRrfK = 60.0`). Wyniki sortuje malejąco po `CombinedScore`, `VectorScore` i `LexicalScore`.

## Vault Markdown i weryfikacja SHA-256

Warstwa Vault obejmuje `SandboxVaultFileSystem`, `VaultPathGuard`, `VaultAtomicFileOperations` oraz `VaultAtomFormatter`.

- **Izolacja ścieżek (`VaultPathGuard`):** Odrzuca ścieżki puste, zakorzenione (`/`, `\`, `~`, `:`), segmenty `.` i `..`, dostęp do `.system/` w zwykłych operacjach oraz symlinki wychodzące poza `VaultOptions.RootPath` (`vault.symlink_escape`). Eksport reguł (`WriteSystemRuleExportAsync`) akceptuje wyłącznie nazwę pliku `.md` w katalogu `VaultOptions.RulesSubdirectory` (`.system/rules`).
- **Atomowy zapis i blokady (`VaultAtomicFileOperations`):** Zapisuje UTF-8 bez BOM (`Utf8NoBom`) do pliku `<path>.<guid>.tmp` i podmienia cel przez `File.Move(..., overwrite: true)`. `SandboxVaultFileSystem` serializuje zapisy per ścieżka przez `SemaphoreSlim(1, 1)`.
- **Optymistyczne blokowanie SHA-256:** `ComputeContentHash` liczy skrót SHA-256 (małe litery hex). Podanie `expectedExistingHash` do `WriteNoteAtomicAsync` wywołuje `VerifyExpectedHashAsync` i zwraca `Error.Conflict("vault.hash_mismatch", ...)` przy niezgodności.
- **Konwencja katalogów (`VaultAtomFormatter`):** Osobne notatki mają ścieżkę `<katalog>/<slug>-<shortId>.md`, a refleksje dopisują sekcje do pliku dziennego `dziennik/yyyy-MM-dd.md`.

| `AtomKind` | Katalog Vault | Format pliku |
| --- | --- | --- |
| `Task` | `zadania/` | `<slug>-<shortId>.md` |
| `Knowledge` | `wiedza/` | `<slug>-<shortId>.md` |
| `Idea` | `pomysly/` | `<slug>-<shortId>.md` |
| `Problem` | `problemy/` | `<slug>-<shortId>.md` |
| `Event` | `wydarzenia/` | `<slug>-<shortId>.md` |
| `MetaRule` | `reguly/` | `<slug>-<shortId>.md` |
| `Reflection` | `dziennik/` | `dziennik/yyyy-MM-dd.md` (dopisywanie sekcji) |
| Pozostałe (fallback) | `notatki/` | `<slug>-<shortId>.md` |

Plik notatki zawiera frontmatter YAML, kotwicę `<!-- atom:<guid> -->`, bloki `> **Mikrokrok:**` / `> **Skojarzenie:**` oraz sekcję `## Powiązania` z wikilinkami `[[Tytuł]]`.

## Hybrydowy routing LLM (`HybridLlmGateway`)

`HybridLlmClientFactory` i `HybridLlmGateway` integrują `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator<string, Embedding<float>>`).

- **Routing etapów:** `ResolveProviderForStage` mapuje `LlmStage` (`Decompose`, `Enrich`, `ActionPlanning`, `ProfileSynthesis`) na `Ollama` lub `OpenAI` zgodnie z sekcją `Ai:Routing` w `AiOptions`. Embeddingi używają dostawcy `Ai:DefaultProvider`.
- **Konfiguracja dostawców:** `Ollama` korzysta z `OllamaApiClient` (`Endpoint`, `ChatModel`, `EmbeddingModel`). `OpenAI` wymaga `Providers:OpenAI:Enabled = true` oraz zmiennej `BRAINDUMPER_OPENAI_KEY` (opcjonalny endpoint z `BRAINDUMPER_OPENAI_ENDPOINT`).
- **Fallback:** Błąd, timeout lub brak konfiguracji `OpenAI` w czacie, embeddingach lub `IsAvailableAsync` przełącza wywołanie na lokalną `Ollama`.
- **Ekstrakcja i naprawa JSON:** `LlmJsonExtractor` usuwa ogrodzenia ` ``` ` i wycina zbalansowany obiekt `{...}` lub tablicę `[...]`. Przy błędzie deserializacji `TryRepairJsonAsync` powtarza naprawę JSON do `Math.Clamp(MaxJsonRepairAttempts, 0, 3)` razy.
- **Limity czasu:** Każde żądanie LLM działa z timeoutem `Math.Clamp(RequestTimeoutSeconds, 5, 600)` s (domyślnie `90` s).

## Silnik autonomii i wtyczki akcji

`AutonomyPolicyEngine` sprawdza politykę dla `ActionType` w tabeli `autonomy_policies` i deleguje wykonanie do `ActionExecutionService`. Dla `ActionType.UpsertAdaptationRule` silnik wymusza `RequireApproval` (gdy typ nie jest `Disabled`) i odrzuca ustawienie `Auto`/`NotifyAfter` błędem `autonomy.meta_rule_requires_approval`.

`ActionPluginRegistry` rejestruje cztery wtyczki zewnętrzne (bez OAuth, domyślnie `RequireApproval`):

| Wtyczka | `ActionType` | Mechanizm i zabezpieczenia |
| --- | --- | --- |
| `CalendarActionPlugin` | `CreateCalendarEvent` | Generuje `.ics` (`IcsEventBuilder`, domyślnie `30 min`, maks. `1440 min`) atomowo w `.system/calendar` z kontrolą path traversal. Opcjonalny `PUT` przez `CalDavEventUploader` (timeout `15 s`, Basic Auth z `BRAINDUMPER_CALDAV_PASSWORD`). |
| `OsNotificationPlugin` | `SendNotification` | Uruchamia `notify-send` przez `SafeProcessRunner` (timeout `5 s`, bezpieczna degradacja headless) i wysyła Web Push przez `WebPushDispatcher` (HTTPS, `TTL: 3600`, timeout `10 s`, VAPID z `BRAINDUMPER_VAPID_PRIVATE_KEY`, usuwanie subskrypcji po `404`/`410`). |
| `WebhookActionPlugin` | `CallWebhook` | Zezwala wyłącznie na nazwy z `ActionPluginsOptions.AllowedWebhooks` i metody `POST`/`PUT`/`PATCH`/`GET`. Nagłówek autoryzacji odczytuje ze zmiennej `AuthHeaderValueEnv`. Timeout `[1, 120]` s, przycinanie odpowiedzi do `1024` znaków. |
| `LocalScriptPlugin` | `RunLocalScript` | Wczytuje manifest `.system/scripts/manifest.json` (`ScriptManifestValidator`). Waliduje nazwę regexem `^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$`, blokuje ucieczkę poza katalog skryptów, weryfikuje parametry (`MaxLength`, `Pattern` z timeoutem `200 ms`, zakaz `\0`/`\r`/`\n`). `SafeProcessRunner` uruchamia proces bez powłoki (`UseShellExecute = false`, `ArgumentList`) i kończy drzewo procesów po przekroczeniu `[1, 300]` s. |

Akcje `ActionType.UpsertAdaptationRule` wykonuje bezpośrednio `ActionExecutionService` przez `RuleManagementService.ApplyApprovedUpsertAsync` (zapis wersji w SQLite i eksport Markdown do `.system/rules`).

## Workery w tle

`DependencyInjection.AddBraindumperInfrastructure` rejestruje trzy usługi `BackgroundService`:

| Komponent | Harmonogram / Wyzwalacz | Zachowanie |
| --- | --- | --- |
| `DumpProcessingWorker` | Start aplikacji + kanał `DumpProcessingSignal` (`Channel<Guid>`) | Inicjalizuje schemat SQLite, wznawia do `100` zrzutów (`RecoverPendingDumpsAsync`), uruchamia `ICognitivePipeline.ProcessDumpAsync` w nowym zakresie DI i ponawia błędy `ExternalFailure`/`Unexpected` do `3` razy z opóźnieniem `2s * 2^(retryCount - 1)`. |
| `SurfacingSchedulerWorker` | `PeriodicTimer` co `SchedulerIntervalMinutes` (`15 min`, zakres `[1, 1440]`) | Buduje `SurfacingPlan`, liczy odcisk planu (`BuildPlanFingerprint`) i publikuje `surface.refreshed` przy zmianie lub po upływie `60 min` (`MinimumRepublishCooldown`). |
| `ProfileSynthesisWorker` | `PeriodicTimer` co `SchedulerIntervalMinutes` (zakres `[1, 60]`) | Uruchamia `IProfileSynthesisService.SynthesizeAsync`, gdy liczba przetworzonych zrzutów osiągnie `ProfileSynthesisDumpInterval` (`15`) lub upłynie `6 godzin` (`PeriodicFallbackInterval`). |

## Niezmienniki domenowe

Warstwa `Braindumper.Domain` wymusza niezmienniki przez metody `Create` i mutatory zwracające `Result` lub `Result<T>`:

- **`Result` / `Result<T>`:** `IsSuccess == true` wymaga `Error == Error.None`. `IsSuccess == false` wymaga błędu innego niż `Error.None`. Odczyt `Value` przy błędzie rzuca `InvalidOperationException`.
- **`ThoughtDump`:** Wymaga niepustego `RawContent`, ustawia domyślny kanał `"pwa"`, blokuje powrót ze stanu `Processed` do `Processing`/`Queued` oraz zwiększa `RetryCount` przy `MarkFailed`.
- **`ThoughtAtom`:** Wymaga `SourceDumpId`, `Title`, `NormalizedContent` i `CognitiveMetadata`. Automatycznie inicjalizuje SM-2 dla `AtomKind.Knowledge`, normalizuje tagi do małych liter, blokuje `Complete` dla `Archived` i `Defer` dla `Completed`/`Archived`, ustawia `HasChronicAvoidanceSignal` przy `DeferCount >= 3`.
- **`CognitiveMetadata` i `SpacedRepetitionState`:** `EmotionalValence` w `[-1.0, 1.0]`, `Arousal` w `[0.0, 1.0]`, `IsOverwhelmSignal` przy `ActivationFriction.High` lub `EmotionalValence <= -0.5 && Arousal >= 0.7`. SM-2 wymusza `quality` w `[0, 5]`, `EaseFactor >= 1.3` (domyślnie `2.5`) i reset serii przy `quality < 3`.
- **`VaultLocation` i `AtomLink`:** `VaultLocation` blokuje ścieżki puste, bezwzględne, `\0` oraz segmenty `.` i `..`. `AtomLink` blokuje samo-połączenia i wymaga `Confidence` w `[0.0, 1.0]`.
- **`ActionProposal` i `AutonomyPolicy`:** Tworzenie propozycji odrzuca `AutonomyLevel.Disabled`. `Approve`/`Reject` działają tylko ze stanu `PendingApproval`, `MarkExecuted`/`MarkFailed` tylko z `Approved`, `MarkRolledBack` tylko z `Executed`. Domyślny poziom to `RequireApproval`, a `SuggestedUpgradeAvailable` aktywuje się po `>= 5` zatwierdzeniach i `0` odrzuceniach (z wyłączeniem `UpsertAdaptationRule`).
- **`AdaptationRule`, `BehavioralTrait`, `CognitiveStateSnapshot`:** Wersjonowanie monotoniczne `Version >= 1`, `RestoreFromVersion` wymaga zgodnego `RuleId`. Stany `Pinned` i `Dismissed` blokują `RefreshInference`. `IsOverwhelmed` ma wartość `true` przy `EnergyLevel.Overwhelmed` lub `OverloadScore >= 0.75`.

## Powiązana dokumentacja

- [Dokumentacja API (REST i SSE)](api.md)
- [Algorytmy, punktacja i maszyna stanów](algorytmy.md)
- [Publikacja HTTPS przez Tailscale](tailscale.md)
- [Historyczny opis prototypu poc-v0](prototyp-poc.md)
- [ADR-001: Architektura warstwowa](adr/001-architektura-warstwowa.md)
- [ADR-002: Hybrydowa brama AI i kolejka WAL](adr/002-hybrydowe-ai-i-wal.md)
- [ADR-003: Poziomy autonomii i akcje bez OAuth](adr/003-autonomia-i-akcje.md)
