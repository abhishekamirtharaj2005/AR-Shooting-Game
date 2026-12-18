using ProjectPhoton.Core;
using UnityEngine;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// Constrains edge-docked HUD containers to Screen.safeArea across diverse mobile aspect ratios and cutouts.
    /// Keep the centered crosshair outside SafeAreaFitter so the reticle always stays dead-center on screen.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _lastSafeArea = Rect.zero;
        private Vector2Int _lastScreenSize = Vector2Int.zero;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            ApplySafeArea();
        }

        private void Update()
        {
            if (_lastSafeArea != Screen.safeArea ||
                _lastScreenSize.x != Screen.width ||
                _lastScreenSize.y != Screen.height)
            {
                ApplySafeArea();
            }
        }

        public void ApplySafeArea()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }

            Rect safeArea = Screen.safeArea;
            _lastSafeArea = safeArea;
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);

            NormalizedRect anchors = SafeAreaMath.ComputeNormalizedAnchors(
                safeArea.x,
                safeArea.y,
                safeArea.width,
                safeArea.height,
                Screen.width,
                Screen.height);

            _rectTransform.anchorMin = new Vector2(anchors.MinX, anchors.MinY);
            _rectTransform.anchorMax = new Vector2(anchors.MaxX, anchors.MaxY);
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
