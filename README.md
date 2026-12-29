# GitHub Review Bot (C# .NET 10 + NetCord + Octokit.NET + @eappflow/ui-shell)

🇬🇧 [English version](README.en.md)

Bot działający jako `BackgroundService`, który cyklicznie monitoruje dowolną liczbę repozytoriów GitHub (bez potrzeby webhooków – idealnie pod homelab i Tailscale):
- wykrywa nowe Pull Requesty gotowe do review,
- oznacza przypisanych reviewerów na docelowym kanale Discord (`<@DiscordUserId>`) i publikuje kolorowy Embed z linkiem do PR,
- aktualizuje status wiadomości na Discordzie (Oczekuje na review / Wymaga zmian / Zatwierdzone / **Zmergowane** / Zamknięte),
- otwiera **wątek (Thread)** pod wiadomością PR przy nowych komentarzach, review lub przypisaniu nowego reviewera i pinguje odpowiednie osoby,
- pokazuje status PR ikoną w nazwie wątku (👀 czeka na review, 🔴 wymaga zmian, ✅ zatwierdzone).

## Szybkie uruchomienie na homelabie (Docker Compose)

1. Skopiuj plik ze zmiennymi środowiskowymi i uzupełnij tokeny:
   ```bash
   cp .env.example .env
   ```
2. Uruchom kontener:
   ```bash
   docker compose up -d --build
   ```
3. Otwórz panel w przeglądarce: `http://<adres-homelaba-lub-tailscale>:8080` i zaloguj się kontem z `.env` (`ADMIN_USERNAME` / `ADMIN_PASSWORD`).
4. W **Ustawienia → Tokeny** wklej token GitHub i token bota Discord. Każdy jest sprawdzany przed zapisem, działa od razu (bez restartu) i ma pierwszeństwo przed `.env`, więc w `.env` tokeny są opcjonalne.

> **Zmiana hasła**: menu użytkownika → *Zmień hasło*. Nowe hasło (hash) trafia do bazy i od tej chwili `ADMIN_PASSWORD` jest ignorowane. Zapomniane hasło? Wyczyść hash, a znowu zadziała `ADMIN_PASSWORD`:
> ```bash
> docker run --rm -v github-bot_bot_data:/data alpine sh -c 'apk add -q sqlite && sqlite3 /data/github-bot.db "UPDATE Settings SET AdminPasswordHash = NULL;"'
> ```

> **Tailscale / brak publicznego IP**: Aplikacja nie wymaga webhooków ani otwierania portów na routerze – wszystkie połączenia z GitHub API i Discord API są wychodzące (outbound polling).

## Wymagane uprawnienia

### Discord Bot (Discord Developer Portal)
Dodaj bota na serwer z uprawnieniami dla docelowych kanałów:
- `View Channels`
- `Send Messages`
- `Embed Links`
- `Create Public Threads`
- `Send Messages in Threads`
- `Read Message History`

### GitHub Personal Access Token
- **Fine-grained PAT**: `Pull requests: Read-only`, `Issues: Read-only`, `Metadata: Read-only` (dla wybranych repozytoriów)
- lub **Classic PAT**: scope `repo` (dla prywatnych repo) / `public_repo` (dla publicznych).

## Uruchomienie developerskie (lokalnie)

Backend (.NET 10):
```bash
cd backend/GitHubReviewBot
GITHUB_TOKEN=... DISCORD_BOT_TOKEN=... ADMIN_USERNAME=admin ADMIN_PASSWORD=admin dotnet run --urls http://localhost:5000
```

Frontend (Vue 3 + `@eappflow/ui-shell`):
```bash
cd frontend
pnpm install
pnpm dev
```
Panel będzie dostępny pod `http://localhost:5173` (proxy `/api` na `http://localhost:5000`).
