using System;
using System.Collections.Generic;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Combat;
using ProjectPhoton.Core.Security;
using ProjectPhoton.Core.Tracking;
using UnityEngine;

namespace ProjectPhoton.Security
{
    /// <summary>
    /// Coordinates Project Photon's layered runtime security & arena safety subsystems:
    /// SecurityAuditLog, MovementAnomalyDetector, ReplayAndRateLimitGuard,
    /// ArenaSafetyController, and SecureCombatGateway.
    /// </summary>
    public class SecurityManager : MonoBehaviour
    {
        [SerializeField] private SecurityPolicyAsset _policyAsset;
        [SerializeField] private string _activeMatchId = string.Empty;
        [SerializeField] private string _localPlayerId = string.Empty;
        [SerializeField] private bool _isServerAuthority;

        public SecurityAuditLog AuditLog { get; private set; }
        public MovementAnomalyDetector AnomalyDetector { get; private set; }
        public ReplayAndRateLimitGuard Guard { get; private set; }
        public ArenaSafetyController SafetyController { get; private set; }
        public SecureCombatGateway CombatGateway { get; private set; }

        public bool IsCombatPaused => SafetyController != null && SafetyController.IsCombatPaused;
        public SafetyEvaluationResult LastSafetyState { get; private set; }

        public event Action<SecurityAuditRecord> SecurityEventLogged;
        public event Action<SafetyEvaluationResult> SafetyStateChanged;

        private void Awake()
        {
            InitializeSubsystems();
        }

        public void Configure(
            SecurityPolicyAsset policyAsset,
            string matchId,
            string localPlayerId,
            bool isServerAuthority,
            AuthoritativeCombatEngine serverCombatEngine = null)
        {
            _policyAsset = policyAsset;
            _activeMatchId = matchId ?? string.Empty;
            _localPlayerId = localPlayerId ?? string.Empty;
            _isServerAuthority = isServerAuthority;
            InitializeSubsystems(serverCombatEngine);
        }

        private void InitializeSubsystems(AuthoritativeCombatEngine serverCombatEngine = null)
        {
            if (_policyAsset == null)
            {
                _policyAsset = Resources.Load<SecurityPolicyAsset>("DefaultSecurityPolicy")
                               ?? SecurityPolicyAsset.CreateRuntimeDefault();
            }

            SecurityPolicyConfig cfg = _policyAsset.Policy;
            AuditLog = new SecurityAuditLog(cfg.MaxAuditLogEntries);
            AuditLog.EventLogged += HandleAuditEvent;

            AnomalyDetector = new MovementAnomalyDetector(cfg, AuditLog);
            Guard = new ReplayAndRateLimitGuard(cfg, AuditLog);
            SafetyController = new ArenaSafetyController(_policyAsset.ArenaBoundary, cfg, AuditLog);
            SafetyController.SafetyStateChanged += HandleSafetyStateChanged;

            if (_isServerAuthority && serverCombatEngine != null)
            {
                CombatGateway = new SecureCombatGateway(serverCombatEngine, Guard, SafetyController, AuditLog);
            }
            else
            {
                CombatGateway = null;
            }
        }

        public void AuthorizeMatchMember(string playerId) => Guard?.AuthorizeMatchMember(_activeMatchId, playerId);

        public void RevokeMatchMember(string playerId) => Guard?.RevokeMatchMember(_activeMatchId, playerId);

        public MovementCheckResult ValidateRemotePose(
            string playerId,
            RigidPose arenaPose,
            double clientTimestampSeconds,
            float trackingConfidence,
            bool isCalibrated)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!_isServerAuthority || Guard == null || AnomalyDetector == null)
            {
                return new MovementCheckResult { IsPlausible = true };
            }

            if (!Guard.VerifyMatchMembership(_activeMatchId, playerId, now) ||
                !Guard.AllowRequest(_activeMatchId, playerId, "pose", now))
            {
                return new MovementCheckResult
                {
                    IsPlausible = false,
                    RecommendedAction = SecurityAction.RejectRequest,
                    Reason = "Pose rejected by membership or rate-limit guard."
                };
            }

            return AnomalyDetector.EvaluatePoseSample(
                _activeMatchId,
                playerId,
                arenaPose,
                clientTimestampSeconds,
                now,
                trackingConfidence,
                isCalibrated);
        }

        public void NotifyTrackingLossOrRecalibration(string playerId)
        {
            AnomalyDetector?.NotifyTrackingLossOrRecalibration(playerId, Time.realtimeSinceStartupAsDouble);
        }

        public SafetyEvaluationResult EvaluateLocalSafety(Vec3 arenaPosition, bool isTrackingReliable)
        {
            if (SafetyController == null)
            {
                return default;
            }

            LastSafetyState = SafetyController.Evaluate(
                _activeMatchId,
                _localPlayerId,
                arenaPosition,
                isTrackingReliable,
                Time.realtimeSinceStartupAsDouble);
            return LastSafetyState;
        }

        public void TriggerLookAtScreenWarning()
        {
            SafetyController?.TriggerLookAtScreenWarning(_activeMatchId, _localPlayerId, Time.realtimeSinceStartupAsDouble);
            SafetyStateChanged?.Invoke(BuildSnapshot());
        }

        public void AcknowledgeLookAtScreenWarning()
        {
            SafetyController?.AcknowledgeLookAtScreenWarning();
            SafetyStateChanged?.Invoke(BuildSnapshot());
        }

        public void ActivateEmergencyStop()
        {
            SafetyController?.ActivateEmergencyStop(_activeMatchId, _localPlayerId, Time.realtimeSinceStartupAsDouble);
            SafetyStateChanged?.Invoke(BuildSnapshot());
        }

        public void SetManualPause(bool paused)
        {
            SafetyController?.SetManualPause(_activeMatchId, _localPlayerId, paused, Time.realtimeSinceStartupAsDouble);
            SafetyStateChanged?.Invoke(BuildSnapshot());
        }

        public bool TryResumeFromSafetyStop()
        {
            bool resumed = SafetyController != null && SafetyController.TryResumeFromSafetyStop();
            SafetyStateChanged?.Invoke(BuildSnapshot());
            return resumed;
        }

        public IReadOnlyList<SecurityAuditRecord> GetAuditSnapshot()
        {
            return AuditLog != null ? AuditLog.GetAllEvents() : Array.Empty<SecurityAuditRecord>();
        }

        private SafetyEvaluationResult BuildSnapshot()
        {
            if (SafetyController == null) return default;
            SafetyPauseReason reasons = SafetyController.ActiveReasons;
            string msg = (reasons & SafetyPauseReason.PlayerEmergencyStop) != 0
                ? "EMERGENCY STOP ACTIVE — STAY STILL AND CHECK SURROUNDINGS"
                : (reasons & SafetyPauseReason.OutOfBounds) != 0
                    ? "OUT OF BOUNDS — RETURN TO ARENA PLAY AREA"
                    : (reasons & SafetyPauseReason.LookUpWarning) != 0
                        ? "STOP MOVING BEFORE LOOKING AT YOUR SCREEN"
                        : (reasons & SafetyPauseReason.TrackingUnreliable) != 0
                            ? "TRACKING UNRELIABLE — COMBAT PAUSED, RECALIBRATE"
                            : (reasons & SafetyPauseReason.PlayerPaused) != 0
                                ? "COMBAT PAUSED"
                                : "ARENA SAFE";

            return new SafetyEvaluationResult
            {
                IsCombatPaused = SafetyController.IsCombatPaused,
                IsOutOfBounds = (reasons & SafetyPauseReason.OutOfBounds) != 0,
                LookUpWarningActive = (reasons & SafetyPauseReason.LookUpWarning) != 0,
                ActiveReasons = reasons,
                StatusMessage = msg
            };
        }

        private void HandleAuditEvent(SecurityAuditRecord record)
        {
            SecurityEventLogged?.Invoke(record);
            if (record.Severity >= SecurityEventSeverity.Warning)
            {
                Debug.LogWarning($"[Security:{record.Severity}] {record.EventType} ({record.RecommendedAction}) - {record.Description}");
            }
        }

        private void HandleSafetyStateChanged(SafetyEvaluationResult state)
        {
            LastSafetyState = state;
            SafetyStateChanged?.Invoke(state);
        }

        private void OnDestroy()
        {
            if (AuditLog != null)
            {
                AuditLog.EventLogged -= HandleAuditEvent;
            }
            if (SafetyController != null)
            {
                SafetyController.SafetyStateChanged -= HandleSafetyStateChanged;
            }
        }
    }
}
