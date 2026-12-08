# Mechanizmy psychologiczne w architekturze braindumper

Dokument mapuje mechanizmy z psychologii poznawczej i motywacji na konkretne klasy, metody, pola i progi liczbowe w kodzie `Braindumper.Domain`, `Braindumper.Application`, `Braindumper.Infrastructure`, `Braindumper.Api` oraz `src/client-pwa`.

## Mapa mechanizmów na kod źródłowy

| Mechanizm psychologiczny | Główne klasy / moduły w kodzie | Kluczowe pola, metody i progi |
| --- | --- | --- |
| Cognitive Load (obciążenie poznawcze) | `SurfacingEngine`, `SurfacingScorer`, `CognitiveStateSnapshot`, `CognitiveStateEstimator`, `SurfacingOptions`, `BraindumperStartupInitializer`, `SurfaceView`, `EnergySelector` | `AbsoluteMaxFocusItems = 5`, `AbsoluteMaxOverwhelmedItems = 2`, `OverloadScore >= 0.75`, `FocusMode.Recovery`, wyłączenie `DueReviews` przy `Overwhelmed` |
| Zeigarnik Effect (domykanie otwartych pętli) | `ThoughtDump`, `DumpProcessingWorker`, `AtomDecompositionStep`, `ThoughtAtom`, `SurfacingScorer`, `CaptureView`, `OfflineDumpQueue`, `useVoiceCapture` | `DumpStatus.Queued`, kolejka IndexedDB `braindumper-offline-db`, dekompozycja na `AtomKind`, `LifecycleState`, `SuggestGuiltFreeRelease` |
| Affect / Friction (afekt, tarcie i unikanie) | `CognitiveMetadata`, `AtomEnrichmentStep`, `ThoughtAtom`, `SurfacingScorer`, `AvoidedTopicsAnalyzer`, `BraindumperStartupInitializer`, `FocusAtomCard` | `EmotionalValence` `[-1, 1]`, `Arousal` `[0, 1]`, `ActivationFriction`, `IsOverwhelmSignal`, `MicroStep`, `DeferCount >= 3` (`HasChronicAvoidanceSignal`) |
| Cognitive Offloading vs SM-2 | `ThoughtAtom`, `SpacedRepetitionState`, `AtomEnrichmentStep`, `SurfacingEngine`, `VaultAtomFormatter`, `ReviewCardPanel` | Osobny zapis Vault vs inicjalizacja SM-2 dla `AtomKind.Knowledge`, `MnemonicCue`, `DefaultEaseFactor = 2.5`, `MinimumEaseFactor = 1.3`, `MaxDueReviews = 3` |
| SDT / Autonomy (sprawczość i kontrola) | `AutonomyLevel`, `AutonomyPolicy`, `AutonomyPolicyEngine`, `RuleManagementService`, `BehavioralTrait`, `CognitiveStateEstimator`, `ActionsView`, `DiffPreview`, `AutonomyPolicyTable` | Domyślne `RequireApproval`, `UpgradeSuggestionApprovalThreshold = 5`, blokada auto-wykonania `UpsertAdaptationRule`, `DiffPreview`, `RestoreFromVersion`, `TraitOverrideState.Pinned`/`Dismissed`, `ExplicitSignalHoldWindow = 2h` |
| Hybrid Profile (profil hybrydowy) | `UserProfile`, `ProfileSynthesisService`, `ProfileSynthesisWorker`, `BehavioralEventAnalyzer`, `AvoidedTopicsAnalyzer`, `CognitivePromptBuilder`, `ProfileVaultView` | `ExplicitRules` + `InferredTraits` (`PeakFocusHours`, `EveningEnergyPattern`, `AvoidedTopics`) + `CurrentState` + `AutonomyPolicies`, okno `30` dni, wyzwalacz `15` zrzutów lub `6h` |

## 1. Cognitive Load (ograniczanie obciążenia poznawczego)

System ogranicza liczbę równoległych bodźców i dopasowuje złożoność propozycji do bieżącej pojemności uwagi użytkownika.

- **Twarde limity powierzchni (`SurfacingEngine`):** Metoda `BuildSurfacePlanAsync` ogranicza listę `FocusItems` do `AbsoluteMaxFocusItems = 5` (`SurfacingOptions.DefaultMaxItems = 5`). W trybie `EnergyLevel.Overwhelmed` limit spada do `AbsoluteMaxOverwhelmedItems = 2` (`OverwhelmedMaxItems = 2`), `FocusMode` przełącza się na `FocusMode.Recovery`, a `DueReviews` zwraca pustą listę.
- **Detekcja przeciążenia (`CognitiveStateSnapshot` i `CognitiveStateEstimator`):** Właściwość `IsOverwhelmed` przyjmuje wartość `true`, gdy `EnergyLevel == Overwhelmed` lub `OverloadScore >= 0.75`. Klasa `CognitiveStateEstimator` wylicza `inferredOverload = clamp(0.15 + velocityLoad + timeOfDayLoad + emotionalLoad, 0.0, 1.0)` z trzech sygnałów:
  - częstotliwości zrzutów w ostatniej godzinie (`VelocityWindow = 1h`: `>= 6` dodaje `0.35`, `>= 3` dodaje `0.20`, `>= 1` dodaje `0.05`),
  - pory dnia (`23:00-05:59` dodaje `0.18`, `20:00-22:59` dodaje `0.08`),
  - ładunku emocjonalnego z ostatnich atomów i zrzutów z `3h` (maksymalnie `0.55`).
- **Filtrowanie w przeciążeniu (`SurfacingScorer`, `SurfaceView`, `EnergySelector`):** `IsSafeForOverwhelmedMode` przepuszcza wyłącznie atomy posiadające `MicroStep` albo spełniające `ActivationFriction == Low && RequiredEnergy <= EnergyLevel.Low`. Tryb `Overwhelmed` wymusza `ShowMicroStepOnly = true`. Przy `EnergyLevel.Low` metoda `IsEligibleForEnergy` ukrywa zadania z `RequiredEnergy == High` pozbawione mikrokroku. Interfejs `SurfaceView` z komponentem `EnergySelector` pozwala natychmiast zmienić tryb energii bez szukania w ustawieniach.
- **Domyślna reguła startowa (`BraindumperStartupInitializer`):** Przy starcie aplikacja idempotentnie tworzy regułę `Ochrona przed przeciazeniem`, utrwalając limit `1-2` mikrokroków i wstrzymanie powtórek SM-2 w promptach LLM.

## 2. Zeigarnik Effect (natychmiastowe odciążenie i domykanie pętli)

Niedomknięte zadania zajmują pamięć roboczą i podnoszą napięcie poznawcze. System rozdziela przechwycenie myśli od jej obróbki i dostarcza bezpieczne ścieżki zamknięcia pętli.

- **Przechwytywanie bez tarcia online i offline (`ThoughtDump`, `DumpProcessingWorker`, `CaptureView`, `OfflineDumpQueue`, `useVoiceCapture`):** Nowy zrzut trafia do SQLite WAL ze statusem `DumpStatus.Queued` (`202 Accepted`) bez wymuszania folderów, tagów ani dat. Gdy urządzenie nie ma sieci, `OfflineDumpQueue` zapisuje myśl lokalnie w IndexedDB (`braindumper-offline-db`, `pending_dumps`) i wysyła ją automatycznie z `clientGeneratedId` po powrocie połączenia. `useVoiceCapture` umożliwia dyktowanie głosowe przez Web Speech API (`pl-PL`).
- **Rozbicie wielowątkowego strumienia (`AtomDecompositionStep`):** Krok 1 potoku rozdziela `ThoughtDump.RawContent` na niezależne obiekty `ThoughtAtom` z typami `AtomKind` (`Task`, `Knowledge`, `Idea`, `Problem`, `Reflection`, `Event`, `MetaRule`). Refleksje i meta-reguły nie trafiają na listę zadań (`SurfacingEngine.FilterActionableCandidates`).
- **Domknięcie bez poczucia winy (`ThoughtAtom` i `SurfacingScorer`):** Cykl życia `AtomLifecycleState` (`Active`, `Completed`, `Deferred`, `Archived`) oraz flaga `SurfacedItem.SuggestGuiltFreeRelease` (aktywna przy `DeferCount >= AvoidanceDeferThreshold`) pozwalają świadomie zarchiwizować porzucone zadanie zamiast utrzymywać je w otwartej pętli.

## 3. Affect / Friction (afekt, tarcie aktywacyjne i unikanie)

Odkładanie zadań wynika często z oporu emocjonalnego i niejasnego kroku startowego, a nie z braku czasu. System zachowuje sygnały emocjonalne zamiast je usuwać.

- **Model afektu i tarcia (`CognitiveMetadata`, `BraindumperStartupInitializer`):** Każda myśl przechowuje `EmotionalValence` (`[-1.0, 1.0]`), `Arousal` (`[0.0, 1.0]`), `ActivationFriction` (`Low`, `Medium`, `High`) oraz `RequiredEnergy`. Właściwość `IsOverwhelmSignal` sygnalizuje przeciążenie przy `ActivationFriction == High` lub przy `EmotionalValence <= -0.5 && Arousal >= 0.7`. Prompt `CognitivePromptBuilder.BuildDecomposeRequest` oraz startowa reguła `Zachowanie sygnalu emocjonalnego` zakazują usuwania sygnałów emocjonalnych.
- **Redukcja tarcia przez 2-minutowy mikrokrok (`AtomEnrichmentStep`, `BraindumperStartupInitializer`):** Dla `AtomKind.Task` z `ActivationFriction == High` lub `HasUnclearGoal == true` (wspierane startową regułą `Mikrokroki przy wysokim tarciu`) system wymaga pola `CognitiveMetadata.MicroStep`. Gdy LLM nie zwróci mikrokroku, `ResolveEnrichedMetadata` generuje bezpieczny krok zastępczy. Dla `AtomKind.Reflection` metoda `FormatReflectionContent` rozdziela obserwacje (`### Obserwacje`) od emocji (`### Emocje`) bez tworzenia zadań.
- **Punktacja i prezentacja bez karania (`SurfacingScorer`, `FocusAtomCard`):** Zadanie z `ActivationFriction.High` otrzymuje `-1.5` punktu bez mikrokroku i `+0.4` z mikrokrokiem (`ScoreFriction`). Flaga `ShowMicroStepOnly` eksponuje w `FocusAtomCard` najpierw 2-minutowy mikrokrok przy wysokim tarciu lub niskiej energii. Metoda `BuildSupportiveReason` generuje neutralne komunikaty pozbawione tonu oceniającego.
- **Wykrywanie przewlekłego unikania (`ThoughtAtom`, `AvoidedTopicsAnalyzer`):** Wielokrotne `Defer` nie nadpisuje `CognitiveMetadata`, a przy `DeferCount >= 3` (`AvoidanceDeferThreshold = 3`) aktywuje `HasChronicAvoidanceSignal`. `AvoidedTopicsAnalyzer` agreguje powtarzające się odkładane tagi i tytuły do cechy `AvoidedTopics`.

## 4. Cognitive Offloading vs SM-2 (pamięć zewnętrzna kontra utrwalanie)

System rozróżnia informacje przeznaczone do wyładowania poza pamięć roboczą (zadania, problemy, dzienniki) od wiedzy wymagającej trwałego zapamiętania.

- **Odciążenie do pamięci zewnętrznej (`AtomPersistenceStep`, `VaultAtomFormatter`):** Wszystkie atomy trafiają do czytelnych plików Markdown w Vault (`tasks/`, `ideas/`, `problems/`, `events/`, `journal/yyyy-MM-dd.md`) z indeksowaniem FTS5 i wektorami `atom_embeddings`. Użytkownik nie musi pamiętać szczegółów operacyjnych.
- **Aktywne utrwalanie wiedzy (`ThoughtAtom`, `AtomEnrichmentStep`):** Tylko `AtomKind.Knowledge` uruchamia automatycznie `SpacedRepetitionState.CreateInitial` (`DefaultEaseFactor = 2.5`, `IntervalDays = 1`, `Repetitions = 0`, `NextReviewAt = now + 1 dzień`). Etap `AtomEnrichmentStep` gwarantuje dla każdego atomu `Knowledge` wygenerowanie wskazówki pamięciowej `CognitiveMetadata.MnemonicCue`.
- **Harmonogram powtórek SM-2 (`SpacedRepetitionState`, `SurfacingEngine`, `ReviewCardPanel`):** Metoda `ApplyReview(quality, now)` przyjmuje oceny `0..5` (przesyłane z `ReviewCardPanel` przez `POST /api/atoms/{id}/review`), stosuje podłogę `MinimumEaseFactor = 1.3`, wyznacza interwały `1` dzień -> `6` dni -> `round(IntervalDays * EaseFactor)` i resetuje serię przy `quality < 3`. `SurfacingEngine.LoadDueReviewsAsync` zwraca maksymalnie `MaxDueReviews = 3` zaległe karty posortowane po najstarszym `NextReviewAt` i najniższym `EaseFactor`.

## 5. SDT / Autonomy (teoria autodeterminacji i sprawczość)

Według teorii autodeterminacji (Self-Determination Theory) trwała współpraca wymaga zachowania autonomii użytkownika. System nie przejmuje kontroli bez jawnej zgody.

- **Opt-in dla efektów ubocznych (`AutonomyPolicy`, `AutonomyPolicyEngine`, `ActionsView`, `AutonomyPolicyTable`):** Każda akcja (`ActionType`) startuje na poziomie `AutonomyLevel.RequireApproval`. Silnik jedynie sygnalizuje możliwość uproszczenia (`AutonomyPolicy.SuggestedUpgradeAvailable = true`) po `5` kolejnych zatwierdzeniach i `0` odrzuceniach (`UpgradeSuggestionApprovalThreshold = 5`). Zmianę poziomu wywołuje wyłącznie użytkownik przez `PUT /api/actions/policies/{actionType}` lub `ApproveActionRequest.UpdatePolicyTo`.
- **Ochrona reguł zachowania systemu (`RuleManagementService`, `AutonomyPolicyEngine`, `DiffPreview`, `RuleListPanel`):** Zmiany `ActionType.UpsertAdaptationRule` nie mogą działać w trybie `Auto` ani `NotifyAfter` (`autonomy.meta_rule_requires_approval`) i nie otrzymują sugestii upgrade. Każda propozycja zawiera `DiffPreview` (`BuildUnifiedDiffPreview`), a każda zapisana zmiana tworzy wersję `AdaptationRuleVersion` z możliwością wycofania przez `POST /api/profile/rules/{id}/rollback` lub przełączenia przez `PUT /api/profile/rules/{id}/toggle`.
- **Prawo weta wobec profilu i stanu (`BehavioralTrait`, `CognitiveStateEstimator`, `TraitListPanel`):** Użytkownik może przypiąć (`TraitOverrideState.Pinned`, ustawia `Confidence = 1.0` dla własnej wartości) lub odrzucić (`TraitOverrideState.Dismissed`) dowolną cechę. `ProfileSynthesisService` nie modyfikuje cech przypiętych ani odrzuconych. Jawna deklaracja energii (`CognitiveStateSource.Explicit` przez `POST /api/profile/state`) natychmiast zastępuje estymację i utrzymuje wagę `65%` przez `2` godziny (`ExplicitSignalHoldWindow`).

## 6. Hybrid Profile (profil hybrydowy)

`UserProfile` łączy jawne deklaracje użytkownika z lokalnym, deterministycznym wnioskowaniem na podstawie historii zdarzeń, bez wysyłania dziennika zachowań do chmurowego LLM.

- **Cztery składowe `UserProfile` (prezentowane w `ProfileVaultView`):**
  1. `ExplicitRules` (`AdaptationRule`) - aktywne instrukcje użytkownika (`GetActiveRules()`), wersjonowane i eksportowane do `.system/rules/*.md`.
  2. `InferredTraits` (`BehavioralTrait`) - cechy wnioskowane lokalnie po odfiltrowaniu `Dismissed` (`GetEffectiveTraits()`).
  3. `CurrentState` (`CognitiveStateSnapshot`) - bieżąca energia, `OverloadScore` i `FocusMode`.
  4. `AutonomyPolicies` (`AutonomyPolicy`) - uprawnienia dla każdego `ActionType`.
- **Lokalna synteza cech (`ProfileSynthesisService`, `ProfileSynthesisWorker`):** Worker uruchamia `SynthesizeAsync` co `15` przetworzonych zrzutów (`SurfacingOptions.ProfileSynthesisDumpInterval`) lub co `6` godzin (`PeriodicFallbackInterval`). Analiza obejmuje ostatnie `30` dni (`LookbackDays = 30`, do `500` zdarzeń `BehavioralEvent`) i generuje trzy cechy:
  - `PeakFocusHours` (`BehavioralEventAnalyzer.AnalyzePeakFocusHours`): 3-godzinne okno z najwyższą liczbą `AtomCompleted` i `AtomReviewed` (minimum `3` zdarzenia).
  - `EveningEnergyPattern` (`BehavioralEventAnalyzer.AnalyzeEveningEnergyPattern`): bilans ukończeń, odłożeń i raportów energii między `18:00` a `23:59` (minimum `2` zdarzenia).
  - `AvoidedTopics` (`AvoidedTopicsAnalyzer.Analyze`): do `5` najczęściej odkładanych tagów lub tytułów powyżej progu `AvoidanceDeferThreshold`.
- **Wstrzykiwanie kontekstu (`CognitivePromptBuilder.AppendProfileContext`):** Etapy `Enrich` i `ActionPlanning` otrzymują `CurrentState`, `GetActiveRules()`, `GetEffectiveTraits()` oraz do `5` powiązanych notatek z `HybridSemanticSearchService`.
