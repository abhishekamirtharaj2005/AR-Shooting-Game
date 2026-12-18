using ProjectPhoton.Core.Combat;

namespace ProjectPhoton.Core.Security
{
    /// <summary>
    /// Security gateway layered cleanly around AuthoritativeCombatEngine.
    /// Rejects forged client damage claims, enforces match membership, replay nonces,
    /// rate limits, and arena safety pauses, and records structured security audit events
    /// without altering AuthoritativeCombatEngine's core combat rules.
    /// </summary>
    public sealed class SecureCombatGateway
    {
        private readonly AuthoritativeCombatEngine _combatEngine;
        private readonly ReplayAndRateLimitGuard _guard;
        private readonly ArenaSafetyController _safetyController;
        private readonly SecurityAuditLog _auditLog;

        public SecureCombatGateway(
            AuthoritativeCombatEngine combatEngine,
            ReplayAndRateLimitGuard guard,
            ArenaSafetyController safetyController,
            SecurityAuditLog auditLog)
        {
            _combatEngine = combatEngine;
            _guard = guard;
            _safetyController = safetyController;
            _auditLog = auditLog;
        }

        public ShotResolutionResult ProcessUntrustedShot(UntrustedShotEnvelope envelope, double serverNowSeconds)
        {
            string matchId = envelope.MatchId ?? string.Empty;
            string playerId = envelope.ShotRequest.ShooterPlayerId ?? string.Empty;

            // 1. Explicitly reject and audit forged damage tampering attempts!
            if (envelope.HasClientClaimedDamage)
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.ForgedDamageAttempt,
                    SecurityEventSeverity.Critical,
                    SecurityAction.FlagForAdminReview,
                    $"Client attempted to inject forged damage field ({envelope.ClaimedClientDamage}); request rejected.",
                    serverNowSeconds);

                return BuildRejected(envelope.ShotRequest, ShotRejectReason.InvalidDirection, serverNowSeconds);
            }

            // 2. Match membership authorization.
            if (!_guard.VerifyMatchMembership(matchId, playerId, serverNowSeconds))
            {
                return BuildRejected(envelope.ShotRequest, ShotRejectReason.Unauthenticated, serverNowSeconds);
            }

            // 3. Arena safety & tracking pause gate.
            if (_safetyController != null && _safetyController.IsCombatPaused)
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.TrackingConfidenceFailure,
                    SecurityEventSeverity.Info,
                    SecurityAction.PauseCombat,
                    $"Shot blocked while safety pause active ({_safetyController.ActiveReasons}).",
                    serverNowSeconds);

                return BuildRejected(envelope.ShotRequest, ShotRejectReason.UnreliableTracking, serverNowSeconds);
            }

            // 4. Per-player shot rate limiting.
            if (!_guard.AllowRequest(matchId, playerId, "shot", serverNowSeconds))
            {
                return BuildRejected(envelope.ShotRequest, ShotRejectReason.CooldownActive, serverNowSeconds);
            }

            // 5. Replay attack nonce check.
            if (!_guard.TryConsumeNonce(matchId, playerId, envelope.ReplayNonce, serverNowSeconds))
            {
                return BuildRejected(envelope.ShotRequest, ShotRejectReason.DuplicateShot, serverNowSeconds);
            }

            // 6. Delegate to authoritative combat engine (server calculates damage strictly from weapon catalog).
            ShotResolutionResult result = _combatEngine.ProcessShotRequest(envelope.ShotRequest, serverNowSeconds);

            if (!result.Accepted)
            {
                AuditCombatRejection(matchId, playerId, result, serverNowSeconds);
            }

            return result;
        }

        private void AuditCombatRejection(string matchId, string playerId, ShotResolutionResult result, double serverNowSeconds)
        {
            SecurityEventType? evType = result.RejectReason switch
            {
                ShotRejectReason.CooldownActive => SecurityEventType.InvalidFireRate,
                ShotRejectReason.DuplicateShot => SecurityEventType.DuplicateShotEvent,
                ShotRejectReason.InvalidSequence => SecurityEventType.InvalidShotSequence,
                ShotRejectReason.InvalidWeaponId => SecurityEventType.InvalidWeaponId,
                ShotRejectReason.EmptyMagazine => SecurityEventType.OutOfAmmoAttempt,
                ShotRejectReason.TimestampOutOfRange => SecurityEventType.PoseTimestampInvalid,
                ShotRejectReason.UnreliableTracking => SecurityEventType.TrackingConfidenceFailure,
                ShotRejectReason.Unauthenticated => SecurityEventType.MatchMembershipDenied,
                _ => null
            };

            if (evType.HasValue)
            {
                SecurityEventSeverity severity = evType.Value == SecurityEventType.InvalidWeaponId ||
                                                 evType.Value == SecurityEventType.InvalidShotSequence
                    ? SecurityEventSeverity.High
                    : SecurityEventSeverity.Warning;

                _auditLog?.Record(
                    matchId,
                    playerId,
                    evType.Value,
                    severity,
                    SecurityAction.RejectRequest,
                    $"Authoritative combat rejected shot '{result.ShotId}': {result.RejectReason}.",
                    serverNowSeconds);
            }
        }

        private static ShotResolutionResult BuildRejected(ShotRequestData req, ShotRejectReason reason, double serverNowSeconds)
        {
            return new ShotResolutionResult
            {
                ShotId = req.ShotId ?? string.Empty,
                ShooterPlayerId = req.ShooterPlayerId ?? string.Empty,
                WeaponId = req.WeaponId ?? string.Empty,
                Accepted = false,
                RejectReason = reason,
                DidHit = false,
                ServerTimestampSeconds = serverNowSeconds
            };
        }
    }
}
