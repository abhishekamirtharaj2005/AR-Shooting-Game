using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core.Security
{
    /// <summary>
    /// Tracks replay nonces, per-player action rate limits, match membership authorization,
    /// and disconnect abuse patterns to protect dedicated game servers.
    /// </summary>
    public sealed class ReplayAndRateLimitGuard
    {
        private readonly SecurityPolicyConfig _policy;
        private readonly SecurityAuditLog _auditLog;

        // Replay nonce tracking with TTL eviction
        private readonly Dictionary<string, double> _nonceExpiry =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Queue<(string Key, double SeenAt)> _nonceOrder =
            new Queue<(string Key, double SeenAt)>();

        // Sliding window rate limiter per player/channel
        private readonly Dictionary<string, Queue<double>> _rateWindows =
            new Dictionary<string, Queue<double>>(StringComparer.Ordinal);

        // Disconnect abuse tracking
        private readonly Dictionary<string, Queue<double>> _disconnectTimes =
            new Dictionary<string, Queue<double>>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _rejoinCooldownUntil =
            new Dictionary<string, double>(StringComparer.Ordinal);

        // Match membership registry: matchId -> active authorized playerIds
        private readonly Dictionary<string, HashSet<string>> _matchMembers =
            new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        public ReplayAndRateLimitGuard(SecurityPolicyConfig policy, SecurityAuditLog auditLog = null)
        {
            _policy = policy ?? new SecurityPolicyConfig();
            _policy.ValidateAndClamp();
            _auditLog = auditLog;
        }

        public void AuthorizeMatchMember(string matchId, string playerId)
        {
            if (string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(playerId)) return;
            if (!_matchMembers.TryGetValue(matchId, out HashSet<string> members))
            {
                members = new HashSet<string>(StringComparer.Ordinal);
                _matchMembers[matchId] = members;
            }
            members.Add(playerId);
        }

        public void RevokeMatchMember(string matchId, string playerId)
        {
            if (string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(playerId)) return;
            if (_matchMembers.TryGetValue(matchId, out HashSet<string> members))
            {
                members.Remove(playerId);
            }
        }

        public bool VerifyMatchMembership(string matchId, string playerId, double serverNowSeconds, bool logOnDenied = true)
        {
            bool allowed = !string.IsNullOrWhiteSpace(matchId) &&
                           !string.IsNullOrWhiteSpace(playerId) &&
                           _matchMembers.TryGetValue(matchId, out HashSet<string> members) &&
                           members.Contains(playerId);

            if (!allowed && logOnDenied)
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.MatchMembershipDenied,
                    SecurityEventSeverity.High,
                    SecurityAction.RejectRequest,
                    "Action denied: player is not an authorized member of this match.",
                    serverNowSeconds);
            }

            return allowed;
        }

        public bool TryConsumeNonce(string matchId, string playerId, string nonce, double serverNowSeconds)
        {
            if (string.IsNullOrWhiteSpace(nonce))
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.ReplayAttackDetected,
                    SecurityEventSeverity.Warning,
                    SecurityAction.RejectRequest,
                    "Missing replay protection nonce.",
                    serverNowSeconds);
                return false;
            }

            PruneExpiredNonces(serverNowSeconds);
            string key = $"{matchId}|{playerId}|{nonce}";
            if (_nonceExpiry.ContainsKey(key))
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.ReplayAttackDetected,
                    SecurityEventSeverity.High,
                    SecurityAction.RejectRequest,
                    "Replayed request nonce detected and blocked.",
                    serverNowSeconds);
                return false;
            }

            _nonceExpiry[key] = serverNowSeconds + _policy.ReplayNonceTtlSeconds;
            _nonceOrder.Enqueue((key, serverNowSeconds));
            while (_nonceOrder.Count > _policy.MaxTrackedNonces)
            {
                var oldest = _nonceOrder.Dequeue();
                _nonceExpiry.Remove(oldest.Key);
            }

            return true;
        }

        public bool AllowRequest(string matchId, string playerId, string channel, double serverNowSeconds)
        {
            int limit = channel switch
            {
                "shot" => _policy.MaxShotRequestsPerSecond,
                "pose" => _policy.MaxPoseUpdatesPerSecond,
                _ => _policy.MaxControlRequestsPerSecond
            };

            string key = $"{matchId}|{playerId}|{channel}";
            if (!_rateWindows.TryGetValue(key, out Queue<double> window))
            {
                window = new Queue<double>();
                _rateWindows[key] = window;
            }

            while (window.Count > 0 && serverNowSeconds - window.Peek() >= 1.0)
            {
                window.Dequeue();
            }

            if (window.Count >= limit)
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.RateLimitExceeded,
                    SecurityEventSeverity.Warning,
                    SecurityAction.TempThrottle,
                    $"Exceeded rate limit ({limit}/s) on channel '{channel}'.",
                    serverNowSeconds);
                return false;
            }

            window.Enqueue(serverNowSeconds);
            return true;
        }

        public bool RecordDisconnectAndCheckAbuse(string matchId, string playerId, double serverNowSeconds)
        {
            if (string.IsNullOrWhiteSpace(playerId)) return false;
            if (!_disconnectTimes.TryGetValue(playerId, out Queue<double> history))
            {
                history = new Queue<double>();
                _disconnectTimes[playerId] = history;
            }

            history.Enqueue(serverNowSeconds);
            while (history.Count > 0 && serverNowSeconds - history.Peek() > _policy.DisconnectWindowSeconds)
            {
                history.Dequeue();
            }

            if (history.Count >= _policy.MaxDisconnectsBeforeFlag)
            {
                _rejoinCooldownUntil[playerId] = serverNowSeconds + _policy.DisconnectRejoinCooldownSeconds;
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.DisconnectAbuseDetected,
                    SecurityEventSeverity.High,
                    SecurityAction.FlagForAdminReview,
                    $"Frequent disconnects ({history.Count} within {_policy.DisconnectWindowSeconds:F0}s); temporary rejoin cooldown applied.",
                    serverNowSeconds);
                return true;
            }

            return false;
        }

        public bool IsRejoinBlocked(string playerId, double serverNowSeconds, out double remainingCooldownSeconds)
        {
            remainingCooldownSeconds = 0.0;
            if (string.IsNullOrWhiteSpace(playerId) ||
                !_rejoinCooldownUntil.TryGetValue(playerId, out double until))
            {
                return false;
            }

            if (serverNowSeconds >= until)
            {
                _rejoinCooldownUntil.Remove(playerId);
                return false;
            }

            remainingCooldownSeconds = until - serverNowSeconds;
            return true;
        }

        private void PruneExpiredNonces(double serverNowSeconds)
        {
            while (_nonceOrder.Count > 0 &&
                   serverNowSeconds - _nonceOrder.Peek().SeenAt > _policy.ReplayNonceTtlSeconds)
            {
                var expired = _nonceOrder.Dequeue();
                if (_nonceExpiry.TryGetValue(expired.Key, out double expiry) && expiry <= serverNowSeconds)
                {
                    _nonceExpiry.Remove(expired.Key);
                }
            }
        }
    }
}
