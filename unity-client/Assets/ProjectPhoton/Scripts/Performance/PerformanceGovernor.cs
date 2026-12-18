using System;
using ProjectPhoton.Core.Performance;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectPhoton.Performance
{
    /// <summary>
    /// Applies adaptive mobile optimization budgets (frame rate, URP render scale,
    /// AR tracking cadence hints, VFX pool caps) with thermal and battery hysteresis.
    /// Zero per-frame heap allocations during polling.
    /// </summary>
    public class PerformanceGovernor : MonoBehaviour
    {
        [SerializeField] private DeviceCompatibilityManager _compatibilityManager;
        [SerializeField] private float _pollIntervalSeconds = 3.0f;
        [SerializeField] private float _stepUpCooldownSeconds = 15.0f;

        private ThermalAndBatteryGovernor _governor;
        private float _nextPollTime;
        private ThermalStatusLevel _reportedThermalStatus = ThermalStatusLevel.Nominal;

        public QualityProfileData ActiveQualityProfile =>
            _governor != null ? _governor.CurrentProfile : QualityProfileData.ForTier(DevicePerformanceTier.Balanced);

        public event Action<QualityProfileData> QualityProfileChanged;

        private void Awake()
        {
            if (_compatibilityManager == null)
            {
                _compatibilityManager = FindFirstObjectByType<DeviceCompatibilityManager>();
            }
        }

        private void Start()
        {
            DevicePerformanceTier initial = DevicePerformanceTier.Balanced;
            if (_compatibilityManager != null)
            {
                DeviceCompatibilityResult compat = _compatibilityManager.EvaluateCurrentDevice();
                if (compat.InitialTier != DevicePerformanceTier.Unsupported)
                {
                    initial = compat.InitialTier;
                }
            }

            _governor = new ThermalAndBatteryGovernor(initial, _stepUpCooldownSeconds);
            ApplyProfile(_governor.CurrentProfile);
            _nextPollTime = Time.unscaledTime + Math.Max(1.0f, _pollIntervalSeconds);
        }

        private void Update()
        {
            if (_governor == null || Time.unscaledTime < _nextPollTime)
            {
                return;
            }

            _nextPollTime = Time.unscaledTime + Math.Max(1.0f, _pollIntervalSeconds);
            bool isCharging = SystemInfo.batteryStatus == BatteryStatus.Charging ||
                              SystemInfo.batteryStatus == BatteryStatus.Full;

            if (_governor.UpdateConditions(_reportedThermalStatus, SystemInfo.batteryLevel, isCharging, Time.realtimeSinceStartupAsDouble))
            {
                ApplyProfile(_governor.CurrentProfile);
            }
        }

        /// <summary>
        /// Hook for Android Thermal API / PowerManager bridge plug-ins to report hardware temperature tiers.
        /// </summary>
        public void ReportThermalStatus(ThermalStatusLevel status)
        {
            _reportedThermalStatus = status;
        }

        private void ApplyProfile(QualityProfileData profile)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = profile.TargetFrameRate;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urpAsset)
            {
                urpAsset.renderScale = profile.UrpRenderScale;
                urpAsset.msaaSampleCount = profile.EnableAntiAliasing ? 2 : 1;
            }

            QualityProfileChanged?.Invoke(profile);
            Debug.Log($"[PerformanceGovernor] Tier={profile.Tier}, FPS={profile.TargetFrameRate}, RenderScale={profile.UrpRenderScale:F2}, PoseHz={profile.PoseSyncHz}");
        }
    }
}
