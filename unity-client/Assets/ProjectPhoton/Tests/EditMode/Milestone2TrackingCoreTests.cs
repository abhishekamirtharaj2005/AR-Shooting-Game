using System;
using NUnit.Framework;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone2TrackingCoreTests
    {
        private static MarkerReferenceDefinition CreateOriginMarker()
        {
            return new MarkerReferenceDefinition
            {
                MarkerId = "PHOTON_MARKER_ORIGIN_N",
                DisplayName = "North Origin Anchor",
                ArenaPose = new RigidPose(new Vec3(0f, 1.2f, 5.0f), Quat.FromYawDegrees(180f)),
                PhysicalWidthMeters = 0.25f,
                PhysicalHeightMeters = 0.25f,
                ReliabilityWeight = 1.0f,
                IsPrimaryOrigin = true
            };
        }

        [Test]
        public void TwoPhones_ObserveSameMarkerFromDifferentOrigins_ReportSameArenaPosition()
        {
            MarkerReferenceDefinition marker = CreateOriginMarker();
            var estimator = new MarkerPoseEstimatorCore(new TrackingQualityPolicy { LockGravityUp = true });
            estimator.SetReferenceMarkers(new[] { marker });

            // Ground-truth physical player standing spot in Arena Space
            RigidPose truePlayerArenaPose = new RigidPose(new Vec3(1.5f, 1.4f, 2.0f), Quat.FromYawDegrees(30f));

            // Phone A booted at arena (0, 0, 0) facing North (yaw 0)
            RigidPose arenaFromPhoneAOrigin = new RigidPose(Vec3.Zero, Quat.FromYawDegrees(0f));
            RigidPose markerInPhoneA = RigidPose.Compose(arenaFromPhoneAOrigin.Inverse(), marker.ArenaPose);
            RigidPose playerInPhoneA = RigidPose.Compose(arenaFromPhoneAOrigin.Inverse(), truePlayerArenaPose);

            // Phone B booted at arena (-3.5, 0.2, 1.0) rotated 90 deg East (yaw 90)
            RigidPose arenaFromPhoneBOrigin = new RigidPose(new Vec3(-3.5f, 0.2f, 1.0f), Quat.FromYawDegrees(90f));
            RigidPose markerInPhoneB = RigidPose.Compose(arenaFromPhoneBOrigin.Inverse(), marker.ArenaPose);
            RigidPose playerInPhoneB = RigidPose.Compose(arenaFromPhoneBOrigin.Inverse(), truePlayerArenaPose);

            var obsA = new MarkerObservation { MarkerId = marker.MarkerId, LocalPose = markerInPhoneA, Quality = MarkerTrackingQuality.Full, TimestampSeconds = 10.0, Confidence01 = 0.95f };
            var obsB = new MarkerObservation { MarkerId = marker.MarkerId, LocalPose = markerInPhoneB, Quality = MarkerTrackingQuality.Full, TimestampSeconds = 10.0, Confidence01 = 0.95f };

            Assert.IsTrue(estimator.TryEstimateAlignment(obsA, 10.0, out RigidPose alignA, out _));
            Assert.IsTrue(estimator.TryEstimateAlignment(obsB, 10.0, out RigidPose alignB, out _));

            var coordsA = new ArenaCoordinateCore();
            var coordsB = new ArenaCoordinateCore();
            Assert.IsTrue(coordsA.TrySetAlignment(alignA));
            Assert.IsTrue(coordsB.TrySetAlignment(alignB));

            Assert.IsTrue(coordsA.TryTransformPoseToArena(playerInPhoneA, out RigidPose arenaPoseA));
            Assert.IsTrue(coordsB.TryTransformPoseToArena(playerInPhoneB, out RigidPose arenaPoseB));

            Assert.AreEqual(truePlayerArenaPose.Position.X, arenaPoseA.Position.X, 0.01f);
            Assert.AreEqual(truePlayerArenaPose.Position.Y, arenaPoseA.Position.Y, 0.01f);
            Assert.AreEqual(truePlayerArenaPose.Position.Z, arenaPoseA.Position.Z, 0.01f);

            Assert.AreEqual(arenaPoseA.Position.X, arenaPoseB.Position.X, 0.01f);
            Assert.AreEqual(arenaPoseA.Position.Y, arenaPoseB.Position.Y, 0.01f);
            Assert.AreEqual(arenaPoseA.Position.Z, arenaPoseB.Position.Z, 0.01f);
            Assert.AreEqual(0f, Quat.AngleDegrees(arenaPoseA.Rotation, arenaPoseB.Rotation), 0.1f);
        }

        [Test]
        public void MovingPhone_ChangesReportedArenaPoseByExactRigidDisplacement()
        {
            var coords = new ArenaCoordinateCore();
            Assert.IsTrue(coords.TrySetAlignment(new RigidPose(new Vec3(2f, 0f, -1f), Quat.FromYawDegrees(90f))));

            var startLocal = new RigidPose(new Vec3(0f, 1.3f, 0f), Quat.Identity);
            var movedLocal = new RigidPose(new Vec3(0f, 1.3f, 2f), Quat.FromYawDegrees(45f));

            Assert.IsTrue(coords.TryTransformPoseToArena(startLocal, out RigidPose startArena));
            Assert.IsTrue(coords.TryTransformPoseToArena(movedLocal, out RigidPose movedArena));

            Assert.AreEqual(2.0f, Vec3.Distance(startArena.Position, movedArena.Position), 0.005f);
            Assert.AreEqual(45.0f, Quat.AngleDegrees(startArena.Rotation, movedArena.Rotation), 0.1f);

            // Round-trip inverse must recover original local pose
            Assert.IsTrue(coords.TryTransformPoseToLocal(movedArena, out RigidPose recoveredLocal));
            Assert.AreEqual(movedLocal.Position.X, recoveredLocal.Position.X, 0.005f);
            Assert.AreEqual(movedLocal.Position.Y, recoveredLocal.Position.Y, 0.005f);
            Assert.AreEqual(movedLocal.Position.Z, recoveredLocal.Position.Z, 0.005f);
        }

        [Test]
        public void RepeatedCalibration_RejectsOutliers_ProducesConsistentAlignment()
        {
            var acc1 = new CalibrationSampleAccumulator(requiredSamples: 3, maxOutlierMeters: 0.35f, maxOutlierDegrees: 12f);
            Assert.IsTrue(acc1.TryAddSample(new RigidPose(new Vec3(1.00f, 0.00f, 2.00f), Quat.FromYawDegrees(10f)), 1f, out _));
            // Outlier observation must be rejected
            Assert.IsFalse(acc1.TryAddSample(new RigidPose(new Vec3(4.50f, 0.00f, 9.00f), Quat.FromYawDegrees(95f)), 1f, out _));
            Assert.IsTrue(acc1.TryAddSample(new RigidPose(new Vec3(1.02f, 0.01f, 1.98f), Quat.FromYawDegrees(10.5f)), 1f, out _));
            Assert.IsTrue(acc1.TryAddSample(new RigidPose(new Vec3(0.98f, -0.01f, 2.02f), Quat.FromYawDegrees(9.5f)), 1f, out _));
            Assert.IsTrue(acc1.TryComputeConsensusPose(out RigidPose consensus1));

            var acc2 = new CalibrationSampleAccumulator(requiredSamples: 3, maxOutlierMeters: 0.35f, maxOutlierDegrees: 12f);
            Assert.IsTrue(acc2.TryAddSample(new RigidPose(new Vec3(1.01f, 0.00f, 1.99f), Quat.FromYawDegrees(10.2f)), 1f, out _));
            Assert.IsTrue(acc2.TryAddSample(new RigidPose(new Vec3(0.99f, 0.00f, 2.01f), Quat.FromYawDegrees(9.8f)), 1f, out _));
            Assert.IsTrue(acc2.TryAddSample(new RigidPose(new Vec3(1.00f, 0.00f, 2.00f), Quat.FromYawDegrees(10.0f)), 1f, out _));
            Assert.IsTrue(acc2.TryComputeConsensusPose(out RigidPose consensus2));

            Assert.AreEqual(0f, Vec3.Distance(consensus1.Position, consensus2.Position), 0.02f);
            Assert.AreEqual(0f, Quat.AngleDegrees(consensus1.Rotation, consensus2.Rotation), 0.5f);
        }

        [Test]
        public void InvalidPoseOrNaN_RejectedByArenaCoordinateCore()
        {
            var coords = new ArenaCoordinateCore();
            Assert.IsFalse(coords.TrySetAlignment(new RigidPose(new Vec3(float.NaN, 0f, 0f), Quat.Identity)));
            Assert.IsFalse(coords.TrySetAlignment(new RigidPose(Vec3.Zero, new Quat(0f, 0f, 0f, 0f))));
            Assert.IsFalse(coords.IsCalibrated);
            Assert.IsFalse(coords.TryTransformPoseToArena(RigidPose.Identity, out _));
        }

        [Test]
        public void PoseFilterCore_SmoothsSteadyPose_AndRejectsImplausibleSpike()
        {
            var filter = new PoseFilterCore(new TrackingQualityPolicy
            {
                PositionMinCutoffHz = 2.0f,
                PositionBeta = 0.2f,
                MaxTranslationSpeedMetersPerSec = 5.0f
            });

            var sensor = default(SensorSample);
            Assert.IsTrue(filter.Update(new RigidPose(new Vec3(0f, 1f, 0f), Quat.Identity), true, sensor, 1f / 60f));

            // Single-frame 10-meter teleport spike should be rejected
            Assert.IsTrue(filter.Update(new RigidPose(new Vec3(10f, 1f, 0f), Quat.Identity), true, sensor, 1f / 60f));
            Assert.IsTrue(filter.FilteredLocalPose.Position.X < 1.0f);

            // Legitimate small movement should smoothly advance pose
            Assert.IsTrue(filter.Update(new RigidPose(new Vec3(0.05f, 1f, 0f), Quat.Identity), true, sensor, 1f / 60f));
            Assert.IsTrue(filter.FilteredLocalPose.Position.X > 0f);
        }

        [Test]
        public void TrackingConfidence_DetectsLossLowLightAndLocksCombat_ThenRecoversAfterCalibration()
        {
            var policy = new TrackingQualityPolicy
            {
                RequireMarkerCalibrationForCombat = true,
                DisableCombatWhenUnreliable = true,
                MinLightingBrightness = 0.25f,
                LowLightConfidencePenalty = 0.35f,
                MinCombatConfidence = 0.55f,
                CombatRecoveryConfidence = 0.65f,
                TrackingLossGraceSeconds = 0.2f
            };
            var conf = new TrackingConfidenceCore(policy);

            // 1. Uncalibrated -> combat locked
            conf.Evaluate(1.0, 0.016f, isCalibrated: false, hasValidFusedPose: true, ArSessionTrackingMode.Tracking, "None", -1.0, 0, 0, 0.8f, true, false, 0f, 0f);
            Assert.AreEqual(TrackingHealthState.AwaitingCalibration, conf.HealthState);
            Assert.IsFalse(conf.IsCombatAllowed);

            // 2. Calibrated + healthy VIO + good light -> combat unlocked
            conf.Evaluate(2.0, 0.016f, isCalibrated: true, hasValidFusedPose: true, ArSessionTrackingMode.Tracking, "None", 1.8, 1, 0, 0.8f, true, false, 0.02f, 0.5f);
            Assert.AreEqual(TrackingHealthState.Tracking, conf.HealthState);
            Assert.IsTrue(conf.IsCombatAllowed);

            // 3. Low light drops confidence -> warning flagged
            conf.Evaluate(3.0, 0.3f, isCalibrated: true, hasValidFusedPose: true, ArSessionTrackingMode.Tracking, "None", 2.0, 0, 0, 0.10f, true, false, 0.02f, 0.5f);
            Assert.AreEqual(TrackingHealthState.LowLight, conf.HealthState);
            Assert.IsTrue((conf.ActiveFlags & TrackingDegradationFlags.LowLight) != 0);

            // 4. Tracking lost -> immediate hard combat lock
            conf.Evaluate(4.0, 0.016f, isCalibrated: true, hasValidFusedPose: false, ArSessionTrackingMode.Lost, "InsufficientFeatures", 2.0, 0, 1, 0.8f, true, false, 0f, 0f);
            Assert.AreEqual(TrackingHealthState.Lost, conf.HealthState);
            Assert.IsFalse(conf.IsCombatAllowed);

            // 5. Recalibration + restored VIO + bright lighting -> combat unlocked again
            conf.Evaluate(5.0, 0.016f, isCalibrated: true, hasValidFusedPose: true, ArSessionTrackingMode.Tracking, "None", 4.9, 1, 0, 0.85f, true, false, 0.01f, 0.2f);
            Assert.AreEqual(TrackingHealthState.Tracking, conf.HealthState);
            Assert.IsTrue(conf.IsCombatAllowed);
        }

        [Test]
        public void TrackingConfidence_DoesNotKillTracking_WhenOnlyMarkerIsOccludedAndVioHealthy()
        {
            var conf = new TrackingConfidenceCore(new TrackingQualityPolicy());
            conf.Evaluate(10.0, 0.016f, isCalibrated: true, hasValidFusedPose: true, ArSessionTrackingMode.Tracking, "None", 9.0, activeMarkerCount: 0, occludedMarkerCount: 1, ambientBrightness: 0.75f, hasAmbientBrightness: true, isExcessiveMotion: false, lastDriftMeters: 0.02f, lastDriftDegrees: 0.5f);

            // ARCore VIO continues tracking between marker observations
            Assert.AreEqual(TrackingHealthState.Tracking, conf.HealthState);
            Assert.IsTrue(conf.IsCombatAllowed);
            Assert.IsTrue((conf.ActiveFlags & TrackingDegradationFlags.MarkerOccluded) != 0);
        }
    }
}
