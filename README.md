# GitHub Review Bot

[![.NET][dotnet-src]][dotnet-href]
[![Vue][vue-src]][vue-href]

GitHub Review Bot is a self-hosted bot that posts GitHub pull requests to [Discord](https://discord.com) and keeps them up to date. It pings the requested reviewers, opens a thread for reviews and comments, and shows the PR status in the message and the thread name (👀 awaiting review, 🔴 changes requested, ✅ approved). You manage it from a web panel.

It polls GitHub instead of using webhooks, so it needs no public IP or open ports.

## Installation

1. Create a bot in the [Discord Developer Portal](https://discord.com/developers/applications) and copy its token. Under **OAuth2 → URL Generator**, select the `bot` scope and these permissions, then open the generated URL to invite it:

   `View Channels`, `Send Messages`, `Embed Links`, `Create Public Threads`, `Send Messages in Threads`, `Read Message History`

2. Create a [GitHub token](https://github.com/settings/tokens): fine-grained with read-only `Pull requests`, `Issues` and `Metadata`, or classic with the `repo` scope (`public_repo` for public repositories only).

3. Copy the config and set `ADMIN_PASSWORD` in `.env`:

```bash
cp .env.example .env
```

4. Start the bot:

```bash
docker compose up -d --build
```

## Usage

Open `http://localhost:8080`, log in with the credentials from `.env`, then:

1. Paste both tokens in **Settings → Tokens**.
2. Add a repository and its Discord channel ID in **Repositories**.
3. Link GitHub usernames to Discord user IDs in **User Mappings**, so the bot can ping people.

To copy IDs in Discord, turn on **User Settings → Advanced → Developer Mode**, then right-click a channel or user.

## Configuration

| Variable | Description |
|---|---|
| `BOT_PORT` | Port of the web panel (default `8080`) |
| `ADMIN_USERNAME` | Login for the web panel |
| `ADMIN_PASSWORD` | Initial password, ignored once you change it in the panel |
| `GITHUB_TOKEN` | Optional, the token saved in the panel takes precedence |
| `DISCORD_BOT_TOKEN` | Optional, the token saved in the panel takes precedence |
| `POLL_INTERVAL_SECONDS` | Default polling interval, minimum `15` (default `60`) |

### Reset the admin password

Clear the stored hash and `ADMIN_PASSWORD` works again. If the volume has a different name, check `docker volume ls`.

```bash
docker run --rm -v github-bot_bot_data:/data alpine sh -c 'apk add -q sqlite && sqlite3 /data/github-bot.db "UPDATE Settings SET AdminPasswordHash = NULL;"'
```

## Development

Set up the pre-commit hook, which formats staged C# files with [CSharpier](https://csharpier.com), and lints and formats staged frontend files with [Oxlint and Oxfmt](https://oxc.rs):

```bash
pnpm install
dotnet tool restore
```

Run the backend:

```bash
cd backend/GitHubReviewBot
ADMIN_USERNAME=admin ADMIN_PASSWORD=admin dotnet run --urls http://localhost:5000
```

Run the frontend at `http://localhost:5173`:

```bash
cd frontend
pnpm install
pnpm dev
```

Run the tests:

```bash
cd backend
dotnet test
```

<!-- Badges -->

[dotnet-src]: https://img.shields.io/badge/.NET%2010-18181B?logo=dotnet
[dotnet-href]: https://dotnet.microsoft.com
[vue-src]: https://img.shields.io/badge/Vue-18181B?logo=vuedotjs
[vue-href]: https://vuejs.org
