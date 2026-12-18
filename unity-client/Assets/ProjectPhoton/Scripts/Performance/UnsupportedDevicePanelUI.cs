using ProjectPhoton.Core.Performance;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.Performance
{
    /// <summary>
    /// Displays graceful guidance when running on unsupported Android devices
    /// or when Google Play Services for AR (ARCore) requires installation/update.
    /// </summary>
    public class UnsupportedDevicePanelUI : MonoBehaviour
    {
        [SerializeField] private DeviceCompatibilityManager _compatibilityManager;
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TextMeshProUGUI _messageText;
        [SerializeField] private TextMeshProUGUI _detailsText;
        [SerializeField] private Button _retryButton;

        private void Awake()
        {
            if (_compatibilityManager == null)
            {
                _compatibilityManager = FindFirstObjectByType<DeviceCompatibilityManager>();
            }
            if (_retryButton != null)
            {
                _retryButton.onClick.AddListener(OnRetryPressed);
            }
        }

        private void OnEnable()
        {
            if (_compatibilityManager != null)
            {
                _compatibilityManager.CompatibilityEvaluated += ApplyResult;
                ApplyResult(_compatibilityManager.LastResult);
            }
        }

        private void OnDisable()
        {
            if (_compatibilityManager != null)
            {
                _compatibilityManager.CompatibilityEvaluated -= ApplyResult;
            }
        }

        private void OnDestroy()
        {
            if (_retryButton != null)
            {
                _retryButton.onClick.RemoveListener(OnRetryPressed);
            }
        }

        private void OnRetryPressed()
        {
            _compatibilityManager?.EvaluateCurrentDevice();
        }

        private void ApplyResult(DeviceCompatibilityResult result)
        {
            if (string.IsNullOrEmpty(result.UserMessage)) return;
            bool show = result.InitialTier == DevicePerformanceTier.Unsupported || !result.CanRunArMatch;
            if (_panelRoot != null) _panelRoot.SetActive(show);
            if (_messageText != null && show) _messageText.text = result.UserMessage;
            if (_detailsText != null && show) _detailsText.text = result.TechnicalReason;
        }
    }
}
