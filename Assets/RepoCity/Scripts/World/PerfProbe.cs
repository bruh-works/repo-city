using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>
    /// Frame-rate tools. F3 shows an FPS readout. With "bench" in the page URL (web build: index.html?bench) or
    /// -bench on the command line, it flies a fixed camera tour through the city at each quality level, logs frame
    /// times to the console (lines starting with REPO_CITY_BENCH), then shows the results on screen.
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        static bool BenchRequested =>
            (Application.absoluteURL ?? "").Contains("bench") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-bench");

        // index.html?cities: shift into every baked real city in turn and log what each one looks like (REPO_CITY_TOUR lines).
        static bool CitiesRequested =>
            (Application.absoluteURL ?? "").Contains("cities") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-cities");

        // index.html?glitch: stand in the city and turn on each screen-corruption effect in turn, KinoGlitch's analog and
        // digital passes, then URP's own effects (the fallback), logging REPO_CITY_GLITCH lines. For the web test.
        static bool GlitchRequested =>
            (Application.absoluteURL ?? "").Contains("glitch") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-glitch");

        // index.html?runtest: in Toronto, one run that ends in an extraction, one that runs out of time and one where a
        // corruption dome decompiles Repo Man, logging REPO_CITY_RUN lines. Checks that the run code (UnityHFSM,
        // GenericEventBus) and the hazards (the energy-shield Shader Graph, the code skin's dissolve) work in the web build.
        static bool RunTestRequested =>
            (Application.absoluteURL ?? "").Contains("runtest") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-runtest");

        // index.html?mapfilter: the map's search filter in the browser (the facade shaders dim what doesn't match; the
        // search box takes typing and suggests), logging REPO_CITY_MAP lines.
        static bool MapFilterRequested =>
            (Application.absoluteURL ?? "").Contains("mapfilter") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-mapfilter");

        readonly Queue<float> recent = new Queue<float>();
        float firstFrameAt = -1f;
        bool showOverlay, benchRunning;
        string results;
        int resultLines;

        void Update()
        {
            if (firstFrameAt < 0f) firstFrameAt = Time.realtimeSinceStartup;
            recent.Enqueue(Time.unscaledDeltaTime);
            while (recent.Count > 120) recent.Dequeue();
            var kb = Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame) showOverlay = !showOverlay;
        }

        IEnumerator Start()
        {
            bool bench = BenchRequested, cities = CitiesRequested, glitch = GlitchRequested, runTest = RunTestRequested, mapFilter = MapFilterRequested;
            if (!bench && !cities && !glitch && !runTest && !mapFilter) yield break;
            PlayerController player;
            while ((player = FindAnyObjectByType<PlayerController>()) == null) yield return null;
            yield return null;
            var game = FindAnyObjectByType<RepoCityGame>();
            game?.StartGame(true); // skip the title screen
            float readyAt = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(2f);
            if (glitch) yield return GlitchTest();
            if (runTest && game != null) yield return RunTest(game);
            if (mapFilter && game != null) yield return MapFilterTest(game);
            if (cities && game != null) yield return CityTour(game, player, readyAt);
            if (bench) yield return Bench(player, readyAt);
        }

        // The run, end to end, as the smoke test does it in the editor (the repair is raised on the run's bus directly).
        IEnumerator RunTest(RepoCityGame game)
        {
            benchRunning = true;
            var runs = game.Runs;
            runs.UseSaveScope(WebTestSave, fresh: true); // never the player's own save
            var s = runs.Session;
            var real = game.Real;
            for (float w = 0f; real.Index == null && w < 20f; w += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            var toronto = real.Index?.cities == null ? null : Array.Find(real.Index.cities, c => c.slug == "toronto");
            int repo = -1;
            if (toronto != null)
                foreach (var id in toronto.repoIds)
                {
                    int ri = Array.FindIndex(game.city.City.repos, r => r.id == id);
                    if (ri >= 0 && game.city.Doors.Exists(d => d.repoIndex == ri)) { repo = ri; break; }
                }
            if (repo < 0) { RunLog("DONE", "{\"error\":\"no Toronto repo with a door\"}"); benchRunning = false; yield break; }

            // 1. The drill: deploy, the first repair opens the exit, 20 s in the ring (at 4x), home.
            yield return game.ShiftFromRepo(toronto, repo);
            float r0 = s.Remaining;
            yield return new WaitForSecondsRealtime(1f);
            RunLog("DEPLOYED", $"{{\"run\":{s.RunId},\"state\":\"{s.State}\",\"length\":{F(s.Length)},\"clockMoved\":{(s.Remaining < r0 ? "true" : "false")},\"panel\":\"{Esc(game.RunHudText.Replace("\n", " / "))}\"}}");
            // The run's first contract, repaired (a repair outside the contracts wouldn't open the exit).
            var contract = s.Contracts.Count > 0 ? s.Contracts[0].Def : null;
            s.Bus.Raise(new RepoCity.Run.BugFixed { runId = s.RunId, repoId = contract?.repo ?? "web-test", issue = contract?.issue ?? "#0 web test" });
            yield return null;
            RunLog("OPENED", $"{{\"open\":{(s.ExtractionOpen ? "true" : "false")},\"marker\":{(runs.MarkerShown ? "true" : "false")},\"waypoint\":\"{Esc(game.ActiveWaypoint?.label)}\"," +
                             $"\"memory\":\"{s.Memory.Used}/{s.Memory.Capacity}\"}}");
            game.Player.Teleport(runs.ExtractionPoint + Vector3.up * 0.1f, Quaternion.identity);
            yield return new WaitForSecondsRealtime(0.5f);
            string prompt = runs.Prompt;
            runs.TestHold = true;
            Time.timeScale = 4f;
            float t0 = Time.realtimeSinceStartup;
            while (s.State != RepoCity.Run.RunState.Success && s.State != RepoCity.Run.RunState.Hub && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            Time.timeScale = 1f;
            runs.TestHold = false;
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || !runs.ScreenOpen) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            // The save, read back fresh from the browser's localStorage.
            var reread = new RepoCity.Run.ProgressionStore(WebTestSave);
            reread.Load();
            RunLog("EXTRACTED", $"{{\"prompt\":\"{Esc(prompt)}\",\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                                $"\"commitScreen\":{(runs.ScreenText.Contains("+ Commit Fragment") ? "true" : "false")},\"banked\":{runs.Store.Data.banked[0]}," +
                                $"\"savedBanked\":{reread.Data.banked[0]},\"savedExtractions\":{reread.Data.extractions},\"saveWritten\":{(runs.Store.LastWriteOk ? "true" : "false")}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
            yield return new WaitForSecondsRealtime(0.5f);

            // 2. The next run: the full 12 minutes, and this one runs out of time.
            yield return game.ShiftFromRepo(toronto, repo);
            RunLog("DEPLOYED", $"{{\"run\":{s.RunId},\"state\":\"{s.State}\",\"length\":{F(s.Length)}}}");
            s.SetRemaining(1.5f);
            t0 = Time.realtimeSinceStartup;
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || !runs.ScreenOpen) && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            RunLog("FAILED", $"{{\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                             $"\"lossScreen\":{(runs.ScreenText.Contains("out of time") ? "true" : "false")},\"bankedStill\":{runs.Store.Data.banked[0]}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();

            // 3. Corruption: in Critical overwrite a dome comes up ahead (seen from the street); then one on Repo Man takes
            // his Integrity to 0 and the run fails, decompiled.
            yield return game.ShiftFromRepo(toronto, repo);
            var field = runs.Field;
            var player = game.Player;
            s.SetRemaining(s.Length / 3f - 1f);
            t0 = Time.realtimeSinceStartup;
            while (field.Hazards.Count == 0 && Time.realtimeSinceStartup - t0 < 8f) yield return null;
            var first = field.Hazards.Count > 0 ? field.Hazards[0] : null;
            if (first != null)
            {
                RepoCity.Run.CorruptionField.ViewSpot(first, player.transform.position, out var view);
                var facing = first.center - view;
                facing.y = 0f;
                player.Teleport(view + Vector3.up * 0.3f, Quaternion.LookRotation(facing.normalized));
                while (first.phase == RepoCity.Run.CorruptionField.Phase.Warning && Time.realtimeSinceStartup - t0 < 14f) yield return null;
            }
            RunLog("DOME", $"{{\"stage\":{s.Stage},\"domes\":{field.Hazards.Count},\"phase\":\"{first?.phase}\",\"shieldLook\":{(field.ShieldLook ? "true" : "false")}," +
                           $"\"hurting\":{(field.Hurting ? "true" : "false")},\"integrity\":{s.Integrity}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            field.Spawn(player.transform.position, 8f, warning: false);
            yield return new WaitForSecondsRealtime(1.2f);
            var skin = player.character.Body.sharedMaterial;
            RunLog("HAZARDS", $"{{\"hurting\":{(field.Hurting ? "true" : "false")},\"integrity\":{s.Integrity},\"skin\":{F(skin.GetFloat("_Integrity") * 100f)}," +
                              $"\"look\":{F(runs.IntegrityLook * 100f)},\"panel\":\"{Esc(game.RunHudText.Replace("\n", " / "))}\"}}");
            yield return new WaitForSecondsRealtime(1.0f);
            Time.timeScale = 4f;
            t0 = Time.realtimeSinceStartup;
            while (s.State != RepoCity.Run.RunState.Failed && s.State != RepoCity.Run.RunState.Hub && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            Time.timeScale = 1f;
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || !runs.ScreenOpen) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return new WaitForSecondsRealtime(1.6f); // his code recompiles once he's home
            RunLog("DECOMPILED", $"{{\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                                 $"\"lossScreen\":{(runs.ScreenText.Contains("decompiled") ? "true" : "false")},\"domesLeft\":{field.Hazards.Count}," +
                                 $"\"skinHome\":{F(player.character.Body.sharedMaterial.GetFloat("_Integrity") * 100f)},\"bankedStill\":{runs.Store.Data.banked[0]}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
            RunLog("DONE", "{}");
            benchRunning = false;
        }

        static void RunLog(string kind, string json) => Debug.Log($"REPO_CITY_RUN {kind} {json}");

        // The map's filter, as a player would use it: a district toggle, then typing a repo with a typo and taking it.
        IEnumerator MapFilterTest(RepoCityGame game)
        {
            benchRunning = true;
            var real = game.Real;
            for (float w = 0f; real.Index == null && w < 20f; w += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            game.OpenMap();
            yield return new WaitForSecondsRealtime(1f);
            var map = game.Map;
            var filter = map.Filter;
            MapLog("OPEN", $"{{\"open\":{Bool(map.IsOpen)},\"repos\":{filter.Total},\"marks\":{map.ShownMarkers}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            var rust = filter.Quick(MapFilter.Kind.District).Find(c => c.key == "rs");
            filter.Add(rust);
            yield return new WaitForSecondsRealtime(0.5f);
            MapLog("DISTRICT", $"{{\"chip\":\"{Esc(rust.Label)}\",\"count\":{filter.Count},\"filterMarks\":{map.FilterMarks}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            filter.Clear();
            map.Panel.Focus();
            yield return new WaitForSecondsRealtime(0.4f);
            map.Panel.SetText("jenkns");
            yield return new WaitForSecondsRealtime(0.5f);
            var top = map.Panel.Shown.Count > 0 ? map.Panel.Shown[0] : null;
            MapLog("TYPED", $"{{\"keys\":{Bool(map.TakesKeys)},\"suggestions\":{map.Panel.Shown.Count},\"top\":\"{Esc(top?.chip.Label)}\",\"live\":{filter.Count}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            map.Panel.AcceptSelected();
            yield return new WaitForSecondsRealtime(0.6f);
            MapLog("PICKED", $"{{\"chips\":{filter.Chips.Count},\"count\":{filter.Count},\"zoom\":{F(map.Zoom)}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            filter.Clear();
            map.Panel.Blur();
            game.CloseMap();
            MapLog("DONE", "{}");
            benchRunning = false;
        }

        static void MapLog(string kind, string json) => Debug.Log($"REPO_CITY_MAP {kind} {json}");
        static string Bool(bool b) => b ? "true" : "false";
        const string WebTestSave = "repo-city-webtest";

        // Each effect in turn for a few seconds (&hold=N to change it), with a frame rate for each:
        // none, KinoGlitch analog, KinoGlitch digital, URP's built-in effects (Resources/GlitchFallbackProfile), none again.
        IEnumerator GlitchTest()
        {
            benchRunning = true;
            var cam = Camera.main;
            var analog = cam != null ? cam.GetComponent<KinoGlitch.AnalogGlitchController>() : null;
            var digital = cam != null ? cam.GetComponent<KinoGlitch.DigitalGlitchController>() : null;
            var fallback = Resources.Load<UnityEngine.Rendering.VolumeProfile>("GlitchFallbackProfile");
            float hold = float.TryParse(Query("hold"), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) ? Mathf.Clamp(h, 2f, 60f) : 4f;
            Glitch("ENV", $"{{\"analog\":{(analog != null ? "true" : "false")},\"digital\":{(digital != null ? "true" : "false")}," +
                          $"\"fallback\":{(fallback != null ? "true" : "false")},\"gpu\":\"{Esc(SystemInfo.graphicsDeviceName)}\",\"api\":\"{SystemInfo.graphicsDeviceType}\"," +
                          $"\"width\":{Screen.width},\"height\":{Screen.height}}}");
            yield return GlitchPhase("none", hold);
            if (analog != null) { SetTestAnalog(analog, true); yield return GlitchPhase("analog", hold); SetTestAnalog(analog, false); }
            if (digital != null) { digital.Intensity = TestDigital; yield return GlitchPhase("digital", hold); digital.Intensity = 0f; }
            if (fallback != null)
            {
                var go = new GameObject("Glitch test volume");
                var volume = go.AddComponent<UnityEngine.Rendering.Volume>();
                volume.isGlobal = true;
                volume.priority = 100f;
                volume.sharedProfile = fallback;
                yield return GlitchPhase("fallback", hold);
                Destroy(go);
            }
            yield return GlitchPhase("after", 2f);
            Glitch("DONE", "{}");
            benchRunning = false;
        }

        IEnumerator GlitchPhase(string name, float hold)
        {
            Glitch("PHASE", $"{{\"name\":\"{name}\",\"hold\":{F(hold)}}}");
            var times = new List<float>(512);
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) { yield return null; times.Add(Time.unscaledDeltaTime); }
            Glitch("FPS", $"{{\"name\":\"{name}\",\"fps\":{F(Fps(times))}}}");
        }

        /// <summary>The strengths the glitch test uses, shared with the editor's Save Glitch Shots.</summary>
        public const float TestDigital = 0.35f;

        public static void SetTestAnalog(KinoGlitch.AnalogGlitchController analog, bool on)
        {
            analog.ScanLineJitter = on ? 0.5f : 0f;
            analog.VerticalJump = on ? 0.05f : 0f;
            analog.HorizontalShake = on ? 0.15f : 0f;
            analog.ColorDrift = on ? 0.6f : 0f;
            analog.HorizontalRipple = on ? 0.3f : 0f;
        }

        static void Glitch(string kind, string json) => Debug.Log($"REPO_CITY_GLITCH {kind} {json}");

        // Every baked real city in turn: shift in (as from one of its repos), hold at street level and measure the frame
        // rate, open the map, then shift back to Repo City. One REPO_CITY_TOUR CITY line per city, then DONE.
        IEnumerator CityTour(RepoCityGame game, PlayerController player, float readyAt)
        {
            benchRunning = true;
            var real = game.Real;
            for (float waited = 0f; real.Index == null && waited < 20f; waited += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            var sb = new StringBuilder();
            sb.AppendLine($"Repo City: real city tour   {Screen.width}x{Screen.height}   {SystemInfo.graphicsDeviceName}");
            Tour("ENV", $"{{\"width\":{Screen.width},\"height\":{Screen.height},\"gpu\":\"{Esc(SystemInfo.graphicsDeviceName)}\",\"ready\":{F(readyAt)}," +
                        $"\"cities\":{real.Index?.cities?.Length ?? 0},\"repos\":{game.city.City.repos.Length}}}");
            if (real.Index?.cities == null) { Tour("DONE", "{\"error\":\"no RealCities/index.json\"}"); benchRunning = false; yield break; }
            var compass = game.compass;
            // ?cities=hangzhou,toronto tours just those; &hold=20 stays that many seconds at street level (for a look).
            var only = Query("cities");
            float hold = float.TryParse(Query("hold"), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) ? Mathf.Clamp(h, 2f, 120f) : 6f;
            foreach (var c in real.Index.cities)
            {
                if (only.Length > 0 && Array.IndexOf(only.Split(','), c.slug) < 0) continue;
                int repo = -1;
                foreach (var id in c.repoIds)
                {
                    int ri = Array.FindIndex(game.city.City.repos, r => r.id == id);
                    if (ri >= 0 && game.city.Doors.Exists(d => d.repoIndex == ri)) { repo = ri; break; }
                }
                if (repo < 0) { Tour("CITY", $"{{\"slug\":\"{c.slug}\",\"ok\":false,\"error\":\"no repo of it has a door\"}}"); continue; }
                float t0 = Time.realtimeSinceStartup;
                yield return game.ShiftFromRepo(c, repo);
                float shiftSeconds = Time.realtimeSinceStartup - t0;
                bool ok = game.InRealCity && real.Built && real.Manifest.slug == c.slug;
                Tour("ARRIVED", $"{{\"slug\":\"{c.slug}\",\"ok\":{(ok ? "true" : "false")}}}");
                yield return new WaitForSecondsRealtime(2f);
                var street = new List<float>(1024);
                for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) { yield return null; street.Add(Time.unscaledDeltaTime); }
                string hud = game.LocationText.Replace("\n", " / ").Replace("<size=20>", "").Replace("</size>", "");
                bool compassShown = compass != null && compass.Shown;
                int compassMarks = compass != null ? compass.MarkerCount : 0;
                game.OpenMap();
                Tour("MAP", $"{{\"slug\":\"{c.slug}\"}}");
                var onMap = new List<float>(512);
                for (float t = 0f; t < 4f; t += Time.unscaledDeltaTime) { yield return null; onMap.Add(Time.unscaledDeltaTime); }
                int mapNames = game.Map != null ? game.Map.ShownStreetNames : 0, mapMarks = game.Map != null ? game.Map.ShownMarkers : 0;
                game.CloseMap();
                var names = real.Names;
                Tour("CITY", $"{{\"slug\":\"{c.slug}\",\"ok\":{(ok ? "true" : "false")},\"shiftSeconds\":{F(shiftSeconds)},\"buildings\":{real.BuildingCount}," +
                             $"\"streets\":{real.StreetCount},\"towers\":{real.Doors.Count},\"repos\":{c.repoIds.Length},\"streetNames\":{names?.NameCount ?? 0}," +
                             $"\"corners\":{names?.Corners.Count ?? 0},\"signs\":{names?.SignsShown ?? 0},\"hud\":\"{Esc(hud)}\",\"compass\":{(compassShown ? "true" : "false")}," +
                             $"\"compassMarks\":{compassMarks},\"mapNames\":{mapNames},\"mapMarks\":{mapMarks},\"streetFps\":{F(Fps(street))},\"mapFps\":{F(Fps(onMap))}}}");
                sb.AppendLine($"{c.name,-16} {(ok ? "ok" : "FAILED"),-6} shift {F(shiftSeconds)} s   {real.BuildingCount,6} buildings   {real.Doors.Count,3} towers   " +
                              $"{names?.NameCount ?? 0,4} street names   street {F(Fps(street))} fps   map {F(Fps(onMap))} fps");
                yield return game.ShiftFromRepo(null, repo);
                yield return new WaitForSecondsRealtime(1f);
            }
            results = sb.ToString();
            resultLines = results.Split('\n').Length;
            Tour("DONE", "{}");
            benchRunning = false;
        }

        // A value from the page URL's query (?key=value&...), or "".
        static string Query(string key)
        {
            var url = Application.absoluteURL ?? "";
            int q = url.IndexOf('?');
            if (q < 0) return "";
            foreach (var part in url.Substring(q + 1).Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part.Substring(0, eq) == key) return Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return "";
        }

        static float Fps(List<float> times)
        {
            float total = 0f;
            foreach (var x in times) total += x;
            return times.Count / Mathf.Max(total, 1e-6f);
        }

        static void Tour(string kind, string json) => Debug.Log($"REPO_CITY_TOUR {kind} {json}");

        IEnumerator Bench(PlayerController player, float readyAt)
        {
            benchRunning = true;
            var rig = Camera.main.GetComponent<ThirdPersonCamera>();
            var layout = FindAnyObjectByType<CityBuilder>().Layout;
            int original = QualitySettings.GetQualityLevel();
            var levels = new List<int> { original };
            for (int i = QualitySettings.names.Length - 1; i >= 0; i--) if (i != original) levels.Add(i);

            var sb = new StringBuilder();
            sb.AppendLine($"Repo City benchmark   {Screen.width}x{Screen.height}   {SystemInfo.graphicsDeviceName}");
            sb.AppendLine($"first frame at {F(firstFrameAt)} s, city built in {F(CityBuilder.LastBuildSeconds)} s, playable at {F(readyAt)} s, {layout.lots.Count} buildings");
            Log("ENV", $"{{\"width\":{Screen.width},\"height\":{Screen.height},\"gpu\":\"{Esc(SystemInfo.graphicsDeviceName)}\",\"api\":\"{Esc(SystemInfo.graphicsDeviceVersion)}\"," +
                       $"\"firstFrame\":{F(firstFrameAt)},\"cityBuild\":{F(CityBuilder.LastBuildSeconds)},\"ready\":{F(readyAt)},\"buildings\":{layout.lots.Count}}}");

            float a0 = layout.wedges.Count > 0 ? layout.wedges[0].startRad : 0f;
            var avenue = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            var ring = layout.rings[layout.rings.Count / 2];
            float r = ring.RoadCenter, R = layout.outerRadius;

            foreach (int q in levels)
            {
                QualitySettings.SetQualityLevel(q, true);
                yield return new WaitForSecondsRealtime(1f);
                string qn = QualitySettings.names[q];

                // The game's own camera, behind Repo Man at the spawn.
                yield return Segment(qn, "spawn", 6f, null, sb);

                player.enabled = false;
                if (rig != null) rig.enabled = false;
                // Eye height, out along an avenue at hoverboard speed.
                yield return Segment(qn, "street", 7f, t => (avenue * (layout.plazaRadius + 24f * t) + Vector3.up * 1.8f, Quaternion.LookRotation(avenue)), sb);
                // Around a middle ring road at hoverboard speed.
                yield return Segment(qn, "ring", 7f, t =>
                {
                    float a = a0 + 0.3f + t * 24f / r;
                    return (new Vector3(Mathf.Cos(a) * r, 3f, Mathf.Sin(a) * r), Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))));
                }, sb);
                // High above the edge, looking across the whole city.
                yield return Segment(qn, "overview", 6f, t =>
                {
                    float a = a0 + 0.04f * t;
                    var p = new Vector3(Mathf.Cos(a) * R * 0.95f, R * 0.45f, Mathf.Sin(a) * R * 0.95f);
                    return (p, Quaternion.LookRotation(-p));
                }, sb);
                player.enabled = true;
                if (rig != null) { rig.enabled = true; rig.SnapBehind(); }
            }

            QualitySettings.SetQualityLevel(original, true);
            results = sb.ToString();
            resultLines = results.Split('\n').Length;
            Log("DONE", "{}");
            benchRunning = false;
        }

        IEnumerator Segment(string quality, string name, float seconds, Func<float, (Vector3, Quaternion)> path, StringBuilder sb)
        {
            var cam = Camera.main;
            var times = new List<float>(2048);
            const float warmUp = 0.5f; // the first frames after a jump aren't representative
            float t = 0f;
            while (t < seconds + warmUp)
            {
                if (path != null)
                {
                    var (p, rot) = path(Mathf.Max(0f, t - warmUp));
                    cam.transform.SetPositionAndRotation(p, rot);
                }
                yield return null;
                float dt = Time.unscaledDeltaTime;
                t += dt;
                if (t > warmUp) times.Add(dt);
            }
            if (times.Count == 0) yield break;
            times.Sort();
            float total = 0f;
            foreach (var x in times) total += x;
            float avgFps = times.Count / Mathf.Max(total, 1e-6f);
            float p50 = times[times.Count / 2] * 1000f;
            float p99 = times[Mathf.Min(times.Count - 1, (int)(times.Count * 0.99f))] * 1000f;
            float worst = times[times.Count - 1] * 1000f;
            sb.AppendLine($"{quality,-7} {name,-9} {F(avgFps),6} fps   median {F(p50),5} ms   1% low {F(1000f / p99),5} fps   worst {F(worst),6} ms");
            Log("SEG", $"{{\"quality\":\"{quality}\",\"segment\":\"{name}\",\"frames\":{times.Count},\"avgFps\":{F(avgFps)},\"p50ms\":{F(p50)},\"p99ms\":{F(p99)},\"worstMs\":{F(worst)}}}");
        }

        void OnGUI()
        {
            if (showOverlay || benchRunning)
            {
                float avg = 0f;
                foreach (var x in recent) avg += x;
                avg /= Mathf.Max(1, recent.Count);
                GUI.Label(new Rect(12, 8, 700, 24),
                    $"{F(1f / Mathf.Max(avg, 1e-6f))} fps ({F(avg * 1000f)} ms)   quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}   {Screen.width}x{Screen.height}");
            }
            if (results != null) GUI.Box(new Rect(12, 34, 780, 12 + 18 * resultLines), results);
        }

        static string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        static string Esc(string s) => (s ?? "").Replace("\\", "/").Replace("\"", "'");
        static void Log(string kind, string json) => Debug.Log($"REPO_CITY_BENCH {kind} {json}");
    }
}
