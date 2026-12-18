using System;
using ProjectPhoton.Core.Performance;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace ProjectPhoton.Performance
{
    /// <summary>
    /// Evaluates Android ARCore availability, hardware capabilities, and screen configuration.
    /// Surfaces graceful fallback state on unsupported devices instead of crashing.
    /// </summary>
    public class DeviceCompatibilityManager : MonoBehaviour
    {
        [SerializeField] private bool _autoCheckOnStart = true;

        public DeviceCapabilityProfile LastProfile { get; private set; }
        public DeviceCompatibilityResult LastResult { get; private set; }

        public event Action<DeviceCompatibilityResult> CompatibilityEvaluated;

        private void Start()
        {
            if (_autoCheckOnStart)
            {
                EvaluateCurrentDevice();
            }
        }

        public DeviceCompatibilityResult EvaluateCurrentDevice()
        {
            ArSupportStatus arStatus = MapArSessionState(ARSession.state);
            float battery = SystemInfo.batteryLevel;
            bool isCharging = SystemInfo.batteryStatus == BatteryStatus.Charging ||
                              SystemInfo.batteryStatus == BatteryStatus.Full;

            LastProfile = new DeviceCapabilityProfile
            {
                ArSupport = arStatus,
                SystemMemoryMb = SystemInfo.systemMemorySize,
                CpuCoreCount = SystemInfo.processorCount,
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                ScreenDpi = Screen.dpi,
                HasRearCamera = WebCamTexture.devices != null && WebCamTexture.devices.Length > 0,
                HasGyroscope = SystemInfo.supportsGyroscope,
                BatteryLevel01 = battery,
                IsCharging = isCharging,
                ThermalStatus = ThermalStatusLevel.Nominal
            };

            LastResult = UnsupportedDevicePolicy.Evaluate(LastProfile);
            CompatibilityEvaluated?.Invoke(LastResult);

            if (!LastResult.CanRunArMatch)
            {
                Debug.LogWarning($"[DeviceCompatibility] Unsupported or ARCore pending: {LastResult.TechnicalReason}");
            }

            return LastResult;
        }

        private static ArSupportStatus MapArSessionState(ARSessionState state)
        {
            return state switch
            {
                ARSessionState.Unsupported => ArSupportStatus.UnsupportedDevice,
                ARSessionState.NeedsInstall => ArSupportStatus.SupportedNeedsInstall,
                ARSessionState.Ready or ARSessionState.SessionInitializing or ARSessionState.SessionTracking
                    => ArSupportStatus.SupportedInstalled,
                _ => ArSupportStatus.Unknown
            };
        }
    }
}
