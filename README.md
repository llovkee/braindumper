# braindumper

Lokalny system w `.NET 10` i React PWA, który zapisuje surowe zrzuty myśli do kolejki SQLite WAL, kompiluje je przez LLM do notatek Markdown i zarządza zadaniami, powtórkami SM-2 oraz akcjami bez OAuth.

## Wymagania wstępne

| Narzędzie | Wersja / Konfiguracja | Rola |
| --- | --- | --- |
| .NET SDK | `10.0.x` (`global.json`: `10.0.0`, `rollForward: latestMinor`) | Kompilacja, uruchomienie backendu i testy |
| Node.js i npm | Node.js z `npm` (Vite `6.3.5`, React `19.1.0`, TypeScript `5.8.3`) | Budowa i testy klienta PWA (`src/client-pwa`) |
| Ollama | Lokalna usługa na `http://localhost:11434`, modele `gemma4:e4b` i `nomic-embed-text` | Lokalna dekompozycja, wzbogacanie i embeddingi |
| Tailscale (opcjonalnie) | `tailscale` z HTTPS w Tailnet | Dostęp HTTPS z telefonu dla PWA, głosu i Web Push |

## Szybki start

1. Pobierz lokalne modele Ollama:

```bash
ollama pull gemma4:e4b
ollama pull nomic-embed-text
```

2. Zbuduj PWA, skopiuj wynik do `wwwroot`, skompiluj solucję i uruchom testy:

```bash
./scripts/build-all.sh
```

3. Uruchom `Braindumper.Api` (serwuje Minimal API oraz zbudowany klient PWA):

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

Interfejs deweloperski otwiera się na `http://localhost:5173`. Klient udostępnia 4 zakładki (`Zrzut`, `Teraz`, `Akcje`, `Baza`) oraz 6 motywów (`Obsidian`, `Papier`, `Nord`, `Gruvbox`, `Mocha`, `Tusz`).

## Konfiguracja

Konfigurację określa `src/Braindumper.Api/appsettings.json` (nadpisywany przez `appsettings.Development.json` i zmienne środowiskowe ASP.NET Core ze składnią sekcji `__`).

### Główne opcje `appsettings.json`

| Klucz | Typ | Domyślnie (`appsettings.json`) | Opis |
| --- | --- | --- | --- |
| `Database:ConnectionString` | `string` | `"Data Source=data/braindumper.db"` | Ścieżka bazy SQLite (w `Development`: `data/braindumper.dev.db`) |
| `Database:EnableWal` | `bool` | `true` | Ustawia `PRAGMA journal_mode = WAL` i `synchronous = NORMAL` |
| `Database:BusyTimeoutMs` | `int` | `5000` | Limit oczekiwania na blokadę SQLite (ms) |
| `Vault:RootPath` | `string` | `"data/vault"` | Katalog główny notatek Markdown (w `Development`: `data/vault-dev`) |
| `Vault:RulesSubdirectory` | `string` | `".system/rules"` | Katalog eksportu reguł adaptacyjnych |
| `Vault:ScriptsSubdirectory` | `string` | `".system/scripts"` | Katalog skryptów lokalnych |
| `Vault:CalendarSubdirectory` | `string` | `".system/calendar"` | Katalog eksportu plików `.ics` |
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
| `Surfacing:DefaultMaxItems` | `int` | `5` | Limit zadań w planie standardowym (`1..5`) |
| `Surfacing:OverwhelmedMaxItems` | `int` | `2` | Limit mikrokroków w trybie przeciążenia (`1..2`) |
| `Surfacing:MaxDueReviews` | `int` | `3` | Limit kart SM-2 w odpowiedzi `/api/surface` |
| `Surfacing:AvoidanceDeferThreshold` | `int` | `3` | Próg odłożeń dla flagi unikania i sugestii archiwizacji |
| `Surfacing:SchedulerIntervalMinutes` | `int` | `15` | Interwał workerów `SurfacingSchedulerWorker` i `ProfileSynthesisWorker` |
| `Surfacing:ProfileSynthesisDumpInterval` | `int` | `15` | Liczba przetworzonych zrzutów wyzwalająca syntezę profilu |
| `ActionPlugins:EnableOsNotifications` | `bool` | `true` | Powiadomienia Linux przez `notify-send` |
| `ActionPlugins:Calendar:CalDavEndpoint` | `string?` | `null` | Opcjonalny adres serwera CalDAV (`PUT`) |
| `ActionPlugins:LocalScripts:Enabled` | `bool` | `true` | Uruchamianie skryptów z białej listy `.system/scripts/manifest.json` |
| `ActionPlugins:LocalScripts:TimeoutSeconds` | `int` | `15` | Limit czasu skryptu lokalnego (`1..300` s) |
| `ActionPlugins:WebPush:Enabled` | `bool` | `false` | Włącza wysyłkę Web Push (VAPID) |
| `Cors:AllowedOrigins` | `string[]` | `["http://localhost:5173", "http://127.0.0.1:5173"]` | Dozwolone źródła CORS |
| `ReverseProxy:Enabled` | `bool` | `true` | Obsługa `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host` |
| `ReverseProxy:KnownNetworks` | `string[]` | `["100.64.0.0/10"]` | Zaufane podsieci reverse proxy (domyślnie CGNAT Tailscale) |

### Zmienne środowiskowe (sekrety i endpointy)

| Zmienna | Klucz w konfiguracji | Opis |
| --- | --- | --- |
| `BRAINDUMPER_OPENAI_KEY` | `Ai:Providers:OpenAI:ApiKeyEnv` | Klucz API OpenAI (wymagany przy `OpenAI:Enabled = true`) |
| `BRAINDUMPER_OPENAI_ENDPOINT` | Stała `HybridLlmClientFactory.OpenAiEndpointEnvVar` | Opcjonalny własny endpoint zgodny z OpenAI API |
| `BRAINDUMPER_CALDAV_PASSWORD` | `ActionPlugins:Calendar:CalDavPasswordEnv` | Hasło Basic Auth dla CalDAV |
| `BRAINDUMPER_VAPID_PRIVATE_KEY` | `ActionPlugins:WebPush:VapidPrivateKeyEnv` | Klucz prywatny VAPID dla Web Push |
| Własna nazwa zmiennej | `ActionPlugins:AllowedWebhooks:<name>:AuthHeaderValueEnv` | Wartość nagłówka autoryzacji dla wybranego webhooka |

## Struktura katalogów

```text
braindumper/
├── braindumper.sln                 # Solucja .NET 10
├── Directory.Build.props           # Wspólne flagi kompilacji (net10.0, TreatWarningsAsErrors)
├── Directory.Build.targets         # Wykluczenie generatora OllamaSharp.SourceGenerators
├── global.json                     # Przypięcie SDK .NET 10.0.0
├── scripts/
│   └── build-all.sh                # Budowa i testy PWA, synchronizacja wwwroot, build i testy .NET
├── src/
│   ├── Braindumper.Domain/         # Encje, obiekty wartości, SM-2, polityki autonomii, Result<T>
│   ├── Braindumper.Application/    # Potok poznawczy, surfacing, adaptacja, silnik autonomii, kontrakty
│   ├── Braindumper.Infrastructure/ # SQLite WAL + FTS5 + RRF, Vault, HybridLlmGateway, wtyczki, workery
│   ├── Braindumper.Api/            # Minimal API, SSE, RFC 7807 ProblemDetails, ForwardedHeaders, wwwroot
│   └── client-pwa/                 # Aplikacja React + TypeScript + Vite PWA (4 zakładki, 6 motywów)
├── tests/
│   ├── Braindumper.UnitTests/      # Testy jednostkowe domeny, aplikacji i infrastruktury
│   └── Braindumper.IntegrationTests/ # Testy integracyjne API i przepływów end-to-end
└── docs/
    ├── architektura.md             # Architektura systemu, diagramy Mermaid i niezmienniki
    ├── api.md                      # Specyfikacja endpointów REST i SSE z przykładami curl
    ├── algorytmy.md                # Punktacja, równanie OverloadScore, SM-2, synteza cech i stany autonomii
    ├── tailscale.md                # Instrukcja publikacji HTTPS przez tailscale serve
    ├── prototyp-poc.md             # Historyczny opis zakresu prototypu poc-v0
    └── adr/                        # Zapisy decyzji architektonicznych (ADR-001..003)
```

Katalogi generowane przez `VaultAtomFormatter` wewnątrz `Vault:RootPath`: `zadania/`, `wiedza/`, `pomysly/`, `problemy/`, `wydarzenia/`, `reguly/`, `dziennik/`, `notatki/`.

## Dokumentacja

- [Architektura systemu](docs/architektura.md)
- [Dokumentacja API (REST i SSE)](docs/api.md)
- [Algorytmy, punktacja i maszyna stanów](docs/algorytmy.md)
- [Publikacja HTTPS przez Tailscale](docs/tailscale.md)
- [Historyczny opis prototypu poc-v0](docs/prototyp-poc.md)
- [ADR-001: Architektura warstwowa](docs/adr/001-architektura-warstwowa.md)
- [ADR-002: Hybrydowa brama AI i kolejka WAL](docs/adr/002-hybrydowe-ai-i-wal.md)
- [ADR-003: Poziomy autonomii i akcje bez OAuth](docs/adr/003-autonomia-i-akcje.md)

## Autorzy

- Kazimierz Krześniak
- Michał Mueller
- Jakub Motyka
