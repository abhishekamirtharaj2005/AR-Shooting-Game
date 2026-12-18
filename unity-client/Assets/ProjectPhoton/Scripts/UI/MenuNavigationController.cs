using System;
using ProjectPhoton.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectPhoton.UI
{
    /// <summary>
    /// Binds menu/scene transition buttons (MainMenu, ArenaCalibration, Results) to the active game service.
    /// </summary>
    public class MenuNavigationController : MonoBehaviour
    {
        [Serializable]
        public struct SceneButtonBinding
        {
            public Button Button;
            public string TargetSceneName;
        }

        [SerializeField] private SceneButtonBinding[] _bindings = Array.Empty<SceneButtonBinding>();

        private IGameStateService _gameStateService;

        public void SetGameStateService(IGameStateService gameStateService)
        {
            _gameStateService = gameStateService;
        }

        public void SetBindings(SceneButtonBinding[] bindings)
        {
            UnbindAll();
            _bindings = bindings ?? Array.Empty<SceneButtonBinding>();
            if (Application.isPlaying && isActiveAndEnabled)
            {
                BindAll();
            }
        }

        private void OnEnable()
        {
            BindAll();
        }

        private void OnDisable()
        {
            UnbindAll();
        }

        private void BindAll()
        {
            if (_bindings == null)
            {
                return;
            }

            for (int i = 0; i < _bindings.Length; i++)
            {
                SceneButtonBinding binding = _bindings[i];
                if (binding.Button == null || string.IsNullOrWhiteSpace(binding.TargetSceneName))
                {
                    continue;
                }

                string target = binding.TargetSceneName;
                binding.Button.onClick.RemoveAllListeners();
                binding.Button.onClick.AddListener(() => Navigate(target));
            }
        }

        private void UnbindAll()
        {
            if (_bindings == null)
            {
                return;
            }

            for (int i = 0; i < _bindings.Length; i++)
            {
                if (_bindings[i].Button != null)
                {
                    _bindings[i].Button.onClick.RemoveAllListeners();
                }
            }
        }

        private void Navigate(string sceneName)
        {
            if (_gameStateService != null)
            {
                _ = _gameStateService.NavigateToSceneAsync(sceneName);
            }
            else
            {
                Debug.LogWarning($"[MenuNavigationController] No IGameStateService assigned; cannot load '{sceneName}'.");
            }
        }
    }
}
