# Project Photon — System Architecture (Milestones 0–9)

## 1. High-Level Overview

Project Photon is an Android multiplayer sci-fi camera-based AR laser-tag shooter built on **Unity 6 LTS**, **URP**, **AR Foundation 6.x**, **Google ARCore**, **Photon Fusion 2** (Client-Server Dedicated Server topology), **FastAPI**, **PostgreSQL**, and **Firebase Authentication**.

```
+------------------------------------------------------------------------+
|                        UNITY CLIENT (Android)                          |
|  Camera (ARCore) -> Hybrid Tracking (VIO + Marker + IMU) -> HUD & VFX  |
|  ArenaSafetyOverlayUI + PerformanceGovernor + PlayerProgressionClient  |
|  Networking Abstraction (Local Wi-Fi / Internet Dedicated Server)      |
+-----------------------------------+------------------------------------+
                                    |
        Real-time UDP / Fusion 2    |    HTTPS REST (Auth, Configs, Stats)
        (15-20 Hz Arena Pose, Shot) |    (Bearer Firebase ID Token)
                                    v
+-----------------------------------+------------------------------------+
|            DEDICATED UNITY GAME SERVER (Headless Linux / LAN)          |
|  ServerPlayerRegistry (Auth, Room Code, 2-16 Cap, Rejoin Dedup)        |
|  MovementAnomalyDetector + ReplayAndRateLimitGuard + ArenaSafety       |
|  SecureCombatGateway -> AuthoritativeCombatEngine (Lag-Comp, LOS)      |
|  MatchControllerCore (FFA, TDM, CaptureTheZone, Survival)              |
+-----------------------------------+------------------------------------+
                                    |
       HTTPS REST (Discrete Events, |  X-Server-API-Key (constant-time)
       Final Results, Sec Alerts)   |  NO raw pose telemetry stored!
                                    v
+-----------------------------------+------------------------------------+
|               BACKEND (FastAPI + SQLAlchemy 2 + Alembic)               |
|  Firebase Admin SDK token verification + RateLimitMiddleware           |
|  11 PostgreSQL Tables (users, player_profiles, arenas, arena_markers,  |
|    weapons, matches, match_participants, match_events, achievements,   |
|    player_achievements, security_events)                               |
|  Admin human-review workflow (zero automatic single-sample AR bans)    |
+------------------------------------------------------------------------+
```

## 2. Unity Assembly Boundaries (`unity-client/Assets/ProjectPhoton/Scripts/`)

| Assembly | Purpose |
|---|---|
| `ProjectPhoton.Core` (`noEngineReferences: true`) | Pure-C# state machines, rigid SE(3) math, tracking fusion/confidence, networking registry/interpolation, authoritative combat engine, modular game modes/progression, security/anti-cheat/safety, and performance/compatibility/bandwidth/network-sim cores. Directly unit-tested via Roslyn and Unity EditMode. |
| `ProjectPhoton.Config` | ScriptableObjects: `GameSettings`, `TrackingSettings`, `NetworkConfiguration`, `WeaponConfiguration`, `PhotonVisualTheme`, `GameModeConfiguration`, `SecurityPolicyAsset`. |
| `ProjectPhoton.Camera` | Runtime permissions & rear ARCore camera lifecycle. |
| `ProjectPhoton.Tracking` | ARCore 6DoF, AR Foundation 6 `ARTrackedImageManager`, IMU sensor fusion, shared arena coordinate service, calibration & debug UI. |
| `ProjectPhoton.Networking` | `INetworkSession`, Fusion 2 adapter (`#if PHOTON_FUSION_2`), LAN & internet dedicated server endpoint profiles, pose sync & connection quality monitor. |
| `ProjectPhoton.Combat` | Weapons, reload/ammo, shields/health, hitboxes, ray evaluation, respawn, combat events, shooting controller. |
| `ProjectPhoton.Modes` | `MatchModeManager`, `ZoneController`, read-only `PlayerProgressionClient`. |
| `ProjectPhoton.VFX` | Mobile URP shaders (`PhotonLaserBeam`, `PhotonHologramPanel`, `PhotonImpactGlow`), object-pooled lasers/flashes/impacts/shields, procedural weapon animation. |
| `ProjectPhoton.UI` | 16 holographic screens/indicators, safe-area scaling, outdoor readability & accessibility settings. |
| `ProjectPhoton.Security` | `SecurityManager`, `ArenaSafetyOverlayUI` (Emergency Stop, Pause/Resume, Look-Up Safety Warning, Out-Of-Bounds & Tracking-Unreliable pause). |
| `ProjectPhoton.Performance` | `DeviceCompatibilityManager`, `PerformanceGovernor` (thermal/battery hysteresis), `UnsupportedDevicePanelUI`. |
| `ProjectPhoton.Editor` | Setup tools (`Milestone1`–`Milestone6`) + `Milestone9BuildPipeline` (Android Debug/Release APK & Dedicated Linux Server). |

## 3. Core Engineering Guarantees
- **Shared Arena Coordinates:** Never compares raw device-local AR frames; transforms all poses through marker-calibrated SE(3) rigid alignment.
- **Server-Authoritative Combat:** Clients submit intent only; dedicated servers calculate hits, LOS, lag-compensation rewind, and damage. Client-claimed damage fields are rejected and logged.
- **Database Telemetry Exclusion:** High-frequency poses/tracking frames are strictly rejected from both `match_events` and `security_events` by Pydantic allowlists and key guards.
- **Confidence-Aware Anti-Cheat:** Low-confidence AR noise and post-relocalization recovery never increment suspicion strikes; sustained anomalies escalate to human administrator review (`security_events`).
- **Platform Abstraction:** Hardware APIs sit behind interfaces (`ICameraFeedProvider`, `IARTrackingProvider`, `IMotionSensorProvider`, `IUwbRangingProvider`) for future iOS/ARKit support.
