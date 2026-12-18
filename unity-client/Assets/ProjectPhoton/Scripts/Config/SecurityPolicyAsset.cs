using ProjectPhoton.Core.Security;
using UnityEngine;

namespace ProjectPhoton.Config
{
    /// <summary>
    /// ScriptableObject holding configurable anti-cheat, tracking anomaly,
    /// disconnect abuse, replay protection, and approved arena safety boundary settings.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultSecurityPolicy", menuName = "Project Photon/Security Policy", order = 7)]
    public class SecurityPolicyAsset : ScriptableObject
    {
        [SerializeField] private SecurityPolicyConfig _policy = new SecurityPolicyConfig();
        [SerializeField] private ArenaBoundaryBox _arenaBoundary = ArenaBoundaryBox.CreateDefault(10f, 10f);

        public SecurityPolicyConfig Policy
        {
            get
            {
                _policy ??= new SecurityPolicyConfig();
                _policy.ValidateAndClamp();
                return _policy;
            }
        }

        public ArenaBoundaryBox ArenaBoundary
        {
            get
            {
                _arenaBoundary.ValidateAndClamp();
                return _arenaBoundary;
            }
        }

        private void OnValidate()
        {
            _policy?.ValidateAndClamp();
            _arenaBoundary.ValidateAndClamp();
        }

        public static SecurityPolicyAsset CreateRuntimeDefault()
        {
            var asset = CreateInstance<SecurityPolicyAsset>();
            asset._policy = new SecurityPolicyConfig();
            asset._policy.ValidateAndClamp();
            asset._arenaBoundary = ArenaBoundaryBox.CreateDefault(10f, 10f);
            return asset;
        }
    }
}
