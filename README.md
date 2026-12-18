# Project Photon

An Android multiplayer sci-fi camera-based AR shooting game built with **Unity 6 LTS**, **URP**, **AR Foundation 6.x**, **Google ARCore**, **Photon Fusion 2**, **FastAPI**, **PostgreSQL**, **Firebase Authentication**, and **Blender**.

## Repository Layout

- `docs/` — Architecture specification, phased implementation plan, and Unity 6 LTS setup guide:
  - [Architecture](docs/ARCHITECTURE.md)
  - [Implementation Plan](docs/IMPLEMENTATION_PLAN.md)
  - [Unity Setup Guide](docs/UNITY_SETUP.md)
  - [Security, Anti-Cheat & Arena Safety](docs/SECURITY_AND_ANTICHEAT.md)
  - [Release Checklist & Known Limitations](docs/RELEASE_CHECKLIST.md)
  - [Automated Test Report](docs/test-reports/AUTOMATED_TEST_REPORT.md)
- `unity-client/` — Unity 6 LTS Android AR client (Milestone 1+)
- `backend/` — FastAPI + PostgreSQL + Firebase Auth backend service (Milestone 5)
- `blender/` — 3D sci-fi weapon, reticle, and arena marker assets (Milestone 6)

## Current Status

- **Milestone 0 (Project Foundation, Documentation & Plan):** Complete
- **Milestone 1 (Unity Foundation and Live Camera):** Implemented; Unity Editor & Android ARCore device acceptance pending.
- **Milestone 2 (Advanced Hybrid AR Tracking):** Implemented; Unity Editor & multi-phone ARCore device acceptance pending.
- **Milestone 3 (Multiplayer Networking — Photon Fusion 2 Client-Server):** Implemented; Photon Fusion 2 SDK import (`PHOTON_FUSION_2`), dedicated server builds, and 2-phone acceptance tests pending.
- **Milestone 4 (Shooting and Combat Engine — Virtual Laser-Tag):** Implemented (`ProjectPhoton.Core.Combat`, `ProjectPhoton.Combat`, `WeaponConfiguration`, `Milestone4CombatSetup`, and EditMode/PlayMode tests); Unity Editor & multi-device acceptance tests pending.
- **Milestone 5 (FastAPI Backend and PostgreSQL):** Implemented (`backend/`); `pytest` (**10/10 passed**, 89% coverage) and Alembic migrations (`0001`–`0003`) verified locally on SQLite. Live PostgreSQL Docker Compose & real Firebase service-account verification pending.
- **Milestone 6 (Sci-Fi Visual System & Pooled VFX):** Implemented (`Shaders/`, `ProjectPhoton.VFX`, `ProjectPhoton.UI` 16 screens/indicators, `PhotonVisualTheme`, `Milestone6VisualSetup`, `Milestone6VisualCoreTests`); Unity Editor visual assembly & Android outdoor/FPS verification pending.
- **Milestone 7 (Game Modes and Player Progression):** Implemented (`Scripts/Core/Modes/`, `Scripts/Modes/`, `GameModeConfiguration.cs`, `backend/app/services/progression.py`, Alembic `0002_game_modes_and_progression.py`, `GET /api/v1/profiles/me/progression`); Core tests and backend `pytest` passing.
- **Milestone 8 (Security and Anti-Cheat):** Implemented (`Scripts/Core/Security/`, `Scripts/Security/`, `SecurityPolicyAsset.cs`, `backend/app/api/v1/security.py`, Alembic `0003_security_audit_and_review.py`, [SECURITY_AND_ANTICHEAT.md](docs/SECURITY_AND_ANTICHEAT.md)); Core tests and backend `pytest` passing.
- **Milestone 9 (Integration, Optimization and Release):** **Partially complete — NOT production-ready.** Added `ProjectPhoton.Performance`, `Milestone9BuildPipeline.cs`, `backend/docker-compose.prod.yml`, stress/E2E tests, and release/test reports. Roslyn C# Core tests (**59/59 passed**) and backend `pytest` (**10/10 passed**, 89% coverage) verified; compiled Android/Server binaries, Photon Fusion 2 SDK integration, live PostgreSQL/Firebase deployment, and physical ARCore multi-device tests remain pending.
