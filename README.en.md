# GitHub Review Bot

A self-hosted bot that watches GitHub repositories and posts pull request updates to Discord:

- posts a color-coded embed for each new PR and pings the requested reviewers (`<@DiscordUserId>`),
- keeps the embed status up to date (Awaiting review / Changes requested / Approved / Merged / Closed),
- opens a thread under the PR message on new reviews, comments or reviewer assignments and pings the right people,
- shows the PR status as an emoji in the thread name (👀 awaiting review, 🔴 changes requested, ✅ approved).

It uses **polling, not webhooks**: every connection is outbound, so it runs fine on a homelab behind NAT or Tailscale with no public IP and no open ports.

Stack: .NET 10 (NetCord, Octokit.NET, SQLite) + Vue 3 (`@eappflow/ui-shell`), shipped as one Docker container.

## Setup

### 1. Create a Discord bot

1. Go to the [Discord Developer Portal](https://discord.com/developers/applications) → **New Application**.
2. Open **Bot** → **Reset Token** and copy the token. This is your `DISCORD_BOT_TOKEN`.
3. Open **OAuth2 → URL Generator** and tick only the `bot` scope. A **Bot Permissions** panel appears below it. Tick these permissions there:
   - `View Channels`
   - `Send Messages`
   - `Embed Links`
   - `Create Public Threads`
   - `Send Messages in Threads`
   - `Read Message History`
4. Open the generated URL and invite the bot to your server.
5. In Discord, enable **User Settings → Advanced → Developer Mode**. You'll need it later to copy channel IDs and user IDs (right-click → *Copy ID*).

### 2. Create a GitHub token

Create a [Personal Access Token](https://github.com/settings/tokens):

- **Fine-grained** (recommended): grant access to the repositories you want to watch, with `Pull requests: Read-only`, `Issues: Read-only` and `Metadata: Read-only`.
- **Classic**: scope `repo` for private repositories, or `public_repo` for public ones only.

Read access is enough. You don't need to be an admin of the repositories.

### 3. Configure and start

```bash
cp .env.example .env
```

Edit `.env`:

| Variable | Description |
|---|---|
| `BOT_PORT` | Port of the web panel on the host (default `8080`) |
| `ADMIN_USERNAME` | Login for the web panel |
| `ADMIN_PASSWORD` | Initial password for the web panel (can be changed later in the UI) |
| `GITHUB_TOKEN` | Token from step 2. Optional: you can paste it in the panel instead |
| `DISCORD_BOT_TOKEN` | Token from step 1. Optional: you can paste it in the panel instead |
| `POLL_INTERVAL_SECONDS` | Default polling interval, minimum `15` (default `60`) |

Then start it:

```bash
docker compose up -d --build
```

Data (SQLite) lives in the `bot_data` Docker volume, so it survives rebuilds.

### 4. Configure the bot in the web panel

Open `http://<homelab-or-tailscale-address>:8080` and log in with `ADMIN_USERNAME` / `ADMIN_PASSWORD`.

1. **Settings → Tokens**: paste the GitHub and Discord tokens and click *Save*. Each token is validated before it's stored, applies immediately (no restart) and takes precedence over `.env`. The API never returns a saved token. Adjust the polling interval and thread notifications if needed.
2. **Repositories** → add a repository: owner, name and the Discord **channel ID** where PRs should be posted. Use the test button to verify GitHub access and the Discord channel. Optionally set a per-repository GitHub token.
3. **User Mappings** → map GitHub usernames to Discord **user IDs**, so the bot can ping people instead of just printing their GitHub login.
4. Hit **Sync now** on the dashboard, or wait for the next polling cycle.

## Changing the admin password

User menu → **Change password**. The new password is stored (hashed) in the database, and from then on `ADMIN_PASSWORD` is ignored.

Forgot it? Clear the stored hash and `ADMIN_PASSWORD` works again:

```bash
docker run --rm -v github-bot_bot_data:/data alpine sh -c 'apk add -q sqlite && sqlite3 /data/github-bot.db "UPDATE Settings SET AdminPasswordHash = NULL;"'
```

The volume name is prefixed with the Compose project name (the directory name by default). Check it with `docker volume ls`.

## How polling works & rate limits

Every polling cycle the bot lists the open PRs of each enabled repository. It only fetches reviews and comments for PRs whose `updated_at` changed since the last cycle. A quiet cycle costs about **one GitHub API request per repository**.

An authenticated token gets 5,000 requests per hour, which leaves plenty of headroom even at a 15–30 s interval. Without `GITHUB_TOKEN` you only get 60 requests per hour, so in practice the token is required.

## Local development

Backend (.NET 10 SDK):

```bash
cd backend/GitHubReviewBot
GITHUB_TOKEN=... DISCORD_BOT_TOKEN=... ADMIN_USERNAME=admin ADMIN_PASSWORD=admin dotnet run --urls http://localhost:5000
```

Frontend (Node 22 + pnpm):

```bash
cd frontend
pnpm install
pnpm dev
```

The panel runs at `http://localhost:5173` and proxies `/api` to `http://localhost:5000`.

Tests:

```bash
cd backend
dotnet test
```
