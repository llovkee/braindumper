# Dokumentacja API (REST i SSE)

`Braindumper.Api` udostępnia Minimal API JSON w konwencji `camelCase` z tekstową serializacją wyliczeń (`JsonStringEnumConverter`). Przykłady `curl` używają domyślnego adresu deweloperskiego `http://localhost:5001`.

## Obsługa błędów (RFC 7807 `ProblemDetails`)

`ApiResultMapper` i `GlobalExceptionHandler` zwracają błędy jako `application/problem+json` z polami `type` (`https://braindumper.local/errors/{errorCode}`), `title`, `status`, `detail`, `instance`, `errorCode` oraz `traceId`.

| Kategoria (`ErrorType`) | Kod HTTP | Domyślny tytuł |
| --- | --- | --- |
| `Validation` | `400 Bad Request` | `Validation error` |
| `Forbidden` | `403 Forbidden` | `Forbidden` |
| `NotFound` | `404 Not Found` | `Resource not found` |
| `Conflict` | `409 Conflict` | `Conflict` |
| `ExternalFailure` | `502 Bad Gateway` | `External service failure` |
| `Unexpected` | `500 Internal Server Error` | `Unexpected error` |
| Nieznana ścieżka `/api/*` | `404 Not Found` | `errorCode: "api.endpoint_not_found"` |

## Zestawienie endpointów

| Metoda | Ścieżka | Kod sukcesu | Opis |
| --- | --- | --- | --- |
| `POST` | `/api/dumps` | `202 Accepted` | Zapisuje zrzut do kolejki WAL i wyzwala potok w tle |
| `GET` | `/api/dumps/recent` | `200 OK` | Zwraca ostatnie zrzuty wraz z atomami (`limit`: `1..100`, domyślnie `20`) |
| `GET` | `/api/dumps/{id:guid}` | `200 OK` | Zwraca status pojedynczego zrzutu i wyodrębnione atomy |
| `GET` | `/api/surface` | `200 OK` | Buduje plan bieżących zadań i zaległych powtórek SM-2 |
| `POST` | `/api/atoms/{id:guid}/complete` | `200 OK` | Oznacza atom jako `Completed` i zapisuje zdarzenie `AtomCompleted` |
| `POST` | `/api/atoms/{id:guid}/defer` | `200 OK` | Odkłada atom (`Deferred`), zwiększa `deferCount`, opcjonalnie ustawia `deferredUntil` |
| `POST` | `/api/atoms/{id:guid}/archive` | `200 OK` | Archiwizuje atom (`Archived`) |
| `POST` | `/api/atoms/{id:guid}/review` | `200 OK` | Aplikuje ocenę SM-2 (`quality`: `0..5`) dla atomu wiedzy |
| `GET` | `/api/actions` | `200 OK` | Zwraca listę propozycji akcji (`status`, `limit`: `1..200`, domyślnie `100`) |
| `POST` | `/api/actions/{id:guid}/approve` | `200 OK` | Zatwierdza i wykonuje propozycję; opcjonalnie zmienia politykę autonomii |
| `POST` | `/api/actions/{id:guid}/reject` | `200 OK` | Odrzuca propozycję i zapisuje opcjonalny powód |
| `PUT` | `/api/actions/policies/{actionType}` | `200 OK` | Zmienia `AutonomyLevel` dla wybranego `ActionType` |
| `GET` | `/api/profile` | `200 OK` | Zwraca stan poznawczy, reguły (z wersjami), cechy i polityki autonomii |
| `POST` | `/api/profile/state` | `200 OK` | Zapisuje jawny sygnał energii (`CognitiveStateSource.Explicit`) |
| `PUT` | `/api/profile/traits/{id:guid}` | `200 OK` | Ustawia `TraitOverrideState` (`Active`, `Pinned`, `Dismissed`) i opcjonalną wartość |
| `POST` | `/api/profile/rules/{id:guid}/rollback` | `200 OK` | Przywraca regułę adaptacyjną do wskazanej wersji `targetVersion` |
| `PUT` | `/api/profile/rules/{id:guid}/toggle` | `200 OK` | Włącza lub wyłącza regułę adaptacyjną i tworzy nową wersję |
| `GET` | `/api/vault/search` | `200 OK` | Uruchamia wyszukiwanie hybrydowe FTS5 + embeddingi + RRF (`q`, `topK`: `1..50`) |
| `GET` | `/api/vault/notes/{*path}` | `200 OK` | Zwraca treść notatki Markdown i skrót SHA-256 (`contentHash`) |
| `GET` | `/api/vault/graph` | `200 OK` | Zwraca węzły atomów (`limit`: `1..500`, domyślnie `200`) i do `500` krawędzi |
| `GET` | `/api/events` | `200 OK` | Strumień Server-Sent Events (`text/event-stream; charset=utf-8`) |
| `POST` | `/api/push/subscribe` | `201 Created` | Zapisuje subskrypcję Web Push (`endpoint`, `keys.p256dh`, `keys.auth`) |
| `GET` | `/api/health` lub `/health` | `200 OK` | Sprawdza dostępność bazy SQLite i zwraca domyślnego dostawcę AI |

## 1. Przechwytywanie myśli (`/api/dumps`)

### `POST /api/dumps`

Zapisuje zrzut w SQLite WAL ze statusem `Queued` i natychmiast zwraca `202 Accepted` z nagłówkiem `Location: /api/dumps/{dumpId}`. Powtórne wysłanie tego samego `clientGeneratedId` zwraca istniejący rekord z `isDuplicate: true`.

**Payload wejściowy (`CreateDumpRequest`):**

```json
{
  "rawContent": "Muszę oddzwonić do dentysty i zapamiętać różnicę między przychodem a dochodem",
  "clientGeneratedId": "7f9a0d1e-2b34-4a5c-9d12-111111111111",
  "sourceChannel": "pwa",
  "selfReportedEnergy": "Low",
  "capturedAt": "2026-12-08T18:00:00Z"
}
```

Wymagane jest tylko pole `rawContent`. Pozostałe pola są opcjonalne (`sourceChannel` przyjmuje domyślnie `"pwa"`, `selfReportedEnergy` przyjmuje `Overwhelmed`, `Low`, `Medium`, `High`).

**Odpowiedź (`202 Accepted`, `CreateDumpResponse`):**

```json
{
  "dumpId": "a1b2c3d4-0000-4000-8000-000000000001",
  "clientGeneratedId": "7f9a0d1e-2b34-4a5c-9d12-111111111111",
  "status": "Queued",
  "capturedAt": "2026-12-08T18:00:00Z",
  "isDuplicate": false
}
```

**Przykład `curl`:**

```bash
curl -i -X POST http://localhost:5001/api/dumps \
  -H "Content-Type: application/json" \
  -d '{"rawContent":"Kupić mleko i zaplanować wizytę u dentysty jutro o 10:00","selfReportedEnergy":"Medium"}'
```

### `GET /api/dumps/{id:guid}` i `GET /api/dumps/recent?limit=20`

Zwracają obiekt lub tablicę `DumpStatusResponse` zawierającą `dumpId`, `clientGeneratedId`, `rawContent`, `status` (`Queued`, `Processing`, `Processed`, `Failed`), `capturedAt`, `processedAt`, `retryCount`, `errorMessage` oraz tablicę `atoms` (`id`, `kind`, `title`, `lifecycleState`, `vaultRelativePath`).

```bash
curl "http://localhost:5001/api/dumps/recent?limit=10"
```

## 2. Powierzchnia dnia i cykl życia atomów (`/api/surface`, `/api/atoms/*`)

### `GET /api/surface`

Parametry query (opcjonalne): `energy` (`Overwhelmed`, `Low`, `Medium`, `High`) oraz `maxItems` (`int`). Zwraca `SurfaceResponse` z polami `effectiveEnergy`, `focusMode`, `generatedAt`, `focusItems` (`atom`, `score`, `reason`, `showMicroStepOnly`, `suggestGuiltFreeRelease`) i `dueReviews` (`atomId`, `title`, `normalizedContent`, `mnemonicCue`, `spacedRepetition`, `vaultRelativePath`).

```bash
curl "http://localhost:5001/api/surface?energy=Low&maxItems=3"
```

### `POST /api/atoms/{id:guid}/complete`, `defer`, `archive`, `review`

Każdy endpoint zwraca `200 OK` z `AtomActionResponse` (`atomId`, `lifecycleState`, `deferCount`, `hasChronicAvoidanceSignal`, `spacedRepetition`, `updatedAt`), dopisuje zdarzenie behawioralne i publikuje `surface.refreshed`.

- `/complete` i `/archive` nie wymagają ciała żądania.
- `/defer` przyjmuje opcjonalny `DeferAtomRequest`: `{"deferredUntil": "2026-12-09T09:00:00Z"}`.
- `/review` wymaga `ReviewAtomRequest`: `{"quality": 4}` (zakres `0..5`; zwraca `400` dla atomów innych niż `Knowledge` bez stanu SM-2).

```bash
curl -X POST http://localhost:5001/api/atoms/<ATOM_ID>/review \
  -H "Content-Type: application/json" \
  -d '{"quality":5}'
```

## 3. Akcje poziomu 3b i polityki autonomii (`/api/actions/*`)

### `GET /api/actions`

Parametry query (opcjonalne): `status` (`PendingApproval`, `Approved`, `Executed`, `Rejected`, `Failed`, `RolledBack`) oraz `limit` (`1..200`, domyślnie `100`). Zwraca tablicę `ActionProposalDto`.

```bash
curl "http://localhost:5001/api/actions?status=PendingApproval&limit=50"
```

### `POST /api/actions/{id:guid}/approve` i `reject`

- `/approve` przyjmuje opcjonalny `ApproveActionRequest`: `{"updatePolicyTo": "NotifyAfter"}`. Zatwierdza i wykonuje propozycję, a następnie aktualizuje politykę autonomii dla tego `ActionType`.
- `/reject` przyjmuje opcjonalny `RejectActionRequest`: `{"reason": "Niepotrzebne wydarzenie"}`.

```bash
curl -X POST http://localhost:5001/api/actions/<PROPOSAL_ID>/approve \
  -H "Content-Type: application/json" \
  -d '{}'
```

### `PUT /api/actions/policies/{actionType}`

`actionType` przyjmuje jedną z wartości: `CreateCalendarEvent`, `SendNotification`, `RunLocalScript`, `CallWebhook`, `UpsertAdaptationRule`. Ciało `UpdateAutonomyPolicyRequest`: `{"level": "NotifyAfter"}` (`Auto`, `NotifyAfter`, `RequireApproval`, `Disabled`). Próba ustawienia `Auto` lub `NotifyAfter` dla `UpsertAdaptationRule` zwraca `403 Forbidden` (`autonomy.meta_rule_requires_approval`).

```bash
curl -X PUT http://localhost:5001/api/actions/policies/CreateCalendarEvent \
  -H "Content-Type: application/json" \
  -d '{"level":"NotifyAfter"}'
```

## 4. Profil użytkownika i adaptacja (`/api/profile/*`)

### `GET /api/profile`

Zwraca `UserProfileDto`: `currentState`, `explicitRules` (wraz z tablicą `versions`), `inferredTraits` oraz `autonomyPolicies`.

```bash
curl http://localhost:5001/api/profile
```

### `POST /api/profile/state`

Zapisuje jawną deklarację stanu (`UpdateCognitiveStateRequest`). Wymagane jest `energyLevel`; `overloadScore` (`0.0..1.0`) i `focusMode` są opcjonalne (wartości domyślne wyznacza `ProfileAuditHelper`).

```bash
curl -X POST http://localhost:5001/api/profile/state \
  -H "Content-Type: application/json" \
  -d '{"energyLevel":"Overwhelmed"}'
```

### `PUT /api/profile/traits/{id:guid}`

Ustawia nadpisanie cechy (`UpdateTraitOverrideRequest`): `overrideState` (`Active`, `Pinned`, `Dismissed`) i opcjonalnie `customValue`.

```bash
curl -X PUT http://localhost:5001/api/profile/traits/<TRAIT_ID> \
  -H "Content-Type: application/json" \
  -d '{"overrideState":"Pinned","customValue":"09:00-12:00"}'
```

### `POST /api/profile/rules/{id:guid}/rollback` i `PUT /api/profile/rules/{id:guid}/toggle`

- `/rollback` wymaga `RollbackRuleRequest`: `{"targetVersion": 1}`. Tworzy nową wersję przywracającą treść wersji docelowej.
- `/toggle` przyjmuje opcjonalny `ToggleRuleRequest` (`{"isEnabled": false}` lub `{"enabled": false}`); brak ciała odwraca bieżący stan.

```bash
curl -X POST http://localhost:5001/api/profile/rules/<RULE_ID>/rollback \
  -H "Content-Type: application/json" \
  -d '{"targetVersion":1}'
```

## 5. Wyszukiwanie, podgląd notatek i graf (`/api/vault/*`)

- `GET /api/vault/search?q=<tekst>&topK=10` zwraca `VaultSearchResponse` (`query`, `hits`: `atomId`, `title`, `snippet`, `vaultRelativePath`, `combinedScore`).
- `GET /api/vault/notes/{*path}` zwraca `VaultNoteResponse` (`relativePath`, `content`, `contentHash`, `lastModifiedAt`). Ścieżki poza Vault lub w `.system/` zwracają `403 Forbidden`.
- `GET /api/vault/graph?limit=200` zwraca `VaultGraphResponse` (`nodes` w stanach `Active`/`Deferred`/`Completed` oraz `edges` do `500` powiązań).

```bash
curl "http://localhost:5001/api/vault/search?q=dentysta&topK=5"
curl "http://localhost:5001/api/vault/notes/tasks/kupic-mleko-12345678.md"
curl "http://localhost:5001/api/vault/graph?limit=100"
```

## 6. Strumień SSE, Web Push i Health

### `GET /api/events` (Server-Sent Events)

Endpoint utrzymuje połączenie z nagłówkami `Content-Type: text/event-stream; charset=utf-8`, `Cache-Control: no-cache`, `Connection: keep-alive` oraz `X-Accel-Buffering: no`. Po nawiązaniu połączenia wysyła ramkę komentarza `: connected\n\n`, a każde zdarzenie w formacie:

```text
event: dump.processed
data: {"eventType":"dump.processed","occurredAt":"2026-12-08T18:00:05Z","payload":{"dumpId":"...","atomCount":2,"proposalCount":1}}
```

| Typ zdarzenia (`SseEventTypes`) | Źródło |
| --- | --- |
| `dump.queued` | `DumpEndpoints.CreateDumpAsync` |
| `dump.processed` | `CognitivePipeline.CompleteDumpAsync` |
| `dump.failed` | `CognitivePipeline.FailDumpAsync` |
| `action.proposed` | `AutonomyPolicyEngine`, `RuleManagementService` |
| `action.updated` | `ActionExecutionService` |
| `surface.refreshed` | `SurfaceEndpoints`, `ProfileAuditHelper`, `SurfacingSchedulerWorker` |
| `profile.updated` | `ProfileAuditHelper`, `RuleManagementService`, `AutonomyPolicyEngine`, `ProfileSynthesisService` |

```bash
curl -N http://localhost:5001/api/events
```

### `POST /api/push/subscribe`

Zapisuje subskrypcję Web Push (`PushSubscriptionRequest`) i zwraca `201 Created` z `PushSubscriptionResponse`.

```bash
curl -i -X POST http://localhost:5001/api/push/subscribe \
  -H "Content-Type: application/json" \
  -d '{"endpoint":"https://push.example/sub/1","keys":{"p256dh":"BASE64_KEY","auth":"BASE64_AUTH"},"userAgent":"Android Chrome"}'
```

### `GET /api/health` i `GET /health`

Weryfikuje odczyt z bazy SQLite i zwraca `HealthResponse`:

```json
{
  "status": "ok",
  "timestamp": "2026-12-08T18:00:00Z",
  "database": "ok",
  "defaultAiProvider": "Ollama"
}
```
