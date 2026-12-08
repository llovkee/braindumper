# ADR-001: Architektura Clean Slate (.NET 9, SQLite WAL, Vault Markdown, PWA)

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Struktura solucji `braindumper.sln`, warstwy Clean Architecture, stos technologiczny

## Kontekst i problem techniczny

Prototyp `poc-v0` zweryfikował podstawowy przepływ przechwytywania myśli przez serwer HTTP i narzędzia plików Markdown. Analiza kodu `poc-v0` ujawniła pięć ograniczeń blokujących rozwój systemu:

- **Brak separacji warstw:** Projekt `Server` łączył routing HTTP (`Program.cs`), logikę agenta (`SemanticMemoryAgent`), statyczne narzędzia plikowe (`UnixVaultTools`) i dostęp do dysku (`SandboxVaultFileSystem`).
- **Synchroniczne przetwarzanie HTTP:** Endpoint `POST /api/flush` wykonywał pełną inferencję modelu przed zwrotem odpowiedzi. Błąd lub opóźnienie LLM blokowało klienta.
- **Twarde powiązanie z jednym modelem:** `Server/Program.cs` tworzył bezpośrednio `OllamaApiClient` ze stałym adresem `http://localhost:11434` i modelem `gemma4:e4b`.
- **Brak trwałego magazynu stanu:** System zapisywał wyłącznie pliki Markdown. Brakowało kolejki zrzutów, grafu powiązań, harmonogramu powtórek SM-2, polityk autonomii i profilu użytkownika.
- **Ograniczony interfejs klienta:** Projekt `Client` działał wyłącznie jako aplikacja konsolowa bez obsługi urządzeń mobilnych, trybu offline i powiadomień push.

## Podjęta decyzja

Zespół zastąpił kod `poc-v0` nową strukturą Clean Architecture w solucji `braindumper.sln` opartej na `.NET 9` (`net9.0`).

### Podział na projekty i warstwy

| Projekt | Rola | Zależności projektowe | Kluczowe pakiety |
| --- | --- | --- | --- |
| `src/Braindumper.Domain` | Encje, obiekty wartości, niezmienniki domenowe, `Result<T>` | Brak | Brak |
| `src/Braindumper.Application` | Interfejsy portów, kontrakty DTO (`ApiContracts.cs`), klasy opcji | `Braindumper.Domain` | `Microsoft.Extensions.Logging.Abstractions` 9.0.10, `Microsoft.Extensions.Options` 9.0.10 |
| `src/Braindumper.Infrastructure` | Implementacje repozytoriów, bramy LLM, systemu plików Vault i wtyczek | `Braindumper.Application`, `Braindumper.Domain` | `Microsoft.Data.Sqlite` 9.0.10, `Microsoft.Extensions.AI` 9.10.2, `Microsoft.Extensions.AI.OpenAI` 9.10.2-preview.1.25552.1, `OllamaSharp` 5.4.9, `YamlDotNet` 18.1.1 |
| `src/Braindumper.Api` | Punkt wejścia HTTP (Minimal API) i kompozycja DI | `Braindumper.Application`, `Braindumper.Infrastructure`, `Braindumper.Domain` | `Microsoft.NET.Sdk.Web` |
| `tests/Braindumper.UnitTests` | Testy jednostkowe domeny, aplikacji i infrastruktury | `Domain`, `Application`, `Infrastructure` | `xunit` 2.9.2, `NSubstitute` 6.2.0 |
| `tests/Braindumper.IntegrationTests` | Testy integracyjne API i przepływów end-to-end | `Api`, `Application`, `Infrastructure`, `Domain` | `Microsoft.AspNetCore.Mvc.Testing` 9.0.10, `xunit` 2.9.2 |

Reguły kompilacji w `Directory.Build.props` wymuszają `TargetFramework=net9.0`, `Nullable=enable`, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true` oraz `Deterministic=true`. Plik `global.json` przypina SDK `9.0.0` z polityką `rollForward=latestMinor`.

### Wybór stosu technologicznego

1. **Backend .NET 9:** Zapewnia jednolity runtime dla API, workera w tle (`Microsoft.Extensions.Hosting.Abstractions`) i biblioteki `Microsoft.Extensions.AI`.
2. **SQLite w trybie WAL:** Przechowuje kolejkę zrzutów (`ThoughtDump`), atomy myśli (`ThoughtAtom`), linki (`AtomLink`), embeddingi, propozycje akcji (`ActionProposal`) i profil użytkownika (`UserProfile`). Klasa `DatabaseOptions` ustawia domyślnie `EnableWal = true`, `BusyTimeoutMs = 5000` i `ConnectionString = "Data Source=braindumper.db"`.
3. **Lokalny Vault Markdown:** Zapisuje notatki w otwartym formacie czytelnym dla zewnętrznych edytorów. Kontrakt `IVaultFileSystem` wymaga operacji atomowych (`WriteNoteAtomicAsync`, `AppendToNoteAtomicAsync`), a `VaultLocation` blokuje ścieżki bezwzględne i traversal (`.` oraz `..`).
4. **Klient PWA:** Zapewnia dostęp z przeglądarki desktopowej i telefonu bez publikacji w sklepach z aplikacjami. Projekt `src/client-pwa` (React 19, Vite PWA, IndexedDB `OfflineDumpQueue`, `SseClient`, `useVoiceCapture`) korzysta z `ClientGeneratedId`, domyślnego kanału `sourceChannel = "pwa"`, subskrypcji `PushSubscriptionRequest` oraz strumienia SSE (`SseEventEnvelope`).

## Konsekwencje

### Zyski

- Warstwa `Braindumper.Domain` nie zależy od baz danych, sieci ani frameworków, co przyspiesza testy jednostkowe.
- Podwójny model zapisu (SQLite WAL i Vault Markdown) łączy zapytania indeksowane z otwartym formatem plików tekstowych.
- SQLite nie wymaga osobnego procesu serwera bazodanowego, co upraszcza uruchomienie lokalne na jednym hoście.
- Flaga `TreatWarningsAsErrors=true` zatrzymuje budowanie przy każdym ostrzeżeniu kompilatora lub analizatora.

### Narzut

- Utrzymanie spójności między rekordami SQLite a plikami Markdown wymaga weryfikacji sum kontrolnych (`VaultLocation.ContentHash`, `expectedExistingHash`).
- Podział na cztery projekty zwiększa liczbę plików interfejsów i klas DTO względem prototypu.

### Odrzucone alternatywy

- **Refaktoryzacja `poc-v0` w miejscu:** Zespół odrzucił to podejście, ponieważ prototyp nie zawierał modelu domenowego, testów ani separacji warstw.
- **PostgreSQL jako główna baza danych:** Zespół odrzucił PostgreSQL, ponieważ wymaga on osobnego serwera bazodanowego dla aplikacji jednoużytkownikowej.
- **Wyłącznie baza danych bez Vault Markdown:** Zespół odrzucił to rozwiązanie, ponieważ przeczy ono założeniu odczytu notatek w zewnętrznych edytorach (`docs/vision.md`).
- **Natywne aplikacje mobilne (Android/iOS):** Zespół odrzucił aplikacje natywne z powodu kosztu utrzymania wielu projektów klienckich wobec jednego interfejsu PWA.
