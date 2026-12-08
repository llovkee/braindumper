# Publikacja braindumper przez Tailscale (HTTPS dla telefonu)

Instrukcja konfiguruje dostęp HTTPS do lokalnego serwera `Braindumper.Api` w prywatnej sieci Tailnet przez `tailscale serve`. Rozwiązanie dostarcza zaufany certyfikat TLS na telefonie bez chmury, bez OAuth i bez przekierowania portów na routerze.

## Wymóg HTTPS na telefonie

Przeglądarki mobilne uznają adresy spoza `localhost` za bezpieczny kontekst (`window.isSecureContext === true`) wyłącznie po HTTPS. Bez HTTPS nie działają trzy funkcje klienta PWA:

- **Instalacja PWA i Service Worker (`sw.js`):** Przeglądarka blokuje rejestrację Workbox Service Workera i tryb `standalone`.
- **Dyktowanie głosowe (`useVoiceCapture.ts`):** Kod blokuje `SpeechRecognition` przy `window.isSecureContext === false` poza `localhost`.
- **Web Push (`WebPushDispatcher`):** Przeglądarka wymaga HTTPS dla `PushManager.subscribe`.

## Konfiguracja reverse proxy w `Braindumper.Api`

`src/Braindumper.Api/appsettings.json` oraz `WebApplicationBuilderExtensions.cs` zawierają gotowe ustawienia dla proxy Tailscale:

- `ReverseProxy:Enabled = true` uruchamia `UseForwardedHeaders()` dla `X-Forwarded-For`, `X-Forwarded-Proto` i `X-Forwarded-Host`.
- `ReverseProxy:KnownProxies` zawiera `127.0.0.1` i `::1`.
- `ReverseProxy:KnownNetworks` zawiera podsieć CGNAT Tailscale `100.64.0.0/10`.
- `EventsEndpoints.StreamEventsAsync` wysyła nagłówek `X-Accel-Buffering: no`, wyłączając buforowanie SSE.

## Wymagania wstępne

1. Zainstaluj Tailscale na komputerze z `braindumper` i na telefonie, a potem zaloguj oba urządzenia na to samo konto Tailnet.
2. W panelu administracyjnym Tailscale (sekcja DNS) włącz `MagicDNS` i `HTTPS Certificates`.

## Procedura konfiguracji

### 1. Zbuduj PWA i backend

Uruchom skrypt budujący, który kompiluje PWA i kopiuje `src/client-pwa/dist` do `src/Braindumper.Api/wwwroot`:

```bash
./scripts/build-all.sh
```

### 2. Uruchom `Braindumper.Api` na interfejsie loopback

Uruchom serwer wyłącznie na `127.0.0.1:5001`:

```bash
ASPNETCORE_ENVIRONMENT=Production dotnet run --project src/Braindumper.Api --no-build --urls http://127.0.0.1:5001
```

### 3. Wystaw usługę przez `tailscale serve`

W drugim terminalu skonfiguruj prywatne proxy HTTPS w Tailnet:

```bash
tailscale serve --bg http://127.0.0.1:5001
```

Nie używaj `tailscale funnel`. `tailscale funnel` wystawia port publicznie w Internecie, a `Braindumper.Api` nie posiada uwierzytelniania dla ruchu publicznego.

### 4. Zweryfikuj HTTPS i strumień SSE

1. Odczytaj przypisaną domenę `*.ts.net`:

```bash
tailscale serve status
```

2. Sprawdź endpoint diagnostyczny (podstaw `<host>.<tailnet>.ts.net`):

```bash
curl https://<host>.<tailnet>.ts.net/api/health
```

Poprawna odpowiedź zwraca JSON ze statusem `"status": "ok"` i `"database": "ok"`.

3. Sprawdź strumień SSE (powinien natychmiast wypisać `: connected`):

```bash
curl -N https://<host>.<tailnet>.ts.net/api/events
```

### 5. Zainstaluj PWA na telefonie

1. Włącz Tailscale na telefonie.
2. Otwórz `https://<host>.<tailnet>.ts.net` w przeglądarce mobilnej.
3. Wybierz `Dodaj do ekranu głównego` lub `Zainstaluj aplikację`.
4. Uruchom zainstalowaną aplikację `braindumper` i sprawdź w zakładce `Zrzut` aktywność przycisku dyktowania głosowego oraz status `Online`.

## Opcjonalna konfiguracja Web Push (VAPID)

1. Wygeneruj parę kluczy VAPID (np. `npx web-push generate-vapid-keys`).
2. Ustaw w `src/Braindumper.Api/appsettings.json` lub zmiennych środowiskowych ASP.NET Core:
   - `ActionPlugins:WebPush:Enabled` = `true`
   - `ActionPlugins:WebPush:Subject` = `"mailto:twoj@adres.local"`
   - `ActionPlugins:WebPush:VapidPublicKey` = `"<KLUCZ_PUBLICZNY>"`
3. Wyeksportuj klucz prywatny przed uruchomieniem serwera:

```bash
export BRAINDUMPER_VAPID_PRIVATE_KEY="<KLUCZ_PRYWATNY>"
```

## Wyłączenie publikacji

Usuń konfigurację proxy poleceniem:

```bash
tailscale serve reset
```
