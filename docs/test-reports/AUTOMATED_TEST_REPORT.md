# Project Photon — Automated Test Report (Milestone 9)

**Date:** 2026-12-19  
**Host Environment:** Windows, Python 3.13.12 (`backend/.venv`), Roslyn `csc.exe` (VS 2022 BuildTools), .NET Runtime 9.0.21 (no .NET SDK).  
**External Tools Unavailable on Host:** Unity 6 LTS Editor, Unity Hub, Android SDK / `adb`, Photon Fusion 2 SDK, running Docker Desktop daemon, Firebase credentials, physical ARCore Android phones.

## 1. Executed & Passing Suites

### A. Pure-C# Core Unit, Stress & Integration Tests
- **Compiler:** Roslyn `csc.exe /nologo /langversion:latest /warn:4 /warnaserror`
- **Command Result:** Exit code `0`, **zero compiler warnings**
- **Test Summary:** **59 passed, 0 failed**
- **Saved Raw Log:** [csharp-core-tests.txt](csharp-core-tests.txt)
- **Coverage by Milestone:**
  - Milestone 1 (`Milestone1CoreTests`): 8/8 passed (scenes, settings clamp, camera permissions, lifecycle pause/resume/timeout, weapon display, notched safe area)
  - Milestone 2 (`Milestone2TrackingCoreTests`): 7/7 passed (two-phone shared coordinates, rigid displacement, outlier-rejecting calibration, NaN rejection, spike filtering, confidence lockout/recovery, occlusion tolerance)
  - Milestone 3 (`Milestone3NetworkingCoreTests`): 11/11 passed (join/discovery, sequence ordering, interpolation, disconnect/rejoin dedup, 4/8/16 player caps, handshake/auth, independent Local/Internet profiles, token redaction, 20 Hz rate limiter, quality grades, room codes)
  - Milestone 4 (`Milestone4CombatCoreTests`): 8/8 passed (shield-then-health, ignored client damage, dup/invalid weapon/cooldown, ammo/reload, elimination/respawn/spawn-protection, LOS/tracking/origin cheat blocks, lag-comp rewind/expiry, friendly fire/shield recharge)
  - Milestone 6 (`Milestone6VisualCoreTests`): 5/5 passed (accessibility/outdoor alpha, kill feed cap/expiry, spatial target indicator projection, scoreboard sorting, object pool double-return guard)
  - Milestone 7 (`Milestone7ModesCoreTests`): 5/5 passed (FFA, TDM, Capture The Zone contested/hold, Survival lives/last-standing, ProgressionCalculator & weapon unlock gates)
  - Milestone 8 (`Milestone8SecurityCoreTests`): 8/8 passed (forged damage rejection, invalid fire rate/dup/replay, unauthorized match member, low-confidence noise skipping & non-auto-ban escalation, timestamp/reversal anomalies, disconnect abuse cooldown, arena safety pause/stop/look-up prompt, rate limiting)
  - Milestone 9 (`Milestone9IntegrationAndPerfTests`): 7/7 passed (device compatibility/unsupported fallback, thermal/battery hysteresis governor, bandwidth budgets for 4/8/16 players, 20% packet-loss + 180 ms latency + 8 simultaneous joins stress test, server restart duplicate-free rejoin, full E2E match lifecycle M1→M9, security stress suite)

### B. Backend FastAPI + SQLAlchemy 2 + Alembic Suite
- **Runner:** `backend/.venv/Scripts/pytest.exe -v --cov=app --cov-report=term-missing --junitxml="c:/VS CODE/AR Game/docs/test-reports/backend-junit.xml"`
- **Test Summary:** **10 passed, 0 failed, 1 warning (4.29s)** — **89% statement coverage**
- **Saved JUnit XML:** [backend-junit.xml](backend-junit.xml)
- **Migration Check:** Alembic `0001_initial_schema` → `0002_game_modes_and_progression` → `0003_security_audit_and_review` → `downgrade base` verified cleanly on SQLite across all **11 tables**.
- **Warning:** Benign upstream `DeprecationWarning` in `starlette/testclient.py:40` (`anyio.abc.BlockingPortal`).

## 2. Unexecuted Suites (Pending External Tooling / Hardware)
- Unity 6 LTS compilation of `UnityEngine` / `ARFoundation` / `URP` / `TMP` / `Editor` assemblies (`Milestone1`–`Milestone9` MonoBehaviours & `Milestone9BuildPipeline`).
- Unity PlayMode tests (`Milestone1IntegrationTests`, `Milestone2TrackingIntegrationTests`, `Milestone3NetworkingIntegrationTests`, `Milestone4CombatIntegrationTests`).
- Live Photon Fusion 2 SDK compilation (`PHOTON_FUSION_2`) and dedicated Linux server binary.
- Live PostgreSQL 16 Docker Compose execution (`docker-compose.yml` & `docker-compose.prod.yml`).
- Live Firebase Admin SDK verification with a real service account.
- Physical Android ARCore device matrix testing (FPS, CPU/GPU, RAM, battery drain, temperature, outdoor legibility, real Wi-Fi/cellular packet loss).
