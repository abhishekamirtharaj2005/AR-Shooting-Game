using System.Collections.Generic;
using NUnit.Framework;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Security;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone8SecurityCoreTests
    {
        private static (SecureCombatGateway Gateway, AuthoritativeCombatEngine Engine, ReplayAndRateLimitGuard Guard, ArenaSafetyController Safety, SecurityAuditLog Audit, SecurityPolicyConfig Policy) BuildStack()
        {
            var policy = new SecurityPolicyConfig
            {
                MaxShotRequestsPerSecond = 8,
                MaxPoseUpdatesPerSecond = 30,
                BoundaryViolationGraceSeconds = 0.0f
            };
            var audit = new SecurityAuditLog(256);
            var guard = new ReplayAndRateLimitGuard(policy, audit);
            var safety = new ArenaSafetyController(ArenaBoundaryBox.CreateDefault(10f, 10f), policy, audit);
            var weapon = new WeaponDefinition
            {
                WeaponId = "PHOTON_PULSE_MK1",
                BaseDamage = 25,
                MagazineSize = 10,
                FireCooldownSeconds = 0.25f,
                MaxRangeMeters = 30f
            };
            var engine = new AuthoritativeCombatEngine(weapons: new[] { weapon });
            engine.RegisterPlayer("p1", PlayerTeam.Alpha, "PHOTON_PULSE_MK1", true);
            engine.RegisterPlayer("p2", PlayerTeam.Beta, "PHOTON_PULSE_MK1", true);
            engine.RecordAcceptedPlayerPose("p1", 10.0, new RigidPose(new Vec3(0f, 1.2f, 0f), Quat.Identity), true, true);
            engine.RecordAcceptedPlayerPose("p2", 10.0, new RigidPose(new Vec3(0f, 1.2f, 5f), Quat.Identity), true, true);
            guard.AuthorizeMatchMember("m1", "p1");
            guard.AuthorizeMatchMember("m1", "p2");
            safety.Evaluate("m1", "p1", new Vec3(0f, 1.2f, 0f), true, 10.0);

            var gateway = new SecureCombatGateway(engine, guard, safety, audit);
            return (gateway, engine, guard, safety, audit, policy);
        }

        [Test]
        public void ForgedDamageAttempt_IsRejectedAndLogged_AndServerDamageRemainsAuthoritative()
        {
            var (gateway, engine, _, _, audit, _) = BuildStack();

            // Client attempts to inject claimed damage 9999 -> rejected & logged as Critical.
            var forged = new UntrustedShotEnvelope
            {
                MatchId = "m1",
                ReplayNonce = "n1",
                HasClientClaimedDamage = true,
                ClaimedClientDamage = 9999,
                ShotRequest = new ShotRequestData
                {
                    ShotId = "s1",
                    ShooterPlayerId = "p1",
                    WeaponId = "PHOTON_PULSE_MK1",
                    ClientTimestampSeconds = 10.0,
                    SequenceNumber = 1,
                    AimOriginArena = new Vec3(0f, 1.2f, 0f),
                    AimDirectionArena = new Vec3(0f, 0f, 1f)
                }
            };
            ShotResolutionResult forgedRes = gateway.ProcessUntrustedShot(forged, 10.0);
            Assert.IsFalse(forgedRes.Accepted);
            Assert.AreEqual(1, audit.Count);
            Assert.AreEqual(SecurityEventType.ForgedDamageAttempt, audit.GetAllEvents()[0].EventType);
            Assert.AreEqual(SecurityEventSeverity.Critical, audit.GetAllEvents()[0].Severity);
            Assert.AreEqual(SecurityAction.FlagForAdminReview, audit.GetAllEvents()[0].RecommendedAction);

            // Clean valid shot uses weapon catalog damage (25), leaving shield at 25 and health at 100.
            var clean = forged;
            clean.HasClientClaimedDamage = false;
            clean.ClaimedClientDamage = 0;
            clean.ReplayNonce = "n2";
            clean.ShotRequest.ShotId = "s2";
            ShotResolutionResult cleanRes = gateway.ProcessUntrustedShot(clean, 10.0);
            Assert.IsTrue(cleanRes.Accepted);
            Assert.IsTrue(cleanRes.DidHit);
            Assert.AreEqual(25, cleanRes.Damage.RawDamage);
            engine.TryGetPlayerState("p2", out int hp, out int shield, out _, out _, out _);
            Assert.AreEqual(100, hp);
            Assert.AreEqual(25, shield);
        }

        [Test]
        public void InvalidFireRate_AndDuplicateShot_AndReplayNonce_AreRejectedAndLogged()
        {
            var (gateway, _, _, _, audit, _) = BuildStack();

            var s1 = new UntrustedShotEnvelope
            {
                MatchId = "m1",
                ReplayNonce = "nonce_a",
                ShotRequest = new ShotRequestData
                {
                    ShotId = "shot_1",
                    ShooterPlayerId = "p1",
                    WeaponId = "PHOTON_PULSE_MK1",
                    ClientTimestampSeconds = 10.0,
                    SequenceNumber = 1,
                    AimOriginArena = new Vec3(0f, 1.2f, 0f),
                    AimDirectionArena = new Vec3(0f, 0f, 1f)
                }
            };
            Assert.IsTrue(gateway.ProcessUntrustedShot(s1, 10.0).Accepted);

            // Replay same nonce immediately -> blocked & logged as ReplayAttackDetected
            var replay = s1;
            replay.ShotRequest.ShotId = "shot_2";
            replay.ShotRequest.SequenceNumber = 2;
            Assert.IsFalse(gateway.ProcessUntrustedShot(replay, 10.3).Accepted);

            // Duplicate shot ID with fresh nonce -> blocked & logged as DuplicateShotEvent
            var dupShot = s1;
            dupShot.ReplayNonce = "nonce_b";
            Assert.IsFalse(gateway.ProcessUntrustedShot(dupShot, 10.4).Accepted);

            // Too-fast fire rate (0.05s < 0.25s cooldown) -> blocked & logged as InvalidFireRate
            var tooFast = s1;
            tooFast.ReplayNonce = "nonce_c";
            tooFast.ShotRequest.ShotId = "shot_3";
            tooFast.ShotRequest.SequenceNumber = 3;
            tooFast.ShotRequest.ClientTimestampSeconds = 10.05;
            Assert.IsFalse(gateway.ProcessUntrustedShot(tooFast, 10.05).Accepted);

            List<SecurityAuditRecord> events = audit.GetAllEvents();
            Assert.IsTrue(events.Exists(e => e.EventType == SecurityEventType.ReplayAttackDetected));
            Assert.IsTrue(events.Exists(e => e.EventType == SecurityEventType.DuplicateShotEvent));
            Assert.IsTrue(events.Exists(e => e.EventType == SecurityEventType.InvalidFireRate));
        }

        [Test]
        public void UnauthorizedMatchMember_CannotFire_AndIsLogged()
        {
            var (gateway, _, _, _, audit, _) = BuildStack();
            var intruderShot = new UntrustedShotEnvelope
            {
                MatchId = "m1",
                ReplayNonce = "nx",
                ShotRequest = new ShotRequestData
                {
                    ShotId = "s_intruder",
                    ShooterPlayerId = "intruder",
                    WeaponId = "PHOTON_PULSE_MK1",
                    ClientTimestampSeconds = 10.0,
                    SequenceNumber = 1,
                    AimOriginArena = new Vec3(0f, 1.2f, 0f),
                    AimDirectionArena = new Vec3(0f, 0f, 1f)
                }
            };

            ShotResolutionResult res = gateway.ProcessUntrustedShot(intruderShot, 10.0);
            Assert.IsFalse(res.Accepted);
            Assert.AreEqual(ShotRejectReason.Unauthenticated, res.RejectReason);
            Assert.AreEqual(SecurityEventType.MatchMembershipDenied, audit.GetAllEvents()[0].EventType);
        }

        [Test]
        public void MovementAnomalyDetector_SkipsLowConfidenceNoise_NeverBansOnOneSample_AndFlagsSustainedAnomalies()
        {
            var policy = new SecurityPolicyConfig
            {
                MinConfidenceForAnomalyScoring = 0.65f,
                AnomalyScorePerHighSample = 1.0f,
                AdminReviewAnomalyScoreThreshold = 4.0f,
                MaxInstantTeleportMeters = 2.5f,
                MaxHumanSpeedMetersPerSec = 9.0f
            };
            var audit = new SecurityAuditLog();
            var detector = new MovementAnomalyDetector(policy, audit);

            // Baseline valid pose
            Assert.IsTrue(detector.EvaluatePoseSample("m1", "p1", new RigidPose(new Vec3(0f, 1.2f, 0f), Quat.Identity), 1.0, 1.0, 0.9f, true).IsPlausible);

            // Low-confidence AR glitch (10 m jump!) MUST NOT add anomaly penalty
            MovementCheckResult noisy = detector.EvaluatePoseSample("m1", "p1", new RigidPose(new Vec3(10f, 1.2f, 0f), Quat.Identity), 1.2, 1.2, 0.35f, true);
            Assert.IsTrue(noisy.SkippedLowConfidence);
            Assert.AreEqual(0f, noisy.CurrentAnomalyScore, 0.001f);

            // Single high-confidence jump rejects sample WITHOUT flagging for admin review
            MovementCheckResult firstJump = detector.EvaluatePoseSample("m1", "p1", new RigidPose(new Vec3(16f, 1.2f, 0f), Quat.Identity), 1.4, 1.4, 0.95f, true);
            Assert.IsFalse(firstJump.IsPlausible);
            Assert.IsFalse(firstJump.FlaggedForAdminReview);
            Assert.AreEqual(SecurityAction.RejectRequest, firstJump.RecommendedAction);

            // Sustained high-confidence impossible jumps escalate to FlagForAdminReview (never auto-ban)
            MovementCheckResult last = firstJump;
            for (int i = 0; i < 4; i++)
            {
                double t = 1.6 + i * 0.2;
                float x = 25f + i * 8f;
                last = detector.EvaluatePoseSample("m1", "p1", new RigidPose(new Vec3(x, 1.2f, 0f), Quat.Identity), t, t, 0.95f, true);
            }

            Assert.IsTrue(last.FlaggedForAdminReview);
            Assert.AreEqual(SecurityAction.FlagForAdminReview, last.RecommendedAction);
        }

        [Test]
        public void MovementAnomalyDetector_RejectsInvalidTimestamp_AndDetectsInconsistentReversals()
        {
            var policy = new SecurityPolicyConfig
            {
                MaxDirectionReversalsPerWindow = 3,
                ReversalWindowSeconds = 3.0f,
                MinSpeedForReversalCheck = 1.5f
            };
            var audit = new SecurityAuditLog();
            var detector = new MovementAnomalyDetector(policy, audit);

            // Future-skewed timestamp rejected
            MovementCheckResult skew = detector.EvaluatePoseSample("m1", "p1", new RigidPose(Vec3.Zero, Quat.Identity), 50.0, 10.0, 0.95f, true);
            Assert.IsFalse(skew.IsPlausible);
            Assert.AreEqual(SecurityEventType.PoseTimestampInvalid, skew.DetectedEventType);

            // Rapid back-and-forth oscillation at ~4 m/s (plausible speed, implausible pattern)
            float[] xs = { 0f, 0.8f, 0f, 0.8f, 0f, 0.8f };
            bool sawPattern = false;
            for (int i = 0; i < xs.Length; i++)
            {
                double t = 10.0 + i * 0.2;
                MovementCheckResult r = detector.EvaluatePoseSample("m1", "p1", new RigidPose(new Vec3(xs[i], 1.2f, 0f), Quat.Identity), t, t, 0.95f, true);
                if (r.DetectedEventType == SecurityEventType.InconsistentMovementPattern)
                {
                    sawPattern = true;
                }
            }

            Assert.IsTrue(sawPattern);
        }

        [Test]
        public void DisconnectAbuseTracker_FlagsRepeatedDisconnects_AndAppliesRejoinCooldown()
        {
            var policy = new SecurityPolicyConfig
            {
                MaxDisconnectsBeforeFlag = 3,
                DisconnectWindowSeconds = 60.0,
                DisconnectRejoinCooldownSeconds = 12.0
            };
            var audit = new SecurityAuditLog();
            var guard = new ReplayAndRateLimitGuard(policy, audit);

            Assert.IsFalse(guard.RecordDisconnectAndCheckAbuse("m1", "p1", 10.0));
            Assert.IsFalse(guard.RecordDisconnectAndCheckAbuse("m1", "p1", 20.0));
            Assert.IsTrue(guard.RecordDisconnectAndCheckAbuse("m1", "p1", 30.0));
            Assert.IsTrue(guard.IsRejoinBlocked("p1", 35.0, out double remaining));
            Assert.IsTrue(remaining > 6.0);
            Assert.IsFalse(guard.IsRejoinBlocked("p1", 43.0, out _));
            Assert.AreEqual(SecurityEventType.DisconnectAbuseDetected, audit.GetAllEvents()[0].EventType);
        }

        [Test]
        public void ArenaSafety_IgnoresBoundsWhenUnreliable_PausesOnExit_HandlesEmergencyStopAndLookUpWarning()
        {
            var policy = new SecurityPolicyConfig { BoundaryViolationGraceSeconds = 0.0f };
            var audit = new SecurityAuditLog();
            var safety = new ArenaSafetyController(ArenaBoundaryBox.CreateDefault(10f, 10f), policy, audit);

            // Unreliable tracking pauses combat for tracking loss, NOT out-of-bounds
            SafetyEvaluationResult unreliable = safety.Evaluate("m1", "p1", new Vec3(50f, 1.2f, 50f), false, 1.0);
            Assert.IsTrue(unreliable.IsCombatPaused);
            Assert.IsFalse(unreliable.IsOutOfBounds);

            // Reliable out-of-bounds pauses combat and logs boundary violation
            SafetyEvaluationResult oob = safety.Evaluate("m1", "p1", new Vec3(7.0f, 1.2f, 0f), true, 2.0);
            Assert.IsTrue(oob.IsCombatPaused);
            Assert.IsTrue(oob.IsOutOfBounds);
            Assert.IsTrue(oob.DistanceOutsideMeters > 1.9f);

            // Back inside arena -> look-up warning prevents resume until acknowledged
            safety.TriggerLookAtScreenWarning("m1", "p1", 3.0);
            safety.Evaluate("m1", "p1", Vec3.Zero, true, 3.0);
            Assert.IsFalse(safety.TryResumeFromSafetyStop());
            safety.AcknowledgeLookAtScreenWarning();
            Assert.IsTrue(safety.TryResumeFromSafetyStop());

            // Immediate emergency stop halts combat
            safety.ActivateEmergencyStop("m1", "p1", 4.0);
            Assert.IsTrue(safety.IsCombatPaused);
            Assert.IsTrue((safety.ActiveReasons & SafetyPauseReason.PlayerEmergencyStop) != 0);
            Assert.IsTrue(safety.TryResumeFromSafetyStop());
        }

        [Test]
        public void RateLimitGuard_ThrottlesShotFlood_AndAuditsSecurityEvent()
        {
            var policy = new SecurityPolicyConfig { MaxShotRequestsPerSecond = 2 };
            var audit = new SecurityAuditLog();
            var guard = new ReplayAndRateLimitGuard(policy, audit);

            Assert.IsTrue(guard.AllowRequest("m1", "p1", "shot", 1.0));
            Assert.IsTrue(guard.AllowRequest("m1", "p1", "shot", 1.1));
            Assert.IsFalse(guard.AllowRequest("m1", "p1", "shot", 1.2));
            Assert.AreEqual(SecurityEventType.RateLimitExceeded, audit.GetAllEvents()[0].EventType);
            Assert.IsTrue(guard.AllowRequest("m1", "p1", "shot", 2.1));
        }
    }
}
