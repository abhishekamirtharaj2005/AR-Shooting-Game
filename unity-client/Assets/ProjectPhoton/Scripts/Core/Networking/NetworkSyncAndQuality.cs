using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Networking
{
    /// <summary>
    /// Time-buffered remote player state interpolator rejecting out-of-order sequence numbers
    /// and smoothing 15-20 Hz pose snapshots with bounded extrapolation.
    /// </summary>
    public sealed class RemotePoseInterpolator
    {
        private readonly List<PoseSyncSample> _buffer = new List<PoseSyncSample>(32);
        private readonly float _interpolationBackTime;
        private readonly float _maxExtrapolationSeconds;
        private uint _highestSequenceReceived;
        private bool _hasAnySample;

        public int BufferedCount => _buffer.Count;
        public uint HighestSequenceReceived => _highestSequenceReceived;

        public RemotePoseInterpolator(float interpolationBackTimeSeconds = 0.12f, float maxExtrapolationSeconds = 0.08f)
        {
            _interpolationBackTime = Math.Max(0.02f, interpolationBackTimeSeconds);
            _maxExtrapolationSeconds = Math.Max(0f, maxExtrapolationSeconds);
        }

        public void Clear()
        {
            _buffer.Clear();
            _highestSequenceReceived = 0;
            _hasAnySample = false;
        }

        public bool PushSample(PoseSyncSample sample)
        {
            if (!sample.ArenaPosition.IsFinite || !sample.ArenaRotation.IsValidRotation())
            {
                return false;
            }

            // Reject duplicate or out-of-order stale sequence numbers.
            if (_hasAnySample && sample.SequenceNumber <= _highestSequenceReceived)
            {
                return false;
            }

            if (_hasAnySample && sample.TimestampSeconds < _buffer[_buffer.Count - 1].TimestampSeconds)
            {
                return false;
            }

            sample.ArenaRotation = sample.ArenaRotation.Normalized();
            _buffer.Add(sample);
            _highestSequenceReceived = sample.SequenceNumber;
            _hasAnySample = true;

            while (_buffer.Count > 32)
            {
                _buffer.RemoveAt(0);
            }

            return true;
        }

        public bool TrySampleInterpolatedPose(double estimatedServerTimeSeconds, out RigidPose interpolatedPose)
        {
            if (_buffer.Count == 0)
            {
                interpolatedPose = RigidPose.Identity;
                return false;
            }

            if (_buffer.Count == 1)
            {
                interpolatedPose = new RigidPose(_buffer[0].ArenaPosition, _buffer[0].ArenaRotation);
                return true;
            }

            double renderTime = estimatedServerTimeSeconds - _interpolationBackTime;

            if (renderTime <= _buffer[0].TimestampSeconds)
            {
                interpolatedPose = new RigidPose(_buffer[0].ArenaPosition, _buffer[0].ArenaRotation);
                return true;
            }

            // Interpolate between surrounding snapshots
            for (int i = 0; i < _buffer.Count - 1; i++)
            {
                PoseSyncSample a = _buffer[i];
                PoseSyncSample b = _buffer[i + 1];
                if (renderTime >= a.TimestampSeconds && renderTime <= b.TimestampSeconds)
                {
                    double span = b.TimestampSeconds - a.TimestampSeconds;
                    float t = span > 1e-5 ? (float)((renderTime - a.TimestampSeconds) / span) : 1f;
                    interpolatedPose = new RigidPose(
                        Vec3.Lerp(a.ArenaPosition, b.ArenaPosition, t),
                        Quat.Slerp(a.ArenaRotation, b.ArenaRotation, t));
                    return true;
                }
            }

            // Bounded linear extrapolation on brief packet gaps (clamped so players never fly through walls)
            PoseSyncSample prev = _buffer[_buffer.Count - 2];
            PoseSyncSample latest = _buffer[_buffer.Count - 1];
            double extraDt = Math.Min(_maxExtrapolationSeconds, Math.Max(0.0, renderTime - latest.TimestampSeconds));
            double pairDt = latest.TimestampSeconds - prev.TimestampSeconds;

            if (extraDt > 0.0 && pairDt > 1e-4)
            {
                Vec3 velocity = (latest.ArenaPosition - prev.ArenaPosition) * (float)(1.0 / pairDt);
                Vec3 extrapolatedPos = latest.ArenaPosition + velocity * (float)extraDt;
                interpolatedPose = new RigidPose(extrapolatedPos, latest.ArenaRotation);
                return true;
            }

            interpolatedPose = new RigidPose(latest.ArenaPosition, latest.ArenaRotation);
            return true;
        }
    }

    /// <summary>
    /// Enforces target 15-20 Hz pose synchronization transmission cadence without throttling combat events.
    /// </summary>
    public sealed class PoseRateLimiter
    {
        private double _minIntervalSeconds;
        private double _lastSentTimestamp = -1.0;

        public PoseRateLimiter(int updatesPerSecond = 20)
        {
            SetRateHz(updatesPerSecond);
        }

        public void SetRateHz(int updatesPerSecond)
        {
            int clamped = updatesPerSecond < 1 ? 1 : (updatesPerSecond > 60 ? 60 : updatesPerSecond);
            _minIntervalSeconds = 1.0 / clamped;
        }

        public bool ShouldSend(double nowSeconds)
        {
            if (_lastSentTimestamp < 0.0 || nowSeconds - _lastSentTimestamp >= _minIntervalSeconds)
            {
                _lastSentTimestamp = nowSeconds;
                return true;
            }

            return false;
        }

        public void Reset() => _lastSentTimestamp = -1.0;
    }

    /// <summary>
    /// Computes rolling RTT, jitter, packet loss percentage, connection grade, and exponential reconnect backoff.
    /// </summary>
    public sealed class ConnectionQualityCore : IConnectionQualityService
    {
        private readonly float _heartbeatTimeoutSeconds;
        private float _smoothedRttMs;
        private float _smoothedJitterMs;
        private float _lastRttMs;
        private bool _hasRtt;
        private int _totalPackets;
        private int _droppedPackets;
        private double _lastServerPacketTime = -1.0;
        private int _reconnectAttempt;

        public ConnectionQualitySnapshot CurrentQuality { get; private set; }
        public event Action<ConnectionQualitySnapshot> QualityUpdated;

        public ConnectionQualityCore(float heartbeatTimeoutSeconds = 6.0f)
        {
            _heartbeatTimeoutSeconds = Math.Max(1f, heartbeatTimeoutSeconds);
        }

        public void RecordRttSample(float rttMs, double nowSeconds)
        {
            if (float.IsNaN(rttMs) || rttMs < 0f)
            {
                return;
            }

            if (!_hasRtt)
            {
                _smoothedRttMs = rttMs;
                _smoothedJitterMs = 0f;
                _hasRtt = true;
            }
            else
            {
                float diff = Math.Abs(rttMs - _lastRttMs);
                _smoothedJitterMs += (diff - _smoothedJitterMs) * 0.15f;
                _smoothedRttMs += (rttMs - _smoothedRttMs) * 0.2f;
            }

            _lastRttMs = rttMs;
            _lastServerPacketTime = nowSeconds;
            Publish(nowSeconds);
        }

        public void RecordPacketLoss(bool dropped)
        {
            _totalPackets++;
            if (dropped) _droppedPackets++;
        }

        public void RecordServerPacketReceived(double nowSeconds)
        {
            _lastServerPacketTime = nowSeconds;
            Publish(nowSeconds);
        }

        public void Evaluate(double nowSeconds, int reconnectAttempt = 0)
        {
            _reconnectAttempt = reconnectAttempt;
            Publish(nowSeconds);
        }

        public static float ComputeReconnectBackoffSeconds(int attempt, float baseDelay, float maxDelay)
        {
            int safeAttempt = attempt < 0 ? 0 : Math.Min(attempt, 10);
            double delay = baseDelay * Math.Pow(2.0, safeAttempt);
            return (float)Math.Min(maxDelay, Math.Max(baseDelay, delay));
        }

        private void Publish(double nowSeconds)
        {
            float lossPct = _totalPackets > 0 ? (float)_droppedPackets / _totalPackets * 100f : 0f;
            float age = _lastServerPacketTime >= 0.0 ? (float)Math.Max(0.0, nowSeconds - _lastServerPacketTime) : 0f;

            ConnectionQualityGrade grade;
            if (_lastServerPacketTime >= 0.0 && age >= _heartbeatTimeoutSeconds)
            {
                grade = ConnectionQualityGrade.Lost;
            }
            else if (!_hasRtt)
            {
                grade = ConnectionQualityGrade.Unknown;
            }
            else if (_smoothedRttMs <= 45f && lossPct <= 1f)
            {
                grade = ConnectionQualityGrade.Excellent;
            }
            else if (_smoothedRttMs <= 90f && lossPct <= 3f)
            {
                grade = ConnectionQualityGrade.Good;
            }
            else if (_smoothedRttMs <= 160f && lossPct <= 8f)
            {
                grade = ConnectionQualityGrade.Fair;
            }
            else
            {
                grade = ConnectionQualityGrade.Poor;
            }

            CurrentQuality = new ConnectionQualitySnapshot
            {
                RttMs = _smoothedRttMs,
                JitterMs = _smoothedJitterMs,
                PacketLossPercent = lossPct,
                SecondsSinceLastPacket = age,
                Grade = grade,
                ReconnectAttempt = _reconnectAttempt
            };
            QualityUpdated?.Invoke(CurrentQuality);
        }
    }
}
