# ADR-002: Hybrydowa brama AI (Microsoft.Extensions.AI) i kolejka WAL 202 Accepted

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Integracja LLM (`ILlmGateway`, `AiOptions`), kolejka zrzutów (`ThoughtDump`, `IDumpProcessingSignal`, `DatabaseOptions`)

## Kontekst i problem techniczny

Prototyp `poc-v0` wywoływał `IOllamaApiClient` synchronicznie podczas `POST /api/flush`. To rozwiązanie powodowało trzy problemy:

- **Blokowanie zapisu:** Klient czekał na wieloetapową inferencję LLM, a niedostępność Ollamy powodowała timeout i utratę danych.
- **Brak routingu dostawców:** Wszystkie zadania korzystały na sztywno z jednego modelu `gemma4:e4b`.
- **Brak kontroli formatu JSON:** Swobodna odpowiedź modelu nie przechodziła walidacji schematu ani kontrolowanej naprawy parsowania.

## Podjęta decyzja

System wprowadza interfejs `ILlmGateway` oparty na `Microsoft.Extensions.AI` oraz asynchroniczną kolejkę zrzutów w SQLite WAL.

### Hybrydowa brama AI (`ILlmGateway` i `AiOptions`)

1. **Kontrakt w Application:** `ILlmGateway` definiuje cztery metody: `CompleteStructuredJsonAsync<T>`, `CompleteTextAsync`, `GenerateEmbeddingAsync` oraz `IsAvailableAsync`.
2. **Implementacja w Infrastructure:** `HybridLlmGateway` i `HybridLlmClientFactory` korzystają z pakietów `Microsoft.Extensions.AI` (`11.0.1`), `Microsoft.Extensions.AI.OpenAI` (`11.0.1`) oraz `OllamaSharp` (`5.5.2`).
3. **Konfiguracja domyślna (`AiOptions`, sekcja `"Ai"`):**

| Parametr | Domyślna wartość | Opis |
| --- | --- | --- |
| `DefaultProvider` | `"Ollama"` | Domyślny dostawca LLM i embeddingów |
| `Providers:Ollama:Endpoint` | `"http://localhost:11434"` | Adres lokalnego serwera Ollama |
| `Providers:Ollama:ChatModel` | `"gemma4:e4b"` | Lokalny model czatowy |
| `Providers:Ollama:EmbeddingModel` | `"nomic-embed-text"` | Lokalny model wektorowy |
| `Providers:OpenAI:Enabled` | `false` | Opcjonalne włączenie zewnętrznego API OpenAI |
| `Providers:OpenAI:Model` | `"gpt-4o-mini"` | Model czatowy OpenAI |
| `Providers:OpenAI:EmbeddingModel` | `"text-embedding-3-small"` | Model wektorowy OpenAI |
| `Providers:OpenAI:ApiKeyEnv` | `"BRAINDUMPER_OPENAI_KEY"` | Nazwa zmiennej środowiskowej z kluczem API |
| `Routing:Decompose` | `"Ollama"` | Dostawca dla `LlmStage.Decompose` |
| `Routing:Enrich` | `"Ollama"` | Dostawca dla `LlmStage.Enrich` |
| `Routing:ActionPlanning` | `"Ollama"` | Dostawca dla `LlmStage.ActionPlanning` |
| `Routing:ProfileSynthesis` | `"Ollama"` | Dostawca dla `LlmStage.ProfileSynthesis` |
| `MaxJsonRepairAttempts` | `1` | Limit prób naprawy niepoprawnego JSON (`0..3`) |
| `RequestTimeoutSeconds` | `90` | Limit czasu pojedynczego żądania LLM (`5..600` s) |

OpenAI pozostaje domyślnie wyłączone. Błąd, timeout lub brak konfiguracji OpenAI przełącza wywołanie na lokalną `Ollama`.

### Kolejka WAL i wzorzec `202 Accepted`

1. **Zapis trwały:** Zrzut zapisuje się jako `ThoughtDump` ze statusem `DumpStatus.Queued` w SQLite WAL (`EnableWal = true`, `BusyTimeoutMs = 5000`).
2. **Idempotencja offline:** `ThoughtDump.ClientGeneratedId` i `IThoughtDumpRepository.GetByClientGeneratedIdAsync` eliminują duplikaty przy ponownej wysyłce (`CreateDumpResponse.IsDuplicate`).
3. **Asynchroniczna odpowiedź HTTP:** `POST /api/dumps` w `DumpEndpoints` zwraca `202 Accepted` z nagłówkiem `Location: /api/dumps/{id}` natychmiast po zapisie rekordu.
4. **Sygnalizacja i wznawianie:** `IDumpProcessingSignal` budzi `DumpProcessingWorker`, a `GetPendingForRecoveryAsync` wznawia do `100` nieprzetworzonych zrzutów po restarcie.
5. **Stany i zdarzenia:** `ThoughtDump` przechodzi przez `Queued`, `Processing`, `Processed` oraz `Failed` (z ponawianiem do `3` prób przez `RequeueForRetry`). `IRealtimeEventPublisher` wysyła zdarzenia SSE `dump.queued`, `dump.processed` i `dump.failed`.

## Konsekwencje

### Zyski

- Czas odpowiedzi `POST /api/dumps` zależy wyłącznie od lokalnego zapisu SQLite WAL, bez czekania na inferencję LLM.
- Wyłączenie lub przeciążenie Ollamy nie powoduje utraty zrzutów, ponieważ rekordy czekają w kolejce na wznowienie.
- Routing per `LlmStage` pozwala utrzymać wybrane etapy lokalnie i kierować pozostałe do zewnętrznego API.

### Narzut

- Pakiet `OllamaSharp` zawiera generator źródeł zbędny przy bezpośrednim użyciu `Microsoft.Extensions.AI`. `Braindumper.Infrastructure.csproj` ustawia `PrivateAssets="analyzers"`, a `Directory.Build.targets` usuwa `OllamaSharp.SourceGenerators` przed kompilacją.
- Asynchroniczny przepływ wymaga śledzenia postępu po stronie klienta przez `DumpStatusResponse` i strumień `/api/events`.
- Wymuszenie ustrukturyzowanego JSON na mniejszych modelach wymaga ekstrakcji (`LlmJsonExtractor`) i prób naprawy (`MaxJsonRepairAttempts`).

### Odrzucone alternatywy

- **Zewnętrzny broker kolejek (RabbitMQ, Redis):** Odrzucony z powodu wymogu uruchomienia dodatkowego procesu w lokalnym wdrożeniu jednowęzłowym.
- **Wyłącznie chmurowe API LLM:** Odrzucone z powodu kosztów, wymogu stałej sieci i lokalnego przechowywania treści.
- **Bezpośrednie wywołania SDK dostawców w warstwie Application:** Odrzucone, aby izolować zależności biblioteczne w `Braindumper.Infrastructure`.
