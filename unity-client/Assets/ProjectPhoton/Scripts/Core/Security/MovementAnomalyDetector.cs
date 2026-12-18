using System;
using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Security
{
    /// <summary>
    /// Confidence-aware movement plausibility and pose timestamp validator.
    /// Intentionally NEVER auto-bans a player from a single noisy AR measurement;
    /// instead it tracks a decaying suspicion score across sustained high-confidence anomalies
    /// and escalates to SecurityAction.FlagForAdminReview for human adjudication.
    /// </summary>
    public sealed class MovementAnomalyDetector
    {
        private sealed class TrackState
        {
            public bool HasSample;
            public RigidPose LastAcceptedPose;
            public double LastClientTimestamp;
            public double LastServerTimestamp;
            public Vec3 LastVelocity;
            public bool HasVelocity;
            public double UnreliableUntilServerTime = -1.0;
            public float AnomalyScore;
            public readonly Queue<double> ReversalTimestamps = new Queue<double>();
        }

        private readonly SecurityPolicyConfig _policy;
        private readonly SecurityAuditLog _auditLog;
        private readonly Dictionary<string, TrackState> _players =
            new Dictionary<string, TrackState>(StringComparer.Ordinal);

        public MovementAnomalyDetector(SecurityPolicyConfig policy, SecurityAuditLog auditLog = null)
        {
            _policy = policy ?? new SecurityPolicyConfig();
            _policy.ValidateAndClamp();
            _auditLog = auditLog;
        }

        public void NotifyTrackingLossOrRecalibration(string playerId, double serverNowSeconds)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return;
            TrackState state = GetOrCreate(playerId);
            state.UnreliableUntilServerTime = serverNowSeconds + _policy.PostRecoveryGraceSeconds;
            state.HasVelocity = false;
            state.ReversalTimestamps.Clear();
        }

        public float GetAnomalyScore(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return 0f;
            return _players.TryGetValue(playerId, out TrackState state) ? state.AnomalyScore : 0f;
        }

        public void ResetPlayer(string playerId)
        {
            if (!string.IsNullOrWhiteSpace(playerId))
            {
                _players.Remove(playerId);
            }
        }

        public MovementCheckResult EvaluatePoseSample(
            string matchId,
            string playerId,
            RigidPose arenaPose,
            double clientTimestampSeconds,
            double serverNowSeconds,
            float trackingConfidence,
            bool isCalibrated)
        {
            var result = new MovementCheckResult
            {
                IsPlausible = true,
                RecommendedAction = SecurityAction.LogOnly
            };

            if (string.IsNullOrWhiteSpace(playerId))
            {
                result.IsPlausible = false;
                result.DetectedEventType = SecurityEventType.PoseTimestampInvalid;
                result.RecommendedAction = SecurityAction.RejectRequest;
                result.Reason = "Missing player identifier.";
                return result;
            }

            // 1. Structural & timestamp validation (always enforced regardless of AR confidence).
            if (!arenaPose.IsValid() ||
                double.IsNaN(clientTimestampSeconds) ||
                double.IsInfinity(clientTimestampSeconds) ||
                clientTimestampSeconds < serverNowSeconds - _policy.MaxPosePastLagSeconds ||
                clientTimestampSeconds > serverNowSeconds + _policy.MaxPoseFutureSkewSeconds)
            {
                result.IsPlausible = false;
                result.DetectedEventType = SecurityEventType.PoseTimestampInvalid;
                result.RecommendedAction = SecurityAction.RejectRequest;
                result.Reason = !arenaPose.IsValid()
                    ? "Non-finite or invalid arena pose transform."
                    : "Pose timestamp is outside allowed lag/skew bounds.";

                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.PoseTimestampInvalid,
                    SecurityEventSeverity.Warning,
                    SecurityAction.RejectRequest,
                    result.Reason,
                    serverNowSeconds,
                    trackingConfidence);
                return result;
            }

            TrackState state = GetOrCreate(playerId);

            // Decay existing suspicion over elapsed server time.
            if (state.HasSample)
            {
                double serverElapsed = Math.Max(0.0, serverNowSeconds - state.LastServerTimestamp);
                state.AnomalyScore = Math.Max(0f, state.AnomalyScore - (float)(serverElapsed * _policy.AnomalyScoreDecayPerSecond));
            }
            result.CurrentAnomalyScore = state.AnomalyScore;

            // Backwards or duplicate client timestamp check.
            if (state.HasSample && clientTimestampSeconds <= state.LastClientTimestamp)
            {
                result.IsPlausible = false;
                result.DetectedEventType = SecurityEventType.PoseTimestampInvalid;
                result.RecommendedAction = SecurityAction.RejectRequest;
                result.Reason = "Out-of-order or replayed pose timestamp.";
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.PoseTimestampInvalid,
                    SecurityEventSeverity.Warning,
                    SecurityAction.RejectRequest,
                    result.Reason,
                    serverNowSeconds,
                    trackingConfidence);
                return result;
            }

            // 2. Confidence-aware gate: NEVER penalize players during low confidence, uncalibrated state,
            //    or immediately after tracking loss / marker relocalization!
            if (!isCalibrated ||
                trackingConfidence < _policy.MinConfidenceForAnomalyScoring ||
                serverNowSeconds < state.UnreliableUntilServerTime)
            {
                result.SkippedLowConfidence = true;
                result.Reason = "Low tracking confidence or recovery grace period; skipping anomaly penalty.";
                state.LastAcceptedPose = arenaPose;
                state.LastClientTimestamp = clientTimestampSeconds;
                state.LastServerTimestamp = serverNowSeconds;
                state.HasSample = true;
                state.HasVelocity = false;
                return result;
            }

            if (!state.HasSample)
            {
                state.LastAcceptedPose = arenaPose;
                state.LastClientTimestamp = clientTimestampSeconds;
                state.LastServerTimestamp = serverNowSeconds;
                state.HasSample = true;
                return result;
            }

            double dt = Math.Max(_policy.MinPoseDeltaSeconds, clientTimestampSeconds - state.LastClientTimestamp);
            Vec3 displacement = new Vec3(
                arenaPose.Position.X - state.LastAcceptedPose.Position.X,
                arenaPose.Position.Y - state.LastAcceptedPose.Position.Y,
                arenaPose.Position.Z - state.LastAcceptedPose.Position.Z);
            float dist = displacement.Magnitude;
            float speed = dist / (float)dt;
            float angleDeg = ComputeAngularDeltaDegrees(state.LastAcceptedPose.Rotation, arenaPose.Rotation);
            float angularSpeed = angleDeg / (float)dt;

            result.MeasuredDistanceJumpMeters = dist;
            result.MeasuredSpeedMetersPerSec = speed;

            // 3. Impossible teleport jump or super-human velocity / rotation spike.
            if (dist > _policy.MaxInstantTeleportMeters ||
                speed > _policy.MaxHumanSpeedMetersPerSec ||
                angularSpeed > _policy.MaxAngularSpeedDegPerSec)
            {
                state.AnomalyScore += _policy.AnomalyScorePerHighSample;
                result.IsPlausible = false;
                result.DetectedEventType = SecurityEventType.ImpossiblePoseJump;
                result.CurrentAnomalyScore = state.AnomalyScore;

                bool escalateToReview = state.AnomalyScore >= _policy.AdminReviewAnomalyScoreThreshold;
                bool warn = state.AnomalyScore >= _policy.WarningAnomalyScoreThreshold;
                result.FlaggedForAdminReview = escalateToReview;
                result.RecommendedAction = escalateToReview
                    ? SecurityAction.FlagForAdminReview
                    : SecurityAction.RejectRequest;
                result.Reason = dist > _policy.MaxInstantTeleportMeters
                    ? $"Instant pose jump ({dist:F2} m) exceeds limit ({_policy.MaxInstantTeleportMeters:F2} m)."
                    : (speed > _policy.MaxHumanSpeedMetersPerSec
                        ? $"Movement speed ({speed:F2} m/s) exceeds limit ({_policy.MaxHumanSpeedMetersPerSec:F2} m/s)."
                        : $"Angular velocity ({angularSpeed:F0} deg/s) exceeds limit.");

                SecurityEventSeverity severity = escalateToReview
                    ? SecurityEventSeverity.High
                    : (warn ? SecurityEventSeverity.Warning : SecurityEventSeverity.Info);

                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.ImpossiblePoseJump,
                    severity,
                    result.RecommendedAction,
                    result.Reason,
                    serverNowSeconds,
                    trackingConfidence);

                // Still advance timestamps so a single spike cannot lock the detector indefinitely,
                // while rejecting the anomalous position for gameplay authority.
                state.LastClientTimestamp = clientTimestampSeconds;
                state.LastServerTimestamp = serverNowSeconds;
                state.HasVelocity = false;
                return result;
            }

            // 4. Inconsistent movement pattern (rapid high-speed velocity reversals / oscillation spoofing).
            Vec3 currentVelocity = new Vec3(
                displacement.X / (float)dt,
                displacement.Y / (float)dt,
                displacement.Z / (float)dt);

            if (state.HasVelocity && speed >= _policy.MinSpeedForReversalCheck)
            {
                float dot = currentVelocity.X * state.LastVelocity.X + currentVelocity.Z * state.LastVelocity.Z;
                if (dot < -0.5f * _policy.MinSpeedForReversalCheck * _policy.MinSpeedForReversalCheck)
                {
                    state.ReversalTimestamps.Enqueue(serverNowSeconds);
                    while (state.ReversalTimestamps.Count > 0 &&
                           serverNowSeconds - state.ReversalTimestamps.Peek() > _policy.ReversalWindowSeconds)
                    {
                        state.ReversalTimestamps.Dequeue();
                    }

                    if (state.ReversalTimestamps.Count >= _policy.MaxDirectionReversalsPerWindow)
                    {
                        state.AnomalyScore += _policy.AnomalyScorePerHighSample * 0.75f;
                        state.ReversalTimestamps.Clear();
                        bool escalate = state.AnomalyScore >= _policy.AdminReviewAnomalyScoreThreshold;
                        result.IsPlausible = false;
                        result.FlaggedForAdminReview = escalate;
                        result.CurrentAnomalyScore = state.AnomalyScore;
                        result.DetectedEventType = SecurityEventType.InconsistentMovementPattern;
                        result.RecommendedAction = escalate
                            ? SecurityAction.FlagForAdminReview
                            : SecurityAction.LogOnly;
                        result.Reason = "Repeated rapid movement direction reversals detected.";

                        _auditLog?.Record(
                            matchId,
                            playerId,
                            SecurityEventType.InconsistentMovementPattern,
                            escalate ? SecurityEventSeverity.High : SecurityEventSeverity.Warning,
                            result.RecommendedAction,
                            result.Reason,
                            serverNowSeconds,
                            trackingConfidence);
                    }
                }
            }

            state.LastAcceptedPose = arenaPose;
            state.LastClientTimestamp = clientTimestampSeconds;
            state.LastServerTimestamp = serverNowSeconds;
            state.LastVelocity = currentVelocity;
            state.HasVelocity = true;
            return result;
        }

        private TrackState GetOrCreate(string playerId)
        {
            if (!_players.TryGetValue(playerId, out TrackState state))
            {
                state = new TrackState();
                _players[playerId] = state;
            }
            return state;
        }

        private static float ComputeAngularDeltaDegrees(Quat a, Quat b)
        {
            Quat na = a.Normalized();
            Quat nb = b.Normalized();
            float dot = Math.Abs(na.X * nb.X + na.Y * nb.Y + na.Z * nb.Z + na.W * nb.W);
            dot = Math.Max(-1f, Math.Min(1f, dot));
            double radians = 2.0 * Math.Acos(dot);
            return (float)(radians * (180.0 / Math.PI));
        }
    }
}
