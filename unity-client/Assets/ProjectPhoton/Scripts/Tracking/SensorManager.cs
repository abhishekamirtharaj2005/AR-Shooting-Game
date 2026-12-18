using System;
using ProjectPhoton.Config;
using ProjectPhoton.Core.Tracking;
using UnityEngine;
using UnityEngine.InputSystem;
using InputGyroscope = UnityEngine.InputSystem.Gyroscope;

namespace ProjectPhoton.Tracking
{
    /// <summary>
    /// Reads mobile IMU motion sensors (Gyroscope, Accelerometer, AttitudeSensor) via the Unity Input System,
    /// detects excessive motion spikes, and provides an optional UWB ranging extension interface hook.
    /// </summary>
    public class SensorManager : MonoBehaviour, ISensorProvider
    {
        [SerializeField] private TrackingSettings _trackingSettings;
        [SerializeField] private bool _enableOnStart = true;

        private IUwbRangingProvider _uwbProvider;
        private bool _sensorsEnabled;
        private SensorSample _latestSample;

        public SensorSample LatestSample => _latestSample;
        public bool HasGyroscope => InputGyroscope.current != null;
        public bool HasAccelerometer => Accelerometer.current != null;
        public bool HasAttitudeSensor => AttitudeSensor.current != null;
        public bool IsUwbAvailable => _uwbProvider != null && _uwbProvider.IsAvailable;

        public event Action<UwbRangeMeasurement> UwbMeasurementReceived;

        private void Awake()
        {
            if (_enableOnStart)
            {
                SetSensorsEnabled(true);
            }
        }

        private void OnDisable()
        {
            SetSensorsEnabled(false);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                SetSensorsEnabled(false);
            }
            else if (_enableOnStart)
            {
                SetSensorsEnabled(true);
            }
        }

        private void Update()
        {
            if (!_sensorsEnabled)
            {
                return;
            }

            TrackingQualityPolicy policy = _trackingSettings != null
                ? _trackingSettings.Policy
                : new TrackingQualityPolicy();

            var sample = new SensorSample
            {
                TimestampSeconds = Time.realtimeSinceStartupAsDouble,
                HasGyroscope = false,
                HasAccelerometer = false,
                HasAttitude = false,
                AccelerationMs2 = Vec3.Zero,
                AngularVelocityRadPerSec = Vec3.Zero,
                Attitude = Quat.Identity,
                IsExcessiveMotion = false
            };

            if (InputGyroscope.current != null && InputGyroscope.current.enabled)
            {
                Vector3 angVel = InputGyroscope.current.angularVelocity.ReadValue();
                sample.AngularVelocityRadPerSec = UnityPoseConversion.ToCore(angVel);
                sample.HasGyroscope = sample.AngularVelocityRadPerSec.IsFinite;
            }

            if (Accelerometer.current != null && Accelerometer.current.enabled)
            {
                Vector3 accel = Accelerometer.current.acceleration.ReadValue();
                // Unity Input System Accelerometer reports values in Gs; convert to m/s^2 for policy comparison.
                Vector3 accelMs2 = accel * 9.80665f;
                sample.AccelerationMs2 = UnityPoseConversion.ToCore(accelMs2);
                sample.HasAccelerometer = sample.AccelerationMs2.IsFinite;
            }

            if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
            {
                Quaternion attitude = AttitudeSensor.current.attitude.ReadValue();
                Quat q = UnityPoseConversion.ToCore(attitude);
                if (q.IsValidRotation())
                {
                    sample.Attitude = q.Normalized();
                    sample.HasAttitude = true;
                }
            }

            bool gyroSpike = sample.HasGyroscope &&
                             sample.AngularVelocityRadPerSec.Magnitude > policy.MaxAngularVelocityRadPerSec;
            bool accelSpike = sample.HasAccelerometer &&
                              sample.AccelerationMs2.Magnitude > policy.MaxLinearAccelerationMs2;
            sample.IsExcessiveMotion = gyroSpike || accelSpike;

            _latestSample = sample;
        }

        public void Configure(TrackingSettings settings)
        {
            _trackingSettings = settings;
        }

        /// <summary>
        /// Attaches an optional hardware-specific UWB ranging provider (decoupled from core AR tracking).
        /// </summary>
        public void AttachUwbProvider(IUwbRangingProvider provider)
        {
            if (_uwbProvider != null)
            {
                _uwbProvider.MeasurementReceived -= HandleUwbMeasurement;
                _uwbProvider.StopRanging();
            }

            _uwbProvider = provider;
            if (_uwbProvider != null)
            {
                _uwbProvider.MeasurementReceived += HandleUwbMeasurement;
                if (_trackingSettings != null && _trackingSettings.EnableOptionalUwbExtension && _uwbProvider.IsAvailable)
                {
                    _uwbProvider.StartRanging();
                }
            }
        }

        public void SetSensorsEnabled(bool enabled)
        {
            _sensorsEnabled = enabled;
            ToggleDevice(InputGyroscope.current, enabled);
            ToggleDevice(Accelerometer.current, enabled);
            ToggleDevice(AttitudeSensor.current, enabled);

            if (_uwbProvider != null && _uwbProvider.IsAvailable)
            {
                if (enabled && _trackingSettings != null && _trackingSettings.EnableOptionalUwbExtension)
                {
                    _uwbProvider.StartRanging();
                }
                else
                {
                    _uwbProvider.StopRanging();
                }
            }
        }

        private void HandleUwbMeasurement(UwbRangeMeasurement measurement)
        {
            UwbMeasurementReceived?.Invoke(measurement);
        }

        private static void ToggleDevice(InputDevice device, bool enable)
        {
            if (device == null)
            {
                return;
            }

            if (enable && !device.enabled)
            {
                InputSystem.EnableDevice(device);
            }
            else if (!enable && device.enabled)
            {
                InputSystem.DisableDevice(device);
            }
        }
    }
}
