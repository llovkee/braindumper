# braindumper

Lokalny system cognitive-first w .NET 9 i React PWA, który przechwytuje surowy strumień myśli do kolejki SQLite WAL, kompiluje go przez LLM do notatek Markdown i zarządza zadaniami, powtórkami SM-2 oraz akcjami bez OAuth.

## Wymagania wstępne

| Narzędzie | Wersja / Konfiguracja | Rola |
| --- | --- | --- |
| .NET SDK | `9.0.x` (`global.json`: `9.0.0`, `rollForward: latestMinor`) | Kompilacja i uruchomienie backendu oraz testów |
| Node.js i npm | Node.js z `npm` (Vite `6.3.5`, React `19.1.0`, TypeScript `5.8.3`) | Budowanie i testy klienta PWA (`src/client-pwa`) |
| Ollama | Lokalna usługa na `http://localhost:11434`, modele `gemma4:e4b` i `nomic-embed-text` | Lokalna dekompozycja, wzbogacanie i embeddingi |
| Tailscale (opcjonalnie) | `tailscale` z włączonym HTTPS w Tailnet | Bezpieczny dostęp HTTPS z telefonu dla PWA, głosu i Web Push |

## Szybki start

1. Pobierz lokalne modele Ollama:

```bash
ollama pull gemma4:e4b
ollama pull nomic-embed-text
```

2. Zbuduj PWA, zsynchronizuj `wwwroot`, skompiluj solucję i uruchom pełny zestaw testów:

```bash
./scripts/build-all.sh
```

3. Uruchom serwer `Braindumper.Api` (serwuje API oraz zbudowaną aplikację PWA):

```bash
dotnet run --project src/Braindumper.Api
```

Domyślny profil `http` w `src/Braindumper.Api/Properties/launchSettings.json` nasłuchuje na `http://localhost:5001`.

4. Zweryfikuj stan serwera:

```bash
curl http://localhost:5001/api/health
```

### Tryb deweloperski PWA (Vite HMR)

`src/client-pwa/vite.config.ts` kieruje żądania `/api` na `http://localhost:5000`. Uruchom backend i serwer Vite w dwóch terminalach:

```bash
dotnet run --project src/Braindumper.Api --urls http://localhost:5000
```

```bash
cd src/client-pwa && npm run dev
```

Interfejs deweloperski otwiera się pod adresem `http://localhost:5173`.

## Konfiguracja

Konfigurację aplikacji określa plik `src/Braindumper.Api/appsettings.json` (nadpisywany przez `appsettings.Development.json` oraz zmienne środowiskowe ASP.NET Core ze składnią sekcji `__`).

### Główne opcje `appsettings.json`

| Klucz | Typ | Domyślnie (`appsettings.json`) | Opis |
| --- | --- | --- | --- |
| `Database:ConnectionString` | `string` | `"Data Source=data/braindumper.db"` | Ścieżka bazy SQLite (w `Development`: `data/braindumper.dev.db`) |
| `Database:EnableWal` | `bool` | `true` | Włącza `PRAGMA journal_mode = WAL` i `synchronous = NORMAL` |
| `Database:BusyTimeoutMs` | `int` | `5000` | Limit oczekiwania na blokadę SQLite (ms) |
| `Vault:RootPath` | `string` | `"data/vault"` | Katalog główny notatek Markdown (w `Development`: `data/vault-dev`) |
| `Vault:RulesSubdirectory` | `string` | `".system/rules"` | Katalog eksportu reguł adaptacyjnych |
| `Vault:ScriptsSubdirectory` | `string` | `".system/scripts"` | Katalog skryptów lokalnych |
| `Vault:CalendarSubdirectory` | `string` | `".system/calendar"` | Domyślny katalog eksportu plików `.ics` |
| `Vault:DefaultInboxPath` | `string` | `"inbox.md"` | Domyślna względna ścieżka skrzynki odbiorczej |
| `Ai:DefaultProvider` | `string` | `"Ollama"` | Domyślny dostawca LLM i embeddingów (`Ollama` lub `OpenAI`) |
| `Ai:Providers:Ollama:Endpoint` | `string` | `"http://localhost:11434"` | Adres lokalnego serwera Ollama |
| `Ai:Providers:Ollama:ChatModel` | `string` | `"gemma4:e4b"` | Lokalny model czatowy |
| `Ai:Providers:Ollama:EmbeddingModel` | `string` | `"nomic-embed-text"` | Lokalny model wektorowy |
| `Ai:Providers:OpenAI:Enabled` | `bool` | `false` | Włącza opcjonalnego dostawcę OpenAI |
| `Ai:Providers:OpenAI:Model` | `string` | `"gpt-4o-mini"` | Model czatowy OpenAI |
| `Ai:Providers:OpenAI:EmbeddingModel` | `string` | `"text-embedding-3-small"` | Model wektorowy OpenAI |
| `Ai:Routing:*` | `string` | `"Ollama"` | Routing per etap: `Decompose`, `Enrich`, `ActionPlanning`, `ProfileSynthesis` |
| `Ai:MaxJsonRepairAttempts` | `int` | `1` | Liczba prób naprawy niepoprawnego JSON z LLM (`0..3`) |
| `Ai:RequestTimeoutSeconds` | `int` | `90` | Timeout pojedynczego żądania LLM (`5..600` s) |
| `Surfacing:DefaultMaxItems` | `int` | `5` | Maksymalna liczba zadań w planie standardowym (`1..5`) |
| `Surfacing:OverwhelmedMaxItems` | `int` | `2` | Maksymalna liczba mikrokroków w trybie przeciążenia (`1..2`) |
| `Surfacing:MaxDueReviews` | `int` | `3` | Maksymalna liczba kart SM-2 w odpowiedzi `/api/surface` |
| `Surfacing:AvoidanceDeferThreshold` | `int` | `3` | Próg odłożeń dla flagi unikania i sugestii odpuszczenia |
| `Surfacing:SchedulerIntervalMinutes` | `int` | `15` | Interwał workerów `SurfacingSchedulerWorker` i `ProfileSynthesisWorker` |
| `Surfacing:ProfileSynthesisDumpInterval` | `int` | `15` | Liczba przetworzonych zrzutów wyzwalająca syntezę profilu |
| `ActionPlugins:EnableOsNotifications` | `bool` | `true` | Wysyłka powiadomień Linux przez `notify-send` |
| `ActionPlugins:Calendar:CalDavEndpoint` | `string?` | `null` | Opcjonalny adres serwera CalDAV (`PUT`) |
| `ActionPlugins:LocalScripts:Enabled` | `bool` | `true` | Włącza uruchamianie skryptów z białej listy `.system/scripts/manifest.json` |
| `ActionPlugins:LocalScripts:TimeoutSeconds` | `int` | `15` | Limit czasu wykonania skryptu lokalnego (`1..300` s) |
| `ActionPlugins:WebPush:Enabled` | `bool` | `false` | Włącza wysyłkę Web Push (VAPID) |
| `Cors:AllowedOrigins` | `string[]` | `["http://localhost:5173", "http://127.0.0.1:5173"]` | Dozwolone źródła CORS |
| `ReverseProxy:Enabled` | `bool` | `true` | Obsługa `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host` |
| `ReverseProxy:KnownNetworks` | `string[]` | `["100.64.0.0/10"]` | Zaufane podsieci reverse proxy (domyślnie zakres CGNAT Tailscale) |

### Zmienne środowiskowe (sekrety i endpointy)

| Zmienna | Domyślny klucz w konfiguracji | Opis |
| --- | --- | --- |
| `BRAINDUMPER_OPENAI_KEY` | `Ai:Providers:OpenAI:ApiKeyEnv` | Klucz API OpenAI (wymagany przy `OpenAI:Enabled = true`) |
| `BRAINDUMPER_OPENAI_ENDPOINT` | Stała `HybridLlmClientFactory.OpenAiEndpointEnvVar` | Opcjonalny własny endpoint zgodny z OpenAI API |
| `BRAINDUMPER_CALDAV_PASSWORD` | `ActionPlugins:Calendar:CalDavPasswordEnv` | Hasło Basic Auth dla CalDAV |
| `BRAINDUMPER_VAPID_PRIVATE_KEY` | `ActionPlugins:WebPush:VapidPrivateKeyEnv` | Klucz prywatny VAPID dla Web Push |
| Własna nazwa zmiennej | `ActionPlugins:AllowedWebhooks:<name>:AuthHeaderValueEnv` | Wartość nagłówka autoryzacji dla wybranego webhooka |

## Struktura katalogów

```text
braindumper/
├── braindumper.sln                 # Solucja .NET 9
├── Directory.Build.props           # Wspólne flagi kompilacji (net9.0, TreatWarningsAsErrors)
├── Directory.Build.targets         # Wykluczenie niezgodnego generatora OllamaSharp.SourceGenerators
├── global.json                     # Przypięcie SDK .NET 9.0
├── scripts/
│   └── build-all.sh                # Budowa i testy PWA, synchronizacja wwwroot, build i testy .NET
├── src/
│   ├── Braindumper.Domain/         # Encje, obiekty wartości, SM-2, polityki autonomii, Result<T>
│   ├── Braindumper.Application/    # Potok poznawczy, surfacing, adaptacja, silnik autonomii, kontrakty
│   ├── Braindumper.Infrastructure/ # SQLite WAL + FTS5 + RRF, Vault v2, HybridLlmGateway, wtyczki 3b, workery
│   ├── Braindumper.Api/            # Minimal API, SSE, RFC 7807 ProblemDetails, ForwardedHeaders, wwwroot
│   └── client-pwa/                 # Aplikacja React + TypeScript + Vite PWA (IndexedDB, SSE, Web Speech)
├── tests/
│   ├── Braindumper.UnitTests/      # Testy jednostkowe domeny, aplikacji i infrastruktury
│   └── Braindumper.IntegrationTests/ # Testy integracyjne API i przepływów end-to-end
└── docs/
    ├── ARCHITECTURE.md             # Architektura systemu, diagramy Mermaid i niezmienniki
    ├── API.md                      # Specyfikacja endpointów REST i SSE z przykładami curl
    ├── PSYCHOLOGY.md               # Mapowanie mechanizmów psychologicznych na klasy w kodzie
    ├── TAILSCALE.md                # Instrukcja publikacji HTTPS przez tailscale serve
    ├── vision.md                   # Historyczna wizja projektu z etapu poc-v0
    └── adr/                        # Zapisy decyzji architektonicznych (ADR-001..003)
```

## Dokumentacja

- [Architektura systemu](docs/ARCHITECTURE.md)
- [Dokumentacja API (REST i SSE)](docs/API.md)
- [Mechanizmy psychologiczne w kodzie](docs/PSYCHOLOGY.md)
- [Publikacja HTTPS przez Tailscale](docs/TAILSCALE.md)
- [ADR-001: Architektura Clean Slate](docs/adr/001-clean-slate-architecture.md)
- [ADR-002: Hybrydowa brama AI i kolejka WAL](docs/adr/002-hybrid-ai-and-wal.md)
- [ADR-003: Poziomy autonomii i akcje bez OAuth](docs/adr/003-autonomy-and-actions-without-oauth.md)

## Autorzy

- Kazimierz Krześniak
- Michał Mueller
- Jakub Motyka
