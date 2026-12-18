using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Game;
using ProjectPhoton.Input;
using ProjectPhoton.UI;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectPhoton.Tests.PlayMode
{
    public class Milestone1IntegrationTests
    {
        private sealed class FakePermissionService : ICameraPermissionService
        {
            public CameraPermissionStatus CurrentStatus { get; private set; }
            public bool HasPermission => CurrentStatus == CameraPermissionStatus.Granted;
            public event Action<CameraPermissionStatus> StatusChanged;

            public FakePermissionService(CameraPermissionStatus status)
            {
                CurrentStatus = status;
            }

            public CameraPermissionStatus CheckPermissionStatus() => CurrentStatus;

            public Task<CameraPermissionStatus> RequestCameraPermissionAsync(CancellationToken cancellationToken = default)
            {
                StatusChanged?.Invoke(CurrentStatus);
                return Task.FromResult(CurrentStatus);
            }

            public bool OpenApplicationSettings() => true;
        }

        private sealed class FakeCameraFeedProvider : ICameraFeedProvider
        {
            public CameraFeedState State { get; private set; } = CameraFeedState.Uninitialized;
            public CameraFailureReason LastFailureReason => CameraFailureReason.None;
            public string LastErrorMessage => string.Empty;
            public bool IsStreaming => State == CameraFeedState.Streaming;

            public int PauseCallCount { get; private set; }
            public int ResumeCallCount { get; private set; }

            public event Action<CameraFeedState> StateChanged;
            public event Action<CameraFailureReason, string> CameraFailed;
            public event Action FirstFrameReceived;

            public Task<bool> InitializeRearCameraAsync(CancellationToken cancellationToken = default)
            {
                State = CameraFeedState.Streaming;
                StateChanged?.Invoke(State);
                FirstFrameReceived?.Invoke();
                return Task.FromResult(true);
            }

            public void PauseCamera()
            {
                PauseCallCount++;
                State = CameraFeedState.Paused;
                StateChanged?.Invoke(State);
            }

            public void ResumeCamera()
            {
                ResumeCallCount++;
                State = CameraFeedState.Streaming;
                StateChanged?.Invoke(State);
            }

            public void ShutdownCamera()
            {
                State = CameraFeedState.Uninitialized;
                StateChanged?.Invoke(State);
            }
        }

        private sealed class FakeSceneLoader : ISceneLoader
        {
            public string ActiveSceneName { get; private set; } = SceneNames.Gameplay;
            public bool IsLoading => false;
            public event Action<string> SceneLoadStarted;
            public event Action<float> SceneLoadProgress;
            public event Action<string> SceneLoadCompleted;

            public Task LoadSceneAsync(string sceneName, CancellationToken cancellationToken = default)
            {
                SceneLoadStarted?.Invoke(sceneName);
                ActiveSceneName = sceneName;
                SceneLoadProgress?.Invoke(1f);
                SceneLoadCompleted?.Invoke(sceneName);
                return Task.CompletedTask;
            }
        }

        [UnityTest]
        public IEnumerator HUDManager_KeepsCrosshairCentered_AndConfiguresResponsiveCanvas()
        {
            var canvasGo = new GameObject("TestCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            HUDManager hud = canvasGo.AddComponent<HUDManager>();

            var crosshairGo = new GameObject("Crosshair", typeof(RectTransform));
            crosshairGo.transform.SetParent(canvasGo.transform, false);
            RectTransform crosshairRt = crosshairGo.GetComponent<RectTransform>();
            crosshairRt.anchoredPosition = new Vector2(123f, -456f); // intentionally off-center before setup

            var ammoGo = new GameObject("Ammo", typeof(RectTransform));
            ammoGo.transform.SetParent(canvasGo.transform, false);
            TMP_Text ammoText = ammoGo.AddComponent<TextMeshProUGUI>();

            var fireBtnGo = new GameObject("Fire", typeof(RectTransform));
            fireBtnGo.transform.SetParent(canvasGo.transform, false);
            Button fireBtn = fireBtnGo.AddComponent<Button>();

            var reloadBtnGo = new GameObject("Reload", typeof(RectTransform));
            reloadBtnGo.transform.SetParent(canvasGo.transform, false);
            Button reloadBtn = reloadBtnGo.AddComponent<Button>();

            hud.AssignViewReferences(
                canvas, scaler, crosshairRt, null, null, null, null,
                null, null, null, null, null, null, ammoText, null, null,
                fireBtn, reloadBtn, null, null, null, null, null, null, null, null);

            yield return null;

            Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), crosshairRt.anchorMin);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), crosshairRt.anchorMax);
            Assert.AreEqual(Vector2.zero, crosshairRt.anchoredPosition);

            UnityEngine.Object.Destroy(canvasGo);
        }

        [UnityTest]
        public IEnumerator FireAndReloadButtons_Respond_AndUpdateWeaponHud()
        {
            var settings = GameSettings.CreateRuntimeDefault();
            settings.ApplyData(new GameSettingsData
            {
                MagazineSize = 10,
                FireCooldownSeconds = 0.05f,
                ReloadDurationSeconds = 0.25f
            });

            var rigGo = new GameObject("TestRig");
            InputManager input = rigGo.AddComponent<InputManager>();
            GameManager gameManager = rigGo.AddComponent<GameManager>();
            var fakePerms = new FakePermissionService(CameraPermissionStatus.Granted);
            var fakeCamera = new FakeCameraFeedProvider();
            var fakeScenes = new FakeSceneLoader();
            gameManager.ConfigureServices(settings, fakePerms, fakeCamera, input, fakeScenes);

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

            var reloadBtnGo = new GameObject("Reload", typeof(RectTransform));
            reloadBtnGo.transform.SetParent(canvasGo.transform, false);
            Button reloadBtn = reloadBtnGo.AddComponent<Button>();

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, ammoText, null, null,
                fireBtn, reloadBtn, null, null, null, null, null, null, null, null);
            gameManager.BindSceneHud(hud);
            input.IsInputEnabled = true;

            yield return null;

            fireBtn.onClick.Invoke();
            yield return null;

            Assert.AreEqual("09 / 10", ammoText.text);

            reloadBtn.onClick.Invoke();
            yield return null;
            Assert.AreEqual("RELOADING", ammoText.text);

            yield return new WaitForSecondsRealtime(0.35f);
            Assert.AreEqual("10 / 10", ammoText.text);

            UnityEngine.Object.Destroy(canvasGo);
            UnityEngine.Object.Destroy(rigGo);
        }

        [UnityTest]
        public IEnumerator GameManager_DeniedPermission_ShowsPermissionOverlay()
        {
            var settings = GameSettings.CreateRuntimeDefault();
            var rigGo = new GameObject("TestRig");
            InputManager input = rigGo.AddComponent<InputManager>();
            GameManager gameManager = rigGo.AddComponent<GameManager>();
            var fakePerms = new FakePermissionService(CameraPermissionStatus.DeniedPermanently);
            var fakeCamera = new FakeCameraFeedProvider();
            var fakeScenes = new FakeSceneLoader();
            gameManager.ConfigureServices(settings, fakePerms, fakeCamera, input, fakeScenes);

            var canvasGo = new GameObject("TestHudCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            HUDManager hud = canvasGo.AddComponent<HUDManager>();
            var permOverlay = new GameObject("PermOverlay");
            permOverlay.transform.SetParent(canvasGo.transform, false);

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, null, null, null,
                null, null, null, permOverlay, null, null, null, null, null, null);
            gameManager.BindSceneHud(hud);

            yield return null;

            var task = gameManager.InitializeBootstrapSequenceAsync();
            while (!task.IsCompleted)
            {
                yield return null;
            }

            Assert.AreEqual(GameFlowState.PermissionBlocked, gameManager.CurrentFlowState);
            Assert.IsTrue(hud.IsPermissionOverlayVisible);

            UnityEngine.Object.Destroy(canvasGo);
            UnityEngine.Object.Destroy(rigGo);
        }

        [UnityTest]
        public IEnumerator GameManager_PauseAndResume_UpdatesInputAndFlowState()
        {
            var settings = GameSettings.CreateRuntimeDefault();
            var rigGo = new GameObject("TestRig");
            InputManager input = rigGo.AddComponent<InputManager>();
            GameManager gameManager = rigGo.AddComponent<GameManager>();
            var fakePerms = new FakePermissionService(CameraPermissionStatus.Granted);
            var fakeCamera = new FakeCameraFeedProvider();
            var fakeScenes = new FakeSceneLoader();
            gameManager.ConfigureServices(settings, fakePerms, fakeCamera, input, fakeScenes);

            yield return null;
            var initTask = gameManager.InitializeBootstrapSequenceAsync();
            while (!initTask.IsCompleted)
            {
                yield return null;
            }

            var navTask = gameManager.NavigateToSceneAsync(SceneNames.Gameplay);
            while (!navTask.IsCompleted)
            {
                yield return null;
            }
            Assert.IsFalse(navTask.IsFaulted);
            Assert.AreEqual(GameFlowState.Gameplay, gameManager.CurrentFlowState);
            Assert.IsTrue(input.IsInputEnabled);

            gameManager.SendMessage("OnApplicationPause", true);
            yield return null;
            Assert.AreEqual(GameFlowState.Paused, gameManager.CurrentFlowState);
            Assert.IsFalse(input.IsInputEnabled);

            gameManager.SendMessage("OnApplicationPause", false);
            yield return null;
            Assert.AreEqual(GameFlowState.Gameplay, gameManager.CurrentFlowState);
            Assert.IsTrue(input.IsInputEnabled);

            UnityEngine.Object.Destroy(rigGo);
        }
    }
}
