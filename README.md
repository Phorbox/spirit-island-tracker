# Spirit Island Tracker

A small web app for logging plays of the board game *Spirit Island* and seeing how you do:
win rate by spirit, by adversary and level, and by player count.

It is also a portfolio project. The app is deliberately simple so the interesting part is
how it's built and run: .NET, MySQL, Docker, Kafka, Playwright, GitHub Actions, Kubernetes
(k3s) and Argo CD on a home Proxmox server, and Terraform for AKS and EKS.

**Live:** <https://spirit.phorbox.dev>. The [scaling demo](https://spirit.phorbox.dev/demo)
runs a load test against the cluster and shows the autoscaler adding and removing API
replicas in real time, with a "how it's built" tour underneath. The
[Bot lab](https://spirit.phorbox.dev/bots) shows bots playing Spirit Island and whether
training is improving them.

![Screenshot](docs/screenshot.png)

## Run it locally

You need Docker with Compose v2.

```bash
cp .env.example .env        # then change the passwords in .env
docker compose up --build
```

Open <http://localhost:8080>. The first start takes a minute while MySQL creates the
schema, loads the spirits, adversaries and scenarios, and Kafka creates its topic.

The stack is MySQL, a single Kafka broker, the API and the stats service. Together they
use roughly 700 MB of RAM at idle.

> **Upgrading from step 1?** The database init scripts only run on an empty volume, so run
> `docker compose down -v` once to start fresh (this deletes logged games).

To stop: `docker compose down`. Your games are kept in the `mysql-data` volume;
`docker compose down -v` wipes them.

### Run the .NET services outside Docker

With the .NET 10 SDK installed and the infrastructure running from Compose
(`docker compose up -d mysql kafka kafka-init`):

```bash
dotnet run --project src/SpiritTracker.Api     # http://localhost:8080 (UI + API)
dotnet run --project src/SpiritTracker.Stats   # http://localhost:8081
```

Kafka is reachable from the host on `localhost:29092`. The `appsettings.json` files use the
`.env.example` passwords; override with `ConnectionStrings__TrackerDb` /
`ConnectionStrings__StatsDb` if yours differ.

### Tests

```bash
dotnet test                                   # unit tests

docker compose up -d --build                  # end-to-end: needs the stack running
cd e2e && npm ci && npx playwright install chromium && npx playwright test
```

Set `BASE_URL` to run the Playwright suite against another deployment. GitHub Actions
(`.github/workflows/ci.yml`) runs both on every pull request: unit tests, then the whole
stack in Docker Compose with Playwright against it.

## Architecture

```mermaid
flowchart LR
    UI[Web UI] -->|REST| API[API<br/>.NET 10]
    API -->|games + outbox<br/>one transaction| DB1[(MySQL<br/>spirit_tracker)]
    API -. OutboxRelay .-> K{{Kafka<br/>games.events}}
    K --> S[Stats service<br/>.NET 10]
    S --> DB2[(MySQL<br/>spirit_stats)]
    API -->|GET /stats| S
```

- **Writes** go to the API. Saving or deleting a game also writes a `GameLogged` /
  `GameDeleted` event to an **outbox table in the same transaction**, so a game is never
  saved without its event, even if Kafka is down.
- **OutboxRelay** (a background service in the API) publishes outbox rows to the
  `games.events` topic, keyed by game id so each game's events stay in order. Rows are
  claimed with `FOR UPDATE SKIP LOCKED`, so several API replicas can relay safely.
- **The stats service** consumes the topic and keeps its own copy of the data in its own
  database (`spirit_stats`). Applying an event is an upsert or delete by game id, so
  duplicates are harmless. It commits Kafka offsets only after an event is applied.
- **Stats are eventually consistent**: they trail a save by well under a second. The topic
  keeps events forever, so the stats service can rebuild from scratch by replaying it.

### Bot lab

```mermaid
flowchart LR
    R[Headless runners] -->|POST /api/bots/runs| API[API]
    API -->|outbox| K1{{bots.events<br/>one event per game}}
    K1 -->|group bot-projection| P[Bot lab consumer<br/>in the API]
    P --> DB[(bot_runs, bot_games)]
    R -->|PUT /api/bots/live/key| API
    API --> K2{{bots.live<br/>compacted}}
    K2 -->|every replica reads all| M[In-memory Live now]
    M -->|server-sent events| B[/bots page/]
```

- **Bot runs are events, on their own topic.** An upload is validated, then written to the
  outbox as one `BotGameRecorded` event per game (a run can hold up to 2,000 games, too big
  for one Kafka message), and the API answers `202 Accepted` with a run key. The stats
  service never reads `bots.events`, so bot games can't reach player stats.
- **Each event carries its run**, so events can arrive in any order (several replicas relay
  the outbox at once). The consumer upserts the run by key and inserts the game once per
  (run, index): redelivered or replayed events change nothing. `GET /api/bots/runs/key/{runKey}`
  finds a run once its games have arrived.
- **Live now is a compacted topic** keyed by run: Kafka keeps only each run's latest report,
  and deletes reports older than a day. Every API replica reads the whole topic into memory
  on start (its own consumer group, no commits) and follows it; `GET /api/bots/live/stream`
  pushes the list to the page as server-sent events on every change. The page falls back to
  polling `GET /api/bots/live` if the stream can't be used.

```bash
# Rebuild the Bot lab's tables from the event log
docker compose stop api
docker compose exec mysql sh -c 'mysql -uroot -p"$MYSQL_ROOT_PASSWORD" spirit_tracker -e "DELETE FROM bot_runs WHERE run_key IS NOT NULL;"'
docker compose exec kafka /opt/kafka/bin/kafka-consumer-groups.sh --bootstrap-server localhost:9092 \
  --group bot-projection --reset-offsets --to-earliest --topic bots.events --execute
docker compose start api
```

Runs uploaded before the switch to events (no run key) stay as they are.

Things you can try:

```bash
docker compose stop kafka      # log a game in the UI: it saves, stats don't move yet
docker compose start kafka     # within seconds the outbox drains and the stats catch up

# Rebuild the stats from the event log
docker compose stop stats
docker compose exec mysql sh -c 'mysql -uroot -p"$MYSQL_ROOT_PASSWORD" -e "DROP DATABASE spirit_stats; CREATE DATABASE spirit_stats;"'
docker compose exec kafka /opt/kafka/bin/kafka-consumer-groups.sh --bootstrap-server localhost:9092 \
  --group stats-service --reset-offsets --to-earliest --topic games.events --execute
docker compose start stats
```

## What's in here

| Path | What it is |
|---|---|
| `src/SpiritTracker.Api/` | ASP.NET Core minimal API (.NET 10) using Dapper + MySqlConnector. Owns games, writes events to the outbox and relays them to Kafka. Also the Bot lab: bot runs go out on `bots.events` and come back into its tables, live reports on `bots.live`. Serves the web UI from `wwwroot/`. |
| `src/SpiritTracker.Stats/` | Stats service: Kafka consumer (Confluent.Kafka) that builds its own read model in MySQL and serves `GET /stats`. |
| `src/SpiritTracker.LoadGen/` | Load generator behind the `/demo` page: runs a fixed 3-minute load test against the API's internal port, and reads pods, the autoscaler, metrics and events from the Kubernetes API (read-only RBAC). |
| `src/SpiritTracker.Contracts/` | Event and stats types shared by both services. |
| `src/SpiritTracker.Api/wwwroot/` | Plain HTML/CSS/JS front end. No build step. Elements carry `data-testid` attributes for Playwright. |
| `db/init/` | API schema, reference data, outbox table, and the stats service's database and user. Runs on MySQL's first start. |
| `tests/SpiritTracker.Api.Tests/` | xUnit tests for game validation and the event format. |
| `tests/SpiritTracker.LoadGen.Tests/` | xUnit tests for the load profile, traffic stats and Kubernetes API parsing. |
| `e2e/` | Playwright end-to-end tests (TypeScript). |
| `docker-compose.yml` | MySQL 8.4, Kafka 4.4 (KRaft, one broker), a topic-setup job, the API and the stats service, with memory limits sized for a shared home server. |
| `.github/workflows/ci.yml` | CI: build, unit tests, then the full stack with Playwright. |
| `.github/workflows/deploy.yml` | After CI on `main`: push images to GHCR and bump the tags Argo CD deploys. |
| `deploy/` | Kubernetes manifests (Kustomize): a shared `base`, an overlay per target (`homelab`, `aks`, `eks`, `local`), the Argo CD Application and a secrets script. |
| `infra/` | Terraform: one provider-agnostic module that installs Argo CD and the app, plus a root module per target (AKS, EKS, or any existing cluster). See [infra/README.md](infra/README.md). |
| `db/Dockerfile`, `db/migrate.sh` | Migration image that applies `db/init` on each deploy. |

### API

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/settings` | Whether saving needs a write key |
| GET | `/api/reference` | Spirits, adversaries and scenarios, grouped by expansion |
| GET | `/api/games?limit=50` | Most recent games |
| GET | `/api/games/{id}` | One game |
| POST | `/api/games` | Log a game (validated; returns 400 with field errors; 401 without the write key when one is set) |
| DELETE | `/api/games/{id}` | Delete a game |
| GET | `/api/stats` | Summary, by spirit, by adversary and level, by player count (from the stats service) |
| GET | `/api/demo/status` | Load demo: run state, traffic, pods, autoscaler, events and a 6-minute history (from the load generator) |
| POST | `/api/demo/runs` | Start a load test (409 if one is running or just finished; 401 without the `X-Demo-Password` header when `Demo__Password` is set) |
| GET | `/api/bots/summary?runs=100` | Bot lab: totals, the latest runs (training history), how games end, by bot version, spirits and adversary |
| GET | `/api/bots/runs/{id}?games=200` | One bot run with its games and per-turn timelines |
| POST | `/api/bots/runs` | Upload a bot run (up to 2,000 games; 401 without the write key when one is set) |
| GET | `/healthz`, `/readyz` | Liveness, and readiness (checks the database) for Kubernetes probes |

Example:

```bash
curl -X POST localhost:8080/api/games -H 'Content-Type: application/json' -d '{
  "playedOn": "2026-12-15", "playerCount": 2, "spiritIds": [1, 5],
  "adversaryId": 2, "adversaryLevel": 3, "outcome": "Victory", "score": 38
}'
```

The stats service listens on 8081 with `GET /stats`, `/healthz` and `/readyz`.

### Event format

Messages on `games.events` are JSON, keyed by game id:

```json
{
  "eventId": "5d1c…", "type": "GameLogged", "occurredAt": "2026-12-17T19:12:32Z", "gameId": 7, "version": 1,
  "game": {
    "gameId": 7, "playedOn": "2026-12-15", "playerCount": 2,
    "spirits": [{ "id": 1, "name": "Lightning's Swift Strike" }, { "id": 5, "name": "Thunderspeaker" }],
    "adversary": { "id": 2, "name": "England" }, "adversaryLevel": 3, "scenario": null,
    "outcome": "Victory", "score": 38
  }
}
```

Events carry display names so consumers never need to call back into the API.

### Data model

`games` holds one row per play (date, player count, adversary and level, scenario, outcome,
score, notes). `game_spirits` links each game to the spirits played, kept separate from
player count because one player can run two spirits. `spirits`, `adversaries` and
`scenarios` are reference tables tagged with their `expansions`.

Bot games are kept apart from real plays, in `bot_runs` (one upload: a bot version and a
setup) and `bot_games` (result, turns, fear, blight, pieces left and a per-turn timeline).
They show on the [Bot lab](https://spirit.phorbox.dev/bots) page and never count towards the
real-player stats. The bots themselves run in a separate, private project.

## Deployment

The live site runs on k3s on a home Proxmox server. When CI passes on `main`, GitHub
Actions pushes images to GHCR and commits the new tags to `deploy/overlays/homelab`; Argo CD
in the cluster picks that up and deploys it. A Cloudflare Tunnel makes it public without
opening any ports. Setup and details: [docs/deploy.md](docs/deploy.md).

Each service is one stateless container listening on a single port, configured only by
environment variables, running as non-root with a read-only filesystem, with `/healthz` and
`/readyz` for probes. Schema migrations and topic creation run as Jobs on each sync.

On a public deployment, set `WriteProtection__Key`: visitors can browse but adding or
deleting games needs the key (sent as the `X-Write-Key` header; the UI asks for it once).

`Demo__Password` does the same for starting a load test on `/demo`: anyone can watch, but
the Start button asks for the password. It's meant to be shared (it goes on a resume), so
it's separate from the write key and unlocks nothing else. Terraform generates three random
words, or pass `-var demo_password=...`; read it with `terraform output demo_password`.

## Roadmap

1. ✅ .NET API, MySQL schema, web UI, Docker Compose
2. ✅ Kafka with a transactional outbox, a separate stats service, Playwright end-to-end tests, CI
3. ✅ Deploy to k3s on Proxmox: GitHub Actions publishes images, Argo CD deploys them,
   a Cloudflare Tunnel makes the site public ([docs/deploy.md](docs/deploy.md))
4. Provider-independent deployment: Terraform builds an AKS or EKS cluster (or uses an
   existing one) and installs Argo CD and the app; switching is `terraform apply` in another
   folder ([infra/README.md](infra/README.md))
5. ✅ A live scaling demo and "how it's built" page ([/demo](https://spirit.phorbox.dev/demo)): a
   HorizontalPodAutoscaler on the API, a load generator service, and a dashboard fed by the
   Kubernetes API

---

Fan-made and not affiliated with Greater Than Games. *Spirit Island* is their trademark.
