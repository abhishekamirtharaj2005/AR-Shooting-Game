using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Networking
{
    /// <summary>
    /// Immediate reliable event dispatcher for combat intents (fire, reload),
    /// match phase changes, and player lifecycle events.
    /// Bypassed from the 15-20 Hz pose synchronization throttle so combat events transmit instantly.
    /// </summary>
    public class NetworkEventManager : MonoBehaviour, INetworkEventBus
    {
        private INetworkTransport _transport;
        private readonly HashSet<string> _seenEventIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenOrder = new Queue<string>(128);
        private const int MaxDedupeHistory = 256;

        public event Action<NetworkCombatEvent> CombatEventReceived;

        public void Configure(INetworkTransport transport)
        {
            _transport = transport;
        }

        public void TransmitImmediate(NetworkCombatEvent combatEvent)
        {
            if (string.IsNullOrWhiteSpace(combatEvent.EventId))
            {
                combatEvent.EventId = Guid.NewGuid().ToString("N");
            }

            if (combatEvent.ServerTimestampSeconds <= 0.0)
            {
                combatEvent.ServerTimestampSeconds = _transport != null
                    ? _transport.ServerTimeSeconds
                    : Time.realtimeSinceStartupAsDouble;
            }

            _transport?.SendCombatEvent(combatEvent);
        }

        public void DispatchLocalOrInbound(NetworkCombatEvent combatEvent)
        {
            if (!string.IsNullOrWhiteSpace(combatEvent.EventId))
            {
                if (!_seenEventIds.Add(combatEvent.EventId))
                {
                    return; // Duplicate packet suppressed cleanly.
                }

                _seenOrder.Enqueue(combatEvent.EventId);
                while (_seenOrder.Count > MaxDedupeHistory)
                {
                    string expired = _seenOrder.Dequeue();
                    _seenEventIds.Remove(expired);
                }
            }

            CombatEventReceived?.Invoke(combatEvent);
        }

        public void ClearHistory()
        {
            _seenEventIds.Clear();
            _seenOrder.Clear();
        }
    }
}
