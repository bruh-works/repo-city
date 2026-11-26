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
        /// <summary>The game's name: the web page's title (it was "Game Off 2026" until Nov 22).</summary>
        public const string Product = "Repo City";

        /// <summary>Names the game (PlayerSettings.productName) and saves the project settings (the "rename" command).</summary>
        public static void Rename()
        {
            PlayerSettings.productName = Product;
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The end credits (CreditsRoll) read CREDITS.md through the game's copy of it, Resources/Credits.txt, made equal
        /// to it here: before every build, and whenever the editor loads its scripts. So the roll and the file can't drift
        /// (the smoke test checks it too).
        /// </summary>
        [InitializeOnLoadMethod]
        static void SyncCreditsOnLoad() => EditorApplication.delayCall += SyncCredits;

        public static void SyncCredits()
        {
            const string from = "CREDITS.md", to = "Assets/RepoCity/Resources/Credits.txt";
            if (!File.Exists(from)) { Debug.LogWarning("Repo City: CREDITS.md is missing, so the end credits keep their last copy"); return; }
            string text = File.ReadAllText(from);
            if (File.Exists(to) && File.ReadAllText(to) == text) return;
            File.WriteAllText(to, text);
            AssetDatabase.ImportAsset(to);
        }

        [MenuItem("Repo City/Build for the Web", priority = 40)]
        public static void BuildWebGL()
        {
            SyncCredits();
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
            // Repo City's own page (Assets/WebGLTemplates/RepoCity): the game fills the window or itch.io's frame, goes full
            // screen on the first click or key, and keeps Esc as its "back" (Unity's default page boxed it at 1280x720).
            PlayerSettings.WebGL.template = "PROJECT:RepoCity";
            // The web page's title and footer (the template's PRODUCT_NAME). Saves are in localStorage under their own
            // scope ("repo-city"), so the name doesn't move them.
            PlayerSettings.productName = Product;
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
            if (s.result == BuildResult.Succeeded) { CopyNotices(WebGLDir); NamePage(WebGLDir); }
            Debug.Log($"Repo City: web build {s.result} in {s.totalTime.TotalMinutes:0.0} min, {bytes / 1048576f:0.0} MB in {WebGLDir} " +
                      $"({s.totalErrors} errors, {s.totalWarnings} warnings)");

            if (previousTarget != BuildTarget.WebGL)
                EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previousTarget);
        }

        /// <summary>
        /// The license texts travel with every web build, next to index.html: BSD, MIT, ISC and OFL ask for their
        /// notices in compiled copies too. Also Emscripten's notices, since Unity compiles the web runtime with it.
        /// </summary>
        // The page's title: just the game's name (Unity's default template puts "Unity Web Player | " before it).
        static void NamePage(string dir)
        {
            var page = Path.Combine(dir, "index.html");
            if (!File.Exists(page)) return;
            var html = File.ReadAllText(page);
            File.WriteAllText(page, html.Replace($"<title>Unity Web Player | {Product}</title>", $"<title>{Product}</title>"));
        }

        public static void CopyNotices(string dir)
        {
            foreach (var (from, to) in new[] { ("CREDITS.md", "CREDITS.txt"), ("THIRD_PARTY_NOTICES.md", "THIRD_PARTY_NOTICES.txt") })
                if (File.Exists(from)) File.Copy(from, Path.Combine(dir, to), true);
                else Debug.LogWarning($"Repo City: {from} is missing, so the web build ships without it");
            var emscripten = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/WebGLSupport/BuildTools/Emscripten");
            var target = Path.Combine(dir, "licenses", "emscripten");
            Directory.CreateDirectory(target);
            if (File.Exists(Path.Combine(emscripten, "LICENSE.txt"))) File.Copy(Path.Combine(emscripten, "LICENSE.txt"), Path.Combine(target, "LICENSE.txt"), true);
            var licenses = Path.Combine(emscripten, "licenses");
            if (Directory.Exists(licenses))
                foreach (var f in Directory.GetFiles(licenses)) File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
            else Debug.LogWarning($"Repo City: no Emscripten licenses at {licenses}");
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
