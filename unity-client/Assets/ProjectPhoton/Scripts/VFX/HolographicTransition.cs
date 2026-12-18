using System;
using System.Collections;
using UnityEngine;

namespace ProjectPhoton.VFX
{
    /// <summary>
    /// Lightweight holographic UI panel transition using CanvasGroup alpha and subtle scale pulse
    /// (zero full-screen post-processing or expensive layout rebuilds).
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class HolographicTransition : MonoBehaviour
    {
        [SerializeField] private float _durationSeconds = 0.20f;
        [SerializeField] private float _hiddenScale = 0.94f;

        private CanvasGroup _canvasGroup;
        private RectTransform _rectTransform;
        private Coroutine _activeRoutine;

        private void Awake()
        {
            _canvasGroup = GetComponent<CanvasGroup>();
            _rectTransform = GetComponent<RectTransform>();
        }

        public void Show(Action onComplete = null)
        {
            gameObject.SetActive(true);
            RunTransition(1f, 1f, deactivateOnEnd: false, onComplete);
        }

        public void Hide(Action onComplete = null)
        {
            RunTransition(0f, _hiddenScale, deactivateOnEnd: true, onComplete);
        }

        private void RunTransition(float targetAlpha, float targetScale, bool deactivateOnEnd, Action onComplete)
        {
            if (_canvasGroup == null) _canvasGroup = GetComponent<CanvasGroup>();
            if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();

            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
            }

            _activeRoutine = StartCoroutine(TransitionRoutine(targetAlpha, targetScale, deactivateOnEnd, onComplete));
        }

        private IEnumerator TransitionRoutine(float targetAlpha, float targetScale, bool deactivateOnEnd, Action onComplete)
        {
            float startAlpha = _canvasGroup.alpha;
            float startScale = _rectTransform != null ? _rectTransform.localScale.x : 1f;
            float elapsed = 0f;
            float dur = Mathf.Max(0.05f, _durationSeconds);

            _canvasGroup.interactable = targetAlpha > 0.5f;
            _canvasGroup.blocksRaycasts = targetAlpha > 0.5f;

            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
                if (_rectTransform != null)
                {
                    float s = Mathf.Lerp(startScale, targetScale, t);
                    _rectTransform.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }

            _canvasGroup.alpha = targetAlpha;
            if (_rectTransform != null)
            {
                _rectTransform.localScale = new Vector3(targetScale, targetScale, 1f);
            }

            if (deactivateOnEnd)
            {
                gameObject.SetActive(false);
            }

            _activeRoutine = null;
            onComplete?.Invoke();
        }
    }
}
