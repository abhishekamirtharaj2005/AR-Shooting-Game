using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core.Security
{
    /// <summary>
    /// Bounded, thread-safe in-memory audit log for discrete security, anti-cheat,
    /// and arena safety events. High-frequency valid pose ticks are never logged here.
    /// </summary>
    public sealed class SecurityAuditLog
    {
        private readonly object _lock = new object();
        private readonly int _maxEntries;
        private readonly List<SecurityAuditRecord> _entries = new List<SecurityAuditRecord>();
        private ulong _counter;

        public event Action<SecurityAuditRecord> EventLogged;

        public SecurityAuditLog(int maxEntries = 1024)
        {
            _maxEntries = Math.Max(64, maxEntries);
        }

        public SecurityAuditRecord Record(
            string matchId,
            string playerId,
            SecurityEventType eventType,
            SecurityEventSeverity severity,
            SecurityAction recommendedAction,
            string description,
            double timestampSeconds,
            float trackingConfidence = 1.0f)
        {
            SecurityAuditRecord entry;
            lock (_lock)
            {
                _counter++;
                entry = new SecurityAuditRecord
                {
                    EventId = $"sec_{_counter:D8}",
                    MatchId = matchId ?? string.Empty,
                    PlayerId = playerId ?? string.Empty,
                    EventType = eventType,
                    Severity = severity,
                    TrackingConfidence = trackingConfidence,
                    RecommendedAction = recommendedAction,
                    Description = description ?? string.Empty,
                    TimestampSeconds = timestampSeconds
                };

                _entries.Add(entry);
                if (_entries.Count > _maxEntries)
                {
                    _entries.RemoveAt(0);
                }
            }

            EventLogged?.Invoke(entry);
            return entry;
        }

        public List<SecurityAuditRecord> GetAllEvents()
        {
            lock (_lock)
            {
                return new List<SecurityAuditRecord>(_entries);
            }
        }

        public List<SecurityAuditRecord> GetEventsForPlayer(string playerId)
        {
            var result = new List<SecurityAuditRecord>();
            if (string.IsNullOrWhiteSpace(playerId)) return result;

            lock (_lock)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (string.Equals(_entries[i].PlayerId, playerId, StringComparison.Ordinal))
                    {
                        result.Add(_entries[i]);
                    }
                }
            }

            return result;
        }

        public int Count => GetCount();

        private int GetCount()
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
            }
        }
    }
}
