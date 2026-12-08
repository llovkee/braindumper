# ADR-003: Poziomy autonomii, AutonomyPolicyEngine i akcje bez OAuth

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Model autonomii (`AutonomyLevel`, `AutonomyPolicy`, `ActionProposal`), silnik polityk (`IAutonomyPolicyEngine`), wtyczki akcji (`IActionPlugin`, `ActionPluginsOptions`)

## Kontekst i problem techniczny

Model LLM interpretuje niejednoznaczny język naturalny i może wygenerować błędne parametry akcji. Natychmiastowe wykonywanie efektów ubocznych bez kontroli naraża użytkownika na niepożądane wpisy kalendarza, wywołania HTTP lub zmiany reguł systemu.

Integracje oparte na OAuth (Google Calendar API, Microsoft Graph) wymagają rejestracji aplikacji w chmurze, odświeżania tokenów i zewnętrznego adresu przekierowań. Taki narzut koliduje z lokalnym wdrożeniem bez usług chmurowych.

## Podjęta decyzja

System stosuje czteropoziomowy model autonomii egzekwowany przez `AutonomyPolicyEngine` oraz zestaw wtyczek akcji bez OAuth.

### Poziomy autonomii (`AutonomyLevel`) i reguły bezpieczeństwa

Domena definiuje cztery poziomy w `AutonomyLevel` i pięć typów akcji w `ActionType` (`CreateCalendarEvent`, `SendNotification`, `RunLocalScript`, `CallWebhook`, `UpsertAdaptationRule`).

| Wartość | Poziom | Status początkowy `ActionProposal` | Zachowanie `AutonomyPolicyEngine` |
| --- | --- | --- | --- |
| `0` | `AutonomyLevel.Auto` | `Approved` | Wykonuje akcję natychmiast bez powiadomienia |
| `1` | `AutonomyLevel.NotifyAfter` | `Approved` | Wykonuje akcję natychmiast i ustawia flagę powiadomienia `notifyAfter` |
| `2` | `AutonomyLevel.RequireApproval` | `PendingApproval` | Zatrzymuje akcję do zatwierdzenia (`ApproveAndExecuteAsync`) |
| `3` | `AutonomyLevel.Disabled` | Odrzucenie (`Error.Forbidden`) | Blokuje utworzenie propozycji kodem `action_proposal.disabled` |

Reguły egzekwowane w domenie i aplikacji:

1. **Domyślna polityka:** `AutonomyPolicy.CreateDefault` ustawia `RequireApproval` (`2`) dla każdego `ActionType`.
2. **Sugestia podniesienia poziomu:** `AutonomyPolicy.RecordApproval` ustawia `SuggestedUpgradeAvailable = true` po `5` zatwierdzeniach (`UpgradeSuggestionApprovalThreshold = 5`) i `0` odrzuceniach na poziomie `RequireApproval`. `RecordRejection` i `WithLevel` zerują tę flagę.
3. **Blokada automatyzacji reguł (`ActionType.UpsertAdaptationRule`):** `AutonomyPolicyEngine` odrzuca zmianę na `Auto` lub `NotifyAfter` błędem `autonomy.meta_rule_requires_approval` i zawsze wymusza `RequireApproval` (gdy typ nie jest `Disabled`). Zmiany reguł zawierają podgląd różnic (`BuildUnifiedDiffPreview`) i obsługują cofnięcie wersji (`AdaptationRule.RestoreFromVersion`).
4. **Ścisłe przejścia stanów:** `MarkExecuted` i `MarkFailed` akceptują wyłącznie `Approved`. `MarkRolledBack` akceptuje wyłącznie `Executed`.

### Wtyczki akcji bez OAuth (`IActionPlugin` i `ActionPluginsOptions`)

Każda wtyczka implementuje `IActionPlugin` (`ActionType`, `DefaultAutonomy`, `ValidateAsync`, `ExecuteAsync`) i rejestruje się w `ActionPluginRegistry`. Konfiguracja `"ActionPlugins"` opiera się na plikach lokalnych, otwartych protokołach i zmiennych środowiskowych:

| Typ akcji (`ActionType`) | Mechanizm bez OAuth | Parametry `ActionPluginsOptions` |
| --- | --- | --- |
| `CreateCalendarEvent` | Eksport lokalnego `.ics` i opcjonalny `PUT` CalDAV | `Calendar:IcsOutputSubdirectory` (`".system/calendar"`), `Calendar:CalDavEndpoint`, `Calendar:CalDavUsername`, `Calendar:CalDavPasswordEnv` (`"BRAINDUMPER_CALDAV_PASSWORD"`) |
| `SendNotification` | Lokalne `notify-send` oraz Web Push (VAPID) | `EnableOsNotifications` (`true`), `WebPush:Enabled` (`false`), `WebPush:Subject`, `WebPush:VapidPublicKey`, `WebPush:VapidPrivateKeyEnv` (`"BRAINDUMPER_VAPID_PRIVATE_KEY"`) |
| `CallWebhook` | Biała lista nazwanych endpointów HTTP z nagłówkiem autoryzacji | `AllowedWebhooks` (`Endpoint`, `Method = "POST"`, `AuthHeaderName`, `AuthHeaderValueEnv`, `TimeoutSeconds = 10`) |
| `RunLocalScript` | Wyłącznie skrypty zadeklarowane w lokalnym manifeście | `LocalScripts:Enabled` (`true`), `LocalScripts:ManifestRelativePath` (`".system/scripts/manifest.json"`), `LocalScripts:TimeoutSeconds` (`15`) |
| `UpsertAdaptationRule` | Wersjonowany zapis reguł w SQLite i eksport do Vault Markdown | `Vault:RulesSubdirectory` (`".system/rules"`), `IVaultFileSystem.WriteSystemRuleExportAsync` |

`AutonomyPolicyEngine`, `ActionExecutionService` i `ActionAuditRecorder` działają w `Braindumper.Application.Actions`. Wtyczki `CalendarActionPlugin`, `OsNotificationPlugin`, `LocalScriptPlugin` i `WebhookActionPlugin` działają w `Braindumper.Infrastructure.Actions`.

## Konsekwencje

### Zyski

- Brak OAuth eliminuje rejestrację aplikacji w chmurze, wygasanie tokenów i zależność od zewnętrznych dostawców tożsamości.
- Sekrety (hasło CalDAV, klucz VAPID, nagłówki webhooków) pochodzą wyłącznie ze zmiennych środowiskowych i nie trafiają do bazy ani do Vault.
- Domyślny poziom `RequireApproval` oraz białe listy (`AllowedWebhooks`, `manifest.json`) ograniczają skutki błędnych wywołań LLM.
- Tabela `action_proposals` przechowuje pełny ślad audytowy (`PayloadJson`, `HumanSummary`, `DiffPreview`, `Reason`, `ExecutionResultJson`, znaczniki czasu).

### Narzut

- Użytkownik ręcznie konfiguruje białą listę webhooków, manifest skryptów lub dane CalDAV w `appsettings.json` i zmiennych środowiskowych.
- Domyślny poziom `RequireApproval` wymaga `5` ręcznych zatwierdzeń danego `ActionType` przed pojawieniem się sugestii zmiany poziomu.

### Odrzucone alternatywy

- **Integracja z Google Calendar / Microsoft 365 przez OAuth 2.0:** Odrzucona z powodu wymogu rejestracji chmurowej i zarządzania tokenami.
- **Dowolne żądania HTTP i polecenia powłoki generowane przez LLM:** Odrzucone z powodu ryzyka wstrzykiwania poleceń i eskalacji uprawnień.
- **Automatyczne wykonywanie wszystkich akcji bez polityk:** Odrzucone, aby błędy LLM nie modyfikowały kalendarza ani reguł bez zgody użytkownika.
