using ProjectPhoton.Core.UI;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// Configurable sci-fi theme palette, outdoor contrast defaults, and mobile VFX pool budgets.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultVisualTheme", menuName = "Project Photon/Visual Theme", order = 5)]
    public class PhotonVisualTheme : ScriptableObject
    {
        [Header("Sci-Fi Color Palette")]
        public Color DarkBackdrop = new Color(0.024f, 0.051f, 0.102f, 0.72f);
        public Color ElectricCyan = new Color(0.047f, 0.878f, 1.0f, 1.0f);
        public Color NeonBlue = new Color(0.169f, 0.608f, 1.0f, 1.0f);
        public Color VioletAccent = new Color(0.612f, 0.361f, 1.0f, 1.0f);
        public Color CombatAlertRed = new Color(1.0f, 0.231f, 0.302f, 1.0f);
        public Color HealthGreen = new Color(0.169f, 0.949f, 0.561f, 1.0f);
        public Color ShieldBlue = new Color(0.200f, 0.761f, 1.0f, 1.0f);
        public Color WarningAmber = new Color(1.0f, 0.722f, 0.180f, 1.0f);
        public Color PrimaryText = new Color(0.95f, 0.98f, 1.0f, 1.0f);

        [Header("Mobile VFX Pool Budgets (No Expensive Post-Processing)")]
        [Range(4, 32)] public int LaserBeamPoolSize = 12;
        [Range(4, 32)] public int MuzzleFlashPoolSize = 10;
        [Range(4, 32)] public int ImpactBurstPoolSize = 12;
        [Range(4, 16)] public int ShieldRipplePoolSize = 6;
        [Range(8, 32)] public int MaxParticlesPerImpact = 12;

        [Header("Holographic Transitions")]
        [Range(0.08f, 0.6f)] public float PanelTransitionSeconds = 0.20f;

        [Header("Default Accessibility")]
        public AccessibilitySettingsData DefaultAccessibility = new AccessibilitySettingsData();

        private void OnValidate()
        {
            if (DefaultAccessibility == null)
            {
                DefaultAccessibility = new AccessibilitySettingsData();
            }

            DefaultAccessibility.ValidateAndClamp();
        }

        public Color GetBackdropWithAccessibility(AccessibilitySettingsData accessibility)
        {
            float alpha = accessibility != null
                ? accessibility.ComputeEffectivePanelAlpha(DarkBackdrop.a)
                : DarkBackdrop.a;
            return new Color(DarkBackdrop.r, DarkBackdrop.g, DarkBackdrop.b, alpha);
        }

        public static PhotonVisualTheme CreateRuntimeDefault()
        {
            var theme = CreateInstance<PhotonVisualTheme>();
            theme.DefaultAccessibility = new AccessibilitySettingsData();
            return theme;
        }
    }
}
