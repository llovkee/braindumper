> [!NOTE]
> Ten plik dokumentuje historyczny zakres prototypu `poc-v0`. Aktualną architekturę (backend `.NET 10`, klient PWA, akcje `.ics`/CalDAV, powiadomienia i adaptację) opisuje [docs/architektura.md](architektura.md).

# Prototyp poc-v0 - pierwotna wizja

`braindumper` w etapie `poc-v0` zakładał lokalnego demona działającego w tle, który przechwytuje surowy strumień tekstu i za pomocą modelu LLM zapisuje ustrukturyzowane notatki oraz zadania w plikach Markdown.

## Problemy wyjściowe

- **Przepełnienie bufora pamięci roboczej:** Trzymanie luźnych myśli, pomysłów i obowiązków w głowie przerywa pracę główną.
- **Tarcie przy zapisie:** Zwykłe narzędzia do notatek wymagają ręcznego wyboru folderu, tagów i daty już w chwili dodawania wpisu.
- **Koszt późniejszego porządkowania:** Ręczne dzielenie surowych notatek na zadania, problemy i materiały edukacyjne zajmuje dodatkowy czas.

## Użytkownicy i konteksty użycia

- **Osoba w ruchu:** Dyktuje luźne myśli i obowiązki bez patrzenia na ekran i oczekuje automatycznej kategoryzacji.
- **Pracownik umysłowy:** Zapisuje poboczny pomysł lub zadanie jednym skrótem, aby natychmiast wrócić do bieżącej pracy.
- **Uczeń / student:** Zapisuje nowe pojęcie i otrzymuje skojarzenie mnemotechniczne ułatwiające powtórki.

## Scenariusze `poc-v0`

- **Jeden strumień, wiele celów:** Pojedyncza wypowiedź zawierająca zakupy, usterkę drukarki i pytanie o definicję dzieli się automatycznie na trzy osobne wpisy.
- **Skojarzenia pamięciowe:** Dla suchego faktu lub definicji system generuje plik `.md` ze skojarzeniem przestrzennym.
- **Logowanie zadania:** Krótkie zdanie o problemie trafia jako ustrukturyzowane zadanie do pliku Markdown.

## Rola modelu LLM w `poc-v0`

- **Parser intencji:** Rzutuje swobodny tekst na ścisły schemat JSON i przypisuje obiekt do kategorii (Zadanie, Notatka, Problem).
- **Generator mnemotechnik:** Tworzy skojarzenia pamięciowe dla notatek edukacyjnych.
- **Filtr szumu:** Pomija potoczne wtrącenia i wyodrębnia samą treść informacji.

## Zakres prototypu `poc-v0`

| W zakresie `poc-v0` | Poza zakresem `poc-v0` |
| --- | --- |
| Minimalne pole wprowadzania tekstu lub głosu bez nawigacji | Edytor notatek lub graficzny przeglądarkowy czytnik |
| Wymuszenie ścisłej struktury JSON na wyjściu modelu | Kalendarz, przypomnienia czasowe i powiadomienia push |
| Generowanie mnemotechnik dla notatek edukacyjnych | Synchronizacja z zewnętrznymi usługami SaaS (Trello, Jira, Notion) - pliki zostają lokalnie |
| Automatyczne mapowanie i zapis w lokalnych plikach Markdown | Ciągła rozmowa z agentem (brak historii czatu - tryb Fire & Forget) |
