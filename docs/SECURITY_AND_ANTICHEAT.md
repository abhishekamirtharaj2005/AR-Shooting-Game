# Project Photon — Security, Anti-Cheat & Arena Safety

## 1. Layered Security Architecture

Project Photon applies defense-in-depth across every subsystem so no single client compromise can affect match integrity or player safety:

1. **Client Layer (`unity-client/Assets/ProjectPhoton/Scripts/Security/`)**
   - Strictly untrusted for combat outcomes, damage, XP, levels, scores, or unlocks.
   - Enforces physical safety overlays (`ArenaSafetyOverlayUI`): immediate **Emergency Stop**, **Pause/Resume**, out-of-bounds warning, tracking-unreliable pause banner, and **"Stop moving before looking at your screen"** prompt.
2. **Transport & Session Layer (`ServerPlayerRegistry` + `ReplayAndRateLimitGuard`)**
   - Authenticated connections (Firebase ID tokens verified server-side; room codes normalized and verified).
   - Replay nonce cache with TTL eviction (`ReplayNonceTtlSeconds`).
   - Per-player, per-channel sliding-window rate limits (`shot`, `pose`, `control`).
   - Disconnect abuse detection with sliding window count and temporary rejoin cooldown (does not penalize isolated Wi-Fi hiccups).
   - Match membership authorization prior to accepting any combat or pose action.
3. **Dedicated Game Server Combat Authority (`SecureCombatGateway` + `AuthoritativeCombatEngine`)**
   - Explicitly rejects and logs `ForgedDamageAttempt` if an untrusted wire envelope includes client-claimed damage (`HasClientClaimedDamage`).
   - Server validates: authenticated membership → safety pause state → rate limit → replay nonce → alive status → duplicate `ShotId` → monotonic sequence → weapon catalog ID → timestamp lag-comp window → weapon cooldown → magazine ammo / reload → finite ray direction → accepted tracking pose & aim-origin deviation → lag-compensated hitbox ray intersection → permitted LOS cover check → server-calculated damage.
4. **Confidence-Aware Tracking Security (`MovementAnomalyDetector`)**
   - Validates pose finiteness, lag/skew bounds, and monotonic client timestamps on every frame.
   - Checks physical plausibility (instant teleport jump, max speed m/s, max angular velocity deg/s, rapid direction-reversal oscillation).
   - **Never auto-bans on a single noisy AR sample.** Suspicion decays over time (`AnomalyScoreDecayPerSecond`) and only sustained high-confidence anomalies escalate to `SecurityAction.FlagForAdminReview`.
5. **Backend & Audit Persistence (`backend/app/api/v1/security.py`, `matches.py`, `0003_security_audit_and_review.py`)**
   - Restricted matches (`is_restricted=True`) and private arenas (`is_public=False`) enforce constant-time `room_code` verification or owner/admin privileges; denied joins return `403` and persist `unauthorized_join_attempt` in `security_events`.
   - Authoritative event ingestion (`POST /api/v1/security/events`, `POST /api/v1/matches/{id}/events`, `POST /api/v1/matches/{id}/finalize`) requires `X-Server-API-Key` (never player Firebase tokens).
   - High-frequency raw pose/sensor telemetry is strictly blocked from PostgreSQL via Pydantic allowlists and `_FORBIDDEN_TELEMETRY_KEYS`.
   - Structured JSON logging automatically redacts sensitive headers/fields (`authorization`, `x-server-api-key`, `token`, `password`, `secret`, `private_key`).

---

## 2. Tracking Anomaly False-Positive Risks

Mobile AR tracking (ARCore VIO + visual markers) regularly produces benign transients that can resemble cheating if treated naively:

| Real-World Cause | Observed Effect | Mitigation Built Into Project Photon |
|---|---|---|
| **Low light / featureless walls / glare** | Drift, momentary jitter, sudden correction | `MinConfidenceForAnomalyScoring` (default `0.65`) skips anomaly penalties when tracking confidence is low or uncalibrated. |
| **ARCore relocalization after marker occlusion** | Sudden 0.5–4 m snap back to true pose | `NotifyTrackingLossOrRecalibration()` enables `PostRecoveryGraceSeconds` (default `1.5s`) where jumps are accepted for recovery without suspicion strikes. |
| **Rapid phone aim flicks or dodge steps** | High angular velocity / quick burst acceleration | Generous default thresholds (`9.0 m/s`, `720 deg/s`, `2.5 m` instant jump) and decaying suspicion score. |
| **Network packet bunching / OS pause** | Multiple poses arriving close together or late | Timestamp checks reject out-of-order/stale samples separately from movement speed strikes. |
| **Multipath Wi-Fi jitter** | Brief burst of disconnects/reconnects | `DisconnectAbuseTracker` requires multiple disconnects (`>= 3`) within `60s` before applying temporary cooldown and flagging for review. |
| **Crowded arena / bystanders blocking camera** | Temporary tracking loss or erroneous bounce | Tracking failure pauses combat safely (`TrackingUnreliable`) and pauses boundary violation triggers when positioning is unreliable. |

> **Policy:** Project Photon prohibits automatic permanent account bans from automated AR/movement detectors. All escalated detections land in `security_events` with `review_status = 'open'` for human administrator adjudication.

---

## 3. Administrator Review Workflow

1. Dedicated servers log discrete alerts to `POST /api/v1/security/events` (authenticated with `X-Server-API-Key`).
2. Restricted-match unauthorized joins are logged automatically by `backend_api`.
3. Administrators (`users.is_admin = True`, cannot be self-assigned via client APIs) query open events via:
   - `GET /api/v1/security/events?review_status=open&severity=high`
4. After checking match context and arena conditions, an admin resolves each event via:
   - `POST /api/v1/security/events/{event_id}/review` with:
     - `dismissed_false_positive` — confirmed ARCore noise, relocalization, or benign network issue.
     - `confirmed_violation` — corroborated cheating/tampering (e.g., repeated forged damage payloads).
     - `escalated` — sent for further manual action/account review.
   - Records `reviewed_by_user_id`, `reviewed_at`, and `review_notes`.

---

## 4. Arena Physical Safety Protocol

- **Approved play boundaries (`ArenaBoundaryBox`):** Configured in shared arena meters with a warning margin (`0.75 m` default). Boundary checks execute **only when AR localization is reliable** to avoid false lockouts.
- **Unreliable tracking pause:** When tracking confidence drops below policy thresholds, combat pauses immediately until recalibration succeeds.
- **Look-up safety warning:** When displaying non-AR overlays or resuming after a pause, players are prompted to **stop moving before looking at their screen** and explicitly acknowledge.
- **Immediate stop / pause controls:** Always-accessible **EMERGENCY STOP** and **PAUSE/RESUME** controls halt combat locally and prevent firing; resume is blocked while tracking is unreliable, out of bounds, or a look-up warning remains unacknowledged.

---

## 5. Configurable Policy Asset (`SecurityPolicyAsset`)

Create via **Assets → Create → Project Photon → Security Policy** (`Resources/DefaultSecurityPolicy.asset`). All thresholds clamp safely via `SecurityPolicyConfig.ValidateAndClamp()` and `ArenaBoundaryBox.ValidateAndClamp()`.
