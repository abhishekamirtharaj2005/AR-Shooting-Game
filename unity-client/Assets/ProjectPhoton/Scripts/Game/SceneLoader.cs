using System;
using System.Threading;
using System.Threading.Tasks;
using ProjectPhoton.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectPhoton.Game
{
    /// <summary>
    /// Asynchronous scene transition service validating Project Photon canonical scene names.
    /// </summary>
    public class SceneLoader : MonoBehaviour, ISceneLoader
    {
        public string ActiveSceneName => SceneManager.GetActiveScene().name;
        public bool IsLoading { get; private set; }

        public event Action<string> SceneLoadStarted;
        public event Action<float> SceneLoadProgress;
        public event Action<string> SceneLoadCompleted;

        public async Task LoadSceneAsync(string sceneName, CancellationToken cancellationToken = default)
        {
            if (!SceneNames.IsValid(sceneName))
            {
                throw new ArgumentException($"Invalid Project Photon scene name: '{sceneName}'.", nameof(sceneName));
            }

            if (IsLoading)
            {
                Debug.LogWarning($"[SceneLoader] Ignored request to load '{sceneName}' while another load is in progress.");
                return;
            }

            IsLoading = true;
            SceneLoadStarted?.Invoke(sceneName);

            try
            {
                AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
                if (operation == null)
                {
                    throw new InvalidOperationException($"SceneManager.LoadSceneAsync returned null for '{sceneName}'. Ensure it is added to Build Settings.");
                }

                while (!operation.isDone)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    SceneLoadProgress?.Invoke(Mathf.Clamp01(operation.progress / 0.9f));
                    await Task.Yield();
                }

                SceneLoadProgress?.Invoke(1f);
                SceneLoadCompleted?.Invoke(sceneName);
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
