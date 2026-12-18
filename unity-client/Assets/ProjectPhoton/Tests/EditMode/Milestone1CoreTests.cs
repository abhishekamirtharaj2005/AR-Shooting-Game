using NUnit.Framework;
using ProjectPhoton.Core;

namespace ProjectPhoton.Tests.EditMode
{
    [TestFixture]
    public class Milestone1CoreTests
    {
        [Test]
        public void SceneNames_ContainsAllRequiredScenesInOrder()
        {
            Assert.AreEqual(
                new[]
                {
                    SceneNames.Bootstrap,
                    SceneNames.MainMenu,
                    SceneNames.ArenaCalibration,
                    SceneNames.Gameplay,
                    SceneNames.Results
                },
                SceneNames.OrderedScenes);

            Assert.IsTrue(SceneNames.IsValid(SceneNames.Bootstrap));
            Assert.IsTrue(SceneNames.IsValid(SceneNames.MainMenu));
            Assert.IsTrue(SceneNames.IsValid(SceneNames.ArenaCalibration));
            Assert.IsTrue(SceneNames.IsValid(SceneNames.Gameplay));
            Assert.IsTrue(SceneNames.IsValid(SceneNames.Results));

            Assert.IsFalse(SceneNames.IsValid(""));
            Assert.IsFalse(SceneNames.IsValid(null));
            Assert.IsFalse(SceneNames.IsValid("NonExistentScene"));
        }

        [Test]
        public void GameSettingsData_ValidateAndClamp_EnforcesSafeBounds()
        {
            var data = new GameSettingsData
            {
                TargetFrameRate = 5,
                PreferredCameraWidth = 100,
                PreferredCameraHeight = 99999,
                CameraInitTimeoutSeconds = 0.2f,
                ScreenMatchWidthOrHeight = 2.5f,
                WeaponName = "   ",
                FireModeLabel = "",
                MagazineSize = -10,
                FireCooldownSeconds = 0.001f,
                ReloadDurationSeconds = 50f,
                DefaultMaxHealth = 0,
                DefaultMaxShield = -5
            };

            data.ValidateAndClamp();

            Assert.AreEqual(30, data.TargetFrameRate);
            Assert.AreEqual(640, data.PreferredCameraWidth);
            Assert.AreEqual(2160, data.PreferredCameraHeight);
            Assert.AreEqual(3.0f, data.CameraInitTimeoutSeconds, 0.001f);
            Assert.AreEqual(1.0f, data.ScreenMatchWidthOrHeight, 0.001f);
            Assert.AreEqual("PHOTON PULSE MK-I", data.WeaponName);
            Assert.AreEqual("SEMI-AUTO", data.FireModeLabel);
            Assert.AreEqual(1, data.MagazineSize);
            Assert.AreEqual(0.04f, data.FireCooldownSeconds, 0.001f);
            Assert.AreEqual(10.0f, data.ReloadDurationSeconds, 0.001f);
            Assert.AreEqual(1, data.DefaultMaxHealth);
            Assert.AreEqual(0, data.DefaultMaxShield);
        }

        [Test]
        public void PermissionStateMachine_HandlesDeniedAndSettingsResumeRecovery()
        {
            var machine = new CameraPermissionStateMachine();
            Assert.AreEqual(CameraPermissionStatus.Unknown, machine.Status);

            machine.BeginRequest();
            Assert.AreEqual(CameraPermissionStatus.Checking, machine.Status);

            machine.HandleDenied(dontAskAgain: false);
            Assert.AreEqual(CameraPermissionStatus.Denied, machine.Status);
            Assert.IsFalse(machine.ShouldShowSettingsPrompt);
            Assert.AreEqual(1, machine.DenialCount);

            machine.BeginRequest();
            machine.HandleDenied(dontAskAgain: true);
            Assert.AreEqual(CameraPermissionStatus.DeniedPermanently, machine.Status);
            Assert.IsTrue(machine.ShouldShowSettingsPrompt);
            Assert.AreEqual(2, machine.DenialCount);

            // Simulate user enabling permission in Android Settings and returning to app
            machine.HandleApplicationResumed(isNowGranted: true);
            Assert.AreEqual(CameraPermissionStatus.Granted, machine.Status);
            Assert.IsFalse(machine.ShouldShowSettingsPrompt);
            Assert.AreEqual(0, machine.DenialCount);
        }

        [Test]
        public void PermissionStateMachine_DismissedPrompt_WithoutGrant_TransitionsToDenied()
        {
            var machine = new CameraPermissionStateMachine();
            machine.BeginRequest();
            machine.HandleRequestDismissed(isCurrentlyGranted: false);

            Assert.AreEqual(CameraPermissionStatus.Denied, machine.Status);
        }

        [Test]
        public void CameraLifecycle_InitializesStreamsAndResumesAfterPause()
        {
            var lifecycle = new CameraLifecycleStateMachine(initTimeoutSeconds: 10f);

            lifecycle.BeginAvailabilityCheck();
            Assert.AreEqual(CameraFeedState.CheckingAvailability, lifecycle.State);

            lifecycle.BeginInitializingRearCamera();
            Assert.AreEqual(CameraFeedState.Initializing, lifecycle.State);

            lifecycle.MarkFirstFrameReceived();
            Assert.AreEqual(CameraFeedState.Streaming, lifecycle.State);
            Assert.IsTrue(lifecycle.IsStreaming);

            // App backgrounded
            bool paused = lifecycle.HandleApplicationPause(true);
            Assert.IsTrue(paused);
            Assert.AreEqual(CameraFeedState.Paused, lifecycle.State);
            Assert.IsFalse(lifecycle.IsStreaming);

            // App foregrounded -> resumes initializing -> receives frame -> streaming
            bool resumed = lifecycle.HandleApplicationPause(false);
            Assert.IsTrue(resumed);
            Assert.AreEqual(CameraFeedState.Initializing, lifecycle.State);

            lifecycle.MarkFirstFrameReceived();
            Assert.AreEqual(CameraFeedState.Streaming, lifecycle.State);
        }

        [Test]
        public void CameraLifecycle_TimesOut_WhenNoFramesArrive()
        {
            var lifecycle = new CameraLifecycleStateMachine(initTimeoutSeconds: 5f);
            CameraFailureReason recordedReason = CameraFailureReason.None;
            lifecycle.Failed += (reason, _) => recordedReason = reason;

            lifecycle.BeginAvailabilityCheck();
            lifecycle.BeginInitializingRearCamera();

            lifecycle.Tick(3.0f);
            Assert.AreEqual(CameraFeedState.Initializing, lifecycle.State);

            lifecycle.Tick(2.5f);
            Assert.AreEqual(CameraFeedState.Failed, lifecycle.State);
            Assert.AreEqual(CameraFailureReason.InitializationTimeout, recordedReason);
        }

        [Test]
        public void WeaponDisplayState_FireCooldownAndReload_RespondCorrectly()
        {
            var settings = new GameSettingsData
            {
                MagazineSize = 2,
                FireCooldownSeconds = 0.2f,
                ReloadDurationSeconds = 1.0f
            };
            var weapon = new WeaponDisplayState(settings);

            Assert.AreEqual(2, weapon.CurrentAmmo);
            Assert.IsTrue(weapon.TryFire());
            Assert.AreEqual(1, weapon.CurrentAmmo);

            // Cooldown should block immediate second shot
            Assert.IsFalse(weapon.TryFire());
            Assert.AreEqual(1, weapon.CurrentAmmo);

            // Advance past cooldown and fire last round
            weapon.Tick(0.25f);
            Assert.IsTrue(weapon.TryFire());
            Assert.AreEqual(0, weapon.CurrentAmmo);

            // Advance past cooldown and try firing empty -> auto-starts reload
            weapon.Tick(0.25f);
            Assert.IsFalse(weapon.TryFire());
            Assert.IsTrue(weapon.IsReloading);

            weapon.Tick(0.5f);
            Assert.IsTrue(weapon.IsReloading);
            Assert.AreEqual(0.5f, weapon.ReloadProgress01, 0.01f);

            weapon.Tick(0.6f);
            Assert.IsFalse(weapon.IsReloading);
            Assert.AreEqual(2, weapon.CurrentAmmo);
        }

        [Test]
        public void SafeAreaMath_ComputesNormalizedAnchorsForNotchedScreens()
        {
            // 2400x1080 display with 120px notch cutout on left and 60px gesture bar on bottom
            NormalizedRect anchors = SafeAreaMath.ComputeNormalizedAnchors(120f, 60f, 2220f, 1020f, 2400, 1080);

            Assert.AreEqual(0.05f, anchors.MinX, 0.001f);
            Assert.AreEqual(60f / 1080f, anchors.MinY, 0.001f);
            Assert.AreEqual(2340f / 2400f, anchors.MaxX, 0.001f);
            Assert.AreEqual(1.0f, anchors.MaxY, 0.001f);

            // Degenerate zero-size screen must not divide by zero
            NormalizedRect fallback = SafeAreaMath.ComputeNormalizedAnchors(0f, 0f, 0f, 0f, 0, 0);
            Assert.AreEqual(0f, fallback.MinX, 0.001f);
            Assert.AreEqual(1f, fallback.MaxX, 0.001f);
        }
    }
}
