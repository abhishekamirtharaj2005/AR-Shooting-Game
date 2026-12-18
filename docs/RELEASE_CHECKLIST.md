# Project Photon — Installation, Build & Release Checklist

> **RELEASE GATE STATUS: NOT PRODUCTION-READY.**  
> Core C# logic (59/59 tests) and FastAPI backend logic (10/10 tests, SQLite migrations `0001`–`0003`, 89% coverage) are verified locally. Production readiness requires completing the Unity 6 LTS build, Photon Fusion 2 integration, live PostgreSQL/Firebase deployment, and multi-device physical Android ARCore acceptance tests listed below.

---

## 1. Completed vs. Pending Deliverables

| Deliverable | Status | Location / Notes |
|---|---|---|
| Architecture documentation | **Completed** | [ARCHITECTURE.md](ARCHITECTURE.md), [SECURITY_AND_ANTICHEAT.md](SECURITY_AND_ANTICHEAT.md), [MULTIPLAYER_SETUP.md](MULTIPLAYER_SETUP.md) |
| Database migrations (`0001`–`0003`) | **Completed (SQLite verified)** | `backend/alembic/versions/` — live PostgreSQL run pending |
| Backend deployment configs | **Completed (files ready)** | `backend/Dockerfile`, `backend/docker-compose.yml`, `backend/docker-compose.prod.yml`, `backend/.env.example` |
| Automated test reports | **Completed (Core + Backend)** | [AUTOMATED_TEST_REPORT.md](test-reports/AUTOMATED_TEST_REPORT.md), [csharp-core-tests.txt](test-reports/csharp-core-tests.txt), [backend-junit.xml](test-reports/backend-junit.xml) |
| Unity Android/Server build automation | **Scripted (unexecuted)** | `unity-client/Assets/ProjectPhoton/Editor/Milestone9BuildPipeline.cs` |
| Android Debug APK binary | **Pending external tool** | Requires Unity 6 LTS + Android Build Support / SDK / NDK |
| Android Release APK binary | **Pending external tool** | Requires Unity 6 LTS + release keystore env vars |
| Dedicated Linux Server binary | **Pending external tool** | Requires Unity 6 LTS + Linux Dedicated Server Build Support + Photon Fusion 2 SDK |
| Multi-device ARCore field test report | **Pending hardware** | Requires 2+ physical ARCore-compatible Android phones |

---

## 2. Installation & Build Instructions

### A. Backend Production Deployment (Docker Compose)
1. Copy `backend/.env.example` to `backend/.env` (never commit `.env`) and populate strong values for:
   `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `DATABASE_URL`, `FIREBASE_PROJECT_ID`, `FIREBASE_CREDENTIALS_HOST_PATH`, `DEDICATED_SERVER_API_KEY`, `CORS_ALLOWED_ORIGINS`.
2. Start PostgreSQL + FastAPI (runs `alembic upgrade head` automatically):
   ```bash
   cd backend
   docker compose -f docker-compose.prod.yml up -d --build
   ```
3. Configure TLS termination at a reverse proxy forwarding HTTPS to `127.0.0.1:8000` (PostgreSQL port `5432` stays private on `photon_internal`).
4. Verify health: `curl https://<your-api-host>/api/v1/health`.
5. Promote trusted admin reviewers directly in PostgreSQL: `UPDATE users SET is_admin = TRUE WHERE firebase_uid = '<uid>';`.

### B. Unity 6 LTS Builds (Android Debug, Release & Dedicated Server)
Prerequisites: **Unity `6000.0.23f1` (or compatible 6.0 LTS)** with **Android Build Support (SDK/NDK/OpenJDK)** and **Linux Build Support (Dedicated Server)** + imported **Photon Fusion 2 SDK** (`PHOTON_FUSION_2` scripting define).

1. Run setup helpers once inside Unity Editor (`Project Photon` menu):
   - Milestone 1–6 scene, URP, ARCore, tracking, networking, combat, and visual setup assets.
   - Create `Resources/DefaultGameModeConfiguration.asset` and `Resources/DefaultSecurityPolicy.asset`.
2. **Android Debug APK:** `Project Photon -> Build -> Android Debug APK` (outputs `Builds/Android/ProjectPhoton-debug.apk`).
3. **Android Release APK:** Set env vars `PHOTON_KEYSTORE_PATH`, `PHOTON_KEYSTORE_PASS`, `PHOTON_KEY_ALIAS`, `PHOTON_KEY_PASS`, then run `Project Photon -> Build -> Android Release APK` (outputs `Builds/Android/ProjectPhoton-release.apk`).
4. **Dedicated Linux Server:** `Project Photon -> Build -> Dedicated Linux Server` (outputs `Builds/Server/ProjectPhotonServer.x86_64`).
5. **Install Debug APK on Android test device:** `adb install -r Builds/Android/ProjectPhoton-debug.apk`.

---

## 3. Known Limitations
1. **No compiled binaries produced in this environment:** Unity 6 LTS, Android SDK/`adb`, Photon Fusion 2 SDK, and Linux Dedicated Server module are not installed here.
2. **No live PostgreSQL or Firebase verification yet:** Backend tests ran against SQLite with `FakeFirebaseVerifier`. Live psycopg3/PostgreSQL constraints, Docker runtime, and real Firebase ID token revocation checks remain pending.
3. **Single-process in-memory backend rate limiter:** `SlidingWindowRateLimiter` protects one process; multi-worker production deployments (`--workers 2`) should front with Redis or reverse-proxy rate limiting for strict global enforcement.
4. **Android thermal API hook:** `PerformanceGovernor.ReportThermalStatus(...)` provides the runtime hook, but binding to Android's native `PowerManager.addThermalStatusListener` requires a small Java/AAR plugin or Unity Adaptive Performance package.
5. **Fusion 2 adapter compile guard:** `FusionNetworkManager.cs` is guarded behind `#if PHOTON_FUSION_2` and has not been compiled against the live Fusion 2 asset package.
6. **Blender 3D assets pending:** Placeholder/procedural sci-fi UI, shaders, and line/particle VFX exist, while dedicated Blender weapon/reticle/marker meshes (`blender/`) have not been authored.

---

## 4. Controlled Field-Testing Release Checklist

- [x] Pure-C# Core tests (M1–M4, M6–M9): **59/59 passed**, zero warnings (`/warnaserror`).
- [x] Backend `pytest` + SQLite Alembic `0001`–`0003`: **10/10 passed**, **89% coverage**.
- [x] Hardened production Compose file, release signing via env vars, zero secrets committed.
- [ ] Run `docker compose -f docker-compose.prod.yml up` against PostgreSQL 16 + real Firebase Admin credentials.
- [ ] Import Photon Fusion 2 SDK and resolve any compile differences under `PHOTON_FUSION_2`.
- [ ] Run all Unity EditMode & PlayMode tests inside Unity 6 LTS.
- [ ] Build & install Debug APK, Release APK, and Dedicated Linux Server binary.
- [ ] Profile 15-minute outdoor match across ≥2 ARCore Android tiers (target 30–60 FPS, memory flat, battery drain & skin temp logged).
- [ ] Verify packet loss (10–20%), 150–250 ms latency, mid-match disconnect/rejoin, server restart, and 4/8/16 player scaling on real Wi-Fi and cellular networks.
- [ ] Verify unauthorized joins, forged damage packets, duplicate shots, manipulated timestamps, and AR tracking-loss combat pauses on physical devices.
- [ ] Verify unsupported Android device fallback UI displays cleanly with zero crash.
- [ ] Add Redis/ingress-level rate limiting if scaling backend beyond a single API replica.
