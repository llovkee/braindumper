# Publikacja braindumper przez Tailscale (HTTPS dla telefonu)

Instrukcja opisuje wystawienie lokalnego serwera `Braindumper.Api` w prywatnej sieci Tailnet za pomocą `tailscale serve`. Rozwiązanie dostarcza zaufany certyfikat HTTPS na telefonie bez chmury, bez OAuth i bez otwierania portów na routerze.

## Dlaczego HTTPS jest wymagany na telefonie

Przeglądarki mobilne (Chrome, Safari, Firefox) traktują adresy spoza `localhost` jako bezpieczny kontekst (`window.isSecureContext === true`) wyłącznie po HTTPS. Bez HTTPS nie działają trzy funkcje klienta PWA:

- **Instalacja PWA i Service Worker (`sw.js`):** Przeglądarka blokuje rejestrację Workbox Service Workera i tryb `standalone` poza HTTPS.
- **Dyktowanie głosowe (`useVoiceCapture.ts`):** Kod jawnie blokuje `SpeechRecognition` przy `window.isSecureContext === false` poza `localhost`.
- **Web Push (`WebPushDispatcher`):** Przeglądarka wymaga HTTPS dla `PushManager.subscribe`, a backend odrzuca endpointy subskrypcji bez schematu `https`.

## Gotowość backendu `Braindumper.Api`

`src/Braindumper.Api/appsettings.json` i `WebApplicationBuilderExtensions.cs` zawierają gotową obsługę reverse proxy Tailscale:

- `ReverseProxy:Enabled = true` włącza middleware `UseForwardedHeaders()` dla nagłówków `X-Forwarded-For`, `X-Forwarded-Proto` i `X-Forwarded-Host`.
- `ReverseProxy:KnownProxies` ufa `127.0.0.1` i `::1`.
- `ReverseProxy:KnownNetworks` ufa podsieci CGNAT Tailscale `100.64.0.0/10`.
- `EventsEndpoints.StreamEventsAsync` wysyła nagłówek `X-Accel-Buffering: no`, co zapobiega buforowaniu strumienia SSE przez proxy.

## Wymagania wstępne

1. Zainstaluj Tailscale na komputerze z `braindumper` oraz na telefonie i zaloguj oba urządzenia na to samo konto Tailnet.
2. W panelu administracyjnym Tailscale (sekcja DNS) włącz `MagicDNS` oraz `HTTPS Certificates`.

## Procedura krok po kroku

### 1. Zbuduj aplikację PWA i backend

Uruchom skrypt budujący, który kopiuje wynik `src/client-pwa/dist` do `src/Braindumper.Api/wwwroot`:

```bash
./scripts/build-all.sh
```

### 2. Uruchom `Braindumper.Api` na lokalnym interfejsie loopback

Uruchom serwer nasłuchujący wyłącznie na `127.0.0.1:5001` (niedostępny bezpośrednio w sieci LAN):

```bash
ASPNETCORE_ENVIRONMENT=Production dotnet run --project src/Braindumper.Api --no-build --urls http://127.0.0.1:5001
```

### 3. Wystaw usługę przez `tailscale serve`

W osobnym terminalu skonfiguruj prywatne proxy HTTPS w Tailnet:

```bash
tailscale serve --bg http://127.0.0.1:5001
```

Nie używaj komendy `tailscale funnel`. `tailscale funnel` publikuje serwer w publicznym Internecie, a `Braindumper.Api` nie posiada warstwy logowania dla ruchu publicznego.

### 4. Zweryfikuj adres HTTPS i działanie API

1. Sprawdź przypisaną domenę `*.ts.net`:

```bash
tailscale serve status
```

2. Sprawdź endpoint diagnostyczny przez HTTPS (zastąp `<host>.<tailnet>.ts.net` adresem z poprzedniego kroku):

```bash
curl https://<host>.<tailnet>.ts.net/api/health
```

Poprawna odpowiedź zwraca JSON ze statusem `"status": "ok"` oraz `"database": "ok"`.

3. Sprawdź strumień SSE (powinien natychmiast wypisać `: connected`):

```bash
curl -N https://<host>.<tailnet>.ts.net/api/events
```

### 5. Zainstaluj PWA na telefonie

1. Włącz aplikację Tailscale na telefonie.
2. Otwórz adres `https://<host>.<tailnet>.ts.net` w przeglądarce mobilnej.
3. Wybierz opcję `Dodaj do ekranu głównego` / `Zainstaluj aplikację`.
4. Otwórz zainstalowaną ikonę `braindumper` i sprawdź w zakładce `Zbierz` aktywność przycisku dyktowania głosowego oraz wskaźnik `Online` (połączenie SSE).

## Opcjonalna konfiguracja Web Push (VAPID)

Aby aktywować powiadomienia Web Push z `OsNotificationPlugin` i `WebPushDispatcher`:

1. Wygeneruj parę kluczy VAPID (np. narzędziem `npx web-push generate-vapid-keys`).
2. Ustaw w `src/Braindumper.Api/appsettings.json` (lub zmiennych środowiskowych ASP.NET Core):
   - `ActionPlugins:WebPush:Enabled` = `true`
   - `ActionPlugins:WebPush:Subject` = `"mailto:twoj@adres.local"`
   - `ActionPlugins:WebPush:VapidPublicKey` = `"<KLUCZ_PUBLICZNY>"`
3. Przed uruchomieniem serwera wyeksportuj klucz prywatny do zmiennej środowiskowej:

```bash
export BRAINDUMPER_VAPID_PRIVATE_KEY="<KLUCZ_PRYWATNY>"
```

## Zatrzymanie publikacji

Aby usunąć konfigurację proxy w Tailscale, wykonaj:

```bash
tailscale serve reset
```
