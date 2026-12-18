using ProjectPhoton.Core.Tracking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Debug tracking visualization overlay displaying shared Arena pose, local ARCore pose,
    /// localization confidence, degradation warnings (low light, occlusion, drift, loss),
    /// combat gate state, calibration progress, and one-tap recalibration controls.
    /// </summary>
    public class TrackingDebugUI : MonoBehaviour
    {
        [Header("Overlay Container")]
        [SerializeField] private GameObject _debugPanelRoot;
        [SerializeField] private bool _visibleOnStart = true;

        [Header("Readout Controls")]
        [SerializeField] private TMP_Text _healthHeaderText;
        [SerializeField] private Image _confidenceBarFill;
        [SerializeField] private TMP_Text _diagnosticsBodyText;
        [SerializeField] private TMP_Text _combatGateText;

        [Header("Actions")]
        [SerializeField] private Button _toggleVisibilityButton;
        [SerializeField] private Button _recalibrateButton;

        private IARTrackingService _trackingService;
        private bool _isSubscribed;

        private static readonly Color OkGreen = new Color(0.18f, 0.95f, 0.56f, 1f);
        private static readonly Color WarnAmber = new Color(1.0f, 0.72f, 0.18f, 1f);
        private static readonly Color AlertRed = new Color(1.0f, 0.28f, 0.28f, 1f);

        private void Awake()
        {
            if (_debugPanelRoot != null)
            {
                _debugPanelRoot.SetActive(_visibleOnStart);
            }

            BindButtons();
        }

        private void OnEnable()
        {
            ResolveTrackingService();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            if (_toggleVisibilityButton != null)
            {
                _toggleVisibilityButton.onClick.RemoveListener(ToggleVisibility);
            }

            if (_recalibrateButton != null)
            {
                _recalibrateButton.onClick.RemoveListener(HandleRecalibrateClicked);
            }
        }

        public void Configure(IARTrackingService trackingService)
        {
            Unsubscribe();
            _trackingService = trackingService;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void AssignViewReferences(
            GameObject debugPanelRoot,
            TMP_Text healthHeaderText,
            Image confidenceBarFill,
            TMP_Text diagnosticsBodyText,
            TMP_Text combatGateText,
            Button toggleVisibilityButton,
            Button recalibrateButton)
        {
            if (_toggleVisibilityButton != null) _toggleVisibilityButton.onClick.RemoveListener(ToggleVisibility);
            if (_recalibrateButton != null) _recalibrateButton.onClick.RemoveListener(HandleRecalibrateClicked);

            _debugPanelRoot = debugPanelRoot;
            _healthHeaderText = healthHeaderText;
            _confidenceBarFill = confidenceBarFill;
            _diagnosticsBodyText = diagnosticsBodyText;
            _combatGateText = combatGateText;
            _toggleVisibilityButton = toggleVisibilityButton;
            _recalibrateButton = recalibrateButton;

            BindButtons();
            if (_debugPanelRoot != null)
            {
                _debugPanelRoot.SetActive(_visibleOnStart);
            }
        }

        public void ToggleVisibility()
        {
            if (_debugPanelRoot != null)
            {
                _debugPanelRoot.SetActive(!_debugPanelRoot.activeSelf);
            }
        }

        public void RenderSnapshot(TrackingDiagnosticsSnapshot s)
        {
            Color stateColor = s.HealthState switch
            {
                TrackingHealthState.Tracking => OkGreen,
                TrackingHealthState.Limited => WarnAmber,
                TrackingHealthState.LowLight => WarnAmber,
                TrackingHealthState.AwaitingCalibration => WarnAmber,
                _ => AlertRed
            };

            if (_healthHeaderText != null)
            {
                _healthHeaderText.text = $"TRACKING: {s.HealthState.ToString().ToUpperInvariant()} ({s.Confidence01 * 100f:F0}%)";
                _healthHeaderText.color = stateColor;
            }

            if (_confidenceBarFill != null)
            {
                _confidenceBarFill.fillAmount = Mathf.Clamp01(s.Confidence01);
                _confidenceBarFill.color = stateColor;
            }

            if (_combatGateText != null)
            {
                _combatGateText.text = s.IsCombatAllowed ? "COMBAT: ENABLED" : "COMBAT: LOCKED (LOW CONFIDENCE)";
                _combatGateText.color = s.IsCombatAllowed ? OkGreen : AlertRed;
            }

            if (_diagnosticsBodyText != null)
            {
                string markerAge = s.SecondsSinceLastMarker >= 0f ? $"{s.SecondsSinceLastMarker:F1}s ago" : "never";
                string lastId = string.IsNullOrWhiteSpace(s.LastMarkerId) ? "none" : s.LastMarkerId;
                string calText = s.IsCalibrating
                    ? $"CALIBRATING {s.CalibrationProgress01 * 100f:F0}% ({s.CalibrationSampleCount} samples)"
                    : (s.IsCalibrated ? "CALIBRATED" : "UNCALIBRATED");

                _diagnosticsBodyText.text =
                    $"State: {s.SessionMode} ({s.NotTrackingReasonLabel})\n" +
                    $"Frame: {calText}\n" +
                    $"Arena Pose: {s.ArenaPose}\n" +
                    $"Local Pose: {s.LocalPose}\n" +
                    $"Markers: {s.ActiveMarkerCount} active, {s.OccludedMarkerCount} occluded | Last: {lastId} ({markerAge})\n" +
                    $"Drift Residual: {s.LastDriftMeters:F2}m / {s.LastDriftDegrees:F1}°\n" +
                    $"Light: {s.AmbientBrightness:F2} {(s.IsLowLight ? "[LOW LIGHT]" : "[OK]")} | UWB: {(s.IsUwbAvailable ? "READY" : "N/A")}\n" +
                    $"Flags: {s.DegradationFlags}\n" +
                    $"{s.StatusMessage}";
            }
        }

        private void BindButtons()
        {
            if (_toggleVisibilityButton != null)
            {
                _toggleVisibilityButton.onClick.AddListener(ToggleVisibility);
            }

            if (_recalibrateButton != null)
            {
                _recalibrateButton.onClick.AddListener(HandleRecalibrateClicked);
            }
        }

        private void HandleRecalibrateClicked()
        {
            _trackingService?.TriggerRecalibration();
        }

        private void ResolveTrackingService()
        {
            if (_trackingService != null)
            {
                return;
            }

            ARTrackingManager manager = FindFirstObjectByType<ARTrackingManager>();
            if (manager != null)
            {
                _trackingService = manager;
            }
        }

        private void Subscribe()
        {
            if (_isSubscribed || _trackingService == null)
            {
                return;
            }

            _trackingService.DiagnosticsUpdated += RenderSnapshot;
            _isSubscribed = true;
            RenderSnapshot(_trackingService.CurrentDiagnostics);
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed || _trackingService == null)
            {
                return;
            }

            _trackingService.DiagnosticsUpdated -= RenderSnapshot;
            _isSubscribed = false;
        }
    }
}
