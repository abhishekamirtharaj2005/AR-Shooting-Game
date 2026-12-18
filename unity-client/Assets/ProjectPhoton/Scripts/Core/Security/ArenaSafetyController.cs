using System;
using ProjectPhoton.Core.Tracking;

namespace ProjectPhoton.Core.Security
{
    /// <summary>
    /// Arena physical safety & play-boundary controller.
    /// Evaluates boundaries ONLY when AR localization is reliable, pauses combat when unsafe,
    /// prompts players to stop before looking at their screen, and supports immediate emergency stop/pause.
    /// </summary>
    public sealed class ArenaSafetyController
    {
        private readonly SecurityPolicyConfig _policy;
        private readonly SecurityAuditLog _auditLog;
        private ArenaBoundaryBox _boundary;

        private bool _emergencyStopped;
        private bool _manuallyPaused;
        private bool _lookUpWarningActive;
        private bool _trackingUnreliable;
        private bool _outOfBounds;
        private double _outOfBoundsSinceSeconds = -1.0;

        public ArenaBoundaryBox Boundary => _boundary;
        public bool IsCombatPaused => ActiveReasons != SafetyPauseReason.None;
        public SafetyPauseReason ActiveReasons { get; private set; } = SafetyPauseReason.None;

        public event Action<SafetyEvaluationResult> SafetyStateChanged;

        public ArenaSafetyController(
            ArenaBoundaryBox boundary,
            SecurityPolicyConfig policy,
            SecurityAuditLog auditLog = null)
        {
            _boundary = boundary;
            _boundary.ValidateAndClamp();
            _policy = policy ?? new SecurityPolicyConfig();
            _policy.ValidateAndClamp();
            _auditLog = auditLog;
        }

        public void SetBoundary(ArenaBoundaryBox boundary)
        {
            boundary.ValidateAndClamp();
            _boundary = boundary;
        }

        public SafetyEvaluationResult Evaluate(
            string matchId,
            string playerId,
            Vec3 arenaPosition,
            bool isTrackingReliable,
            double serverNowSeconds)
        {
            bool wasPaused = IsCombatPaused;
            SafetyPauseReason prevReasons = ActiveReasons;

            _trackingUnreliable = _policy.PauseCombatOnUnreliableTracking && !isTrackingReliable;

            bool inWarningZone = false;
            float distanceOutside = 0f;

            // Only evaluate physical boundary violations when positioning is reliable!
            if (isTrackingReliable && arenaPosition.IsFinite)
            {
                inWarningZone = _boundary.IsInWarningZone(arenaPosition);
                distanceOutside = _boundary.DistanceOutsideMeters(arenaPosition);
                if (distanceOutside > 0f)
                {
                    if (_outOfBoundsSinceSeconds < 0.0)
                    {
                        _outOfBoundsSinceSeconds = serverNowSeconds;
                    }

                    bool exceededGrace = (serverNowSeconds - _outOfBoundsSinceSeconds) >= _policy.BoundaryViolationGraceSeconds;
                    if (exceededGrace && !_outOfBounds)
                    {
                        _outOfBounds = true;
                        _auditLog?.Record(
                            matchId,
                            playerId,
                            SecurityEventType.ArenaBoundaryViolation,
                            SecurityEventSeverity.Warning,
                            _policy.PauseCombatOnBoundaryViolation ? SecurityAction.PauseCombat : SecurityAction.LogOnly,
                            $"Player exited approved arena boundary by {distanceOutside:F2} m.",
                            serverNowSeconds);
                    }
                }
                else
                {
                    _outOfBoundsSinceSeconds = -1.0;
                    _outOfBounds = false;
                }
            }
            else
            {
                _outOfBoundsSinceSeconds = -1.0;
                _outOfBounds = false;
            }

            if (_trackingUnreliable && (prevReasons & SafetyPauseReason.TrackingUnreliable) == 0)
            {
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.TrackingConfidenceFailure,
                    SecurityEventSeverity.Warning,
                    SecurityAction.PauseCombat,
                    "Combat paused because AR tracking localization became unreliable.",
                    serverNowSeconds,
                    0f);
            }

            SafetyPauseReason reasons = SafetyPauseReason.None;
            if (_trackingUnreliable) reasons |= SafetyPauseReason.TrackingUnreliable;
            if (_outOfBounds && _policy.PauseCombatOnBoundaryViolation) reasons |= SafetyPauseReason.OutOfBounds;
            if (_lookUpWarningActive) reasons |= SafetyPauseReason.LookUpWarning;
            if (_emergencyStopped) reasons |= SafetyPauseReason.PlayerEmergencyStop;
            if (_manuallyPaused) reasons |= SafetyPauseReason.PlayerPaused;

            ActiveReasons = reasons;

            var result = new SafetyEvaluationResult
            {
                IsCombatPaused = reasons != SafetyPauseReason.None,
                IsInBoundaryWarningZone = inWarningZone,
                IsOutOfBounds = _outOfBounds,
                LookUpWarningActive = _lookUpWarningActive,
                DistanceOutsideMeters = distanceOutside,
                ActiveReasons = reasons,
                StatusMessage = BuildMessage(reasons, inWarningZone)
            };

            if (wasPaused != result.IsCombatPaused || prevReasons != reasons)
            {
                SafetyStateChanged?.Invoke(result);
            }

            return result;
        }

        public void TriggerLookAtScreenWarning(string matchId, string playerId, double serverNowSeconds)
        {
            if (!_policy.RequireLookUpSafetyAcknowledgement) return;
            _lookUpWarningActive = true;
            ActiveReasons |= SafetyPauseReason.LookUpWarning;
            _auditLog?.Record(
                matchId,
                playerId,
                SecurityEventType.LookUpSafetyWarning,
                SecurityEventSeverity.Info,
                SecurityAction.PauseCombat,
                "Safety prompt displayed: stop moving before looking at your screen.",
                serverNowSeconds);
        }

        public void AcknowledgeLookAtScreenWarning()
        {
            _lookUpWarningActive = false;
            ActiveReasons &= ~SafetyPauseReason.LookUpWarning;
        }

        public void ActivateEmergencyStop(string matchId, string playerId, double serverNowSeconds)
        {
            _emergencyStopped = true;
            ActiveReasons |= SafetyPauseReason.PlayerEmergencyStop;
            _auditLog?.Record(
                matchId,
                playerId,
                SecurityEventType.EmergencyStopActivated,
                SecurityEventSeverity.Warning,
                SecurityAction.PauseCombat,
                "Immediate safety emergency stop activated.",
                serverNowSeconds);
        }

        public void SetManualPause(string matchId, string playerId, bool paused, double serverNowSeconds)
        {
            _manuallyPaused = paused;
            if (paused)
            {
                ActiveReasons |= SafetyPauseReason.PlayerPaused;
                _auditLog?.Record(
                    matchId,
                    playerId,
                    SecurityEventType.ManualPauseActivated,
                    SecurityEventSeverity.Info,
                    SecurityAction.PauseCombat,
                    "Player paused combat manually.",
                    serverNowSeconds);
            }
            else
            {
                ActiveReasons &= ~SafetyPauseReason.PlayerPaused;
            }
        }

        public bool TryResumeFromSafetyStop()
        {
            if (_trackingUnreliable || _outOfBounds || _lookUpWarningActive)
            {
                return false;
            }

            _emergencyStopped = false;
            _manuallyPaused = false;
            ActiveReasons &= ~(SafetyPauseReason.PlayerEmergencyStop | SafetyPauseReason.PlayerPaused);
            return true;
        }

        private static string BuildMessage(SafetyPauseReason reasons, bool inWarningZone)
        {
            if ((reasons & SafetyPauseReason.PlayerEmergencyStop) != 0)
                return "EMERGENCY STOP ACTIVE — STAY STILL AND CHECK SURROUNDINGS";
            if ((reasons & SafetyPauseReason.OutOfBounds) != 0)
                return "OUT OF BOUNDS — RETURN TO ARENA PLAY AREA";
            if ((reasons & SafetyPauseReason.LookUpWarning) != 0)
                return "STOP MOVING BEFORE LOOKING AT YOUR SCREEN";
            if ((reasons & SafetyPauseReason.TrackingUnreliable) != 0)
                return "TRACKING UNRELIABLE — COMBAT PAUSED, RECALIBRATE";
            if ((reasons & SafetyPauseReason.PlayerPaused) != 0)
                return "COMBAT PAUSED";
            if (inWarningZone)
                return "NEAR ARENA BOUNDARY — SLOW DOWN";
            return "ARENA SAFE";
        }
    }
}
