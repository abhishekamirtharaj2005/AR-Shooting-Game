using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Combat
{
    /// <summary>
    /// Bounded time-ordered ring buffer of server-accepted player poses for lag compensation.
    /// Rejects invalid poses and supports linear/SLERP interpolation at rewind timestamps.
    /// </summary>
    public sealed class PoseHistoryBuffer
    {
        public struct Entry
        {
            public double TimestampSeconds;
            public RigidPose ArenaPose;
            public bool IsCalibrated;
            public bool IsCombatAllowed;
        }

        private readonly List<Entry> _entries = new List<Entry>(64);
        private readonly float _maxDurationSeconds;
        private readonly int _maxSamples;

        public int Count => _entries.Count;

        public PoseHistoryBuffer(float maxDurationSeconds = 1.0f, int maxSamples = 64)
        {
            _maxDurationSeconds = Math.Max(0.1f, maxDurationSeconds);
            _maxSamples = Math.Max(4, maxSamples);
        }

        public void RecordPose(double timestampSeconds, RigidPose arenaPose, bool isCalibrated, bool isCombatAllowed)
        {
            if (!arenaPose.IsValid())
            {
                return;
            }

            if (_entries.Count > 0 && timestampSeconds < _entries[_entries.Count - 1].TimestampSeconds)
            {
                return;
            }

            _entries.Add(new Entry
            {
                TimestampSeconds = timestampSeconds,
                ArenaPose = arenaPose.Normalized(),
                IsCalibrated = isCalibrated,
                IsCombatAllowed = isCombatAllowed
            });

            Prune(timestampSeconds);
        }

        public bool TrySampleAt(double targetTimestampSeconds, out Entry sampled)
        {
            if (_entries.Count == 0)
            {
                sampled = default;
                return false;
            }

            if (_entries.Count == 1 || targetTimestampSeconds <= _entries[0].TimestampSeconds)
            {
                sampled = _entries[0];
                return true;
            }

            Entry last = _entries[_entries.Count - 1];
            if (targetTimestampSeconds >= last.TimestampSeconds)
            {
                sampled = last;
                return true;
            }

            for (int i = 0; i < _entries.Count - 1; i++)
            {
                Entry a = _entries[i];
                Entry b = _entries[i + 1];
                if (targetTimestampSeconds >= a.TimestampSeconds && targetTimestampSeconds <= b.TimestampSeconds)
                {
                    double span = b.TimestampSeconds - a.TimestampSeconds;
                    float t = span > 1e-5 ? (float)((targetTimestampSeconds - a.TimestampSeconds) / span) : 1f;
                    sampled = new Entry
                    {
                        TimestampSeconds = targetTimestampSeconds,
                        ArenaPose = RigidPose.LerpSlerp(a.ArenaPose, b.ArenaPose, t, t),
                        IsCalibrated = a.IsCalibrated && b.IsCalibrated,
                        IsCombatAllowed = a.IsCombatAllowed && b.IsCombatAllowed
                    };
                    return true;
                }
            }

            sampled = last;
            return true;
        }

        public void Clear() => _entries.Clear();

        private void Prune(double newestTimestamp)
        {
            while (_entries.Count > _maxSamples)
            {
                _entries.RemoveAt(0);
            }

            double cutoff = newestTimestamp - _maxDurationSeconds;
            while (_entries.Count > 2 && _entries[0].TimestampSeconds < cutoff)
            {
                _entries.RemoveAt(0);
            }
        }
    }
}
