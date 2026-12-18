using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Networking;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectPhoton.Tests.PlayMode
{
    public class Milestone3NetworkingIntegrationTests
    {
        private sealed class FakeAuthProvider : INetworkAuthProvider
        {
            public bool IsAuthenticated => true;
            public string PlayerId { get; }
            public string DisplayName { get; }

            public FakeAuthProvider(string playerId, string displayName)
            {
                PlayerId = playerId;
                DisplayName = displayName;
            }

            public Task<string> GetValidAuthTokenAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult($"token_for_{PlayerId}");
        }

        private sealed class FakeTransport : INetworkTransport
        {
            public bool IsSdkAvailable => true;
            public NetworkConnectionState ConnectionState { get; private set; } = NetworkConnectionState.Disconnected;
            public NetworkPeerRole Role { get; private set; } = NetworkPeerRole.Client;
            public string ActiveRoomCode { get; private set; } = string.Empty;
            public double ServerTimeSeconds { get; set; } = 1.0;
            public float LocalRttMs { get; set; } = 24f;

            public MatchSessionRequest LastRequest { get; private set; }
            public List<NetworkCombatEvent> SentEvents { get; } = new List<NetworkCombatEvent>();
            public List<PoseSyncSample> SentPoses { get; } = new List<PoseSyncSample>();

            public event Action<NetworkConnectionState> ConnectionStateChanged;
            public event Action<string, string> PlayerPeerConnected { add { } remove { } }
            public event Action<string> PlayerPeerDisconnected { add { } remove { } }
            public event Action<PoseSyncSample> PoseSampleReceived;
            public event Action<PlayerNetworkSnapshot> PlayerSnapshotReceived;
            public event Action<NetworkCombatEvent> CombatEventReceived;
            public event Action<string> TransportError { add { } remove { } }

            public Task<bool> StartDedicatedServerAsync(MatchSessionRequest request, CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                Role = NetworkPeerRole.DedicatedServer;
                ActiveRoomCode = request.RoomCode;
                ConnectionState = NetworkConnectionState.Connected;
                ConnectionStateChanged?.Invoke(ConnectionState);
                return Task.FromResult(true);
            }

            public Task<bool> ConnectClientAsync(MatchSessionRequest request, CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                Role = NetworkPeerRole.Client;
                ActiveRoomCode = request.RoomCode;
                ConnectionState = NetworkConnectionState.Connected;
                ConnectionStateChanged?.Invoke(ConnectionState);
                return Task.FromResult(true);
            }

            public Task DisconnectAsync(CancellationToken cancellationToken = default)
            {
                ConnectionState = NetworkConnectionState.Disconnected;
                ActiveRoomCode = string.Empty;
                ConnectionStateChanged?.Invoke(ConnectionState);
                return Task.CompletedTask;
            }

            public void SendPoseSample(PoseSyncSample sample) => SentPoses.Add(sample);
            public void SendCombatEvent(NetworkCombatEvent combatEvent) => SentEvents.Add(combatEvent);
            public void BroadcastPlayerSnapshot(PlayerNetworkSnapshot snapshot) => PlayerSnapshotReceived?.Invoke(snapshot);
            public void SimulateInboundEvent(NetworkCombatEvent ev) => CombatEventReceived?.Invoke(ev);
        }

        [UnityTest]
        public IEnumerator NetworkManager_LocalAndInternetJoin_UsesIndependentConfigsAndDeduplicatesEvents()
        {
            var config = NetworkConfiguration.CreateRuntimeDefault();
            config.Data.LocalWifiProfile.ServerAddress = "192.168.50.10";
            config.Data.LocalWifiProfile.ServerPort = 27015;
            config.Data.InternetProfile.ServerAddress = "cloud-arena.example.invalid";
            config.Data.InternetProfile.ServerPort = 28015;

            var hostGo = new GameObject("NetTestHost");
            var netMgr = hostGo.AddComponent<NetworkManager>();
            var sessionMgr = hostGo.AddComponent<NetworkSessionManager>();
            var matchMgr = hostGo.AddComponent<MatchmakingManager>();
            var eventMgr = hostGo.AddComponent<NetworkEventManager>();
            var qualityMon = hostGo.AddComponent<ConnectionQualityMonitor>();
            var transport = new FakeTransport();
            var auth = new FakeAuthProvider("uid_phone_a", "PhoneA");

            netMgr.ConfigureServices(config, transport, sessionMgr, matchMgr, eventMgr, qualityMon, auth);

            // Local Wi-Fi join
            var localJoinTask = netMgr.JoinMatchAsync(NetworkEnvironmentMode.LocalWifi, "LAN123");
            while (!localJoinTask.IsCompleted) yield return null;
            Assert.IsTrue(localJoinTask.Result);
            Assert.AreEqual("192.168.50.10", transport.LastRequest.Endpoint.ServerAddress);
            Assert.AreEqual((ushort)27015, transport.LastRequest.Endpoint.ServerPort);

            // Internet join uses separate config
            var netJoinTask = netMgr.JoinMatchAsync(NetworkEnvironmentMode.Internet, "WEB456");
            while (!netJoinTask.IsCompleted) yield return null;
            Assert.IsTrue(netJoinTask.Result);
            Assert.AreEqual("cloud-arena.example.invalid", transport.LastRequest.Endpoint.ServerAddress);
            Assert.AreEqual((ushort)28015, transport.LastRequest.Endpoint.ServerPort);

            // Duplicate combat event suppressed cleanly
            int receivedCount = 0;
            eventMgr.CombatEventReceived += _ => receivedCount++;
            var ev = new NetworkCombatEvent { EventId = "ev_001", EventType = NetworkCombatEventType.FireIntent, SourcePlayerId = "uid_phone_a" };
            transport.SimulateInboundEvent(ev);
            transport.SimulateInboundEvent(ev);
            yield return null;
            Assert.AreEqual(1, receivedCount);

            UnityEngine.Object.Destroy(hostGo);
        }
    }
}
