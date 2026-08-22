# Spirit Island Tracker

A small web app for tracking my [Spirit Island](https://greaterthangames.com/spirit-island) games — which spirits I've played, which adversaries I've beaten, at what difficulty, and how the stats break down over time.

This project doubles as a hands-on demonstration of a full development pipeline: automated testing (unit, integration, and Selenium end-to-end), a Dockerized build, a CI pipeline in GitHub Actions, and a deployment to a local Kubernetes cluster.

## Status

Planning complete, build starting. See the phased roadmap below.

## Planned stack

- **Backend:** Python + FastAPI
- **Data:** SQLAlchemy + SQLite
- **Frontend:** Jinja2 server-rendered templates
- **Tests:** pytest (unit/integration) + Selenium (E2E, headless Chrome)
- **Containerization:** Docker
- **CI/CD:** GitHub Actions
- **Orchestration:** Kubernetes (kind or minikube, local)

## Scope (V1)

- Log a game: date, spirit(s), adversary, adversary level (0–6), scenario (optional), player count, win/loss, notes.
- View game history as a list/table.
- Basic stats: win rate overall, by spirit, by adversary level, most-played spirits.
- Full automated test suite: unit, API/integration, and Selenium E2E.
- Containerized with Docker, built and tested via GitHub Actions CI.
- Deployed to a local Kubernetes cluster, with the E2E suite able to run against that deployment.

Out of scope for V1: accounts/auth, mobile app, a polished design system, Postgres/Helm/ingress/cloud deployment (all candidate stretch goals after V1 ships).

## Roadmap

0. **Setup** — repo, project skeleton, README. *(you are here)*
1. **Core backend** — SQLAlchemy model, Pydantic schemas, FastAPI CRUD + stats endpoints, pytest unit tests.
2. **Web UI** — Jinja2 pages: log-a-game form, game history table, stats page.
3. **Full test suite** — API integration tests, Selenium E2E suite.
4. **Containerize + CI** — Dockerfile, GitHub Actions workflow (lint, test, build).
5. **Kubernetes** — Deployment/Service manifests on kind/minikube, E2E suite re-pointed at the cluster.
6. **Polish & packaging** — final README, screenshots, CI badge, license.

## Running locally

Not yet runnable — backend build starts in Phase 1.

## License

TBD.
