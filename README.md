# Spirit Island Tracker

A small web app for logging plays of the board game *Spirit Island* and seeing how you do:
win rate by spirit, by adversary and level, and by player count.

It is also a portfolio project. The app is deliberately simple so the interesting part is
how it's built and run: .NET, MySQL, Docker, and (in later steps) Kafka, Playwright,
GitHub Actions, Kubernetes (k3s) and Argo CD on a home Proxmox server.

![Screenshot](docs/screenshot.png)

## Run it locally

You need Docker with Compose v2.

```bash
cp .env.example .env        # then change the passwords in .env
docker compose up --build
```

Open <http://localhost:8080>. The first start takes a minute while MySQL creates the
schema and loads the spirits, adversaries and scenarios.

To stop: `docker compose down`. Your games are kept in the `mysql-data` volume;
`docker compose down -v` wipes them.

### Run the API outside Docker

With the .NET 10 SDK installed and MySQL running from Compose (`docker compose up -d mysql`):

```bash
dotnet run --project src/SpiritTracker.Api
```

`appsettings.json` points at `localhost:3306` with the dev password; override it with
the `ConnectionStrings__TrackerDb` environment variable if yours differs.

### Tests

```bash
dotnet test
```

## What's in here

| Path | What it is |
|---|---|
| `src/SpiritTracker.Api/` | ASP.NET Core minimal API (.NET 10) using Dapper + MySqlConnector. Also serves the web UI from `wwwroot/`. |
| `src/SpiritTracker.Api/wwwroot/` | Plain HTML/CSS/JS front end. No build step. Elements carry `data-testid` attributes for Playwright. |
| `db/init/` | MySQL schema and reference data. Runs on the database's first start. |
| `tests/SpiritTracker.Api.Tests/` | xUnit tests for game validation. |
| `docker-compose.yml` | MySQL 8.4 + the API, with memory limits sized for a shared home server. |

### API

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/reference` | Spirits, adversaries and scenarios, grouped by expansion |
| GET | `/api/games?limit=50` | Most recent games |
| GET | `/api/games/{id}` | One game |
| POST | `/api/games` | Log a game (validated; returns 400 with field errors) |
| DELETE | `/api/games/{id}` | Delete a game |
| GET | `/api/stats` | Summary, by spirit, by adversary and level, by player count |
| GET | `/healthz`, `/readyz` | Liveness, and readiness (checks the database) for Kubernetes probes |

Example:

```bash
curl -X POST localhost:8080/api/games -H 'Content-Type: application/json' -d '{
  "playedOn": "2026-12-15", "playerCount": 2, "spiritIds": [1, 5],
  "adversaryId": 2, "adversaryLevel": 3, "outcome": "Victory", "score": 38
}'
```

### Data model

`games` holds one row per play (date, player count, adversary and level, scenario, outcome,
score, notes). `game_spirits` links each game to the spirits played, kept separate from
player count because one player can run two spirits. `spirits`, `adversaries` and
`scenarios` are reference tables tagged with their `expansions`.

## Design choices that set up later steps

- **Events:** saving a game raises a `GameLogged` event through `IGameEventPublisher`.
  Right now it only logs; step 2 swaps in a Kafka producer without touching the endpoint.
- **Stats:** `/api/stats` goes through `IStatsService`, computed in SQL today. Step 2 moves
  this into a separate stats service that consumes the Kafka events.
- **Kubernetes-ready:** one stateless container listening on 8080, configured only by
  environment variables, running as a non-root user, with health and readiness endpoints.
- **Lightweight:** the API idles around 40 MB and MySQL is capped with a 128 MB buffer pool.

## Roadmap

1. ✅ .NET API, MySQL schema, web UI, Docker Compose
2. Kafka (`games.logged` topic), a separate stats service, Playwright end-to-end tests
3. Deploy to k3s on Proxmox through GitHub Actions (self-hosted runner) and Argo CD,
   exposed with a Cloudflare Tunnel
4. A "How it's built" page and a demo write-up

---

Fan-made and not affiliated with Greater Than Games. *Spirit Island* is their trademark.
