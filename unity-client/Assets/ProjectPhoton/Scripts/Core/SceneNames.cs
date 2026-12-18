using System;
using System.Collections.Generic;

namespace ProjectPhoton.Core
{
    /// <summary>
    /// Canonical scene identifiers registered in Unity Build Settings for Project Photon.
    /// </summary>
    public static class SceneNames
    {
        public const string Bootstrap = "Bootstrap";
        public const string MainMenu = "MainMenu";
        public const string ArenaCalibration = "ArenaCalibration";
        public const string Gameplay = "Gameplay";
        public const string Results = "Results";

        private static readonly HashSet<string> ValidScenes = new HashSet<string>(StringComparer.Ordinal)
        {
            Bootstrap,
            MainMenu,
            ArenaCalibration,
            Gameplay,
            Results
        };

        /// <summary>
        /// Ordered scene list matching Build Settings indices.
        /// </summary>
        public static readonly string[] OrderedScenes =
        {
            Bootstrap,
            MainMenu,
            ArenaCalibration,
            Gameplay,
            Results
        };

        /// <summary>
        /// Checks whether <paramref name="sceneName"/> is a recognized Project Photon scene.
        /// </summary>
        public static bool IsValid(string sceneName)
        {
            return !string.IsNullOrWhiteSpace(sceneName) && ValidScenes.Contains(sceneName);
        }
    }
}
