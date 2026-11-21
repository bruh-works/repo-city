using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Repo City > Build for the Web (or the "webgl" watcher command): a WebGL build in Builds/WebGL that runs from
    /// any static host, itch.io included. Serve it locally with: node Tools/web/serve.mjs
    /// </summary>
    public static class RepoCityBuild
    {
        public const string WebGLDir = "Builds/WebGL";

        [MenuItem("Repo City/Build for the Web", priority = 40)]
        public static void BuildWebGL()
        {
            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = BuildPipeline.GetBuildTargetGroup(previousTarget);

            // The web build uses the same quality level as the editor ("PC"), so it looks like what we review.
            // The project had "PC" switched off for WebGL, which left only "Mobile": no post-processing renderer,
            // so URP stripped the bloom/tonemapping shader. Both levels ship; PC is the default.
            IncludeQualityLevelOn("PC", "WebGL");
            SetPlatformDefaultQuality("WebGL", System.Array.IndexOf(QualitySettings.names, "PC"));
            // Release-style code: faster at runtime than "shorter build time" (the default), without LTO's long builds.
            EditorUserBuildSettings.SetPlatformSettings("WebGL", "CodeOptimization", "RuntimeSpeed");
            // Gzip, unpacked by the loader when the host doesn't send Content-Encoding headers (itch.io doesn't).
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            Debug.Log($"Repo City: WebGL code optimization: '{EditorUserBuildSettings.GetPlatformSettings("WebGL", "CodeOptimization")}'");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/RepoCity/Scenes/City.unity" },
                locationPathName = WebGLDir,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });

            var s = report.summary;
            long bytes = 0;
            if (Directory.Exists(WebGLDir))
                foreach (var f in Directory.GetFiles(WebGLDir, "*", SearchOption.AllDirectories)) bytes += new FileInfo(f).Length;
            Debug.Log($"Repo City: web build {s.result} in {s.totalTime.TotalMinutes:0.0} min, {bytes / 1048576f:0.0} MB in {WebGLDir} " +
                      $"({s.totalErrors} errors, {s.totalWarnings} warnings)");

            if (previousTarget != BuildTarget.WebGL)
                EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previousTarget);
        }

        static void IncludeQualityLevelOn(string levelName, string platform)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var levels = so.FindProperty("m_QualitySettings");
            if (levels == null) return;
            for (int i = 0; i < levels.arraySize; i++)
            {
                var level = levels.GetArrayElementAtIndex(i);
                if (level.FindPropertyRelative("name")?.stringValue != levelName) continue;
                var excluded = level.FindPropertyRelative("excludedTargetPlatforms");
                for (int j = excluded.arraySize - 1; j >= 0; j--)
                    if (excluded.GetArrayElementAtIndex(j).stringValue == platform) excluded.DeleteArrayElementAtIndex(j);
            }
            so.ApplyModifiedProperties();
        }

        static void SetPlatformDefaultQuality(string platform, int level)
        {
            if (level < 0) return;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var map = so.FindProperty("m_PerPlatformDefaultQuality");
            if (map == null) return;
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first")?.stringValue == platform)
                    entry.FindPropertyRelative("second").intValue = level;
            }
            so.ApplyModifiedProperties();
        }
    }
}
