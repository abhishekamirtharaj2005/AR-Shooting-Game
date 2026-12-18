using System;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Serializable, platform-independent configuration values for Project Photon.
    /// Wrapped by the Unity ScriptableObject <c>GameSettings</c>.
    /// </summary>
    [Serializable]
    public class GameSettingsData
    {
        // Rendering & Performance
        public int TargetFrameRate = 60;
        public int PreferredCameraWidth = 1280;
        public int PreferredCameraHeight = 720;
        public int PreferredCameraFps = 60;
        public bool EnableAutoFocus = true;
        public CameraRenderOrderPreference BackgroundRenderOrder = CameraRenderOrderPreference.BeforeOpaques;
        public float CameraInitTimeoutSeconds = 12.0f;

        // UI & Responsive HUD
        public int ReferenceResolutionWidth = 1920;
        public int ReferenceResolutionHeight = 1080;
        public float ScreenMatchWidthOrHeight = 0.5f;
        public float CrosshairRecoilKickPixels = 14.0f;
        public float CrosshairRecoverySpeed = 12.0f;

        // Weapon Display & Responsiveness (Milestone 1 local HUD feedback only; no damage/network)
        public string WeaponName = "PHOTON PULSE MK-I";
        public string FireModeLabel = "SEMI-AUTO";
        public int MagazineSize = 24;
        public float FireCooldownSeconds = 0.16f;
        public float ReloadDurationSeconds = 1.6f;
        public int DefaultMaxHealth = 100;
        public int DefaultMaxShield = 50;

        /// <summary>
        /// Clamps and sanitizes all configurable parameters to safe runtime bounds.
        /// </summary>
        public void ValidateAndClamp()
        {
            TargetFrameRate = ClampInt(TargetFrameRate, 30, 120);
            PreferredCameraWidth = ClampInt(PreferredCameraWidth, 640, 3840);
            PreferredCameraHeight = ClampInt(PreferredCameraHeight, 480, 2160);
            PreferredCameraFps = ClampInt(PreferredCameraFps, 24, 120);

            if (CameraInitTimeoutSeconds < 3.0f)
            {
                CameraInitTimeoutSeconds = 3.0f;
            }
            else if (CameraInitTimeoutSeconds > 60.0f)
            {
                CameraInitTimeoutSeconds = 60.0f;
            }

            ReferenceResolutionWidth = ClampInt(ReferenceResolutionWidth, 800, 3840);
            ReferenceResolutionHeight = ClampInt(ReferenceResolutionHeight, 600, 2160);
            ScreenMatchWidthOrHeight = ClampFloat(ScreenMatchWidthOrHeight, 0.0f, 1.0f);
            CrosshairRecoilKickPixels = ClampFloat(CrosshairRecoilKickPixels, 0.0f, 64.0f);
            CrosshairRecoverySpeed = ClampFloat(CrosshairRecoverySpeed, 1.0f, 40.0f);

            if (string.IsNullOrWhiteSpace(WeaponName))
            {
                WeaponName = "PHOTON PULSE MK-I";
            }

            if (string.IsNullOrWhiteSpace(FireModeLabel))
            {
                FireModeLabel = "SEMI-AUTO";
            }

            MagazineSize = ClampInt(MagazineSize, 1, 200);
            FireCooldownSeconds = ClampFloat(FireCooldownSeconds, 0.04f, 5.0f);
            ReloadDurationSeconds = ClampFloat(ReloadDurationSeconds, 0.25f, 10.0f);
            DefaultMaxHealth = ClampInt(DefaultMaxHealth, 1, 10000);
            DefaultMaxShield = ClampInt(DefaultMaxShield, 0, 10000);
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static float ClampFloat(float value, float min, float max)
        {
            if (float.IsNaN(value) || value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
