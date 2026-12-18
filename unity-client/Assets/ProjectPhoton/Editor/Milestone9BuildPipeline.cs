using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectPhoton.Editor
{
    /// <summary>
    /// Reproducible Unity 6 LTS build & mobile optimization automation for:
    ///   - Android Debug APK (development, script debugging, ARM64 IL2CPP)
    ///   - Android Release APK (stripped, env-var signing ONLY — zero hardcoded secrets)
    ///   - Dedicated Linux x86_64 Headless Server build
    /// Invoke via Unity Editor menu (Project Photon -> Build) or CLI -executeMethod.
    /// </summary>
    public static class Milestone9BuildPipeline
    {
        private const string AndroidDebugPath = "Builds/Android/ProjectPhoton-debug.apk";
        private const string AndroidReleasePath = "Builds/Android/ProjectPhoton-release.apk";
        private const string DedicatedServerPath = "Builds/Server/ProjectPhotonServer.x86_64";

        [MenuItem("Project Photon/Build/Apply Mobile Optimization Settings")]
        public static void ApplyMobileOptimizationSettings()
        {
            var androidTarget = NamedBuildTarget.Android;
            PlayerSettings.SetScriptingBackend(androidTarget, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.SetManagedStrippingLevel(androidTarget, ManagedStrippingLevel.Medium);
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.Android.textureCompressionFormats = new[] { TextureCompressionFormat.ASTC };
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            QualitySettings.vSyncCount = 0;
            AssetDatabase.SaveAssets();
            Debug.Log("[Milestone9BuildPipeline] Applied Android IL2CPP/ARM64/ASTC/Stripping optimizations.");
        }

        [MenuItem("Project Photon/Build/Android Debug APK")]
        public static void BuildAndroidDebugApk()
        {
            ApplyMobileOptimizationSettings();
            EnsureParentDir(AndroidDebugPath);

            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenePaths(),
                locationPathName = AndroidDebugPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            };

            ExecuteBuild(options, "Android Debug APK");
        }

        [MenuItem("Project Photon/Build/Android Release APK")]
        public static void BuildAndroidReleaseApk()
        {
            ApplyMobileOptimizationSettings();
            ConfigureReleaseSigningFromEnv();
            EnsureParentDir(AndroidReleasePath);

            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenePaths(),
                locationPathName = AndroidReleasePath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.CompressWithLz4HC
            };

            ExecuteBuild(options, "Android Release APK");
        }

        [MenuItem("Project Photon/Build/Dedicated Linux Server")]
        public static void BuildDedicatedLinuxServer()
        {
            EnsureParentDir(DedicatedServerPath);

            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenePaths(),
                locationPathName = DedicatedServerPath,
                target = BuildTarget.StandaloneLinux64,
                targetGroup = BuildTargetGroup.Standalone,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                options = BuildOptions.CompressWithLz4HC
            };

            ExecuteBuild(options, "Dedicated Linux Server");
        }

        private static string[] GetEnabledScenePaths()
        {
            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled)
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                throw new InvalidOperationException("No enabled scenes found in EditorBuildSettings. Run Milestone 1 setup first.");
            }
            return scenes;
        }

        private static void ConfigureReleaseSigningFromEnv()
        {
            string keystorePath = Environment.GetEnvironmentVariable("PHOTON_KEYSTORE_PATH");
            string keystorePass = Environment.GetEnvironmentVariable("PHOTON_KEYSTORE_PASS");
            string keyAlias = Environment.GetEnvironmentVariable("PHOTON_KEY_ALIAS");
            string keyPass = Environment.GetEnvironmentVariable("PHOTON_KEY_PASS");

            if (string.IsNullOrWhiteSpace(keystorePath) ||
                string.IsNullOrWhiteSpace(keystorePass) ||
                string.IsNullOrWhiteSpace(keyAlias) ||
                string.IsNullOrWhiteSpace(keyPass))
            {
                throw new InvalidOperationException(
                    "Release signing env vars missing. Set PHOTON_KEYSTORE_PATH, PHOTON_KEYSTORE_PASS, PHOTON_KEY_ALIAS, and PHOTON_KEY_PASS before building Release APK.");
            }

            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystorePath;
            PlayerSettings.Android.keystorePass = keystorePass;
            PlayerSettings.Android.keyaliasName = keyAlias;
            PlayerSettings.Android.keyaliasPass = keyPass;
        }

        private static void EnsureParentDir(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private static void ExecuteBuild(BuildPlayerOptions options, string label)
        {
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"[Milestone9BuildPipeline] {label} FAILED: {summary.result} (errors={summary.totalErrors}).");
            }

            Debug.Log($"[Milestone9BuildPipeline] {label} SUCCEEDED: {summary.outputPath} ({summary.totalSize} bytes, {summary.totalTime.TotalSeconds:F1}s)");
        }
    }
}
