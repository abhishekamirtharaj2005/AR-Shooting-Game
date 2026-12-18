using ProjectPhoton.Core.Security;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.Security
{
    /// <summary>
    /// Mobile-friendly physical safety HUD overlay displaying boundary warnings,
    /// tracking-unreliable combat pauses, the "stop before looking at your screen" prompt,
    /// and immediate emergency stop / manual pause controls.
    /// </summary>
    public class ArenaSafetyOverlayUI : MonoBehaviour
    {
        [SerializeField] private SecurityManager _securityManager;
        [SerializeField] private GameObject _safetyBannerPanel;
        [SerializeField] private TextMeshProUGUI _safetyBannerText;
        [SerializeField] private GameObject _lookUpWarningPanel;
        [SerializeField] private Button _acknowledgeLookUpButton;
        [SerializeField] private Button _emergencyStopButton;
        [SerializeField] private Button _pauseResumeButton;
        [SerializeField] private TextMeshProUGUI _pauseResumeLabel;

        private bool _isManuallyPaused;

        private void Awake()
        {
            if (_securityManager == null)
            {
                _securityManager = FindFirstObjectByType<SecurityManager>();
            }

            if (_emergencyStopButton != null)
                _emergencyStopButton.onClick.AddListener(OnEmergencyStopPressed);
            if (_pauseResumeButton != null)
                _pauseResumeButton.onClick.AddListener(OnPauseResumePressed);
            if (_acknowledgeLookUpButton != null)
                _acknowledgeLookUpButton.onClick.AddListener(OnAcknowledgeLookUpPressed);
        }

        private void OnEnable()
        {
            if (_securityManager != null)
            {
                _securityManager.SafetyStateChanged += ApplySafetyState;
                ApplySafetyState(_securityManager.LastSafetyState);
            }
        }

        private void OnDisable()
        {
            if (_securityManager != null)
            {
                _securityManager.SafetyStateChanged -= ApplySafetyState;
            }
        }

        private void OnDestroy()
        {
            if (_emergencyStopButton != null)
                _emergencyStopButton.onClick.RemoveListener(OnEmergencyStopPressed);
            if (_pauseResumeButton != null)
                _pauseResumeButton.onClick.RemoveListener(OnPauseResumePressed);
            if (_acknowledgeLookUpButton != null)
                _acknowledgeLookUpButton.onClick.RemoveListener(OnAcknowledgeLookUpPressed);
        }

        private void OnEmergencyStopPressed()
        {
            _securityManager?.ActivateEmergencyStop();
        }

        private void OnPauseResumePressed()
        {
            if (_securityManager == null) return;

            if (_securityManager.IsCombatPaused)
            {
                bool resumed = _securityManager.TryResumeFromSafetyStop();
                if (resumed)
                {
                    _isManuallyPaused = false;
                }
            }
            else
            {
                _isManuallyPaused = true;
                _securityManager.SetManualPause(true);
            }

            UpdatePauseButtonLabel();
        }

        private void OnAcknowledgeLookUpPressed()
        {
            _securityManager?.AcknowledgeLookAtScreenWarning();
        }

        private void ApplySafetyState(SafetyEvaluationResult state)
        {
            bool showBanner = state.IsCombatPaused || state.IsInBoundaryWarningZone;
            if (_safetyBannerPanel != null)
            {
                _safetyBannerPanel.SetActive(showBanner);
            }
            if (_safetyBannerText != null && showBanner)
            {
                _safetyBannerText.text = string.IsNullOrWhiteSpace(state.StatusMessage)
                    ? "SAFETY PAUSE ACTIVE — CHECK SURROUNDINGS"
                    : state.StatusMessage;
            }

            if (_lookUpWarningPanel != null)
            {
                _lookUpWarningPanel.SetActive(state.LookUpWarningActive);
            }

            _isManuallyPaused = (state.ActiveReasons & SafetyPauseReason.PlayerPaused) != 0;
            UpdatePauseButtonLabel();
        }

        private void UpdatePauseButtonLabel()
        {
            if (_pauseResumeLabel == null || _securityManager == null) return;
            _pauseResumeLabel.text = (_securityManager.IsCombatPaused || _isManuallyPaused) ? "RESUME" : "PAUSE";
        }
    }
}
