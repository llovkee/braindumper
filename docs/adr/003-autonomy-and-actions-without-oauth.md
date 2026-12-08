# ADR-003: Poziomy autonomii, AutonomyPolicyEngine i akcje bez OAuth

- **Status:** Zatwierdzony
- **Data:** 2026-12-08
- **Zakres:** Model autonomii (`AutonomyLevel`, `AutonomyPolicy`, `ActionProposal`), silnik polityk (`IAutonomyPolicyEngine`), wtyczki akcji (`IActionPlugin`, `ActionPluginsOptions`)

## Kontekst i problem techniczny

System przetwarza niejednoznaczny język naturalny za pomocą modelu LLM, który potrafi wygenerować błędne parametry lub niepożądane działania. Bezpośrednie wykonywanie efektów ubocznych przez model naraża użytkownika na nieautoryzowane zmiany w kalendarzu, wywołania sieciowe lub modyfikacje reguł systemu.

Integracje oparte na OAuth (np. Google Calendar API, Microsoft Graph) wymagają rejestracji aplikacji w chmurze, zarządzania tokenami odświeżania i zewnętrznego adresu przekierowań. Ten narzut koliduje z założeniem lokalnego, samodzielnego wdrożenia.

## Podjęta decyzja

System wprowadza wielopoziomowy model autonomii egzekwowany przez `IAutonomyPolicyEngine` oraz zestaw wtyczek akcji bez OAuth.

### Poziomy autonomii (`AutonomyLevel`) i zabezpieczenia polityk

Domena definiuje cztery wartości w wyliczeniu `AutonomyLevel` oraz pięć typów akcji w `ActionType` (`CreateCalendarEvent`, `SendNotification`, `RunLocalScript`, `CallWebhook`, `UpsertAdaptationRule`).

| Wartość | Nazwa w kodzie | Status początkowy `ActionProposal` | Zachowanie silnika `IAutonomyPolicyEngine` |
| --- | --- | --- | --- |
| `0` | `AutonomyLevel.Auto` | `Approved` | Wykonuje akcję natychmiast bez ingerencji użytkownika |
| `1` | `AutonomyLevel.NotifyAfter` | `Approved` | Wykonuje akcję natychmiast i wysyła powiadomienie po fakcie |
| `2` | `AutonomyLevel.RequireApproval` | `PendingApproval` | Zatrzymuje akcję do jawnego zatwierdzenia (`ApproveAndExecuteAsync`) |
| `3` | `AutonomyLevel.Disabled` | Odrzucone (`Error.Forbidden`) | Blokuje tworzenie propozycji kodem `action_proposal.disabled` |

Reguły bezpieczeństwa w domenie i aplikacji:

1. **Domyślna zasada ostrożności:** `AutonomyPolicy.CreateDefault` ustawia poziom `RequireApproval` (`2`) dla każdego `ActionType`.
2. **Stopniowe podnoszenie zaufania:** `AutonomyPolicy.RecordApproval` ustawia `SuggestedUpgradeAvailable = true` dopiero po `5` zatwierdzeniach (`UpgradeSuggestionApprovalThreshold = 5`) przy `0` odrzuceniach na poziomie `RequireApproval`. Każde odrzucenie (`RecordRejection`) resetuje sugestię na `false`.
3. **Ochrona meta-reguł (`ActionType.UpsertAdaptationRule`):** `AutonomyPolicy.RecordApproval` wyklucza `UpsertAdaptationRule` z automatycznej sugestii podniesienia poziomu autonomii. Zmiany reguł wymagają podglądu różnic (`IRuleManagementService.BuildUnifiedDiffPreview`) i podlegają wersjonowaniu z wycofaniem (`AdaptationRule.RestoreFromVersion`).
4. **Ścisły cykl życia propozycji:** `ActionProposal.MarkExecuted` i `MarkFailed` akceptują wyłącznie status `Approved`. `ActionProposal.MarkRolledBack` akceptuje wyłącznie status `Executed`.
5. **Adnotacja o poziomach (`0/1/2/3b`):** W kodzie domenowym `AutonomyLevel` modeluje cztery tryby nadzoru (`0`..`3`), natomiast w `CognitivePipeline` podział etapów rozróżnia wzbogacanie atomów (`Level 0+1` w `AtomEnrichmentStep`) oraz planowanie akcji zewnętrznych (`Level 3b` w `ActionPlanningStep` i `CognitivePromptBuilder.BuildActionPlanRequest`).

### Wtyczki akcji bez OAuth (`IActionPlugin` i `ActionPluginsOptions`)

Każda wtyczka implementuje interfejs `IActionPlugin` (`ActionType`, `DefaultAutonomy`, `ValidateAsync`, `ExecuteAsync`) i rejestruje się w `IActionPluginRegistry`. Konfiguracja w sekcji `"ActionPlugins"` korzysta wyłącznie z plików lokalnych, otwartych protokołów i zmiennych środowiskowych:

| Typ akcji (`ActionType`) | Mechanizm bez OAuth | Kluczowe parametry `ActionPluginsOptions` |
| --- | --- | --- |
| `CreateCalendarEvent` | Eksport lokalnych plików `.ics` oraz opcjonalny CalDAV | `Calendar:IcsOutputSubdirectory` (`".system/calendar"`), `Calendar:CalDavEndpoint`, `Calendar:CalDavUsername`, `Calendar:CalDavPasswordEnv` (`"BRAINDUMPER_CALDAV_PASSWORD"`) |
| `SendNotification` | Powiadomienia lokalnego systemu operacyjnego oraz Web Push (VAPID) | `EnableOsNotifications` (`true`), `WebPush:Enabled` (`false`), `WebPush:Subject`, `WebPush:VapidPublicKey`, `WebPush:VapidPrivateKeyEnv` (`"BRAINDUMPER_VAPID_PRIVATE_KEY"`) |
| `CallWebhook` | Jawna biała lista nazwanych endpointów HTTP z nagłówkiem autoryzacji | `AllowedWebhooks` (`Endpoint`, `Method = "POST"`, `AuthHeaderName`, `AuthHeaderValueEnv`, `TimeoutSeconds = 10`) |
| `RunLocalScript` | Uruchamianie wyłącznie skryptów zadeklarowanych w lokalnym manifeście | `LocalScripts:Enabled` (`true`), `LocalScripts:ManifestRelativePath` (`".system/scripts/manifest.json"`), `LocalScripts:TimeoutSeconds` (`15`) |
| `UpsertAdaptationRule` | Wersjonowany zapis reguł w SQLite i eksport do Vault Markdown | `Vault:RulesSubdirectory` (`".system/rules"`), `IVaultFileSystem.WriteSystemRuleExportAsync` |

Silnik `AutonomyPolicyEngine` i `ActionExecutionService` znajdują się w `Braindumper.Application.Actions`, a wtyczki `CalendarActionPlugin`, `OsNotificationPlugin`, `LocalScriptPlugin` i `WebhookActionPlugin` w `Braindumper.Infrastructure.Actions`.

## Konsekwencje

### Zyski

- Brak przepływów OAuth eliminuje rejestrację aplikacji w chmurze, wygasanie tokenów odświeżania i zależność od zewnętrznych dostawców tożsamości.
- System odczytuje sekrety (hasło CalDAV, klucz VAPID, nagłówki webhooków) ze zmiennych środowiskowych i nie zapisuje ich w bazie ani w Vault.
- Domyślny poziom `RequireApproval` oraz białe listy (`AllowedWebhooks`, `manifest.json`) ograniczają skutki błędnych propozycji LLM.
- Każda propozycja akcji zachowuje ślad audytowy (`PayloadJson`, `HumanSummary`, `DiffPreview`, `Reason`, `ExecutionResultJson`, znaczniki czasu).

### Narzut

- Użytkownik samodzielnie konfiguruje białą listę webhooków, manifest skryptów lub dane CalDAV w pliku konfiguracyjnym i zmiennych środowiskowych.
- Domyślny tryb `RequireApproval` wymaga ręcznego zatwierdzenia pierwszych `5` wywołań danego typu akcji przed pojawieniem się sugestii automatyzacji.

### Odrzucone alternatywy

- **Integracja z Google Calendar / Microsoft 365 przez OAuth 2.0:** Zespół odrzucił OAuth ze względu na złożoność konfiguracji chmurowej i wymóg odświeżania tokenów.
- **Dowolne wywołania HTTP i poleceń powłoki przez LLM:** Zespół odrzucił swobodne wywołania z powodu ryzyka eskalacji uprawnień i wstrzykiwania poleceń.
- **Automatyczne wykonywanie wszystkich akcji bez polityk:** Zespół odrzucił pełną automatyzację, ponieważ błędy LLM mogłyby bez nadzoru zmieniać kalendarz lub reguły adaptacyjne.
