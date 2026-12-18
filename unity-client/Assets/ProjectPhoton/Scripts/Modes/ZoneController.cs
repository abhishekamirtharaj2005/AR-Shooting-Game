using ProjectPhoton.Core.Modes;
using ProjectPhoton.Core.Networking;
using UnityEngine;

namespace ProjectPhoton.Modes
{
    /// <summary>
    /// Visualizes an arena capture zone for Capture The Zone matches using the server-replicated ZoneRuntimeState.
    /// </summary>
    public class ZoneController : MonoBehaviour
    {
        [SerializeField] private MatchModeManager _matchModeManager;
        [SerializeField] private Renderer _zoneRingRenderer;
        [SerializeField] private Color _neutralColor = new Color(0.9f, 0.9f, 1f, 0.55f);
        [SerializeField] private Color _alphaColor = new Color(0.05f, 0.88f, 1f, 0.75f);
        [SerializeField] private Color _betaColor = new Color(1.0f, 0.25f, 0.35f, 0.75f);
        [SerializeField] private Color _contestedColor = new Color(1.0f, 0.72f, 0.18f, 0.85f);

        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (_matchModeManager == null)
            {
                _matchModeManager = FindFirstObjectByType<MatchModeManager>();
            }
        }

        private void Update()
        {
            if (_matchModeManager == null || _zoneRingRenderer == null)
            {
                return;
            }

            ZoneRuntimeState state = _matchModeManager.ZoneState;
            Color targetColor = state.IsContested
                ? _contestedColor
                : state.OwnerTeam switch
                {
                    PlayerTeam.Alpha => _alphaColor,
                    PlayerTeam.Beta => _betaColor,
                    _ => _neutralColor
                };

            _mpb.SetColor(BaseColorId, targetColor);
            _zoneRingRenderer.SetPropertyBlock(_mpb);
        }
    }
}
