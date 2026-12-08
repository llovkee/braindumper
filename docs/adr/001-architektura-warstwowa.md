# ADR-001: Architektura warstwowa (.NET 10, SQLite WAL, Vault Markdown, PWA)

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Struktura solucji `braindumper.sln`, warstwy Clean Architecture, stos technologiczny

## Kontekst i problem techniczny

Prototyp `poc-v0` zweryfikował zapis surowego tekstu do plików Markdown przez serwer HTTP. Analiza kodu `poc-v0` wykazała pięć ograniczeń:

- **Brak separacji warstw:** Projekt `Server` łączył routing HTTP (`Program.cs`), logikę agenta (`SemanticMemoryAgent`), narzędzia plikowe (`UnixVaultTools`) i dostęp do dysku (`SandboxVaultFileSystem`).
- **Synchroniczne przetwarzanie HTTP:** Endpoint `POST /api/flush` uruchamiał pełną inferencję LLM przed zwrotem odpowiedzi i blokował klienta przy opóźnieniu modelu.
- **Sztywne wiązanie z jednym modelem:** `Server/Program.cs` tworzył bezpośrednio `OllamaApiClient` ze stałym adresem `http://localhost:11434` i modelem `gemma4:e4b`.
- **Brak bazy stanu:** System zapisywał wyłącznie pliki Markdown bez kolejki zrzutów, grafu powiązań, harmonogramu SM-2, polityk autonomii i profilu użytkownika.
- **Klient wyłącznie konsolowy:** Projekt `Client` nie obsługiwał urządzeń mobilnych, trybu offline ani powiadomień push.

## Podjęta decyzja

Zespół zastąpił prototyp `poc-v0` architekturą warstwową w solucji `braindumper.sln` opartej na `.NET 10` (`net10.0`).

### Projekty i zależności

| Projekt | Rola | Zależności projektowe | Kluczowe pakiety |
| --- | --- | --- | --- |
| `src/Braindumper.Domain` | Encje, obiekty wartości, niezmienniki domenowe, `Result<T>` | Brak | Brak |
| `src/Braindumper.Application` | Interfejsy portów, potok, surfacing, adaptacja, kontrakty DTO, opcje | `Braindumper.Domain` | `Microsoft.Extensions.Logging.Abstractions` 11.0.1, `Microsoft.Extensions.Options` 11.0.1 |
| `src/Braindumper.Infrastructure` | Repozytoria SQLite, brama LLM, Vault, wtyczki akcji, workery | `Braindumper.Application`, `Braindumper.Domain` | `Microsoft.Data.Sqlite` 11.0.1, `Microsoft.Extensions.AI` 11.0.1, `Microsoft.Extensions.AI.OpenAI` 11.0.1, `Microsoft.Extensions.Hosting.Abstractions` 11.0.1, `Microsoft.Extensions.Http` 11.0.1, `OllamaSharp` 5.5.2, `YamlDotNet` 18.1.1 |
| `src/Braindumper.Api` | Minimal API, SSE, middleware i kompozycja DI | `Braindumper.Application`, `Braindumper.Infrastructure`, `Braindumper.Domain` | `Microsoft.NET.Sdk.Web` |
| `tests/Braindumper.UnitTests` | Testy jednostkowe domeny, aplikacji i infrastruktury | `Domain`, `Application`, `Infrastructure` | `xunit` 2.9.3, `NSubstitute` 6.2.0 |
| `tests/Braindumper.IntegrationTests` | Testy integracyjne API i przepływów end-to-end | `Api`, `Application`, `Infrastructure`, `Domain` | `Microsoft.AspNetCore.Mvc.Testing` 10.0.16, `xunit` 2.9.3 |

`Directory.Build.props` wymusza `TargetFramework=net10.0`, `Nullable=enable`, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true` oraz `Deterministic=true`. Plik `global.json` przypina SDK `10.0.0` z polityką `rollForward=latestMinor`.

### Stos technologiczny

1. **Backend `.NET 10`:** Zapewnia wspólne środowisko uruchomieniowe dla Minimal API, workerów `BackgroundService` i `Microsoft.Extensions.AI`.
2. **SQLite WAL:** Przechowuje zrzuty (`ThoughtDump`), atomy (`ThoughtAtom`), linki (`AtomLink`), embeddingi, indeks FTS5, propozycje akcji (`ActionProposal`) i profil (`UserProfile`). `DatabaseOptions` ustawia domyślnie `EnableWal = true`, `BusyTimeoutMs = 5000` i `ConnectionString = "Data Source=braindumper.db"` (w `appsettings.json`: `Data Source=data/braindumper.db`).
3. **Lokalny Vault Markdown:** Zapisuje notatki w otwartym formacie Markdown w katalogach `zadania/`, `wiedza/`, `pomysly/`, `problemy/`, `wydarzenia/`, `reguly/`, `dziennik/` i `notatki/`. `IVaultFileSystem` wymaga operacji atomowych (`WriteNoteAtomicAsync`, `AppendToNoteAtomicAsync`), a `VaultPathGuard` i `VaultLocation` blokują ścieżki bezwzględne oraz traversal (`.` i `..`).
4. **Klient PWA (`src/client-pwa`):** React 19, TypeScript 5.8, Vite 6 PWA. Udostępnia 4 zakładki (`Zrzut`, `Teraz`, `Akcje`, `Baza`), 6 motywów (`Obsidian`, `Papier`, `Nord`, `Gruvbox`, `Mocha`, `Tusz`), kolejkę offline IndexedDB (`OfflineDumpQueue`), strumień SSE (`SseClient`) i dyktowanie głosowe (`useVoiceCapture`).

## Konsekwencje

### Zyski

- `Braindumper.Domain` nie ma zależności zewnętrznych, co skraca czas uruchomienia testów jednostkowych.
- Połączenie SQLite WAL i Vault Markdown daje indeksowane wyszukiwanie oraz bezpośredni odczyt plików w zewnętrznych edytorach.
- SQLite działa w procesie aplikacji bez osobnego serwera bazodanowego.
- `TreatWarningsAsErrors=true` przerywa kompilację przy każdym ostrzeżeniu kompilatora i analizatora.

### Narzut

- Spójność między SQLite a plikami Markdown wymaga weryfikacji skrótów SHA-256 (`VaultLocation.ContentHash`, `expectedExistingHash`).
- Podział na cztery projekty zwiększa liczbę interfejsów portów i klas mapujących względem `poc-v0`.

### Odrzucone alternatywy

- **Refaktoryzacja `poc-v0` w miejscu:** Odrzucona z powodu braku modelu domenowego, testów i rozdziału warstw.
- **PostgreSQL jako główna baza:** Odrzucony z powodu wymogu utrzymania osobnego serwera bazodanowego w aplikacji jednoużytkownikowej.
- **Wyłącznie baza danych bez Vault Markdown:** Odrzucona, ponieważ uniemożliwia odczyt notatek w zewnętrznych edytorach ([prototyp-poc.md](../prototyp-poc.md)).
- **Natywne aplikacje mobilne (Android/iOS):** Odrzucone z powodu kosztu utrzymania oddzielnych projektów zamiast jednego PWA.
