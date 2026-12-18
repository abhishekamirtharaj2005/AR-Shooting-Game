using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Game;
using ProjectPhoton.Input;
using ProjectPhoton.Tracking;
using ProjectPhoton.UI;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectPhoton.Tests.PlayMode
{
    public class Milestone2TrackingIntegrationTests
    {
        private sealed class FakePermissionService : ICameraPermissionService
        {
            public CameraPermissionStatus CurrentStatus => CameraPermissionStatus.Granted;
            public bool HasPermission => true;
            public event Action<CameraPermissionStatus> StatusChanged { add { } remove { } }
            public CameraPermissionStatus CheckPermissionStatus() => CurrentStatus;
            public Task<CameraPermissionStatus> RequestCameraPermissionAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(CurrentStatus);
            public bool OpenApplicationSettings() => true;
        }

        private sealed class FakeCameraFeedProvider : ICameraFeedProvider
        {
            public CameraFeedState State => CameraFeedState.Streaming;
            public CameraFailureReason LastFailureReason => CameraFailureReason.None;
            public string LastErrorMessage => string.Empty;
            public bool IsStreaming => true;
            public event Action<CameraFeedState> StateChanged { add { } remove { } }
            public event Action<CameraFailureReason, string> CameraFailed { add { } remove { } }
            public event Action FirstFrameReceived { add { } remove { } }
            public Task<bool> InitializeRearCameraAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
            public void PauseCamera() { }
            public void ResumeCamera() { }
            public void ShutdownCamera() { }
        }

        private sealed class FakeSceneLoader : ISceneLoader
        {
            public string ActiveSceneName => SceneNames.Gameplay;
            public bool IsLoading => false;
            public event Action<string> SceneLoadStarted { add { } remove { } }
            public event Action<float> SceneLoadProgress { add { } remove { } }
            public event Action<string> SceneLoadCompleted { add { } remove { } }
            public Task LoadSceneAsync(string sceneName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        private sealed class FakeTrackingService : IARTrackingService
        {
            public TrackingDiagnosticsSnapshot CurrentDiagnostics { get; private set; }
            public bool IsCombatAllowed { get; private set; }
            public bool IsCalibrated { get; private set; }
            public RigidPose CurrentArenaPose => CurrentDiagnostics.ArenaPose;

            public event Action<TrackingDiagnosticsSnapshot> DiagnosticsUpdated;
            public event Action<bool, string> CombatAvailabilityChanged;

            public void SetState(bool calibrated, bool combatAllowed, TrackingHealthState health, string message)
            {
                IsCalibrated = calibrated;
                IsCombatAllowed = combatAllowed;
                CurrentDiagnostics = new TrackingDiagnosticsSnapshot
                {
                    IsCalibrated = calibrated,
                    IsCombatAllowed = combatAllowed,
                    HealthState = health,
                    Confidence01 = combatAllowed ? 0.92f : 0.1f,
                    StatusMessage = message
                };
                DiagnosticsUpdated?.Invoke(CurrentDiagnostics);
                CombatAvailabilityChanged?.Invoke(combatAllowed, message);
            }

            public void StartCalibration() { }
            public void TriggerRecalibration() => SetState(true, true, TrackingHealthState.Tracking, "Recalibrated");
        }

        [UnityTest]
        public IEnumerator InvalidTracking_LocksFireButtonAndPreventsShooting_ThenRecalibrationUnlocks()
        {
            var gameSettings = GameSettings.CreateRuntimeDefault();
            gameSettings.ApplyData(new GameSettingsData { MagazineSize = 10, FireCooldownSeconds = 0.05f });

            var rigGo = new GameObject("TestTrackingRig");
            InputManager input = rigGo.AddComponent<InputManager>();
            GameManager gameManager = rigGo.AddComponent<GameManager>();
            var fakeTracking = new FakeTrackingService();
            fakeTracking.SetState(calibrated: false, combatAllowed: false, TrackingHealthState.AwaitingCalibration, "Scan marker");

            gameManager.ConfigureServices(
                gameSettings,
                new FakePermissionService(),
                new FakeCameraFeedProvider(),
                input,
                new FakeSceneLoader(),
                fakeTracking);

            var canvasGo = new GameObject("TestHudCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            HUDManager hud = canvasGo.AddComponent<HUDManager>();

            var ammoGo = new GameObject("Ammo", typeof(RectTransform));
            ammoGo.transform.SetParent(canvasGo.transform, false);
            TMP_Text ammoText = ammoGo.AddComponent<TextMeshProUGUI>();

            var fireBtnGo = new GameObject("Fire", typeof(RectTransform));
            fireBtnGo.transform.SetParent(canvasGo.transform, false);
            Button fireBtn = fireBtnGo.AddComponent<Button>();

            var badgeGo = new GameObject("Badge", typeof(RectTransform));
            badgeGo.transform.SetParent(canvasGo.transform, false);
            TMP_Text badgeText = badgeGo.AddComponent<TextMeshProUGUI>();

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, ammoText, null, null,
                fireBtn, null, badgeText, null, null, null, null, null, null, null);
            gameManager.BindSceneHud(hud);

            yield return null;

            Assert.IsTrue(hud.IsCombatLocked);
            Assert.IsFalse(fireBtn.interactable);

            // Even direct programmatic TriggerFire must not consume ammo while tracking is invalid!
            input.IsInputEnabled = true;
            input.TriggerFire();
            yield return null;
            Assert.AreEqual("10 / 10", ammoText.text);

            // Recalibrate -> tracking valid -> combat unlocked & firing works
            fakeTracking.TriggerRecalibration();
            yield return null;

            Assert.IsFalse(hud.IsCombatLocked);
            Assert.IsTrue(fireBtn.interactable);
            fireBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual("09 / 10", ammoText.text);

            UnityEngine.Object.Destroy(canvasGo);
            UnityEngine.Object.Destroy(rigGo);
        }

        [UnityTest]
        public IEnumerator ArenaCalibrationManager_LocksAlignmentAfterThreeValidMarkerObservations()
        {
            var trackingSettings = TrackingSettings.CreateRuntimeDefault();
            var go = new GameObject("CalibrationTestHost");
            var coordSys = go.AddComponent<ArenaCoordinateSystem>();
            var markerTracking = go.AddComponent<MarkerTrackingManager>();
            var estimator = go.AddComponent<MarkerPoseEstimator>();
            var calibration = go.AddComponent<ArenaCalibrationManager>();

            estimator.Configure(trackingSettings);
            calibration.Configure(trackingSettings, markerTracking, estimator, coordSys);

            bool completed = false;
            calibration.CalibrationCompleted += _ => completed = true;
            calibration.BeginCalibration();

            double now = Time.realtimeSinceStartupAsDouble;
            var markerPose = new RigidPose(new Vec3(0f, 1.2f, 2.0f), Quat.FromYawDegrees(180f));

            for (int i = 0; i < 3; i++)
            {
                markerTracking.InjectSyntheticObservation(new MarkerObservation
                {
                    MarkerId = "PHOTON_MARKER_ORIGIN_N",
                    LocalPose = markerPose,
                    Quality = MarkerTrackingQuality.Full,
                    TimestampSeconds = now + i * 0.05,
                    Confidence01 = 0.95f
                });
                yield return null;
            }

            Assert.IsTrue(completed);
            Assert.IsTrue(coordSys.IsCalibrated);

            UnityEngine.Object.Destroy(go);
        }
    }
}
