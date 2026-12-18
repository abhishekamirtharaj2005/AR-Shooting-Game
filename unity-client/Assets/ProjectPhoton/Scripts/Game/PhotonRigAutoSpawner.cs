using UnityEngine;

namespace ProjectPhoton.Game
{
    /// <summary>
    /// Ensures the persistent PhotonCoreRig (GameManager + ARSession + XROrigin + CameraManager)
    /// exists even if a scene other than Bootstrap is launched directly in the Unity Editor.
    /// </summary>
    public class PhotonRigAutoSpawner : MonoBehaviour
    {
        private const string RigResourcePath = "PhotonCoreRig";

        private void Awake()
        {
            if (GameManager.Instance != null || FindFirstObjectByType<GameManager>() != null)
            {
                return;
            }

            GameObject rigPrefab = Resources.Load<GameObject>(RigResourcePath);
            if (rigPrefab == null)
            {
                Debug.LogWarning($"[PhotonRigAutoSpawner] '{RigResourcePath}' prefab not found in Resources. Run 'Project Photon/Milestone 1/Build Project Setup & Scenes'.");
                return;
            }

            Instantiate(rigPrefab);
        }
    }
}
