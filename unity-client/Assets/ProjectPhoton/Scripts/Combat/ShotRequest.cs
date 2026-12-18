using System;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Networking;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Combat
{
    /// <summary>
    /// Serializable client-to-server virtual shot request.
    /// Intentionally contains NO authoritative damage or hit-result fields;
    /// any spoofed payload metadata appended by a malicious client is strictly ignored on the server.
    /// </summary>
    [Serializable]
    public sealed class ShotRequest
    {
        public string ShotId = string.Empty;
        public string ShooterPlayerId = string.Empty;
        public string WeaponId = string.Empty;
        public double ClientTimestampSeconds;
        public uint SequenceNumber;
        public Vec3 AimOriginArena;
        public Vec3 AimDirectionArena;

        public ShotRequestData ToCoreData()
        {
            return new ShotRequestData
            {
                ShotId = ShotId ?? string.Empty,
                ShooterPlayerId = ShooterPlayerId ?? string.Empty,
                WeaponId = WeaponId ?? string.Empty,
                ClientTimestampSeconds = ClientTimestampSeconds,
                SequenceNumber = SequenceNumber,
                AimOriginArena = AimOriginArena,
                AimDirectionArena = AimDirectionArena
            };
        }

        public NetworkCombatEvent ToNetworkEvent()
        {
            return new NetworkCombatEvent
            {
                EventId = ShotId,
                EventType = NetworkCombatEventType.FireIntent,
                SourcePlayerId = ShooterPlayerId,
                WeaponId = WeaponId,
                ArenaOrigin = AimOriginArena,
                ArenaDirection = AimDirectionArena,
                ServerTimestampSeconds = ClientTimestampSeconds,
                SequenceNumber = SequenceNumber
            };
        }

        /// <summary>
        /// Builds a camera-centered shot request in Shared Arena Coordinates from the player's current pose.
        /// </summary>
        public static ShotRequest CreateFromCameraPose(
            string playerId,
            string weaponId,
            RigidPose cameraArenaPose,
            double clientTimestampSeconds,
            uint sequenceNumber)
        {
            Vec3 forward = cameraArenaPose.Rotation.Normalized() * Vec3.Forward;
            return new ShotRequest
            {
                ShotId = Guid.NewGuid().ToString("N"),
                ShooterPlayerId = playerId ?? string.Empty,
                WeaponId = weaponId ?? string.Empty,
                ClientTimestampSeconds = clientTimestampSeconds,
                SequenceNumber = sequenceNumber,
                AimOriginArena = cameraArenaPose.Position,
                AimDirectionArena = forward
            };
        }
    }
}
