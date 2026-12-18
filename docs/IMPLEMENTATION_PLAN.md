# Project Photon — Phased Implementation Plan

Each milestone must pass its acceptance tests (automated unit/integration tests + documented manual verification) before starting the next milestone.

---

## Milestone 0: Project Foundation, Documentation & Plan (Complete)
**Goal:** Establish repository structure, `.gitignore`, system architecture, phased implementation plan, and Unity 6 LTS setup guide.
- **Deliverables:**
  - Git repository initialized with security-conscious `.gitignore`
  - `docs/ARCHITECTURE.md`
  - `docs/IMPLEMENTATION_PLAN.md`
  - `docs/UNITY_SETUP.md`
  - `README.md`

---

## Milestone 1: Unity Foundation and Live Camera (In Progress — Device Acceptance Pending)
**Goal:** Configure the Unity 6 LTS Android/URP/ARCore foundation, modular C# architecture, rear camera lifecycle & permissions, responsive sci-fi HUD, and 5 core scenes without multiplayer or actual damage.
- **Deliverables:**
  - `unity-client/Packages/manifest.json` & `ProjectSettings/ProjectVersion.txt`
  - Modular assemblies (`ProjectPhoton.Core`, `ProjectPhoton.Config`, `ProjectPhoton.Camera`, `ProjectPhoton.Input`, `ProjectPhoton.UI`, `ProjectPhoton.Game`, `ProjectPhoton.Editor`, `ProjectPhoton.Tests.*`)
  - Initial scripts: `CameraManager.cs`, `CameraPermissionManager.cs`, `GameManager.cs`, `HUDManager.cs`, `InputManager.cs`, `GameSettings.cs`, `SceneLoader.cs`
  - `Milestone1ProjectSetup.cs` Editor generator for Android/URP/ARCore settings and 5 scenes (`Bootstrap`, `MainMenu`, `ArenaCalibration`, `Gameplay`, `Results`)
  - EditMode unit tests and PlayMode integration tests
- **Acceptance Criteria:**
  - Application launches on Android.
  - Camera permission is requested correctly (and denied states handled gracefully).
  - Rear camera displays correctly behind the UI.
  - Crosshair remains centered.
  - Fire and reload controls respond.
  - HUD scales correctly across different screen sizes.
  - Camera resumes correctly after application backgrounding.

---

## Milestone 2: Advanced Hybrid AR Tracking (In Progress — Device Acceptance Pending)
**Goal:** Implement ARCore 6DoF + fixed visual marker alignment + IMU sensor fusion, shared Arena coordinate system, localization confidence/degradation monitoring, recalibration, debug UI, optional UWB interface, and combat lockout when tracking is unreliable.
- **Deliverables:**
  - Pure-C# tracking core (`ProjectPhoton.Core.Tracking`: validated rigid SE(3) math, `ArenaCoordinateCore`, `MarkerPoseEstimatorCore`, `CalibrationSampleAccumulator`, `PoseFilterCore`, `TrackingConfidenceCore`, `IUwbRangingProvider`)
  - `TrackingSettings.cs` configurable marker definitions (unique IDs) and tracking quality policy
  - All 9 tracking scripts (`ARTrackingManager.cs`, `ArenaCoordinateSystem.cs`, `MarkerTrackingManager.cs`, `MarkerPoseEstimator.cs`, `PoseFusionManager.cs`, `SensorManager.cs`, `TrackingConfidenceManager.cs`, `ArenaCalibrationManager.cs`, `TrackingDebugUI.cs`)
  - `Milestone2TrackingSetup.cs` Editor integration helper
  - EditMode & PlayMode tests verifying multi-phone shared coordinates, pose changes, outlier rejection, loss/low-light detection, recalibration, and combat lockout
- **Acceptance Criteria:**
  - Two phones recognize the same arena markers and produce positions in a shared coordinate system.
  - Moving a phone changes its reported pose.
  - Repeated calibration produces consistent results.
  - Tracking loss is detected.
  - Recalibration restores tracking.
  - Invalid tracking prevents combat.

---

## Milestone 3: Multiplayer Networking (Photon Fusion 2 Client-Server) (In Progress — SDK & Device Acceptance Pending)
**Goal:** Implement Fusion 2 Client-Server multiplayer with local Wi-Fi dedicated server and cloud-hosted internet dedicated server support, private room codes, authenticated handshakes, 15–20 Hz arena-space pose sync with interpolation, immediate combat events, and duplicate-free reconnection.
- **Deliverables:**
  - Pure-C# networking core (`ProjectPhoton.Core.Networking`: `ServerPlayerRegistry`, `RemotePoseInterpolator`, `PoseRateLimiter`, `ConnectionQualityCore`, `RoomCodeGenerator`, `ConnectionHandshakePayload`)
  - `NetworkConfiguration.cs` (independent `LocalWifiProfile` & `InternetProfile`; `MaxPlayers` 2–4, expandable to 8 and 16)
  - All 9 networking runtime scripts (`NetworkManager.cs`, `FusionNetworkManager.cs`, `NetworkSessionManager.cs`, `MatchmakingManager.cs`, `PlayerNetworkController.cs`, `NetworkPlayerState.cs`, `NetworkPoseSync.cs`, `NetworkEventManager.cs`, `ConnectionQualityMonitor.cs`)
  - `Milestone3NetworkSetup.cs` Editor helper & [MULTIPLAYER_SETUP.md](MULTIPLAYER_SETUP.md)
  - EditMode & PlayMode tests verifying opponent discovery, pose sync/interpolation, disconnect/rejoin deduplication, and independent Local/Internet configs

---

## Milestone 4: Shooting and Combat Engine (In Progress — Device Acceptance Pending)
**Goal:** Implement the complete virtual laser-tag shooting engine with camera-centered aiming, configurable weapons, ammo/reload/cooldown, hit detection, shields, health, elimination, respawn, lag compensation, LOS cover checks, and strictly server-authoritative damage calculation.
- **Deliverables:**
  - Pure-C# combat core (`ProjectPhoton.Core.Combat`: `AuthoritativeCombatEngine`, `HitDetectionCore`, `PoseHistoryBuffer`, `HealthShieldCore`, `ReloadAndAmmoCore`)
  - `WeaponConfiguration.cs` (configurable weapons, hitbox geometry, `CombatPolicy`)
  - All 11 runtime combat scripts (`WeaponManager.cs`, `ShootingController.cs`, `ShotRequest.cs`, `HitDetectionSystem.cs`, `HitboxManager.cs`, `DamageManager.cs`, `HealthManager.cs`, `ShieldManager.cs`, `ReloadManager.cs`, `RespawnManager.cs`, `CombatEventManager.cs`)
  - `Milestone4CombatSetup.cs` Editor tool & EditMode/PlayMode tests

---

## Milestone 5: FastAPI Backend and PostgreSQL (Implemented — Local `pytest` & Migrations Passed; Live PostgreSQL Container Pending)
**Goal:** Build the authoritative backend service for authentication, player profiles, arenas/markers, weapon configs, match records/participants/discrete events, history, leaderboards, and achievements.
- **Deliverables:**
  - `backend/` FastAPI application under `/api/v1` with modular routers (`health`, `auth`, `profiles`, `arenas`, `weapons`, `matches`, `leaderboards`, `achievements`)
  - SQLAlchemy 2 models + Alembic migration (`0001_initial_schema.py`) for all 10 tables (`users`, `player_profiles`, `arenas`, `arena_markers`, `weapons`, `matches`, `match_participants`, `match_events`, `achievements`, `player_achievements`)
  - Server-side Firebase ID token verification, `X-Server-API-Key` authoritative server-only match event/finalization protection, rate limiting, structured JSON logging with secret redaction
  - `requirements.txt`, `Dockerfile`, `docker-compose.yml`, `.env.example`, `backend/README.md`, and `pytest` suite
- **Acceptance Criteria:**
  - Database initializes and Alembic migrations run (`upgrade head` & `downgrade base` verified in `pytest` on SQLite).
  - User registration, token verification, profile creation, match history, and unauthorized rejection verified (`7/7` tests passed, `87%` coverage).
  - Live PostgreSQL Docker container execution pending Docker Desktop startup.

---

## Milestone 6: Project Photon Sci-Fi Visual System (Implemented — Unity Visual & Device Acceptance Pending)
**Goal:** Build the dark futuristic electric-cyan/neon-blue/violet/combat-red interface across all 16 screens/indicators, mobile-friendly custom URP shaders, object-pooled VFX (lasers, muzzle flash, impact bursts, shield ripples), procedural weapon animation, spatial target indicators, and outdoor readability/accessibility settings.
- **Deliverables:**
  - Pure-C# visual core (`VisualSystemCore.cs`: `PhotonColorPalette`, `AccessibilitySettingsData`, `KillFeedBuffer`, `SpatialIndicatorMath`, `ScoreboardSorter`, `GenericObjectPool<T>`)
  - Mobile-friendly URP HLSL shaders (`PhotonLaserBeam.shader`, `PhotonHologramPanel.shader`, `PhotonImpactGlow.shader`) — zero expensive post-processing
  - `PhotonVisualTheme.cs`, `ProjectPhoton.VFX` (`VfxManager`, `LaserBeamVfx`, `MuzzleFlashVfx`, `ImpactParticleVfx`, `ShieldEffectVfx`, `HolographicTransition`, `WeaponAnimationController`)
  - All 16 UI screens & HUD indicators (`SplashAndMenuUI.cs`, `ProfileAndLobbyUI.cs`, `CombatHudIndicatorsUI.cs`, `MatchOverlayScreensUI.cs`, `SpatialTargetIndicatorUI.cs`, `PhotonAccessibilitySettings.cs`, `HUDManager.cs`)
  - `Milestone6VisualSetup.cs` Editor tool & `Milestone6VisualCoreTests.cs`

---

## Milestone 7: Game Modes and Player Progression (Implemented — Core & Backend Tests Passed; Unity/Live DB Pending)
**Goal:** Implement 4 modular multiplayer game modes (`FreeForAll`, `TeamDeathmatch`, `CaptureTheZone`, `Survival`), server-controlled match lifecycle/timers/scoring/victory rules, persistent match history, and trusted backend progression (XP, levels, achievements, weapon unlocks, player statistics, leaderboard).
- **Deliverables:**
  - Pure-C# modes & progression core (`Scripts/Core/Modes/`: `GameModeTypes.cs`, `GameModeRules.cs`, `MatchControllerCore.cs`) using `IGameModeRule` + `GameModeFactory` so new modes require zero combat/networking rewrites
  - Unity config & runtime (`GameModeConfiguration.cs`, `ProjectPhoton.Modes.asmdef`, `MatchModeManager.cs`, `ZoneController.cs`, read-only `PlayerProgressionClient.cs`)
  - Backend progression service (`app/services/progression.py`), Alembic migration (`0002_game_modes_and_progression.py`), updated models/schemas/seed (`player_profiles.level`, `weapons.unlock_level`, `matches.game_mode/duration_seconds/target_score`, `match_participants.score/zone_captures`, `ZONE_MASTER` achievement), and `GET /api/v1/profiles/me/progression`
  - Unit & integration tests (`Milestone7ModesCoreTests.cs` + `test_game_modes_progression_weapon_unlocks_and_anti_tamper` in `backend/tests/test_api.py`)
- **Acceptance Criteria:**
  - All 4 modes start, enforce timers, track scores/K-D/zones/lives, and enforce victory conditions (Core tests passed).
  - Match statistics, XP, levels, weapon unlock gates, and achievements persist via authoritative backend finalization (`pytest` `8/8` passed, `88%` coverage, Alembic `0001` → `0002` → `base` verified on SQLite).
  - Players cannot award themselves arbitrary XP, levels, scores, or match outcomes (rejected by `X-Server-API-Key` authority + read-only client cache).
  - Live PostgreSQL Docker container, Unity 6 LTS PlayMode/Fusion sync, and multi-device Android acceptance pending external tooling/hardware.

---

## Milestone 8: Security and Anti-Cheat (Implemented — Core & Backend Tests Passed; Unity/Live DB Pending)
**Goal:** Implement layered security across combat validation, authenticated sessions, replay/rate-limit/disconnect-abuse guards, confidence-aware tracking anomaly detection, arena physical safety boundaries/emergency stop, restricted-match access control, persistent `security_events` audit logging, and human admin review workflows.
- **Deliverables:**
  - Pure-C# security core (`Scripts/Core/Security/`: `SecurityTypes.cs`, `SecurityAuditLog.cs`, `MovementAnomalyDetector.cs`, `ReplayAndRateLimitGuard.cs`, `ArenaSafetyController.cs`, `SecureCombatGateway.cs`)
  - Unity config & runtime (`SecurityPolicyAsset.cs`, `ProjectPhoton.Security.asmdef`, `SecurityManager.cs`, `ArenaSafetyOverlayUI.cs`)
  - Backend audit & review (`app/db/models.py` `SecurityEvent` & `Match.is_restricted`, Alembic `0003_security_audit_and_review.py`, `app/api/v1/security.py`, `require_admin_user`, restricted join hardening in `matches.py`)
  - [SECURITY_AND_ANTICHEAT.md](SECURITY_AND_ANTICHEAT.md) documenting false-positive risks & human admin review (no auto-bans on noisy AR samples)
  - Unit & integration tests (`Milestone8SecurityCoreTests.cs` + `test_restricted_match_security_audit_and_admin_review`)
- **Acceptance Criteria:**
  - Forged damage values, invalid fire rates, duplicate/replayed shots, unauthorized match members, and invalid timestamps are rejected and logged (`52/52` Roslyn C# Core tests passed).
  - Restricted match unauthorized joins rejected & logged; raw pose streams blocked; admin review workflow persists (`9/9` backend `pytest` passed, `89%` coverage, Alembic `0001`–`0003` verified on SQLite).
  - Live PostgreSQL container, Unity 6 LTS UI/PlayMode wiring, and physical ARCore multi-device verification pending external tooling/hardware.

---

## Milestone 9: Integration, Optimization and Release (Partially Complete — External Builds & Hardware Pending)
**Goal:** Prepare Project Photon for controlled real-world Android testing with mobile optimization, thermal/battery governance, unsupported-device handling, reproducible Unity/Server build scripts, production backend deployment config, stress/E2E tests, test reports, architecture refresh, and an honest release checklist.
- **Deliverables:**
  - Pure-C# optimization/compatibility/network-sim core (`Scripts/Core/Performance/PerformanceCore.cs`)
  - Unity runtime (`ProjectPhoton.Performance`: `DeviceCompatibilityManager`, `PerformanceGovernor`, `UnsupportedDevicePanelUI`)
  - Unity build pipeline (`Editor/Milestone9BuildPipeline.cs` — Android Debug/Release APK & Dedicated Linux Server, env-var signing)
  - Hardened backend deployment (`backend/docker-compose.prod.yml`)
  - Automated stress & E2E suites (`Milestone9IntegrationAndPerfTests.cs`, `test_security_suite_invalid_auth_tampered_payloads_and_simultaneous_joins`)
  - Updated [ARCHITECTURE.md](ARCHITECTURE.md), [AUTOMATED_TEST_REPORT.md](test-reports/AUTOMATED_TEST_REPORT.md), and [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)
- **Status:** NOT production-ready until Unity 6 LTS builds, Fusion 2 integration, live PostgreSQL/Firebase deployment, and multi-device physical ARCore tests pass.
