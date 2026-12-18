using System.Collections.Generic;
using ProjectPhoton.Core.Tracking;
using ProjectPhoton.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// Object-pooled spatial target indicator overlay projecting opponent positions into
    /// crisp on-screen brackets or off-screen directional edge arrows with distance readouts.
    /// </summary>
    public class SpatialTargetIndicatorUI : MonoBehaviour
    {
        public struct TargetMarkerInput
        {
            public string PlayerId;
            public Vector3 CameraLocalPosition;
            public bool IsEnemy;
        }

        [SerializeField] private RectTransform _container;
        [SerializeField] private float _horizontalFovDegrees = 68f;
        [SerializeField] private float _verticalFovDegrees = 42f;
        [SerializeField] private float _edgePadding = 0.08f;
        [SerializeField] private int _poolSize = 16;

        private sealed class IndicatorWidget
        {
            public RectTransform Root;
            public Image Diamond;
            public TMP_Text DistanceText;
        }

        private GenericObjectPool<IndicatorWidget> _pool;
        private readonly List<IndicatorWidget> _activeWidgets = new List<IndicatorWidget>(16);

        private void Awake()
        {
            if (_container == null) _container = GetComponent<RectTransform>();
            _pool = new GenericObjectPool<IndicatorWidget>(
                CreateWidget,
                initialCount: 4,
                maxPoolSize: Mathf.Max(4, _poolSize),
                onReturn: w => w.Root.gameObject.SetActive(false));
        }

        public void RenderTargets(IReadOnlyList<TargetMarkerInput> targets)
        {
            // Return previous frame's widgets to pool (zero per-frame allocations!)
            for (int i = 0; i < _activeWidgets.Count; i++)
            {
                _pool.Return(_activeWidgets[i]);
            }
            _activeWidgets.Clear();

            if (targets == null || _container == null)
            {
                return;
            }

            Vector2 size = _container.rect.size;
            for (int i = 0; i < targets.Count; i++)
            {
                TargetMarkerInput t = targets[i];
                SpatialIndicatorResult proj = SpatialIndicatorMath.ProjectTarget(
                    new Vec3(t.CameraLocalPosition.x, t.CameraLocalPosition.y, t.CameraLocalPosition.z),
                    _horizontalFovDegrees,
                    _verticalFovDegrees,
                    _edgePadding);

                IndicatorWidget widget = _pool.Rent();
                widget.Root.gameObject.SetActive(true);
                widget.Root.anchoredPosition = new Vector2(
                    (proj.ViewportX - 0.5f) * size.x,
                    (proj.ViewportY - 0.5f) * size.y);

                widget.Diamond.color = t.IsEnemy
                    ? new Color(1.0f, 0.231f, 0.302f, 0.92f)
                    : new Color(0.047f, 0.878f, 1.0f, 0.85f);
                widget.Diamond.rectTransform.localRotation = Quaternion.Euler(
                    0f, 0f, proj.IsOnScreen ? 45f : proj.EdgeAngleDegrees);
                widget.DistanceText.text = $"{proj.DistanceMeters:F1}m";

                _activeWidgets.Add(widget);
            }
        }

        private IndicatorWidget CreateWidget()
        {
            var rootObj = new GameObject("SpatialTargetMarker", typeof(RectTransform));
            rootObj.transform.SetParent(_container, false);
            var rootRt = rootObj.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(44f, 44f);

            var diamondObj = new GameObject("MarkerIcon", typeof(RectTransform));
            diamondObj.transform.SetParent(rootObj.transform, false);
            var dRt = diamondObj.GetComponent<RectTransform>();
            dRt.sizeDelta = new Vector2(18f, 18f);
            var diamond = diamondObj.AddComponent<Image>();
            diamond.raycastTarget = false;

            var txtObj = new GameObject("Dist", typeof(RectTransform));
            txtObj.transform.SetParent(rootObj.transform, false);
            var tRt = txtObj.GetComponent<RectTransform>();
            tRt.anchoredPosition = new Vector2(0f, -20f);
            tRt.sizeDelta = new Vector2(64f, 20f);
            var tmp = txtObj.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 14;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;

            return new IndicatorWidget { Root = rootRt, Diamond = diamond, DistanceText = tmp };
        }
    }
}
