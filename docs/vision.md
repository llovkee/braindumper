> [!NOTE]
> Ten plik zawiera historyczną wizję z etapu prototypu `poc-v0`. Aktualną architekturę (w tym klienta PWA, akcje kalendarza `.ics`/CalDAV, powiadomienia i adaptację) opisuje [docs/ARCHITECTURE.md](ARCHITECTURE.md).

## Wizja projektu

**braindumper**, asynchroniczny demon działający w tle, który przechwytuje rozmyty strumień świadomości użytkownika i przy użyciu modelu LLM automatycznie kompiluje go do ustrukturyzowanych, kategoryzowanych notatek i zadań zapisywanych bezpośrednio w plikach Markdown.

### Problem

* **Przepełnienie bufora poznawczego:** Przetrzymywanie luźnych myśli, pomysłów, obowiązków domowych czy zawodowych w pamięci krótkotrwałej niszczy skupienie i wyrywa ze stanu głębokiej pracy.
* **Tarcie interfejsowe (Friction):** Tradycyjne aplikacje do notowania wymuszają manualne podejmowanie decyzji (wybór folderu, przypisanie tagu, ustawienie daty) już w momencie dodawania notatki, co zniechęca do ich używania w biegu.
* **Czasochłonne przetwarzanie informacji:** Ręczne segregowanie surowych notatek na zadania, logi problemów i materiały do nauki wymaga dodatkowego czasu pod koniec dnia.

---

### Użytkownicy i Konteksty

* **Osoba w ciągłym ruchu (Multitasker):** Prowadząc samochód, spacerując lub wykonując prace domowe, dyktuje luźne myśli, pomysły i obowiązki bez patrzenia w ekran, oczekując, że system sam uporządkuje chaos.
* **Pracownik Umysłowy (Knowledge Worker / Inżynier):** Podczas głębokiego skupienia nad głównym projektem wpada na pomysł poboczny lub przypomina sobie o drobnym obowiązku. Chce to zapisać jednym skrótem klawiszowym, aby z czystą głową wrócić do pracy.
* **Uczeń / Student:** Spotyka się z nowym, abstrakcyjnym pojęciem, które chce szybko zarchiwizować i otrzymać dla niego wygenerowaną strukturę mnemotechniczną ułatwiającą późniejszą naukę.

---

### Scenariusze

* **Jeden strumień, wiele celów (Multitasking Drop):** Użytkownik wprowadza: *"Muszę kupić mleko, sprawdzić dlaczego drukarka nie łączy się z Wi-Fi i wymyśl mi łatwy sposób na zapamiętanie różnicy między przychodem a dochodem"*. System automatycznie rozdziela ten ciąg na trzy osobne obiekty: dopisuje pozycję do listy zakupów, tworzy wpis w dzienniku napraw sprzętu i generuje nową notatkę edukacyjną.
* **Błyskawiczne wsparcie pamięci (Mnemonic On-Demand):** Użytkownik wrzuca suchy fakt (np. datę historyczną lub definicję z ekonomii). System tworzy plik `.md`, w którym poza surową informacją generuje absurdalne, przestrzenne skojarzenie ułatwiające zakodowanie faktu w pamięci (np. techniką Pałacu Pamięci).
* **Zrzut zadaniowy (Task Logging):** Użytkownik wrzuca krótkie zdanie o problemie do rozwiązania. System parsuje intencję, formatuje ją jako zadanie z przypisanym kontekstem i dodaje jako nowy wiersz do odpowiedniej tabeli lub listy TO-DO w zdefiniowanym pliku.

---

### Rola agenta AI

* **Deterministyczny Kompilator (Semantic Router):** Działa jako parser języka naturalnego. Rzutuje nieskończenie wymiarowy, rozmyty język człowieka na ścisły schemat danych (JSON), klasyfikując wypowiedzi na obiekty domenowe (Zadanie, Notatka, Problem).
* **Generator Skojarzeń Przestrzennych:** Wykorzystuje zdolności asocjacyjne do tłumaczenia nudnych, technicznych lub suchych faktów na plastyczne wizualizacje mnemotechniczne.
* **Filtr Szumu:** Automatycznie ignoruje potoczne "wypełniacze" (np. "O kurde, znowu zapomniałem...", "Przypomnij mi, żebym..."), wyciągając i zapisując wyłącznie esencję informacji.

---

### Zakres

| W zakresie | Poza zakresem |
| --- | --- |
| Jedno minimalistyczne okno wprowadzania danych (Text/Voice) bez opcji nawigacyjnych | Tworzenie edytora notatek lub interfejsu graficznego do ich czytania (odczyt w zewnętrznych programach) |
| Wymuszanie na modelu językowym ścisłej struktury wyjścia (JSON Schema / Structured Outputs) | Obsługa kalendarza, przypomnień czasowych i powiadomień push |
| Generowanie mnemotechnik ułatwiających zapamiętywanie dla zidentyfikowanych notatek edukacyjnych | Synchronizacja z zewnętrznymi usługami SaaS (Trello, Jira, Notion) – pliki zostają lokalnie |
| Automatyczne mapowanie i nadpisywanie plików tekstowych w lokalnej strukturze katalogów | Ciągła konwersacja z agentem (brak historii chatu – architektura typu Fire & Forget) |
