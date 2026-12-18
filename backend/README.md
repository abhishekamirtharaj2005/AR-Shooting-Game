# Project Photon — FastAPI + PostgreSQL Backend

Authoritative REST backend for authentication, player profiles, arenas & markers, weapon presets, discrete match events, final match summaries, leaderboards, and achievements.

**Important:** High-frequency player tracking/pose telemetry **never** touches PostgreSQL. It flows solely over Photon Fusion 2 during live matches.

## API Prefix & OpenAPI Docs

- Base URL prefix: `/api/v1`
- Interactive Swagger UI (when `ENABLE_DOCS=true`): `/docs`
- OpenAPI JSON schema: `/api/v1/openapi.json`

### Key Endpoints

| Method | Path | Auth | Purpose |
|---|---|---|---|
| `GET` | `/api/v1/health` | Public | Liveness + DB check |
| `POST` | `/api/v1/auth/register` | Firebase Bearer | Register user + create profile |
| `POST` | `/api/v1/auth/login` | Firebase Bearer | Verify token + update login timestamp |
| `GET` | `/api/v1/auth/me` | Firebase Bearer | Current user & profile |
| `GET/PATCH` | `/api/v1/profiles/me` | Firebase Bearer | View / update profile & username |
| `GET` | `/api/v1/profiles/{username}` | Firebase Bearer | Lookup public profile |
| `GET/POST` | `/api/v1/arenas` | Firebase Bearer | List visible arenas / create arena |
| `GET` | `/api/v1/arenas/{arena_id}` | Firebase Bearer | Get arena (private arenas owner-only) |
| `POST` | `/api/v1/arenas/{arena_id}/markers` | Owner/Admin | Register fixed marker pose |
| `GET` | `/api/v1/weapons` | Firebase Bearer | List active weapon configs |
| `POST` | `/api/v1/matches` | Firebase Bearer | Create waiting match |
| `GET` | `/api/v1/matches/history/me` | Firebase Bearer | Current player's match history |
| `POST` | `/api/v1/matches/{id}/participants` | Firebase Bearer | Join waiting match |
| `POST` | `/api/v1/matches/{id}/events` | `X-Server-API-Key` | Dedicated server discrete events only |
| `POST` | `/api/v1/matches/{id}/finalize` | `X-Server-API-Key` | Dedicated server authoritative results |
| `GET` | `/api/v1/leaderboards` | Firebase Bearer | Ranked player leaderboard |
| `GET` | `/api/v1/achievements` / `/me` | Firebase Bearer | Achievements catalog & unlocked |

## Running Locally with Docker Compose

1. Copy `.env.example` to `.env` and set strong `POSTGRES_PASSWORD`, `FIREBASE_CREDENTIALS_PATH`, and `DEDICATED_SERVER_API_KEY`.
2. Start PostgreSQL + API (automatically executes `alembic upgrade head`):
   ```bash
   docker compose up --build
   ```

## Running Tests Locally (Python 3.13)

```bash
py -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
pytest -v
```
