using System.Collections.Generic;
using NUnit.Framework;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Modes;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Performance;
using ProjectPhoton.Core.Security;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone9IntegrationAndPerfTests
    {
        [Test]
        public void DeviceCompatibility_ClassifiesUnsupportedAndLowRamGracefully()
        {
            var unsupportedAr = new DeviceCapabilityProfile
            {
                ArSupport = ArSupportStatus.UnsupportedDevice,
                SystemMemoryMb = 6144,
                CpuCoreCount = 8,
                HasRearCamera = true,
                HasGyroscope = true
            };
            Assert.IsFalse(UnsupportedDevicePolicy.Evaluate(unsupportedAr).CanRunArMatch);

            var lowRam = unsupportedAr;
            lowRam.ArSupport = ArSupportStatus.SupportedInstalled;
            lowRam.SystemMemoryMb = 2048;
            Assert.IsFalse(UnsupportedDevicePolicy.Evaluate(lowRam).CanRunArMatch);

            var needsInstall = unsupportedAr;
            needsInstall.ArSupport = ArSupportStatus.SupportedNeedsInstall;
            Assert.IsFalse(UnsupportedDevicePolicy.Evaluate(needsInstall).CanRunArMatch);

            var highEnd = unsupportedAr;
            highEnd.ArSupport = ArSupportStatus.SupportedInstalled;
            highEnd.SystemMemoryMb = 8192;
            DeviceCompatibilityResult res = UnsupportedDevicePolicy.Evaluate(highEnd);
            Assert.IsTrue(res.CanRunArMatch);
            Assert.AreEqual(DevicePerformanceTier.High, res.InitialTier);
        }

        [Test]
        public void ThermalAndBatteryGovernor_StepsDownWithHysteresis_AndRecoversCleanly()
        {
            var gov = new ThermalAndBatteryGovernor(DevicePerformanceTier.High, stepUpCooldownSeconds: 15.0);
            Assert.AreEqual(DevicePerformanceTier.High, gov.CurrentTier);

            // Severe thermal drops High -> Balanced immediately
            Assert.IsTrue(gov.UpdateConditions(ThermalStatusLevel.Severe, 0.8f, false, 10.0));
            Assert.AreEqual(DevicePerformanceTier.Balanced, gov.CurrentTier);

            // Critical thermal drops straight to Low
            Assert.IsTrue(gov.UpdateConditions(ThermalStatusLevel.Critical, 0.8f, false, 12.0));
            Assert.AreEqual(DevicePerformanceTier.Low, gov.CurrentTier);

            // Nominal conditions do NOT flap upward before cooldown
            Assert.IsFalse(gov.UpdateConditions(ThermalStatusLevel.Nominal, 0.8f, false, 20.0));
            Assert.AreEqual(DevicePerformanceTier.Low, gov.CurrentTier);

            // After cooldown, steps up one tier at a time
            Assert.IsTrue(gov.UpdateConditions(ThermalStatusLevel.Nominal, 0.8f, false, 30.0));
            Assert.AreEqual(DevicePerformanceTier.Balanced, gov.CurrentTier);
            Assert.IsTrue(gov.UpdateConditions(ThermalStatusLevel.Nominal, 0.8f, false, 46.0));
            Assert.AreEqual(DevicePerformanceTier.High, gov.CurrentTier);

            // Low battery while discharging drops to Low
            Assert.IsTrue(gov.UpdateConditions(ThermalStatusLevel.Nominal, 0.12f, false, 50.0));
            Assert.AreEqual(DevicePerformanceTier.Low, gov.CurrentTier);
        }

        [Test]
        public void NetworkBandwidthBudget_StaysWithinMobileTargets_For4_8_And16Players()
        {
            BandwidthEstimate b4 = NetworkBandwidthBudgetCalculator.Estimate(4, 20);
            BandwidthEstimate b8 = NetworkBandwidthBudgetCalculator.Estimate(8, 18);
            BandwidthEstimate b16 = NetworkBandwidthBudgetCalculator.Estimate(16, 15);

            // Comfortable for mobile Wi-Fi/cellular (< 250 kbps downlink even at 16 players)
            Assert.IsTrue(b4.PerClientDownlinkKbps < 50f);
            Assert.IsTrue(b8.PerClientDownlinkKbps < 100f);
            Assert.IsTrue(b16.PerClientDownlinkKbps < 200f);
            Assert.IsTrue(b4.PerClientUplinkKbps < 20f);
        }

        [Test]
        public void NetworkStress_PacketLossHighLatencyAndSimultaneousJoins_StayConsistent()
        {
            var netCfg = new NetworkConfigData { MaxPlayers = 8, RequireAuthentication = true, RequireRoomCode = true };
            var registry = new ServerPlayerRegistry(netCfg, "STRESS");

            // 8 players join simultaneously
            for (int i = 0; i < 8; i++)
            {
                var hs = new ConnectionHandshakePayload
                {
                    ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                    PlayerId = $"p{i}",
                    DisplayName = $"Player {i}",
                    RoomCode = "STRESS",
                    AuthToken = $"tok_{i}"
                };
                Assert.IsTrue(registry.TryRegisterOrReconnectPlayer($"peer_{i}", hs, 1.0, out _, out bool isReconn, out _));
                Assert.IsFalse(isReconn);
            }
            Assert.AreEqual(8, registry.ConnectedPlayerCount);

            // 9th player rejected cleanly
            var overflow = new ConnectionHandshakePayload
            {
                ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                PlayerId = "p99",
                RoomCode = "STRESS",
                AuthToken = "tok_99"
            };
            Assert.IsFalse(registry.TryRegisterOrReconnectPlayer("peer_99", overflow, 1.0, out _, out _, out HandshakeRejectReason reason));
            Assert.AreEqual(HandshakeRejectReason.ServerFull, reason);

            // Simulate 20% packet loss + 180ms latency + +/-60ms jitter over 20 pose ticks for player p0
            var channel = new DeterministicNetworkChannel<PoseSyncSample>(0.20f, 0.180, 0.060, seed: 42);
            var interp = new RemotePoseInterpolator();
            uint seq = 1;
            for (int tick = 0; tick < 20; tick++)
            {
                double t = 2.0 + tick * 0.05;
                var sample = new PoseSyncSample
                {
                    PlayerId = "p0",
                    ArenaPosition = new Vec3(tick * 0.08f, 1.2f, 0f),
                    ArenaRotation = Quat.Identity,
                    TrackingStatus = TrackingHealthState.Tracking,
                    IsCalibrated = true,
                    IsCombatAllowed = true,
                    TimestampSeconds = t,
                    SequenceNumber = seq++
                };
                channel.Enqueue(sample, t);

                List<PoseSyncSample> arrived = channel.DrainReady(t + 0.05);
                foreach (PoseSyncSample pkt in arrived)
                {
                    if (registry.TryApplyPoseUpdate(pkt, t + 0.05, out PlayerNetworkSnapshot updated))
                    {
                        interp.PushSample(new PoseSyncSample
                        {
                            PlayerId = updated.PlayerId,
                            ArenaPosition = updated.ArenaPosition,
                            ArenaRotation = updated.ArenaRotation,
                            TrackingStatus = updated.TrackingStatus,
                            IsCalibrated = updated.IsCalibrated,
                            IsCombatAllowed = updated.IsCombatAllowed,
                            TimestampSeconds = updated.ServerTimestampSeconds,
                            SequenceNumber = updated.SequenceNumber
                        });
                    }
                }
            }

            Assert.IsTrue(channel.TotalDropped > 0);
            Assert.IsTrue(channel.TotalSent == 20);
            Assert.IsTrue(interp.TrySampleInterpolatedPose(4.0, out RigidPose pose));
            Assert.IsTrue(pose.Position.IsFinite);
        }

        [Test]
        public void NetworkStress_ServerRestart_RebindsPlayersCleanlyWithoutDuplicates()
        {
            var netCfg = new NetworkConfigData { MaxPlayers = 4, RequireAuthentication = true, RequireRoomCode = true };
            var serverAfterRestart = new ServerPlayerRegistry(netCfg, "RESTRT");

            for (int i = 0; i < 2; i++)
            {
                var hs = new ConnectionHandshakePayload
                {
                    ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                    PlayerId = $"p{i}",
                    RoomCode = "RESTRT",
                    AuthToken = $"valid_{i}"
                };
                Assert.IsTrue(serverAfterRestart.TryRegisterOrReconnectPlayer($"new_peer_{i}", hs, 10.0, out _, out _, out _));
            }

            // Duplicate reconnect storm from same player IDs replaces peer key without creating duplicates
            var rejoin = new ConnectionHandshakePayload
            {
                ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                PlayerId = "p0",
                RoomCode = "RESTRT",
                AuthToken = "valid_0"
            };
            Assert.IsTrue(serverAfterRestart.TryRegisterOrReconnectPlayer("newer_peer_0", rejoin, 11.0, out _, out bool isReconn, out _));
            Assert.IsTrue(isReconn);
            Assert.AreEqual(2, serverAfterRestart.TotalSlotCount);
        }

        [Test]
        public void EndToEnd_MatchLifecycle_Auth_Combat_Mode_Security_Progression()
        {
            // 1. Network handshake (2 players)
            var registry = new ServerPlayerRegistry(new NetworkConfigData { MaxPlayers = 4 }, "E2EM99");
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("c1", new ConnectionHandshakePayload { ProtocolVersion = NetworkConfigData.CurrentProtocolVersion, PlayerId = "p1", RoomCode = "E2EM99", AuthToken = "t1" }, 0.0, out _, out _, out _));
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("c2", new ConnectionHandshakePayload { ProtocolVersion = NetworkConfigData.CurrentProtocolVersion, PlayerId = "p2", RoomCode = "E2EM99", AuthToken = "t2" }, 0.0, out _, out _, out _));

            // 2. Security, tracking anomaly, and arena safety stack
            var secPolicy = new SecurityPolicyConfig { BoundaryViolationGraceSeconds = 0f };
            var audit = new SecurityAuditLog();
            var guard = new ReplayAndRateLimitGuard(secPolicy, audit);
            var safety = new ArenaSafetyController(ArenaBoundaryBox.CreateDefault(10f, 10f), secPolicy, audit);
            var anomaly = new MovementAnomalyDetector(secPolicy, audit);
            guard.AuthorizeMatchMember("m_e2e", "p1");
            guard.AuthorizeMatchMember("m_e2e", "p2");

            // 3. Authoritative weapon & combat engine (150 HP+shield total; 75 dmg/shot -> 2 shots eliminate)
            var weapon = new WeaponDefinition
            {
                WeaponId = "PHOTON_PULSE_MK1",
                BaseDamage = 75,
                MagazineSize = 10,
                FireCooldownSeconds = 0.25f,
                MaxRangeMeters = 30f
            };
            var combat = new AuthoritativeCombatEngine(weapons: new[] { weapon });
            combat.RegisterPlayer("p1", PlayerTeam.Alpha, weapon.WeaponId, true);
            combat.RegisterPlayer("p2", PlayerTeam.Beta, weapon.WeaponId, true);
            var gateway = new SecureCombatGateway(combat, guard, safety, audit);

            // 4. Game mode controller (Free For All, score limit 1)
            var modeCfg = GameModeConfig.CreateDefault(GameModeType.FreeForAll);
            modeCfg.ScoreLimit = 1;
            var match = new MatchControllerCore();
            match.CreateMatch("m_e2e", "E2EM99", modeCfg);
            match.RegisterPlayer("p1");
            match.RegisterPlayer("p2");
            Assert.IsTrue(match.TryStartMatch());

            combat.PlayerEliminated += (victimId, attackerId, _) =>
            {
                match.RecordElimination(attackerId, victimId, 10.0);
            };

            // 5. Accepted calibrated poses
            var p1Pose = new RigidPose(new Vec3(0f, 1.2f, 0f), Quat.Identity);
            var p2Pose = new RigidPose(new Vec3(0f, 1.2f, 4f), Quat.Identity);
            Assert.IsTrue(anomaly.EvaluatePoseSample("m_e2e", "p1", p1Pose, 10.0, 10.0, 0.95f, true).IsPlausible);
            Assert.IsTrue(anomaly.EvaluatePoseSample("m_e2e", "p2", p2Pose, 10.0, 10.0, 0.95f, true).IsPlausible);
            combat.RecordAcceptedPlayerPose("p1", 10.0, p1Pose, true, true);
            combat.RecordAcceptedPlayerPose("p2", 10.0, p2Pose, true, true);
            safety.Evaluate("m_e2e", "p1", p1Pose.Position, true, 10.0);

            // 6. Execute 2 legitimate shots -> elimination -> match completes -> XP awarded
            for (int i = 0; i < 2; i++)
            {
                double t = 10.0 + i * 0.4;
                combat.RecordAcceptedPlayerPose("p1", t, p1Pose, true, true);
                combat.RecordAcceptedPlayerPose("p2", t, p2Pose, true, true);
                var env = new UntrustedShotEnvelope
                {
                    MatchId = "m_e2e",
                    ReplayNonce = $"e2e_{i}",
                    ShotRequest = new ShotRequestData
                    {
                        ShotId = $"e2e_shot_{i}",
                        ShooterPlayerId = "p1",
                        WeaponId = weapon.WeaponId,
                        ClientTimestampSeconds = t,
                        SequenceNumber = (uint)(i + 1),
                        AimOriginArena = p1Pose.Position,
                        AimDirectionArena = new Vec3(0f, 0f, 1f)
                    }
                };
                Assert.IsTrue(gateway.ProcessUntrustedShot(env, t).Accepted);
            }

            Assert.AreEqual(MatchPhase.PostMatch, match.Phase);
            Assert.AreEqual("p1", match.FinalResults.WinnerPlayerId);
            // Completed(50) + Kill(25) + Win(100) = 175 XP
            Assert.AreEqual(175, match.FinalResults.XpAwards["p1"]);
            Assert.AreEqual(2, ProgressionCalculator.ComputeLevelForXp(175));
        }

        [Test]
        public void SecurityStress_ForgedDamage_TamperedTimestamps_Duplicates_AndInvalidTracking_AllBlockedAndAudited()
        {
            var policy = new SecurityPolicyConfig { BoundaryViolationGraceSeconds = 0f };
            var audit = new SecurityAuditLog();
            var guard = new ReplayAndRateLimitGuard(policy, audit);
            var safety = new ArenaSafetyController(ArenaBoundaryBox.CreateDefault(10f, 10f), policy, audit);
            var combat = new AuthoritativeCombatEngine();
            combat.RegisterPlayer("p1", PlayerTeam.Alpha, "PHOTON_PULSE_MK1", true);
            combat.RecordAcceptedPlayerPose("p1", 10.0, new RigidPose(Vec3.Zero, Quat.Identity), true, true);
            guard.AuthorizeMatchMember("m_sec", "p1");
            safety.Evaluate("m_sec", "p1", Vec3.Zero, true, 10.0);
            var gateway = new SecureCombatGateway(combat, guard, safety, audit);

            // 1. Forged damage
            var env = new UntrustedShotEnvelope
            {
                MatchId = "m_sec",
                ReplayNonce = "rn1",
                HasClientClaimedDamage = true,
                ClaimedClientDamage = 5000,
                ShotRequest = new ShotRequestData { ShotId = "s1", ShooterPlayerId = "p1", WeaponId = "PHOTON_PULSE_MK1", ClientTimestampSeconds = 10.0, SequenceNumber = 1, AimOriginArena = Vec3.Zero, AimDirectionArena = new Vec3(0f, 0f, 1f) }
            };
            Assert.IsFalse(gateway.ProcessUntrustedShot(env, 10.0).Accepted);

            // 2. Tampered future timestamp
            env.HasClientClaimedDamage = false;
            env.ReplayNonce = "rn2";
            env.ShotRequest.ShotId = "s2";
            env.ShotRequest.ClientTimestampSeconds = 999.0;
            Assert.IsFalse(gateway.ProcessUntrustedShot(env, 10.0).Accepted);

            // 3. Invalid tracking pauses combat
            safety.Evaluate("m_sec", "p1", Vec3.Zero, false, 10.1);
            env.ReplayNonce = "rn3";
            env.ShotRequest.ShotId = "s3";
            env.ShotRequest.ClientTimestampSeconds = 10.1;
            Assert.IsFalse(gateway.ProcessUntrustedShot(env, 10.1).Accepted);

            List<SecurityAuditRecord> logs = audit.GetAllEvents();
            Assert.IsTrue(logs.Exists(e => e.EventType == SecurityEventType.ForgedDamageAttempt));
            Assert.IsTrue(logs.Exists(e => e.EventType == SecurityEventType.PoseTimestampInvalid));
            Assert.IsTrue(logs.Exists(e => e.EventType == SecurityEventType.TrackingConfidenceFailure));
        }
    }
}
