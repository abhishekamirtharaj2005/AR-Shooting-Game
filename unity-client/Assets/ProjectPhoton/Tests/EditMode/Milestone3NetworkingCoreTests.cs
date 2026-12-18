using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone3NetworkingCoreTests
    {
        private static ConnectionHandshakePayload MakeHandshake(string playerId, string displayName, string room, string token = "valid_jwt_token")
        {
            return new ConnectionHandshakePayload
            {
                ProtocolVersion = NetworkConfigData.CurrentProtocolVersion,
                PlayerId = playerId,
                DisplayName = displayName,
                RoomCode = room,
                AuthToken = token,
                EnvironmentMode = NetworkEnvironmentMode.LocalWifi
            };
        }

        [Test]
        public void TwoPlayersJoinOneMatch_AndIdentifyCorrectOpponents()
        {
            var config = new NetworkConfigData { MaxPlayers = 4, RequireAuthentication = true, RequireRoomCode = true };
            var registry = new ServerPlayerRegistry(config, "ARENA9");

            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peer1", MakeHandshake("uid_alpha", "AlphaOne", "ARENA9"), 1.0, out PlayerNetworkSnapshot p1, out bool r1, out _));
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peer2", MakeHandshake("uid_beta", "BetaTwo", "arena9"), 1.2, out PlayerNetworkSnapshot p2, out bool r2, out _));

            Assert.IsFalse(r1);
            Assert.IsFalse(r2);
            Assert.AreEqual(2, registry.ConnectedPlayerCount);
            Assert.AreNotEqual(p1.Team, p2.Team); // Balanced Alpha vs Beta teams

            List<PlayerNetworkSnapshot> opponentsOfP1 = registry.GetOpponentsFor("uid_alpha");
            Assert.AreEqual(1, opponentsOfP1.Count);
            Assert.AreEqual("uid_beta", opponentsOfP1[0].PlayerId);

            List<PlayerNetworkSnapshot> opponentsOfP2 = registry.GetOpponentsFor("uid_beta");
            Assert.AreEqual(1, opponentsOfP2.Count);
            Assert.AreEqual("uid_alpha", opponentsOfP2[0].PlayerId);
        }

        [Test]
        public void PoseUpdates_SyncWithServerTimestampsAndSequence_RejectOutOfOrder()
        {
            var registry = new ServerPlayerRegistry(new NetworkConfigData { MaxPlayers = 4 }, "RM1001");
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peer1", MakeHandshake("uid_1", "P1", "RM1001"), 10.0, out _, out _, out _));

            var sample1 = new PoseSyncSample
            {
                PlayerId = "uid_1",
                ArenaPosition = new Vec3(1.5f, 1.3f, 2.0f),
                ArenaRotation = Quat.FromYawDegrees(45f),
                TrackingStatus = TrackingHealthState.Tracking,
                IsCalibrated = true,
                IsCombatAllowed = true,
                TimestampSeconds = 10.05,
                SequenceNumber = 5
            };

            Assert.IsTrue(registry.TryApplyPoseUpdate(sample1, 10.06, out PlayerNetworkSnapshot updated1));
            Assert.AreEqual(1.5f, updated1.ArenaPosition.X, 0.001f);
            Assert.AreEqual(10.06f, (float)updated1.ServerTimestampSeconds, 0.001f);

            // Out-of-order stale sequence number (3 < 5) must be rejected
            var stale = sample1;
            stale.SequenceNumber = 3;
            stale.ArenaPosition = new Vec3(99f, 0f, 0f);
            Assert.IsFalse(registry.TryApplyPoseUpdate(stale, 10.08, out _));
        }

        [Test]
        public void RemotePoseInterpolator_InterpolatesAndRejectsStalePackets()
        {
            var interp = new RemotePoseInterpolator(interpolationBackTimeSeconds: 0.10f, maxExtrapolationSeconds: 0.05f);

            Assert.IsTrue(interp.PushSample(new PoseSyncSample
            {
                PlayerId = "uid_2",
                ArenaPosition = new Vec3(0f, 1f, 0f),
                ArenaRotation = Quat.FromYawDegrees(0f),
                TimestampSeconds = 1.0,
                SequenceNumber = 1
            }));

            Assert.IsTrue(interp.PushSample(new PoseSyncSample
            {
                PlayerId = "uid_2",
                ArenaPosition = new Vec3(2f, 1f, 0f),
                ArenaRotation = Quat.FromYawDegrees(90f),
                TimestampSeconds = 1.2,
                SequenceNumber = 2
            }));

            // Duplicate/older sequence rejected
            Assert.IsFalse(interp.PushSample(new PoseSyncSample
            {
                PlayerId = "uid_2",
                ArenaPosition = new Vec3(50f, 1f, 0f),
                ArenaRotation = Quat.Identity,
                TimestampSeconds = 1.3,
                SequenceNumber = 2
            }));

            // serverTime = 1.20, backTime = 0.10 => renderTime = 1.10 (exact midpoint)
            Assert.IsTrue(interp.TrySampleInterpolatedPose(1.20, out RigidPose mid));
            Assert.AreEqual(1.0f, mid.Position.X, 0.01f);
            Assert.AreEqual(45.0f, mid.Rotation.GetYawDegrees(), 1.0f);

            // Extrapolation must clamp to 0.05s beyond latest sample (velocity 10 m/s * 0.05s = +0.5m => 2.5m)
            Assert.IsTrue(interp.TrySampleInterpolatedPose(5.0, out RigidPose extrap));
            Assert.AreEqual(2.5f, extrap.Position.X, 0.01f);
        }

        [Test]
        public void DisconnectAndRejoin_DoesNotCreateDuplicatePlayers()
        {
            var registry = new ServerPlayerRegistry(new NetworkConfigData { MaxPlayers = 4, ReconnectGraceSeconds = 30f }, "ROOM42");
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peerA", MakeHandshake("uid_a", "Alice", "ROOM42"), 1.0, out PlayerNetworkSnapshot initialA, out _, out _));
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peerB", MakeHandshake("uid_b", "Bob", "ROOM42"), 1.1, out _, out _, out _));

            // Disconnect Bob
            Assert.IsTrue(registry.HandlePeerDisconnected("peerB", 5.0, out PlayerNetworkSnapshot droppedB));
            Assert.IsFalse(droppedB.IsConnected);
            Assert.IsFalse(droppedB.IsCombatAllowed);
            Assert.AreEqual(1, registry.ConnectedPlayerCount);
            Assert.AreEqual(2, registry.TotalSlotCount); // Slot reserved during grace window

            // Rejoin Bob with new peerKey but same authenticated PlayerId
            Assert.IsTrue(registry.TryRegisterOrReconnectPlayer("peerB_new", MakeHandshake("uid_b", "Bob", "ROOM42"), 12.0, out PlayerNetworkSnapshot rejoinedB, out bool isReconnect, out _));
            Assert.IsTrue(isReconnect);
            Assert.IsTrue(rejoinedB.IsConnected);
            Assert.AreEqual(2, registry.ConnectedPlayerCount);
            Assert.AreEqual(2, registry.TotalSlotCount); // NO duplicate player created!
            Assert.AreEqual(initialA.SlotIndex == 0 ? 1 : 0, rejoinedB.SlotIndex);

            // Grace expiry removes permanently departed player
            Assert.IsTrue(registry.HandlePeerDisconnected("peerB_new", 20.0, out _));
            registry.PruneExpiredDisconnections(55.0);
            Assert.AreEqual(1, registry.TotalSlotCount);
        }

        [Test]
        public void PlayerCap_ScalesAcross4_8_And16_AndRejectsOverflow()
        {
            foreach (int cap in new[] { 4, 8, 16 })
            {
                var config = new NetworkConfigData { MaxPlayers = cap };
                var registry = new ServerPlayerRegistry(config, "SCALE1");

                for (int i = 0; i < cap; i++)
                {
                    Assert.IsTrue(registry.TryRegisterOrReconnectPlayer($"p{i}", MakeHandshake($"uid_{i}", $"Player{i}", "SCALE1"), i, out _, out _, out _));
                }

                Assert.IsFalse(registry.TryRegisterOrReconnectPlayer("overflow", MakeHandshake("uid_extra", "Extra", "SCALE1"), 99.0, out _, out _, out HandshakeRejectReason reason));
                Assert.AreEqual(HandshakeRejectReason.ServerFull, reason);
            }
        }

        [Test]
        public void HandshakeValidation_RejectsMissingAuthOrWrongRoomCode()
        {
            var config = new NetworkConfigData { RequireAuthentication = true, RequireRoomCode = true };
            var registry = new ServerPlayerRegistry(config, "SECRET");

            Assert.AreEqual(HandshakeRejectReason.MissingAuthentication, registry.ValidateHandshake(MakeHandshake("u1", "A", "SECRET", token: ""), false));
            Assert.AreEqual(HandshakeRejectReason.InvalidRoomCode, registry.ValidateHandshake(MakeHandshake("u1", "A", "WRONG1", token: "tok"), false));
            Assert.AreEqual(HandshakeRejectReason.None, registry.ValidateHandshake(MakeHandshake("u1", "A", "secret", token: "tok"), false));
        }

        [Test]
        public void LocalAndInternetProfiles_AreIndependent()
        {
            var config = new NetworkConfigData();
            config.LocalWifiProfile.ServerAddress = "192.168.10.50";
            config.LocalWifiProfile.ServerPort = 27015;
            config.InternetProfile.ServerAddress = "photon-eu.example.invalid";
            config.InternetProfile.ServerPort = 28000;

            NetworkEndpointProfile local = config.GetProfile(NetworkEnvironmentMode.LocalWifi);
            NetworkEndpointProfile internet = config.GetProfile(NetworkEnvironmentMode.Internet);

            Assert.AreEqual("192.168.10.50", local.ServerAddress);
            Assert.AreEqual((ushort)27015, local.ServerPort);
            Assert.AreEqual("photon-eu.example.invalid", internet.ServerAddress);
            Assert.AreEqual((ushort)28000, internet.ServerPort);
        }

        [Test]
        public void HandshakePayload_RoundTrips_AndRedactsAuthTokenInLogs()
        {
            var original = MakeHandshake("firebase_uid_99", "Nova", "HX7K2P", "super_secret_token_value");
            byte[] bytes = original.ToUtf8Bytes();

            Assert.IsTrue(ConnectionHandshakePayload.TryParse(bytes, out ConnectionHandshakePayload parsed));
            Assert.AreEqual("firebase_uid_99", parsed.PlayerId);
            Assert.AreEqual("Nova", parsed.DisplayName);
            Assert.AreEqual("HX7K2P", parsed.RoomCode);
            Assert.AreEqual("super_secret_token_value", parsed.AuthToken);

            // Must NEVER leak raw token in string logs
            Assert.IsFalse(parsed.ToString().Contains("super_secret_token_value"));
            Assert.IsTrue(parsed.ToString().Contains("<redacted>"));
        }

        [Test]
        public void PoseRateLimiter_Enforces20HzCadence()
        {
            var limiter = new PoseRateLimiter(updatesPerSecond: 20); // 0.05s interval
            Assert.IsTrue(limiter.ShouldSend(0.00));
            Assert.IsFalse(limiter.ShouldSend(0.02));
            Assert.IsFalse(limiter.ShouldSend(0.04));
            Assert.IsTrue(limiter.ShouldSend(0.05));
            Assert.IsFalse(limiter.ShouldSend(0.08));
            Assert.IsTrue(limiter.ShouldSend(0.11));
        }

        [Test]
        public void ConnectionQualityCore_TracksGradeAndBackoff()
        {
            var quality = new ConnectionQualityCore(heartbeatTimeoutSeconds: 5.0f);
            quality.RecordRttSample(32f, 1.0);
            Assert.AreEqual(ConnectionQualityGrade.Excellent, quality.CurrentQuality.Grade);

            quality.Evaluate(7.0, reconnectAttempt: 2);
            Assert.AreEqual(ConnectionQualityGrade.Lost, quality.CurrentQuality.Grade);

            Assert.AreEqual(1.0f, ConnectionQualityCore.ComputeReconnectBackoffSeconds(0, 1.0f, 12.0f), 0.01f);
            Assert.AreEqual(2.0f, ConnectionQualityCore.ComputeReconnectBackoffSeconds(1, 1.0f, 12.0f), 0.01f);
            Assert.AreEqual(12.0f, ConnectionQualityCore.ComputeReconnectBackoffSeconds(6, 1.0f, 12.0f), 0.01f);
        }

        [Test]
        public void RoomCodeGenerator_CreatesValidUnambiguousCodes()
        {
            string code = RoomCodeGenerator.Generate(6);
            Assert.AreEqual(6, code.Length);
            Assert.IsTrue(RoomCodeGenerator.IsValid(code));
            Assert.IsFalse(code.Contains("0"));
            Assert.IsFalse(code.Contains("O"));
            Assert.IsFalse(code.Contains("1"));
            Assert.IsFalse(code.Contains("I"));
            Assert.IsFalse(RoomCodeGenerator.IsValid("A!"));
        }
    }
}
