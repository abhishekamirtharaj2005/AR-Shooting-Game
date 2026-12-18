using System;
using System.Collections.Generic;
using System.IO;
using ProjectPhoton.Camera;
using ProjectPhoton.Config;
using ProjectPhoton.Core;
using ProjectPhoton.Game;
using ProjectPhoton.Input;
using ProjectPhoton.UI;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Idempotent Unity 6 Editor builder for Project Photon Milestone 1:
    /// configures Android Player Settings, URP + ARBackgroundRendererFeature, ARCore XR Plug-in Management,
    /// GameSettings, PhotonCoreRig prefab, and all 5 Milestone 1 scenes with futuristic sci-fi HUD.
    /// </summary>
    [InitializeOnLoad]
    public static class Milestone1ProjectSetup
    {
        private const string ScenesFolder = "Assets/ProjectPhoton/Scenes";
        private const string SettingsFolder = "Assets/ProjectPhoton/Settings";
        private const string ResourcesFolder = "Assets/ProjectPhoton/Resources";
        private const string ArtUiFolder = "Assets/ProjectPhoton/Art/UI";

        private const string RendererAssetPath = SettingsFolder + "/Mobile_UniversalRenderer.asset";
        private const string UrpPipelineAssetPath = SettingsFolder + "/Mobile_URP_Pipeline.asset";
        private const string GameSettingsAssetPath = ResourcesFolder + "/DefaultGameSettings.asset";
        private const string CoreRigPrefabPath = ResourcesFolder + "/PhotonCoreRig.prefab";
        private const string WhiteSpriteTexturePath = ArtUiFolder + "/PhotonWhitePixel.png";
        private const string FallbackFontPath = SettingsFolder + "/PhotonFallbackTMPFont.asset";

        private const string PromptShownSessionKey = "ProjectPhoton_M1SetupPromptShown";

        // Sci-Fi Color Palette
        private static readonly Color CyanAccent = new Color(0.05f, 0.88f, 1.0f, 0.95f);
        private static readonly Color CyanDim = new Color(0.05f, 0.88f, 1.0f, 0.35f);
        private static readonly Color PanelBackground = new Color(0.03f, 0.08f, 0.14f, 0.62f);
        private static readonly Color OverlayBackground = new Color(0.02f, 0.04f, 0.08f, 0.86f);
        private static readonly Color HealthGreen = new Color(0.18f, 0.95f, 0.56f, 0.95f);
        private static readonly Color ShieldBlue = new Color(0.22f, 0.68f, 1.0f, 0.95f);
        private static readonly Color WarningAmber = new Color(1.0f, 0.72f, 0.18f, 0.95f);
        private static readonly Color FireCoral = new Color(1.0f, 0.28f, 0.28f, 0.88f);

        static Milestone1ProjectSetup()
        {
            EditorApplication.delayCall += PromptFirstTimeSetupIfNeeded;
        }

        private static void PromptFirstTimeSetupIfNeeded()
        {
            if (Application.isBatchMode || SessionState.GetBool(PromptShownSessionKey, false))
            {
                return;
            }

            string bootstrapScene = $"{ScenesFolder}/{SceneNames.Bootstrap}.unity";
            if (File.Exists(bootstrapScene))
            {
                return;
            }

            SessionState.SetBool(PromptShownSessionKey, true);
            bool runNow = EditorUtility.DisplayDialog(
                "Project Photon — Milestone 1 Setup",
                "Milestone 1 scenes, URP ARBackgroundRendererFeature, and Android settings have not been generated yet.\n\nGenerate them automatically now?",
                "Generate Now",
                "Later");

            if (runNow)
            {
                BuildProjectSetupAndScenes();
            }
        }

        [MenuItem("Project Photon/Milestone 1/Build Project Setup & Scenes", false, 1)]
        public static void BuildProjectSetupAndScenes()
        {
            try
            {
                EnsureFolders();
                Sprite whiteSprite = EnsureWhitePixelSprite();
                TMP_FontAsset uiFont = ResolveOrCreateUiFont();

                ConfigureAndroidProjectSettings();
                ConfigureUrpForMobileAR();
                GameSettings settings = EnsureDefaultGameSettings();
                GameObject coreRigPrefab = CreateOrUpdateCoreRigPrefab(settings);

                BuildAllScenes(coreRigPrefab, whiteSprite, uiFont);
                RegisterBuildScenes();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[ProjectPhoton] Milestone 1 setup complete: Android, URP + ARCore, PhotonCoreRig, and 5 scenes generated.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ProjectPhoton] Milestone 1 setup failed: {ex}");
                throw;
            }
        }

        /// <summary>
        /// Batch-mode entrypoint for automated CLI execution:
        /// Unity.exe -batchmode -quit -projectPath unity-client -executeMethod ProjectPhoton.Editor.Milestone1ProjectSetup.RunBatchSetup
        /// </summary>
        public static void RunBatchSetup()
        {
            BuildProjectSetupAndScenes();
        }

        private static void EnsureFolders()
        {
            EnsureFolderPath("Assets/ProjectPhoton");
            EnsureFolderPath(ScenesFolder);
            EnsureFolderPath(SettingsFolder);
            EnsureFolderPath(ResourcesFolder);
            EnsureFolderPath("Assets/ProjectPhoton/Art");
            EnsureFolderPath(ArtUiFolder);
        }

        private static void EnsureFolderPath(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string folderName = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolderPath(parent);
            }

            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static void ConfigureAndroidProjectSettings()
        {
            PlayerSettings.companyName = "ProjectPhoton";
            PlayerSettings.productName = "Project Photon";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.projectphoton.arshooter");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.forceInternetPermission = true;

            // Landscape sci-fi weapon orientation with auto-rotation across left/right landscape.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                }
                else
                {
                    Debug.LogWarning("[ProjectPhoton] Android Build Support module is not installed in this Unity Editor; skipped SwitchActiveBuildTarget.");
                }
            }

            TryEnableArCoreLoader();
        }

        private static void TryEnableArCoreLoader()
        {
            var androidSettings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (androidSettings == null || androidSettings.Manager == null)
            {
                Debug.LogWarning("[ProjectPhoton] XRGeneralSettings for Android is not initialized yet. Open Edit -> Project Settings -> XR Plug-in Management -> Android and enable Google ARCore.");
                return;
            }

            androidSettings.InitManagerOnStart = true;
            string loaderType = typeof(ARCoreLoader).FullName;
            bool assigned = XRPackageMetadataStore.AssignLoader(androidSettings.Manager, loaderType, BuildTargetGroup.Android);
            if (assigned)
            {
                EditorUtility.SetDirty(androidSettings);
                EditorUtility.SetDirty(androidSettings.Manager);
            }
            else
            {
                Debug.LogWarning("[ProjectPhoton] Could not assign ARCoreLoader automatically. Verify Google ARCore in Project Settings -> XR Plug-in Management.");
            }
        }

        private static void ConfigureUrpForMobileAR()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
            }

            rendererData.depthPrimingMode = DepthPrimingMode.Disabled;
            EnsureArBackgroundRendererFeature(rendererData);
            EditorUtility.SetDirty(rendererData);

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpPipelineAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, UrpPipelineAssetPath);
            }

            // Mobile optimization: disable MSAA & HDR for fast passthrough compositing, short shadow distance.
            urpAsset.msaaSampleCount = 1;
            urpAsset.supportsHDR = false;
            urpAsset.shadowDistance = 20f;
            urpAsset.renderScale = 1.0f;
            EditorUtility.SetDirty(urpAsset);

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            QualitySettings.renderPipeline = urpAsset;
        }

        private static void EnsureArBackgroundRendererFeature(ScriptableRendererData rendererData)
        {
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                if (rendererData.rendererFeatures[i] is ARBackgroundRendererFeature)
                {
                    return;
                }
            }

            ARBackgroundRendererFeature arFeature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            arFeature.name = nameof(ARBackgroundRendererFeature);
            AssetDatabase.AddObjectToAsset(arFeature, rendererData);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(arFeature, out _, out long localId);

            SerializedObject serializedRenderer = new SerializedObject(rendererData);
            serializedRenderer.Update();

            SerializedProperty featuresProp = serializedRenderer.FindProperty("m_RendererFeatures");
            SerializedProperty featureMapProp = serializedRenderer.FindProperty("m_RendererFeatureMap");

            int index = featuresProp.arraySize;
            featuresProp.arraySize++;
            featuresProp.GetArrayElementAtIndex(index).objectReferenceValue = arFeature;

            if (featureMapProp != null)
            {
                featureMapProp.arraySize++;
                featureMapProp.GetArrayElementAtIndex(index).longValue = localId;
            }

            serializedRenderer.ApplyModifiedProperties();
            rendererData.SetDirty();
            AssetDatabase.SaveAssetIfDirty(rendererData);
        }

        private static GameSettings EnsureDefaultGameSettings()
        {
            GameSettings existing = AssetDatabase.LoadAssetAtPath<GameSettings>(GameSettingsAssetPath);
            if (existing != null)
            {
                return existing;
            }

            GameSettings created = ScriptableObject.CreateInstance<GameSettings>();
            created.ApplyData(new GameSettingsData());
            AssetDatabase.CreateAsset(created, GameSettingsAssetPath);
            return created;
        }

        private static GameObject CreateOrUpdateCoreRigPrefab(GameSettings settings)
        {
            GameObject root = new GameObject("PhotonCoreRig");

            try
            {
                GameManager gameManager = root.AddComponent<GameManager>();
                CameraPermissionManager permissionManager = root.AddComponent<CameraPermissionManager>();
                CameraManager cameraManager = root.AddComponent<CameraManager>();
                InputManager inputManager = root.AddComponent<InputManager>();
                SceneLoader sceneLoader = root.AddComponent<SceneLoader>();

                // AR Session + ARInputManager
                GameObject sessionObj = new GameObject("AR Session");
                sessionObj.transform.SetParent(root.transform, false);
                ARSession arSession = sessionObj.AddComponent<ARSession>();
                sessionObj.AddComponent<ARInputManager>();

                // XR Origin -> Camera Offset -> Main Camera (AR Camera)
                GameObject xrOriginObj = new GameObject("XR Origin");
                xrOriginObj.transform.SetParent(root.transform, false);
                XROrigin xrOrigin = xrOriginObj.AddComponent<XROrigin>();

                GameObject cameraOffsetObj = new GameObject("Camera Offset");
                cameraOffsetObj.transform.SetParent(xrOriginObj.transform, false);
                xrOrigin.CameraFloorOffsetObject = cameraOffsetObj;

                GameObject mainCamObj = new GameObject("Main Camera");
                mainCamObj.tag = "MainCamera";
                mainCamObj.transform.SetParent(cameraOffsetObj.transform, false);

                UnityEngine.Camera camera = mainCamObj.AddComponent<UnityEngine.Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 200f;

                mainCamObj.AddComponent<AudioListener>();
                mainCamObj.GetUniversalAdditionalCameraData();

                TrackedPoseDriver poseDriver = mainCamObj.AddComponent<TrackedPoseDriver>();
                poseDriver.positionInput = new InputActionProperty(
                    new InputAction("ARPosition", InputActionType.Value, "<HandheldARInputDevice>/devicePosition", expectedControlType: "Vector3"));
                poseDriver.rotationInput = new InputActionProperty(
                    new InputAction("ARRotation", InputActionType.Value, "<HandheldARInputDevice>/deviceRotation", expectedControlType: "Quaternion"));

                ARCameraManager arCameraManager = mainCamObj.AddComponent<ARCameraManager>();
                arCameraManager.requestedFacingDirection = CameraFacingDirection.World;
                arCameraManager.autoFocusRequested = settings.Data.EnableAutoFocus;
                arCameraManager.requestedBackgroundRenderingMode = CameraBackgroundRenderingMode.BeforeOpaques;

                ARCameraBackground arCameraBackground = mainCamObj.AddComponent<ARCameraBackground>();
                xrOrigin.Camera = camera;

                // Wire SerializedObject references cleanly
                WireCameraManagerFields(cameraManager, arSession, arCameraManager, arCameraBackground, camera, permissionManager, settings);
                WireGameManagerFields(gameManager, settings, permissionManager, cameraManager, inputManager, sceneLoader);

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, CoreRigPrefabPath);
                return savedPrefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void WireCameraManagerFields(
            CameraManager cameraManager,
            ARSession arSession,
            ARCameraManager arCameraManager,
            ARCameraBackground arCameraBackground,
            UnityEngine.Camera arCamera,
            CameraPermissionManager permissionManager,
            GameSettings settings)
        {
            SerializedObject so = new SerializedObject(cameraManager);
            so.FindProperty("_arSession").objectReferenceValue = arSession;
            so.FindProperty("_arCameraManager").objectReferenceValue = arCameraManager;
            so.FindProperty("_arCameraBackground").objectReferenceValue = arCameraBackground;
            so.FindProperty("_arCamera").objectReferenceValue = arCamera;
            so.FindProperty("_permissionManager").objectReferenceValue = permissionManager;
            so.FindProperty("_gameSettings").objectReferenceValue = settings;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireGameManagerFields(
            GameManager gameManager,
            GameSettings settings,
            CameraPermissionManager permissionManager,
            CameraManager cameraManager,
            InputManager inputManager,
            SceneLoader sceneLoader)
        {
            SerializedObject so = new SerializedObject(gameManager);
            so.FindProperty("_gameSettings").objectReferenceValue = settings;
            so.FindProperty("_permissionManager").objectReferenceValue = permissionManager;
            so.FindProperty("_cameraManager").objectReferenceValue = cameraManager;
            so.FindProperty("_inputManager").objectReferenceValue = inputManager;
            so.FindProperty("_sceneLoader").objectReferenceValue = sceneLoader;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildAllScenes(GameObject coreRigPrefab, Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            BuildBootstrapScene(coreRigPrefab, whiteSprite, uiFont);
            BuildMainMenuScene(whiteSprite, uiFont);
            BuildArenaCalibrationScene(whiteSprite, uiFont);
            BuildGameplayScene(whiteSprite, uiFont);
            BuildResultsScene(whiteSprite, uiFont);
        }

        private static void BuildBootstrapScene(GameObject coreRigPrefab, Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PrefabUtility.InstantiatePrefab(coreRigPrefab);
            CreateEventSystem();

            Canvas canvas = CreateResponsiveCanvas("BootstrapHUDCanvas", out CanvasScaler scaler);
            HUDManager hud = canvas.gameObject.AddComponent<HUDManager>();

            GameObject safeRoot = CreateSafeAreaRoot(canvas.transform);
            TMP_Text badge = CreateHudBadge(safeRoot.transform, "OPTICS: INITIALIZING REAR FEED...", new Vector2(0.5f, 0.92f), uiFont, whiteSprite);
            CreatePermissionAndFailureOverlays(
                safeRoot.transform,
                whiteSprite,
                uiFont,
                out GameObject permRoot,
                out TMP_Text permText,
                out Button retryPermBtn,
                out Button openSettingsBtn,
                out GameObject failRoot,
                out TMP_Text failText,
                out Button retryCamBtn);

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, null, null, null,
                null, null, badge, permRoot, permText, retryPermBtn, openSettingsBtn, failRoot, failText, retryCamBtn);
            EditorUtility.SetDirty(hud);

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{SceneNames.Bootstrap}.unity");
        }

        private static void BuildMainMenuScene(Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateSceneAutoSpawner();
            CreateEventSystem();

            Canvas canvas = CreateResponsiveCanvas("MainMenuCanvas", out CanvasScaler scaler);
            HUDManager hud = canvas.gameObject.AddComponent<HUDManager>();
            GameObject safeRoot = CreateSafeAreaRoot(canvas.transform);

            TMP_Text badge = CreateHudBadge(safeRoot.transform, "OPTICS: LIVE REAR FEED", new Vector2(0.5f, 0.92f), uiFont, whiteSprite);

            GameObject panel = CreatePanel(safeRoot.transform, "MenuPanel", new Vector2(0.5f, 0.5f), new Vector2(720f, 430f), PanelBackground, whiteSprite);
            CreateLabel(panel.transform, "Title", "PROJECT PHOTON", 52, CyanAccent, new Vector2(0f, 130f), new Vector2(640f, 70f), uiFont);
            CreateLabel(panel.transform, "Subtitle", "MILESTONE 1 // LIVE AR OPTICS READY", 22, Color.white, new Vector2(0f, 72f), new Vector2(640f, 40f), uiFont);

            Button calibrateBtn = CreateSciFiButton(panel.transform, "CalibrateButton", "ARENA CALIBRATION", new Vector2(0f, -15f), new Vector2(460f, 76f), CyanDim, CyanAccent, uiFont, whiteSprite);
            Button gameplayBtn = CreateSciFiButton(panel.transform, "EnterGameplayButton", "ENTER COMBAT HUD", new Vector2(0f, -115f), new Vector2(460f, 76f), FireCoral, Color.white, uiFont, whiteSprite);

            MenuNavigationController nav = canvas.gameObject.AddComponent<MenuNavigationController>();
            nav.SetBindings(new[]
            {
                new MenuNavigationController.SceneButtonBinding { Button = calibrateBtn, TargetSceneName = SceneNames.ArenaCalibration },
                new MenuNavigationController.SceneButtonBinding { Button = gameplayBtn, TargetSceneName = SceneNames.Gameplay }
            });

            CreatePermissionAndFailureOverlays(
                safeRoot.transform,
                whiteSprite,
                uiFont,
                out GameObject permRoot,
                out TMP_Text permText,
                out Button retryPermBtn,
                out Button openSettingsBtn,
                out GameObject failRoot,
                out TMP_Text failText,
                out Button retryCamBtn);

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, null, null, null,
                null, null, badge, permRoot, permText, retryPermBtn, openSettingsBtn, failRoot, failText, retryCamBtn);
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(nav);

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{SceneNames.MainMenu}.unity");
        }

        private static void BuildArenaCalibrationScene(Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateSceneAutoSpawner();
            CreateEventSystem();

            Canvas canvas = CreateResponsiveCanvas("ArenaCalibrationCanvas", out CanvasScaler scaler);
            HUDManager hud = canvas.gameObject.AddComponent<HUDManager>();

            // Centered calibration guide
            CreateCrosshairHierarchy(canvas.transform, whiteSprite, out RectTransform crosshairRoot, out RectTransform top, out RectTransform bottom, out RectTransform left, out RectTransform right);

            GameObject safeRoot = CreateSafeAreaRoot(canvas.transform);
            TMP_Text badge = CreateHudBadge(safeRoot.transform, "OPTICS: LIVE REAR FEED", new Vector2(0.5f, 0.92f), uiFont, whiteSprite);

            GameObject topGuide = CreatePanel(safeRoot.transform, "CalibrationBanner", new Vector2(0.5f, 0.80f), new Vector2(820f, 110f), PanelBackground, whiteSprite);
            CreateLabel(topGuide.transform, "GuideTitle", "ARENA CALIBRATION PREVIEW", 30, CyanAccent, new Vector2(0f, 20f), new Vector2(760f, 44f), uiFont);
            CreateLabel(topGuide.transform, "GuideSub", "Verify clear rear-camera alignment before entering combat HUD.", 20, Color.white, new Vector2(0f, -22f), new Vector2(760f, 36f), uiFont);

            Button menuBtn = CreateSciFiButton(safeRoot.transform, "BackToMenuBtn", "MAIN MENU", new Vector2(-180f, -390f), new Vector2(280f, 70f), PanelBackground, CyanAccent, uiFont, whiteSprite);
            Button startCombatBtn = CreateSciFiButton(safeRoot.transform, "LaunchHudBtn", "CONFIRM & LAUNCH HUD", new Vector2(180f, -390f), new Vector2(360f, 70f), CyanDim, Color.white, uiFont, whiteSprite);

            MenuNavigationController nav = canvas.gameObject.AddComponent<MenuNavigationController>();
            nav.SetBindings(new[]
            {
                new MenuNavigationController.SceneButtonBinding { Button = menuBtn, TargetSceneName = SceneNames.MainMenu },
                new MenuNavigationController.SceneButtonBinding { Button = startCombatBtn, TargetSceneName = SceneNames.Gameplay }
            });

            CreatePermissionAndFailureOverlays(
                safeRoot.transform,
                whiteSprite,
                uiFont,
                out GameObject permRoot,
                out TMP_Text permText,
                out Button retryPermBtn,
                out Button openSettingsBtn,
                out GameObject failRoot,
                out TMP_Text failText,
                out Button retryCamBtn);

            hud.AssignViewReferences(
                canvas, scaler, crosshairRoot, top, bottom, left, right,
                null, null, null, null, null, null, null, null, null,
                null, null, badge, permRoot, permText, retryPermBtn, openSettingsBtn, failRoot, failText, retryCamBtn);
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(nav);

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{SceneNames.ArenaCalibration}.unity");
        }

        private static void BuildGameplayScene(Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateSceneAutoSpawner();
            CreateEventSystem();

            Canvas canvas = CreateResponsiveCanvas("GameplayHUDCanvas", out CanvasScaler scaler);
            HUDManager hud = canvas.gameObject.AddComponent<HUDManager>();

            // Crosshair lives directly on full-screen Canvas root so asymmetric cutouts never shift center aim!
            CreateCrosshairHierarchy(canvas.transform, whiteSprite, out RectTransform crosshairRoot, out RectTransform topArm, out RectTransform bottomArm, out RectTransform leftArm, out RectTransform rightArm);

            GameObject safeRoot = CreateSafeAreaRoot(canvas.transform);

            // Top-Left: Health & Shield Vitals
            GameObject vitalsPanel = CreateAnchoredPanel(safeRoot.transform, "VitalsPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(440f, 142f), PanelBackground, whiteSprite);
            CreateLabelAnchored(vitalsPanel.transform, "HealthLabel", "HULL INTEGRITY", 18, HealthGreen, new Vector2(18f, -14f), new Vector2(200f, 28f), TextAlignmentOptions.Left, uiFont);
            TMP_Text healthValText = CreateLabelAnchored(vitalsPanel.transform, "HealthValue", "100/100", 20, Color.white, new Vector2(290f, -14f), new Vector2(130f, 28f), TextAlignmentOptions.Right, uiFont);
            Image healthFill = CreateProgressBar(vitalsPanel.transform, "HealthBar", new Vector2(18f, -44f), new Vector2(404f, 18f), HealthGreen, whiteSprite);

            CreateLabelAnchored(vitalsPanel.transform, "ShieldLabel", "ENERGY SHIELD", 18, ShieldBlue, new Vector2(18f, -76f), new Vector2(200f, 28f), TextAlignmentOptions.Left, uiFont);
            TMP_Text shieldValText = CreateLabelAnchored(vitalsPanel.transform, "ShieldValue", "50/50", 20, Color.white, new Vector2(290f, -76f), new Vector2(130f, 28f), TextAlignmentOptions.Right, uiFont);
            Image shieldFill = CreateProgressBar(vitalsPanel.transform, "ShieldBar", new Vector2(18f, -106f), new Vector2(404f, 18f), ShieldBlue, whiteSprite);

            // Top-Center: Optics Badge & Quick Scene Nav
            TMP_Text cameraBadge = CreateHudBadge(safeRoot.transform, "OPTICS: LIVE REAR FEED", new Vector2(0.5f, 0.94f), uiFont, whiteSprite);
            Button menuNavBtn = CreateAnchoredButton(safeRoot.transform, "MenuQuickBtn", "MENU", new Vector2(1f, 1f), new Vector2(-200f, -24f), new Vector2(150f, 54f), PanelBackground, CyanAccent, uiFont, whiteSprite);
            Button resultsNavBtn = CreateAnchoredButton(safeRoot.transform, "ResultsQuickBtn", "END TEST", new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(160f, 54f), PanelBackground, WarningAmber, uiFont, whiteSprite);

            // Bottom-Left: Weapon Info & Ammo Display
            GameObject weaponPanel = CreateAnchoredPanel(safeRoot.transform, "WeaponPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 24f), new Vector2(470f, 156f), PanelBackground, whiteSprite);
            TMP_Text weaponNameText = CreateLabelAnchored(weaponPanel.transform, "WeaponName", "PHOTON PULSE MK-I", 24, CyanAccent, new Vector2(18f, -14f), new Vector2(310f, 34f), TextAlignmentOptions.Left, uiFont);
            TMP_Text fireModeText = CreateLabelAnchored(weaponPanel.transform, "FireMode", "SEMI-AUTO", 18, WarningAmber, new Vector2(320f, -18f), new Vector2(130f, 28f), TextAlignmentOptions.Right, uiFont);
            TMP_Text ammoText = CreateLabelAnchored(weaponPanel.transform, "AmmoCounter", "24 / 24", 46, Color.white, new Vector2(18f, -54f), new Vector2(430f, 56f), TextAlignmentOptions.Left, uiFont);

            GameObject reloadRoot = new GameObject("ReloadIndicator", typeof(RectTransform));
            reloadRoot.transform.SetParent(weaponPanel.transform, false);
            RectTransform reloadRootRt = reloadRoot.GetComponent<RectTransform>();
            reloadRootRt.anchorMin = new Vector2(0f, 1f);
            reloadRootRt.anchorMax = new Vector2(0f, 1f);
            reloadRootRt.pivot = new Vector2(0f, 1f);
            reloadRootRt.anchoredPosition = new Vector2(18f, -120f);
            reloadRootRt.sizeDelta = new Vector2(434f, 18f);
            Image reloadFill = CreateProgressBar(reloadRoot.transform, "ReloadProgressBar", Vector2.zero, new Vector2(434f, 16f), WarningAmber, whiteSprite);
            reloadRoot.SetActive(false);

            // Bottom-Right: Touch-Friendly Fire & Reload Controls
            Button reloadBtn = CreateAnchoredButton(safeRoot.transform, "ReloadButton", "RELOAD", new Vector2(1f, 0f), new Vector2(-240f, 30f), new Vector2(170f, 88f), PanelBackground, CyanAccent, uiFont, whiteSprite);
            Button fireBtn = CreateAnchoredButton(safeRoot.transform, "FireButton", "FIRE", new Vector2(1f, 0f), new Vector2(-28f, 30f), new Vector2(196f, 146f), FireCoral, Color.white, uiFont, whiteSprite);

            MenuNavigationController nav = canvas.gameObject.AddComponent<MenuNavigationController>();
            nav.SetBindings(new[]
            {
                new MenuNavigationController.SceneButtonBinding { Button = menuNavBtn, TargetSceneName = SceneNames.MainMenu },
                new MenuNavigationController.SceneButtonBinding { Button = resultsNavBtn, TargetSceneName = SceneNames.Results }
            });

            CreatePermissionAndFailureOverlays(
                safeRoot.transform,
                whiteSprite,
                uiFont,
                out GameObject permRoot,
                out TMP_Text permText,
                out Button retryPermBtn,
                out Button openSettingsBtn,
                out GameObject failRoot,
                out TMP_Text failText,
                out Button retryCamBtn);

            hud.AssignViewReferences(
                canvas, scaler,
                crosshairRoot, topArm, bottomArm, leftArm, rightArm,
                healthFill, healthValText,
                shieldFill, shieldValText,
                weaponNameText, fireModeText, ammoText,
                reloadFill, reloadRoot,
                fireBtn, reloadBtn,
                cameraBadge,
                permRoot, permText, retryPermBtn, openSettingsBtn,
                failRoot, failText, retryCamBtn);

            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(nav);

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{SceneNames.Gameplay}.unity");
        }

        private static void BuildResultsScene(Sprite whiteSprite, TMP_FontAsset uiFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateSceneAutoSpawner();
            CreateEventSystem();

            Canvas canvas = CreateResponsiveCanvas("ResultsCanvas", out CanvasScaler scaler);
            HUDManager hud = canvas.gameObject.AddComponent<HUDManager>();
            GameObject safeRoot = CreateSafeAreaRoot(canvas.transform);

            TMP_Text badge = CreateHudBadge(safeRoot.transform, "OPTICS: LIVE REAR FEED", new Vector2(0.5f, 0.92f), uiFont, whiteSprite);

            GameObject panel = CreatePanel(safeRoot.transform, "ResultsPanel", new Vector2(0.5f, 0.5f), new Vector2(740f, 380f), PanelBackground, whiteSprite);
            CreateLabel(panel.transform, "Header", "OPTICS & HUD SESSION COMPLETE", 38, CyanAccent, new Vector2(0f, 110f), new Vector2(680f, 56f), uiFont);
            CreateLabel(panel.transform, "Note", "Live rear camera remained active. Multiplayer scoring activates in later milestones.", 22, Color.white, new Vector2(0f, 40f), new Vector2(660f, 64f), uiFont);

            Button replayBtn = CreateSciFiButton(panel.transform, "ReturnGameplayBtn", "RETURN TO HUD", new Vector2(-175f, -95f), new Vector2(300f, 72f), CyanDim, Color.white, uiFont, whiteSprite);
            Button menuBtn = CreateSciFiButton(panel.transform, "ReturnMenuBtn", "MAIN MENU", new Vector2(175f, -95f), new Vector2(300f, 72f), PanelBackground, CyanAccent, uiFont, whiteSprite);

            MenuNavigationController nav = canvas.gameObject.AddComponent<MenuNavigationController>();
            nav.SetBindings(new[]
            {
                new MenuNavigationController.SceneButtonBinding { Button = replayBtn, TargetSceneName = SceneNames.Gameplay },
                new MenuNavigationController.SceneButtonBinding { Button = menuBtn, TargetSceneName = SceneNames.MainMenu }
            });

            CreatePermissionAndFailureOverlays(
                safeRoot.transform,
                whiteSprite,
                uiFont,
                out GameObject permRoot,
                out TMP_Text permText,
                out Button retryPermBtn,
                out Button openSettingsBtn,
                out GameObject failRoot,
                out TMP_Text failText,
                out Button retryCamBtn);

            hud.AssignViewReferences(
                canvas, scaler, null, null, null, null, null,
                null, null, null, null, null, null, null, null, null,
                null, null, badge, permRoot, permText, retryPermBtn, openSettingsBtn, failRoot, failText, retryCamBtn);
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(nav);

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{SceneNames.Results}.unity");
        }

        private static void RegisterBuildScenes()
        {
            var buildScenes = new List<EditorBuildSettingsScene>();
            foreach (string sceneName in SceneNames.OrderedScenes)
            {
                buildScenes.Add(new EditorBuildSettingsScene($"{ScenesFolder}/{sceneName}.unity", true));
            }

            EditorBuildSettings.scenes = buildScenes.ToArray();
        }

        private static void CreateSceneAutoSpawner()
        {
            GameObject spawner = new GameObject("PhotonRigAutoSpawner");
            spawner.AddComponent<PhotonRigAutoSpawner>();
        }

        private static void CreateEventSystem()
        {
            GameObject eventSystemObj = new GameObject("EventSystem");
            eventSystemObj.AddComponent<EventSystem>();
            eventSystemObj.AddComponent<InputSystemUIInputModule>();
        }

        private static Canvas CreateResponsiveCanvas(string name, out CanvasScaler scaler)
        {
            GameObject canvasObj = new GameObject(name);
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static GameObject CreateSafeAreaRoot(Transform parent)
        {
            GameObject safeRoot = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeRoot.transform.SetParent(parent, false);
            RectTransform rt = safeRoot.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            safeRoot.AddComponent<SafeAreaFitter>();
            return safeRoot;
        }

        private static void CreateCrosshairHierarchy(
            Transform parent,
            Sprite whiteSprite,
            out RectTransform crosshairRoot,
            out RectTransform topArm,
            out RectTransform bottomArm,
            out RectTransform leftArm,
            out RectTransform rightArm)
        {
            GameObject rootObj = new GameObject("CrosshairRoot", typeof(RectTransform));
            rootObj.transform.SetParent(parent, false);
            crosshairRoot = rootObj.GetComponent<RectTransform>();
            crosshairRoot.anchorMin = new Vector2(0.5f, 0.5f);
            crosshairRoot.anchorMax = new Vector2(0.5f, 0.5f);
            crosshairRoot.pivot = new Vector2(0.5f, 0.5f);
            crosshairRoot.anchoredPosition = Vector2.zero;
            crosshairRoot.sizeDelta = new Vector2(96f, 96f);

            // Center dot
            CreateCrosshairBar(crosshairRoot, "CenterDot", Vector2.zero, new Vector2(6f, 6f), CyanAccent, whiteSprite);
            topArm = CreateCrosshairBar(crosshairRoot, "TopArm", new Vector2(0f, 14f), new Vector2(4f, 18f), CyanAccent, whiteSprite);
            bottomArm = CreateCrosshairBar(crosshairRoot, "BottomArm", new Vector2(0f, -14f), new Vector2(4f, 18f), CyanAccent, whiteSprite);
            leftArm = CreateCrosshairBar(crosshairRoot, "LeftArm", new Vector2(-14f, 0f), new Vector2(18f, 4f), CyanAccent, whiteSprite);
            rightArm = CreateCrosshairBar(crosshairRoot, "RightArm", new Vector2(14f, 0f), new Vector2(18f, 4f), CyanAccent, whiteSprite);
        }

        private static RectTransform CreateCrosshairBar(Transform parent, string name, Vector2 pos, Vector2 size, Color color, Sprite sprite)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = obj.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private static TMP_Text CreateHudBadge(Transform parent, string text, Vector2 anchor, TMP_FontAsset font, Sprite sprite)
        {
            GameObject badgeObj = new GameObject("CameraStatusBadge", typeof(RectTransform));
            badgeObj.transform.SetParent(parent, false);
            RectTransform rt = badgeObj.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(430f, 42f);

            Image bg = badgeObj.AddComponent<Image>();
            bg.sprite = sprite;
            bg.color = PanelBackground;
            bg.raycastTarget = false;

            return CreateLabel(badgeObj.transform, "BadgeLabel", text, 20, CyanAccent, Vector2.zero, new Vector2(410f, 36f), font);
        }

        private static void CreatePermissionAndFailureOverlays(
            Transform parent,
            Sprite sprite,
            TMP_FontAsset font,
            out GameObject permRoot,
            out TMP_Text permText,
            out Button retryPermBtn,
            out Button openSettingsBtn,
            out GameObject failRoot,
            out TMP_Text failText,
            out Button retryCamBtn)
        {
            permRoot = CreateFullScreenOverlay(parent, "PermissionDeniedOverlay", sprite);
            GameObject permBox = CreatePanel(permRoot.transform, "PermissionBox", new Vector2(0.5f, 0.5f), new Vector2(820f, 360f), PanelBackground, sprite);
            CreateLabel(permBox.transform, "PermTitle", "CAMERA ACCESS REQUIRED", 34, WarningAmber, new Vector2(0f, 110f), new Vector2(760f, 48f), font);
            permText = CreateLabel(permBox.transform, "PermMessage", "Project Photon requires rear camera permission.", 22, Color.white, new Vector2(0f, 25f), new Vector2(740f, 96f), font);
            retryPermBtn = CreateSciFiButton(permBox.transform, "RetryPermissionBtn", "ALLOW CAMERA", new Vector2(-175f, -95f), new Vector2(300f, 70f), CyanDim, Color.white, font, sprite);
            openSettingsBtn = CreateSciFiButton(permBox.transform, "OpenSettingsBtn", "OPEN SETTINGS", new Vector2(175f, -95f), new Vector2(300f, 70f), PanelBackground, WarningAmber, font, sprite);
            permRoot.SetActive(false);

            failRoot = CreateFullScreenOverlay(parent, "CameraFailureOverlay", sprite);
            GameObject failBox = CreatePanel(failRoot.transform, "FailureBox", new Vector2(0.5f, 0.5f), new Vector2(820f, 340f), PanelBackground, sprite);
            CreateLabel(failBox.transform, "FailTitle", "CAMERA SUBSYSTEM OFFLINE", 34, FireCoral, new Vector2(0f, 100f), new Vector2(760f, 48f), font);
            failText = CreateLabel(failBox.transform, "FailMessage", "Failed to initialize AR rear camera.", 22, Color.white, new Vector2(0f, 15f), new Vector2(740f, 96f), font);
            retryCamBtn = CreateSciFiButton(failBox.transform, "RetryCameraBtn", "RETRY CAMERA", new Vector2(0f, -95f), new Vector2(340f, 70f), CyanDim, Color.white, font, sprite);
            failRoot.SetActive(false);
        }

        private static GameObject CreateFullScreenOverlay(Transform parent, string name, Sprite sprite)
        {
            GameObject overlay = new GameObject(name, typeof(RectTransform));
            overlay.transform.SetParent(parent, false);
            RectTransform rt = overlay.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = overlay.AddComponent<Image>();
            img.sprite = sprite;
            img.color = OverlayBackground;
            return overlay;
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchor, Vector2 size, Color bgColor, Sprite sprite)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            RectTransform rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            Image img = panel.AddComponent<Image>();
            img.sprite = sprite;
            img.color = bgColor;
            return panel;
        }

        private static GameObject CreateAnchoredPanel(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color bgColor, Sprite sprite)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            RectTransform rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = panel.AddComponent<Image>();
            img.sprite = sprite;
            img.color = bgColor;
            return panel;
        }

        private static Image CreateProgressBar(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Color fillColor, Sprite sprite)
        {
            GameObject bgObj = new GameObject(name + "_BG", typeof(RectTransform));
            bgObj.transform.SetParent(parent, false);
            RectTransform bgRt = bgObj.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 1f);
            bgRt.anchorMax = new Vector2(0f, 1f);
            bgRt.pivot = new Vector2(0f, 1f);
            bgRt.anchoredPosition = anchoredPos;
            bgRt.sizeDelta = size;
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.sprite = sprite;
            bgImg.color = new Color(0.08f, 0.14f, 0.22f, 0.85f);
            bgImg.raycastTarget = false;

            GameObject fillObj = new GameObject(name + "_Fill", typeof(RectTransform));
            fillObj.transform.SetParent(bgObj.transform, false);
            RectTransform fillRt = fillObj.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            Image fillImg = fillObj.AddComponent<Image>();
            fillImg.sprite = sprite;
            fillImg.color = fillColor;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = 0;
            fillImg.fillAmount = 1f;
            fillImg.raycastTarget = false;
            return fillImg;
        }

        private static TMP_Text CreateLabel(Transform parent, string name, string text, float fontSize, Color color, Vector2 pos, Vector2 size, TMP_FontAsset font)
        {
            GameObject labelObj = new GameObject(name, typeof(RectTransform));
            labelObj.transform.SetParent(parent, false);
            RectTransform rt = labelObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            TextMeshProUGUI tmp = labelObj.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            if (font != null)
            {
                tmp.font = font;
            }

            return tmp;
        }

        private static TMP_Text CreateLabelAnchored(Transform parent, string name, string text, float fontSize, Color color, Vector2 pos, Vector2 size, TextAlignmentOptions align, TMP_FontAsset font)
        {
            GameObject labelObj = new GameObject(name, typeof(RectTransform));
            labelObj.transform.SetParent(parent, false);
            RectTransform rt = labelObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            TextMeshProUGUI tmp = labelObj.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            if (font != null)
            {
                tmp.font = font;
            }

            return tmp;
        }

        private static Button CreateSciFiButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, Color textColor, TMP_FontAsset font, Sprite sprite)
        {
            GameObject btnObj = new GameObject(name, typeof(RectTransform));
            btnObj.transform.SetParent(parent, false);
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Image img = btnObj.AddComponent<Image>();
            img.sprite = sprite;
            img.color = bgColor;

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;

            CreateLabel(btnObj.transform, "Label", label, 24, textColor, Vector2.zero, size, font);
            return btn;
        }

        private static Button CreateAnchoredButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color bgColor, Color textColor, TMP_FontAsset font, Sprite sprite)
        {
            GameObject btnObj = new GameObject(name, typeof(RectTransform));
            btnObj.transform.SetParent(parent, false);
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Image img = btnObj.AddComponent<Image>();
            img.sprite = sprite;
            img.color = bgColor;

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;

            CreateLabel(btnObj.transform, "Label", label, 26, textColor, Vector2.zero, size, font);
            return btn;
        }

        private static Sprite EnsureWhitePixelSprite()
        {
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpriteTexturePath);
            if (existing != null)
            {
                return existing;
            }

            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(255, 255, 255, 255);
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            byte[] pngBytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(WhiteSpriteTexturePath, pngBytes);

            AssetDatabase.ImportAsset(WhiteSpriteTexturePath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(WhiteSpriteTexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.filterMode = FilterMode.Point;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpriteTexturePath);
        }

        private static TMP_FontAsset ResolveOrCreateUiFont()
        {
            if (TMP_Settings.defaultFontAsset != null)
            {
                return TMP_Settings.defaultFontAsset;
            }

            TMP_FontAsset cached = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FallbackFontPath);
            if (cached != null)
            {
                return cached;
            }

            Font builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (builtinFont == null)
            {
                return null;
            }

            TMP_FontAsset generated = TMP_FontAsset.CreateFontAsset(builtinFont);
            if (generated == null)
            {
                return null;
            }

            AssetDatabase.CreateAsset(generated, FallbackFontPath);
            if (generated.atlasTexture != null)
            {
                AssetDatabase.AddObjectToAsset(generated.atlasTexture, generated);
            }

            if (generated.material != null)
            {
                AssetDatabase.AddObjectToAsset(generated.material, generated);
            }

            AssetDatabase.SaveAssets();
            return generated;
        }
    }
}
