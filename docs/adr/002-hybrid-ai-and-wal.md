# ADR-002: Hybrydowa brama AI (Microsoft.Extensions.AI) i kolejka WAL 202 Accepted

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Integracja LLM (`ILlmGateway`, `AiOptions`), kolejka zrzutów (`ThoughtDump`, `IDumpProcessingSignal`, `DatabaseOptions`)

## Kontekst i problem techniczny

Prototyp `poc-v0` wywoływał `IOllamaApiClient` bezpośrednio podczas obsługi żądania `POST /api/flush`. Takie podejście powodowało trzy problemy techniczne:

- **Blokowanie przechwytywania myśli:** Klient czekał na zakończenie wieloetapowej inferencji LLM. Przeciążenie lub wyłączenie Ollamy groziło timeoutem i utratą zrzutu.
- **Brak elastyczności dostawców:** Kod wiązał wszystkie zadania (klasyfikację, ekstrakcję, zapis notatek) z jednym lokalnym modelem `gemma4:e4b`.
- **Brak gwarantowanego formatu wyjścia:** Swobodny tekst z modelu nie wymuszał schematu JSON ani kontrolowanej naprawy błędów parsowania.

## Podjęta decyzja

System wprowadza abstrakcję `ILlmGateway` opartą na `Microsoft.Extensions.AI` oraz asynchroniczny potok przetwarzania z kolejką w SQLite WAL.

### Hybrydowa brama AI (`ILlmGateway` i `AiOptions`)

1. **Kontrakt w warstwie Application:** Interfejs `ILlmGateway` definiuje cztery metody: `CompleteStructuredJsonAsync<T>`, `CompleteTextAsync`, `GenerateEmbeddingAsync` oraz `IsAvailableAsync`.
2. **Abstrakcja dostawców w Infrastructure:** Projekt `Braindumper.Infrastructure` dołącza pakiety `Microsoft.Extensions.AI` (`9.10.2`), `OllamaSharp` (`5.4.9`) oraz `Microsoft.Extensions.AI.OpenAI` (`9.10.2-preview.1.25552.1`).
3. **Konfiguracja domyślna i routing etapów (`AiOptions`, sekcja `"Ai"`):**

| Parametr | Domyślna wartość | Opis |
| --- | --- | --- |
| `DefaultProvider` | `"Ollama"` | Domyślny dostawca LLM |
| `Providers:Ollama:Endpoint` | `"http://localhost:11434"` | Adres lokalnej instancji Ollama |
| `Providers:Ollama:ChatModel` | `"gemma4:e4b"` | Lokalny model czatowy |
| `Providers:Ollama:EmbeddingModel` | `"nomic-embed-text"` | Lokalny model wektorowy |
| `Providers:OpenAI:Enabled` | `false` | Opcjonalne włączenie zewnętrznego API OpenAI |
| `Providers:OpenAI:Model` | `"gpt-4o-mini"` | Model czatowy OpenAI |
| `Providers:OpenAI:EmbeddingModel` | `"text-embedding-3-small"` | Model wektorowy OpenAI |
| `Providers:OpenAI:ApiKeyEnv` | `"BRAINDUMPER_OPENAI_KEY"` | Nazwa zmiennej środowiskowej z kluczem API |
| `Routing:Decompose` | `"Ollama"` | Dostawca dla etapu `LlmStage.Decompose` |
| `Routing:Enrich` | `"Ollama"` | Dostawca dla etapu `LlmStage.Enrich` |
| `Routing:ActionPlanning` | `"Ollama"` | Dostawca dla etapu `LlmStage.ActionPlanning` |
| `Routing:ProfileSynthesis` | `"Ollama"` | Dostawca dla etapu `LlmStage.ProfileSynthesis` |
| `MaxJsonRepairAttempts` | `1` | Liczba prób naprawy niepoprawnego JSON |
| `RequestTimeoutSeconds` | `90` | Limit czasu pojedynczego wywołania LLM |

Zewnętrzne API OpenAI pozostaje domyślnie wyłączone. Użytkownik przypisuje wybrane etapy `LlmStage` do OpenAI w konfiguracji bez modyfikacji kodu domenowego.

### Kolejka WAL i wzorzec `202 Accepted`

1. **Natychmiastowy zapis trwały:** System zapisuje zrzut jako encję `ThoughtDump` ze statusem `DumpStatus.Queued` w bazie SQLite z trybem WAL (`DatabaseOptions.EnableWal = true`, `BusyTimeoutMs = 5000`).
2. **Idempotencja offline:** Pole `ThoughtDump.ClientGeneratedId` i metoda `IThoughtDumpRepository.GetByClientGeneratedIdAsync` zapobiegają duplikatom przy ponowieniu wysyłki (`CreateDumpResponse.IsDuplicate`).
3. **Asynchroniczna odpowiedź HTTP:** Endpoint `POST /api/dumps` w `DumpEndpoints` zwraca `CreateDumpResponse` z kodem `202 Accepted` i nagłówkiem `Location: /api/dumps/{id}` natychmiast po zapisie rekordu w SQLite, a przetwarzanie w tle realizuje `DumpProcessingWorker`.
4. **Sygnalizacja i odzyskiwanie:** `IDumpProcessingSignal` budzi worker w tle (`NotifyDumpQueuedAsync`, `WaitForDumpsAsync`), a `IThoughtDumpRepository.GetPendingForRecoveryAsync` wznawia zrzuty po restarcie procesu.
5. **Maszyna stanów i zdarzenia:** `ThoughtDump` przechodzi przez stany `Queued`, `Processing`, `Processed` oraz `Failed` (z licznikiem `RetryCount` i metodą `RequeueForRetry()`). `IRealtimeEventPublisher` publikuje postęp zdarzeniami SSE (`dump.queued`, `dump.processed`, `dump.failed`).

## Konsekwencje

### Zyski

- Czas odpowiedzi na przechwycenie myśli zależy wyłącznie od lokalnego zapisu w SQLite WAL, a nie od czasu inferencji LLM.
- Niedostępność Ollamy nie powoduje utraty danych, ponieważ surowe zrzuty czekają w kolejce na wznowienie.
- Routing per `LlmStage` zachowuje prywatność lokalną dla wybranych etapów i pozwala delegować inne do API chmurowego.

### Narzut

- Pakiet `OllamaSharp 5.4.9` zawiera generator źródeł dla Roslyn 4.14 (SDK `9.0.300+`). Plik `Directory.Build.targets` usuwa analizator `OllamaSharp.SourceGenerators` przed kompilacją dla środowisk z SDK `9.0.1xx`.
- Architektura asynchroniczna wymaga śledzenia statusu przetwarzania po stronie klienta (`DumpStatusResponse` oraz strumień `/api/events`).
- Wymuszenie ustrukturyzowanego wyjścia JSON na małych modelach lokalnych wymaga obsługi prób naprawy (`MaxJsonRepairAttempts`).

### Odrzucone alternatywy

- **Zewnętrzny broker kolejek (RabbitMQ, Redis):** Zespół odrzucił brokera, ponieważ wymaga on dodatkowego procesu infrastrukturalnego w lokalnym wdrożeniu jednowęzłowym.
- **Wyłączne wykorzystanie chmurowego API LLM:** Zespół odrzucił ten wariant z powodu kosztów, zależności od sieci i wymogu lokalnej prywatności myśli.
- **Bezpośrednie użycie SDK dostawców w warstwie Application:** Zespół odrzucił takie wiązanie, aby zapobiec przeciekowi typów bibliotecznych poza `Braindumper.Infrastructure`.
