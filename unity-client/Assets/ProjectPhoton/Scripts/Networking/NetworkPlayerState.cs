using System;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Tracking;
using UnityEngine;
#if PHOTON_FUSION_2
using Fusion;
#endif

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Synchronized player state container holding all Milestone 3 replicated attributes:
    /// PlayerId, ArenaPosition, ArenaRotation, TrackingStatus, Health, Shield, Ammunition,
    /// IsAlive, Team, MatchStatus, ServerTimestamp, and SequenceNumber.
    /// Uses Fusion [Networked] properties when PHOTON_FUSION_2 is defined.
    /// </summary>
#if PHOTON_FUSION_2
    public class NetworkPlayerState : NetworkBehaviour
    {
        [Networked] public NetworkString<_64> NetPlayerId { get; set; }
        [Networked] public NetworkString<_32> NetDisplayName { get; set; }
        [Networked] public int NetSlotIndex { get; set; }
        [Networked] public Vector3 NetArenaPosition { get; set; }
        [Networked] public Quaternion NetArenaRotation { get; set; }
        [Networked] public int NetTrackingStatus { get; set; }
        [Networked] public NetworkBool NetIsCalibrated { get; set; }
        [Networked] public NetworkBool NetIsCombatAllowed { get; set; }
        [Networked] public int NetHealth { get; set; }
        [Networked] public int NetMaxHealth { get; set; }
        [Networked] public int NetShield { get; set; }
        [Networked] public int NetMaxShield { get; set; }
        [Networked] public int NetAmmunition { get; set; }
        [Networked] public int NetMagazineSize { get; set; }
        [Networked] public NetworkBool NetIsAlive { get; set; }
        [Networked] public int NetTeam { get; set; }
        [Networked] public int NetMatchStatus { get; set; }
        [Networked] public NetworkBool NetIsConnected { get; set; }
        [Networked] public double NetServerTimestamp { get; set; }
        [Networked] public uint NetSequenceNumber { get; set; }
#else
    public class NetworkPlayerState : MonoBehaviour
    {
#endif
        private PlayerNetworkSnapshot _snapshot;
        private uint _highestSequence;

        public PlayerNetworkSnapshot Snapshot => _snapshot;
        public string PlayerId => _snapshot.PlayerId ?? string.Empty;
        public bool IsConnected => _snapshot.IsConnected;

        public event Action<PlayerNetworkSnapshot> SnapshotUpdated;

        public bool ApplySnapshot(PlayerNetworkSnapshot incoming)
        {
            if (string.IsNullOrWhiteSpace(incoming.PlayerId))
            {
                return false;
            }

            if (_highestSequence > 0 && incoming.SequenceNumber < _highestSequence)
            {
                return false; // Reject stale out-of-order snapshot.
            }

            _highestSequence = incoming.SequenceNumber;
            _snapshot = incoming;

#if PHOTON_FUSION_2
            if (Object != null && Object.IsValid && HasStateAuthority)
            {
                NetPlayerId = incoming.PlayerId;
                NetDisplayName = incoming.DisplayName;
                NetSlotIndex = incoming.SlotIndex;
                NetArenaPosition = UnityPoseConversion.ToUnity(incoming.ArenaPosition);
                NetArenaRotation = UnityPoseConversion.ToUnity(incoming.ArenaRotation);
                NetTrackingStatus = (int)incoming.TrackingStatus;
                NetIsCalibrated = incoming.IsCalibrated;
                NetIsCombatAllowed = incoming.IsCombatAllowed;
                NetHealth = incoming.Health;
                NetMaxHealth = incoming.MaxHealth;
                NetShield = incoming.Shield;
                NetMaxShield = incoming.MaxShield;
                NetAmmunition = incoming.Ammunition;
                NetMagazineSize = incoming.MagazineSize;
                NetIsAlive = incoming.IsAlive;
                NetTeam = (int)incoming.Team;
                NetMatchStatus = (int)incoming.MatchStatus;
                NetIsConnected = incoming.IsConnected;
                NetServerTimestamp = incoming.ServerTimestampSeconds;
                NetSequenceNumber = incoming.SequenceNumber;
            }
#endif

            SnapshotUpdated?.Invoke(_snapshot);
            return true;
        }

#if PHOTON_FUSION_2
        public PlayerNetworkSnapshot ReadFromFusionNetworkedState()
        {
            return new PlayerNetworkSnapshot
            {
                PlayerId = NetPlayerId.ToString(),
                DisplayName = NetDisplayName.ToString(),
                SlotIndex = NetSlotIndex,
                ArenaPosition = UnityPoseConversion.ToCore(NetArenaPosition),
                ArenaRotation = UnityPoseConversion.ToCore(NetArenaRotation),
                TrackingStatus = (TrackingHealthState)NetTrackingStatus,
                IsCalibrated = NetIsCalibrated,
                IsCombatAllowed = NetIsCombatAllowed,
                Health = NetHealth,
                MaxHealth = NetMaxHealth,
                Shield = NetShield,
                MaxShield = NetMaxShield,
                Ammunition = NetAmmunition,
                MagazineSize = NetMagazineSize,
                IsAlive = NetIsAlive,
                Team = (PlayerTeam)NetTeam,
                MatchStatus = (MatchPhase)NetMatchStatus,
                IsConnected = NetIsConnected,
                ServerTimestampSeconds = NetServerTimestamp,
                SequenceNumber = NetSequenceNumber
            };
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SubmitPoseSample(Vector3 arenaPos, Quaternion arenaRot, int trackingState, NetworkBool isCalibrated, NetworkBool isCombatAllowed, double timestamp, uint sequence)
        {
            if (sequence <= _highestSequence && _highestSequence > 0)
            {
                return;
            }

            _highestSequence = sequence;
            NetArenaPosition = arenaPos;
            NetArenaRotation = arenaRot;
            NetTrackingStatus = trackingState;
            NetIsCalibrated = isCalibrated;
            NetIsCombatAllowed = isCombatAllowed;
            NetServerTimestamp = Runner.SimulationTime;
            NetSequenceNumber = sequence;

            _snapshot = ReadFromFusionNetworkedState();
            SnapshotUpdated?.Invoke(_snapshot);
        }
#endif
    }
}
