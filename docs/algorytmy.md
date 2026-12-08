# Specyfikacja algorytmów, punktacji i maszyny stanów

Specyfikacja obejmuje deterministyczne algorytmy z warstw `Braindumper.Domain` i `Braindumper.Application`: dobór i punktację zadań (`SurfacingEngine`, `SurfacingScorer`), równanie `OverloadScore` (`CognitiveStateEstimator`), harmonogram SM-2 (`SpacedRepetitionState`), syntezę cech behawioralnych (`ProfileSynthesisService`, `BehavioralEventAnalyzer`, `AvoidedTopicsAnalyzer`) oraz maszynę stanów autonomii (`AutonomyPolicyEngine`, `ActionProposal`, `AutonomyPolicy`).

## 1. Punktacja i filtrowanie zadań (`SurfacingEngine`, `SurfacingScorer`)

### Filtrowanie wstępne (`SurfacingEngine.FilterActionableCandidates`)

`SurfacingEngine.BuildSurfacePlanAsync` pobiera do `200` atomów w stanach `Active` i `Deferred`. Z listy kandydatów odrzuca:

- atomy o typie `AtomKind.Reflection`, `AtomKind.MetaRule` oraz `AtomKind.Knowledge`,
- atomy ze stanem `AtomLifecycleState.Deferred`, gdy `DeferredUntil > now`.

### Rozwiązanie efektywnej energii i limitu wyników

- Bez jawnego parametru `energyOverride`: `effectiveEnergy = state.IsOverwhelmed ? EnergyLevel.Overwhelmed : state.EnergyLevel`.
- Tryb `Overwhelmed`: limit wyników wynosi `Math.Clamp(maxItems ?? OverwhelmedMaxItems, 1, 2)` (`AbsoluteMaxOverwhelmedItems = 2`), `FocusMode` przechodzi na `FocusMode.Recovery`, a `DueReviews` zwraca pustą tablicę.
- Tryb standardowy: limit wyników wynosi `Math.Clamp(maxItems ?? DefaultMaxItems, 1, 5)` (`AbsoluteMaxFocusItems = 5`), a `DueReviews` zwraca maksymalnie `Math.Clamp(MaxDueReviews, 0, 5)` kart (domyślnie `3`).

### Filtry bezpieczeństwa i energii (`SurfacingScorer`)

- `IsSafeForOverwhelmedMode(atom)` zwraca `true`, gdy `MicroStep` jest niepusty albo `ActivationFriction == Low && RequiredEnergy <= EnergyLevel.Low`.
- `IsEligibleForEnergy(atom, effectiveEnergy)` odrzuca atom wyłącznie wtedy, gdy `effectiveEnergy == EnergyLevel.Low && RequiredEnergy == EnergyLevel.High && MicroStep == null`.

### Punktacja trybu `Overwhelmed` (`ScoreOverwhelmed`)

`ScoreOverwhelmed` sumuje cztery składniki i zaokrągla wynik do `2` miejsc po przecinku:

| Składnik | Warunek | Punkty |
| --- | --- | --- |
| `ActivationFriction` | `Low` / `Medium` / `High` | `+4.0` / `+2.0` / `+0.5` |
| `MicroStep` | Niepusty tekst | `+2.5` |
| `RequiredEnergy` | `Overwhelmed` / `Low` / `Medium` / `High` | `+2.0` / `+1.5` / `+0.5` / `0.0` |
| `Urgency` | `UrgencyLevel.Deadline` | `+0.5` |

Sortowanie końcowe w trybie `Overwhelmed`: malejąco po `Score`, następnie rosnąco po `ActivationFriction` i `RequiredEnergy`.

### Punktacja trybu standardowego (`ScoreStandard`)

`ScoreStandard` wylicza sumę trzech funkcji i zaokrągla wynik do `2` miejsc po przecinku:

```text
score = ScoreEnergyAlignment + ScoreFriction + ScoreGentleTiming
```

1. **`ScoreEnergyAlignment(required, effective, hasMicroStep)`** (`diff = (int)required - (int)effective`, gdzie `Overwhelmed=0`, `Low=1`, `Medium=2`, `High=3`):
   - `diff == 0`: `+3.0`
   - `diff < 0`: `2.0 + (diff * 0.3)`
   - `diff > 0`: `-2.5 * diff` (bez mikrokroku) lub `(-2.5 * diff) + 1.0` (z niepustym `MicroStep`)
2. **`ScoreFriction(friction, effective, hasMicroStep)`**:
   - `Low`: `+1.5`
   - `Medium`: `+0.7` dla `effective >= EnergyLevel.Medium`, w przeciwnym razie `-0.4`
   - `High`: `+0.4` z niepustym `MicroStep`, w przeciwnym razie `-1.5`
3. **`ScoreGentleTiming(urgency, dueAt, now)`**:
   - `UrgencyLevel.Deadline` lub `dueAt <= now + 48h`: `+2.0`
   - `UrgencyLevel.Soon` lub `dueAt <= now + 7d`: `+1.0`
   - pozostałe przypadki: `0.0`

Sortowanie końcowe w trybie standardowym: malejąco po `Score`, następnie rosnąco po `ActivationFriction` i `CreatedAt`.

### Flagi pozycji `SurfacedItem` (`SurfacingScorer.BuildItem`)

- `SuggestGuiltFreeRelease = atom.DeferCount >= Math.Max(1, AvoidanceDeferThreshold)` (domyślny próg: `3`).
- `ShowMicroStepOnly = forceMicroStepOnly || (effectiveEnergy == Low && hasMicroStep) || (ActivationFriction == High && hasMicroStep)`.
- `Reason` (`BuildSelectionReason`, pierwsza pasująca reguła):
  1. `SuggestGuiltFreeRelease == true` -> `"Wielokrotnie odkładane"`
  2. `effectiveEnergy == Overwhelmed` -> `"Niski próg wejścia"`
  3. `Urgency == Deadline || DueAt != null` -> `"Bliski termin"`
  4. `RequiredEnergy == effectiveEnergy` -> `"Dopasowana energia"`, inaczej `"Dostępne teraz"`.

## 2. Równanie `OverloadScore` (`CognitiveStateEstimator`)

`CognitiveStateSnapshot.IsOverwhelmed` przyjmuje `true`, gdy `EnergyLevel == Overwhelmed` lub `OverloadScore >= 0.75`.

`CognitiveStateEstimator.Estimate` wylicza bazowe przeciążenie:

```text
inferredOverload = clamp(0.15 + velocityLoad + timeOfDayLoad + emotionalLoad, 0.0, 1.0)
```

### Składniki równania

| Składnik | Okno / Wejście | Wartość |
| --- | --- | --- |
| `velocityLoad` | Zdarzenia `DumpCaptured` w oknie `1h` (`VelocityWindow`) | `>= 6` -> `0.35`; `>= 3` -> `0.20`; `>= 1` -> `0.05`; `0` -> `0.0` |
| `timeOfDayLoad` | Godzina `now.Hour` | `23:00-05:59` -> `0.18`; `20:00-22:59` -> `0.08`; pozostałe -> `0.0` |
| `emotionalLoad` (limit `0.55`) | Bieżące `RecentAtomMetadata` + zdarzenia `DumpCaptured` z ostatnich `3h` | Suma 3 podskładników ograniczona do `Math.Min(0.55, load)` |

Podskładniki `emotionalLoad`:

1. Liczba atomów z `IsOverwhelmSignal == true` (`overwhelmCount > 0`): `Math.Min(0.40, 0.25 + (overwhelmCount - 1) * 0.08)`. Flaga `CognitiveMetadata.IsOverwhelmSignal` jest prawdziwa dla `ActivationFriction == High` lub `EmotionalValence <= -0.5 && Arousal >= 0.7`.
2. Średnia walencja `avgValence` i maksymalne pobudzenie `maxArousal`: `+0.25` dla `avgValence <= -0.3 && maxArousal >= 0.6`, albo `+0.10` dla `avgValence < -0.2`.
3. Zdarzenia `DumpCaptured` z ostatnich `3h` zawierające w JSON `isOverwhelmSignal: true` lub `emotionalValence <= -0.5 && arousal >= 0.7`: `>= 2` zdarzenia -> `+0.30`; `1` zdarzenie -> `+0.15`; `0` -> `0.0`.

### Priorytet sygnału jawnego i wyznaczanie `EnergyLevel`

1. **Nowy sygnał jawny (`ExplicitEnergySignal != null`):** Zapisuje `Source = Explicit` z korektą `OverloadScore`:
   - `Overwhelmed`: `Math.Max(0.85, inferredOverload)`
   - `Low`: `Math.Clamp(Math.Max(0.50, inferredOverload), 0.45, 0.74)`
   - `Medium`: `Math.Clamp(inferredOverload, 0.15, 0.65)`
   - `High`: `Math.Min(0.30, inferredOverload)`
2. **Wygaszanie sygnału jawnego (`ExplicitSignalHoldWindow = 2h`):** Gdy poprzedni stan ma `Source == Explicit` i mieści się w `2h`, wylicza `blendedOverload = clamp(current.OverloadScore * 0.65 + inferredOverload * 0.35, 0.0, 1.0)`. Przełącza energię na `Overwhelmed` (`FocusMode.Recovery`), gdy `blendedOverload >= 0.85`; w przeciwnym razie zachowuje `current.EnergyLevel` i `current.FocusMode`.
3. **Wnioskowanie bez aktywnego sygnału jawnego (`InferEnergyLevel`):**
   - `inferredOverload >= 0.75` -> `Overwhelmed` (`FocusMode.Recovery`)
   - `inferredOverload >= 0.55 || hour >= 23 || hour < 6` -> `Low` (`FocusMode.LightTasks`)
   - `inferredOverload <= 0.25 && hour >= 8 && hour <= 17` -> `High` (`FocusMode.DeepWork`)
   - pozostałe przypadki -> `Medium` (`FocusMode.Capture`)

Wszystkie wynikowe wartości `OverloadScore` zaokrągla `Math.Round(..., 3, MidpointRounding.AwayFromZero)`.

## 3. Algorytm powtórek SM-2 (`SpacedRepetitionState`)

Tylko atomy typu `AtomKind.Knowledge` otrzymują początkowy stan SM-2 (`CreateInitial`):

- `EaseFactor = 2.5` (`DefaultEaseFactor`)
- `MinimumEaseFactor = 1.3`
- `IntervalDays = 1`
- `Repetitions = 0`
- `NextReviewAt = now.AddDays(1)`

### Aktualizacja po ocenie (`ApplyReview(quality, now)`)

Parametr `quality` musi należeć do całkowitego przedziału `[0, 5]`.

```text
delta = 0.1 - (5 - quality) * (0.08 + (5 - quality) * 0.02)
updatedEase = max(1.3, round(EaseFactor + delta, 4))
```

| Warunek | `updatedRepetitions` | `updatedIntervalDays` |
| --- | --- | --- |
| `quality < 3` | `0` | `1` |
| `quality >= 3` i `updatedRepetitions == 1` | `Repetitions + 1` | `1` |
| `quality >= 3` i `updatedRepetitions == 2` | `Repetitions + 1` | `6` |
| `quality >= 3` i `updatedRepetitions >= 3` | `Repetitions + 1` | `max(1, round(IntervalDays * updatedEase))` |

Nowy termin powtórki: `NextReviewAt = now.AddDays(updatedIntervalDays)`. `SurfacingEngine.LoadDueReviewsAsync` wybiera atomy z `NextReviewAt <= now`, sortuje rosnąco po `NextReviewAt` i `EaseFactor`, a następnie zwraca do `MaxDueReviews` (domyślnie `3`) pozycji.

## 4. Synteza cech behawioralnych (`ProfileSynthesisService`)

`ProfileSynthesisWorker` uruchamia `ProfileSynthesisService.SynthesizeAsync` po przetworzeniu `15` nowych zrzutów (`SurfacingOptions.ProfileSynthesisDumpInterval`) lub po upływie `6h` (`PeriodicFallbackInterval`). Analiza obejmuje okno `30` dni (`LookbackDays = 30`), do `500` zdarzeń `BehavioralEvent` oraz do `200` atomów w stanach `Active`/`Deferred`.

Cechy ze stanem `TraitOverrideState.Pinned` lub `TraitOverrideState.Dismissed` są pomijane podczas aktualizacji (`TryRefreshExistingTraitAsync`).

| Klucz cechy | Analizator | Próg minimalny | Reguła i wzór pewności (`Confidence`) |
| --- | --- | --- | --- |
| `PeakFocusHours` | `BehavioralEventAnalyzer.AnalyzePeakFocusHours` | `>= 3` zdarzenia `AtomCompleted` lub `AtomReviewed` | Przesuwne okno `3h` po 24-godzinnym histogramie (z zawijaniem modulo 24); zwraca okno o największej sumie. `Confidence = clamp(0.45 + totalCompletions * 0.04, 0.45, 0.95)`. |
| `EveningEnergyPattern` | `BehavioralEventAnalyzer.AnalyzeEveningEnergyPattern` | `>= 2` zdarzenia w godzinach `18:00-23:59` | `lowScore = deferrals + lowReports * 2`, `highScore = completions + highReports * 2` (`Low`/`Overwhelmed` -> `lowReports`, `Medium`/`High` -> `highReports`). Porównanie `lowScore` i `highScore` wybiera etykietę (`Niska` / `Wysoka` / `Umiarkowana aktywność po 18:00`). `Confidence = clamp(0.45 + total * 0.05, 0.45, 0.90)`. |
| `AvoidedTopics` | `AvoidedTopicsAnalyzer.Analyze` | `DeferCount >= threshold` lub `>= threshold` zdarzeń `AtomDeferred` dla tematu (`threshold = max(1, AvoidanceDeferThreshold)`) | Zbiera wagi tagów (lub tytułu przy braku tagów) z odkładanych atomów i zdarzeń `AtomDeferred`, wybiera top `5` tematów. `Confidence = clamp(0.50 + max(avoidedAtomCount, topTopics.Count) * 0.10, 0.50, 0.95)`. |

Po syntezie cech serwis przelicza bieżący `CognitiveStateSnapshot` przez `ICognitiveStateEstimator.Estimate`, zapisuje stan i publikuje zdarzenie SSE `profile.updated`.

## 5. Maszyna stanów autonomii (`AutonomyPolicyEngine`, `ActionProposal`, `AutonomyPolicy`)

### Decyzja polityki (`AutonomyPolicyEngine.EvaluateAsync`)

Domyślny poziom dla każdego z 5 typów `ActionType` to `AutonomyLevel.RequireApproval`. Dla `ActionType.UpsertAdaptationRule` metoda `ResolveEffectiveLevel` zawsze wymusza `RequireApproval`, chyba że polityka ma poziom `Disabled`. Próba zapisania poziomu `Auto` lub `NotifyAfter` dla `UpsertAdaptationRule` zwraca `Error.Forbidden("autonomy.meta_rule_requires_approval", ...)`.

| `AutonomyLevel` | `ShouldExecuteImmediately` | `ShouldNotifyAfter` | `RequiresUserApproval` | Stan początkowy `ActionProposal` |
| --- | --- | --- | --- | --- |
| `Auto` (`0`) | `true` | `false` | `false` | `Approved` |
| `NotifyAfter` (`1`) | `true` | `true` | `false` | `Approved` |
| `RequireApproval` (`2`) | `false` | `false` | `true` | `PendingApproval` |
| `Disabled` (`3`) | `false` | `false` | `false` | Brak (błąd `action_proposal.disabled`) |

### Diagram przejść stanów `ActionProposal`

```mermaid
stateDiagram-v2
    [*] --> PendingApproval : Create (RequireApproval)
    [*] --> Approved : Create (Auto / NotifyAfter)
    PendingApproval --> Approved : Approve()
    PendingApproval --> Rejected : Reject()
    Approved --> Executed : MarkExecuted()
    Approved --> Failed : MarkFailed()
    Executed --> RolledBack : MarkRolledBack()
```

### Warunki przejść i sugestia podniesienia poziomu

- `Approve` i `Reject` wymagają stanu `PendingApproval` (inaczej błąd `action_proposal.not_pending`).
- `MarkExecuted` i `MarkFailed` wymagają stanu `Approved` (inaczej `action_proposal.not_approved`).
- `MarkRolledBack` wymaga stanu `Executed` (inaczej `action_proposal.not_executed`).
- `AutonomyPolicy.RecordApproval` zwiększa `ApprovalCount` i ustawia `SuggestedUpgradeAvailable = true` wyłącznie wtedy, gdy spełnione są wszystkie cztery warunki:
  1. `Level == AutonomyLevel.RequireApproval`
  2. `ActionType != ActionType.UpsertAdaptationRule`
  3. `ApprovalCount >= 5` (`UpgradeSuggestionApprovalThreshold = 5`)
  4. `RejectionCount == 0`
- `AutonomyPolicy.RecordRejection` zwiększa `RejectionCount` i zeruje `SuggestedUpgradeAvailable = false`.
- `AutonomyPolicy.WithLevel` zmienia poziom i zeruje `SuggestedUpgradeAvailable = false`.
