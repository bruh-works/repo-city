using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using RepoCity.Run;
using RepoCity.Arcade;
using Object = UnityEngine.Object;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Repo City > Play-mode Smoke Test (or the "smoketest" watcher command): presses Play, then calls up the
    /// hoverboard, walks into torvalds/linux, visits every floor's elevator, fixes a bug and walks back out,
    /// checking each step and saving in-game screenshots (Screenshots/play-*.png). It writes PASS/FAIL lines to
    /// Library/RepoCityCommands/smoketest.txt and the console, then leaves Play mode.
    /// It drives the game through the same calls the keys make (SetRiding for H, the prompt's action for E).
    /// </summary>
    [InitializeOnLoad]
    static partial class RepoCitySmokeTest
    {
        const string Flag = "RepoCity.SmokeTest";
        const string MuteKey = "RepoCity.SmokeTest.WasMuted";
        const string SmokeSave = "repo-city-smoketest";
        static IEnumerator steps;
        static double wakeAt;
        static float wakeGame; // the trailer's waits: on the game's clock
        static StringBuilder report;
        static int passed, failed;
        static readonly List<string> errors = new List<string>();

        // camtest: only the board camera's checks, quick to run while working on the camera (results in camtest.txt).
        const string CameraFlag = "RepoCity.SmokeTest.CameraOnly";
        static bool CameraOnly => SessionState.GetBool(CameraFlag, false);
        // camslow: Toronto's two rides only, every riding frame held to at least this many ms (a slow machine).
        const string SlowKey = "RepoCity.SmokeTest.CameraSlowMs";
        static int CameraSlowMs => SessionState.GetInt(SlowKey, 0);

        // parttest: one part on a fresh save, quick to rerun ("m8": mission 8 and the ending; "four": music, film, title,
        // old saves; "arcade": STREAKFALL). Results in parttest.txt.
        const string PartKey = "RepoCity.SmokeTest.Part";
        static string Part => SessionState.GetString(PartKey, "");

        static string ResultPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", "RepoCityCommands",
                                                 Trailer.Length > 0 ? "trailer.txt" : Part.Length > 0 ? "parttest.txt" : CameraOnly ? "camtest.txt" : "smoketest.txt");

        static RepoCitySmokeTest()
        {
            EditorApplication.update += Tick;
        }

        [MenuItem("Repo City/Play-mode Smoke Test", priority = 30)]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(CameraFlag, false);
            SessionState.SetInt(SlowKey, 0);
            SessionState.SetString(PartKey, "");
            SessionState.SetString(TrailerKey, "");
            Start();
        }

        /// <summary>One part of the smoke test on a fresh save (parttest m8 / four / arcade).</summary>
        public static void RunPart(string part)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(CameraFlag, false);
            SessionState.SetInt(SlowKey, 0);
            SessionState.SetString(PartKey, part);
            SessionState.SetString(TrailerKey, "");
            Start();
        }

        /// <summary>Only the board camera's rides (camtest): Repo City's ring road, then Toronto and New York City. With
        /// slowMs (camslow), only Toronto's, each riding frame held to at least that long, as on a slow machine.</summary>
        public static void RunCamera(int slowMs = 0)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(CameraFlag, true);
            SessionState.SetInt(SlowKey, slowMs);
            SessionState.SetString(PartKey, "");
            SessionState.SetString(TrailerKey, "");
            Start();
        }

        static void Start()
        {
            const string scene = "Assets/RepoCity/Scenes/City.unity";
            if (EditorSceneManager.GetActiveScene().path != scene) EditorSceneManager.OpenScene(scene);
            if (File.Exists(ResultPath)) File.Delete(ResultPath);
            SessionState.SetBool(Flag, true);
            // Silent while it runs (the editor's own mute, as the Game view's Mute Audio); put back when it's done.
            SessionState.SetBool(MuteKey, EditorUtility.audioMasterMute);
            EditorUtility.audioMasterMute = true;
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Flag, false)) return;
            if (!EditorApplication.isPlaying)
            {
                if (steps != null) { Check(false, "Play mode ended before the test finished"); Finish(); }
                return;
            }
            if (steps == null)
            {
                inner.Clear();
                steps = Trailer.Length > 0 ? TrailerSteps(Trailer) : Part.Length > 0 ? PartSteps(Part) : CameraOnly ? CameraSteps() : Steps();
                // At Vela's shift (Dispatch), Shift is pressed for him as soon as it takes: the scene still plays. (The
                // "shift" part checks the scene with its own presses.)
                RunDirector.AutoShift = true;
                // The keyboard's names in every prompt the checks read, whatever a pad on the desk does (the pads part
                // follows the input itself).
                Buttons.Pinned = Hands.KeyboardMouse;
                wakeAt = 0;
                wakeGame = 0f;
                passed = failed = 0;
                errors.Clear();
                report = new StringBuilder($"Repo City smoke test, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
                Application.logMessageReceived += OnLog;
            }
            if (Trailer.Length > 0 ? Now < wakeGame : EditorApplication.timeSinceStartup < wakeAt) return;

            bool more;
            try { more = Step(); }
            catch (Exception e) { Check(false, $"the test itself crashed: {e.GetType().Name}: {e.Message}"); more = false; }
            if (!more) { Finish(); return; }
            var current = inner.Count > 0 ? inner.Peek().Current : steps.Current;
            wakeAt = EditorApplication.timeSinceStartup + (current is float seconds ? seconds : 0f);
            wakeGame = Now + (current is float wait ? wait : 0f);
        }

        // One step. A step that yields another list of steps (an IEnumerator) runs that one to its end first.
        static readonly Stack<IEnumerator> inner = new Stack<IEnumerator>();

        static bool Step()
        {
            while (true)
            {
                var top = inner.Count > 0 ? inner.Peek() : steps;
                bool more = top.MoveNext();
                if (!more && inner.Count > 0) { inner.Pop(); continue; }
                if (more && top.Current is IEnumerator nested) { inner.Push(nested); continue; }
                return more;
            }
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(message.Split('\n')[0]);
        }

        static void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            report?.AppendLine((ok ? "PASS  " : "FAIL  ") + what);
        }

        /// <summary>
        /// The timing audit (Nov 24 playtest: he was late): each line given to his box in play, where, when it was said,
        /// when its first letter showed, how long that took, whether its condition still held, and why any never came up.
        /// Written next to the results; returns the lines that came up more than a second late (a line said together with
        /// the one before it counts from when that one finished) or after their condition stopped holding.
        /// </summary>
        static List<string> TimingReport(string file)
        {
            var late = new List<string>();
            var sb = new StringBuilder("where | id | kind | said | first letter | delay | chained | conditioned | held at show | held at end | dropped | cut by\n");
            int play = 0, shown = 0;
            var drops = new Dictionary<string, List<string>>();
            foreach (var t in CommBox.Timings)
            {
                if (t.mode != CommBox.Mode.Play || t.id.StartsWith("test.")) continue;
                play++;
                sb.Append($"{t.where} | {t.id} | {t.kind} | {t.said:0.00} | {(t.shown >= 0f ? t.shown.ToString("0.00") : "-")} | " +
                          $"{(t.shown >= 0f ? t.Delay.ToString("0.00") : "-")} | {t.chained} | {t.conditioned} | {t.held} | {t.heldToEnd} | {t.dropped} | {t.cutBy}\n");
                if (t.shown >= 0f)
                {
                    shown++;
                    if (t.Delay > 1f || !t.held) late.Add($"{t.id} ({t.where}: {t.Delay:0.0} s{(t.held ? "" : ", its condition no longer held")})");
                }
                else if (t.dropped.Length > 0)
                {
                    if (!drops.TryGetValue(t.dropped, out var list)) drops[t.dropped] = list = new List<string>();
                    list.Add(t.id);
                }
            }
            sb.Append($"\n{play} lines in play, {shown} came up; {late.Count} more than a second late or no longer true:\n");
            foreach (var l in late) sb.Append($"  {l}\n");
            foreach (var kv in drops) sb.Append($"dropped ({kv.Key}): {kv.Value.Count}: {string.Join(", ", kv.Value)}\n");
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(ResultPath), file), sb.ToString());
            return late;
        }

        static void Finish()
        {
            Application.logMessageReceived -= OnLog;
            var late = TimingReport(Trailer.Length > 0 ? "linetiming-trailer.txt" : Part.Length > 0 ? $"linetiming-{Part.Replace(':', '-')}.txt" : CameraOnly ? "linetiming-cam.txt" : "linetiming.txt");
            report.AppendLine($"INFO  his lines' timing: {late.Count} came up more than a second late or no longer true" +
                              (late.Count > 0 ? $": {string.Join("; ", late.GetRange(0, Mathf.Min(12, late.Count)))}" : ""));
            Check(errors.Count == 0, errors.Count == 0 ? "no errors or exceptions in the console"
                                                       : $"{errors.Count} errors in the console, first: {errors[0]}");
            report.AppendLine($"{passed} passed, {failed} failed");
            Debug.Log(report.ToString());
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            File.WriteAllText(ResultPath, report.ToString());
            steps = null;
            inner.Clear();
            RunDirector.AutoShift = false;
            Buttons.Pinned = null;
            TouchControls.ResetForTests();
            PadCleanup();
            RunDirector.RehearseTouch = 0f;
            RunDirector.NudgeChance = 2f / 3f;
            RunDirector.HomeChance = 0.5f;
            CameraRide.PadFrameMs = 0;
            if (Trailer.Length > 0) TrailerCleanup();
            SessionState.SetBool(CameraFlag, false);
            SessionState.SetInt(SlowKey, 0);
            SessionState.SetString(PartKey, "");
            SessionState.SetBool(Flag, false);
            EditorUtility.audioMasterMute = SessionState.GetBool(MuteKey, false);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        static void Shot(string file)
        {
            var cam = Camera.main;
            if (cam != null) RepoCityMenu.Capture(cam, Path.Combine(RepoCityMenu.ScreenshotDir(), file), 1600, 900);
        }

        // The Game view as the player sees it, menus and HUD included (camera renders leave out overlay UI).
        // Written at the end of the next frame.
        static void GameViewShot(string file) => ScreenCapture.CaptureScreenshot(Path.Combine(RepoCityMenu.ScreenshotDir(), file));

        static bool Carries(MemoryInventory memory, string issue)
        {
            foreach (var item in memory.Carried) if (item.issue == issue) return true;
            return false;
        }

        static string Prompt(PlayerController player) => player.Current?.prompt ?? "(no prompt)";

        // Contribution Man is saying this line in his comm box now (or said it there this session), and the middle panel
        // doesn't have it.
        static bool CommSays(RunDirector runs, string id) =>
            CommBox.Instance != null && CommBox.Instance.LineId == id && !runs.ScreenText.Contains(StoryLines.Get(id));
        static bool CommSaid(RunDirector runs, string id) =>
            CommBox.Instance != null && CommBox.Instance.HasSaid(id) && !runs.ScreenText.Contains(StoryLines.Get(id));

        // The run's report is filed (RunDirector.Logbook.cs): he's home, and the Logbook has it. There's no report screen.
        static bool Filed(RunDirector runs) => runs.Session.State == RunState.Hub && runs.ReportRun == runs.Session.RunId;

        // One of his end lines, said for this run, in his comm box (not on any panel).
        static bool EndSaid(RunDirector runs, string id) => runs.Said.Contains(id) && CommSaid(runs, id);

        // The sweep: every one of Contribution Man's lines the game said went through his comm box, and none of the toasts
        // or middle panels shown this session carried his words (the Archive keeps a topic's verdict as its record).
        static void CommSweep(RepoCityGame game, string where)
        {
            var comm = CommBox.Instance;
            var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            var runs = game.Runs;
            var missing = new List<string>();
            int said = 0;
            foreach (var id in runs.Said)
            {
                if (!StoryLines.IsHis(id)) continue;
                said++;
                if (comm == null || !comm.HasSaid(id)) missing.Add(id);
            }
            var leaks = new List<string>();
            int his = 0;
            string archive = StoryLines.Get("archive.title");
            foreach (var id in StoryLines.Ids)
            {
                if (!StoryLines.IsHis(id)) continue;
                string text = StoryLines.Get(id);
                int cut = text.IndexOf('{');
                if (cut >= 0) text = text.Substring(0, cut);
                if (text.Length < 20) continue; // short ones ("Linked.", "Dead air.") can turn up in other words
                his++;
                if (hud == null) continue;
                if (hud.Toasts.Exists(t => t.Contains(text))) leaks.Add($"toast {id}");
                if (hud.Screens.Exists(s => s.Contains(text) && !(id.EndsWith(".verdict") && s.StartsWith(archive)))) leaks.Add($"panel {id}");
            }
            Check(comm != null && hud != null && said > 0 && missing.Count == 0 && leaks.Count == 0,
                  $"{where}: the sweep: all {said} of Contribution Man's lines said came through his comm box" +
                  (missing.Count > 0 ? $" (not these: {string.Join(", ", missing)})" : "") +
                  $", and none of his {his} lines is in the {hud?.Toasts.Count} toasts or {hud?.Screens.Count} middle panels shown" +
                  (leaks.Count > 0 ? $" (found: {string.Join(", ", leaks)})" : ""));
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // A spot in the city's own meters (x,z from its origin).
        static string Here(Vector3 p) { var q = p - RealCity.Origin; return $"{q.x:0},{q.z:0}"; }

        // For the audit: the ground around a spot, 2 m a cell, north up. "." room to stand, "#" none; the walker's plan
        // "*" (or "@" where there's no room), a street link "-" ("=" with no room), a street node "o" ("O"), the spot "X".
        static string GroundMap(Vector3 center, List<Vector3> plan, StreetGraph graph, float cell = 2f, int half = 15, List<RealLine> roads = null)
        {
            var edges = graph.EdgesNear(center, half * cell * 1.5f + 30f);
            // The map's own roads near here (a coarse map shows them, and which ones the graph has).
            var raw = new List<(Vector3 a, Vector3 b)>();
            if (roads != null)
                foreach (var line in roads)
                    for (int i = 0; i + 1 < line.points.Length; i++)
                    {
                        var a = RealCity.Origin + new Vector3(line.points[i].x, 0f, line.points[i].y);
                        var b = RealCity.Origin + new Vector3(line.points[i + 1].x, 0f, line.points[i + 1].y);
                        if (Flat(a - center) < half * cell * 1.5f + 200f || Flat(b - center) < half * cell * 1.5f + 200f) raw.Add((a, b));
                    }
            var nodes = graph.NodesNear(center, half * cell * 1.5f);
            bool Near(Vector3 p, Vector3 a, Vector3 b)
            {
                var ab = new Vector2(b.x - a.x, b.z - a.z);
                var ap = new Vector2(p.x - a.x, p.z - a.z);
                float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
                return (ap - ab * t).magnitude <= cell * 0.5f;
            }
            var sb = new StringBuilder();
            for (int z = half; z >= -half; z--)
            {
                sb.Append("      ");
                for (int x = -half; x <= half; x++)
                {
                    var p = new Vector3(center.x + x * cell, RealCity.Origin.y, center.z + z * cell);
                    bool room = !Physics.CheckCapsule(p + Vector3.up * 0.8f, p + Vector3.up * 1.7f, 0.45f, 1, QueryTriggerInteraction.Ignore);
                    bool inside = roads != null && room && StreetGraph.InsideBuilding(p);
                    char c = inside ? 'B' : room ? '.' : '#';
                    if (raw.Exists(e => Near(p, e.a, e.b))) c = ':';
                    if (edges.Exists(e => Near(p, e.a, e.b))) c = room ? '-' : '=';
                    if (nodes.Exists(q => Mathf.Abs(q.x - p.x) <= cell * 0.5f && Mathf.Abs(q.z - p.z) <= cell * 0.5f)) c = room ? 'o' : 'O';
                    for (int i = 1; i < plan.Count; i++)
                        if (Near(p, plan[i - 1], plan[i])) { c = room ? '*' : '@'; break; }
                    if (x == 0 && z == 0) c = 'X';
                    sb.Append(c);
                }
                if (z > -half) sb.Append('\n');
            }
            return sb.ToString();
        }

        // Street level here, with nothing at head height (the test the domes use).
        static bool OpenGround(Vector3 p) => CorruptionField.OpenGround(ref p);

        static Vector3 Origin(Vector3 local) => InteriorBuilder.Origin + local;

        static bool SightLine(Vector3 him, Vector3 toward, float distance, out Vector3 spot) => OverwriterSquad.SightSpot(him, toward, distance, out spot);

        static string LineWith(string text, string part)
        {
            foreach (var line in text.Split('\n')) if (line.Contains(part)) return line;
            return "";
        }

        // The Overwriters, in a mission after the drill (Scripts/Run/Overwriter.cs, OverwriterSquad.cs). Patrols on the
        // real streets; one on its beat sees Repo Man, its meter fills, it chases and touches him: Integrity, and his Patch
        // Module knocked onto the street (E picks it back up). The Revert pulse stuns it; R patches him up. The escape:
        // chased into a tower, it waits at the door and gives up. The push is loud (they all head for the ring), a touch
        // resets it, and then they wear him down until the run is lost.
        static IEnumerator OverwriterRun(RepoCityGame game, PlayerController player, RealCityEntry toronto, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var squad = runs.Squad;
            var store = runs.Store;
            int bankedBefore = store.Data.banked[0], runBefore = session.RunId;
            int touched = 0; // every touch, counted as it lands (the squad's own count resets with the run)
            System.Action<Overwriter> onTouch = _ => touched++;
            squad.HitRepoMan += onTouch;
            game.StartCoroutine(game.Deploy(toronto));
            for (int i = 0; i < 200 && (session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
            yield return 0.8f;
            var arrival = player.transform.position;
            var hudOw = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            var graph = squad.Graph;
            int reach = graph != null ? graph.Reachable(arrival) : 0;
            var patroller = squad.Agents.Count > 0 ? squad.Agents[0] : null;
            float patrolAway = patroller != null ? Flat(patroller.transform.position - arrival) : 0f;
            Check(session.State == RunState.Active && session.RunId == runBefore + 1 && !session.Drill && graph != null && graph.NodeCount > 1000 && reach == graph.NodeCount &&
                  squad.Agents.Count == OverwriterSquad.PerStage[session.Stage] && patroller != null && patroller.Current == Overwriter.State.Patrol && patrolAway > 55f &&
                  hudOw != null && hudOw.Wheel != null && !hudOw.Wheel.Shown,
                  $"run #{session.RunId}, a mission: Overwriters patrol the real streets, a graph of {graph?.NodeCount} street nodes within {OverwriterSquad.GraphRadius:0} m, " +
                  $"all reachable from where he came out ({graph?.DeadEndsJoined} dead ends and {graph?.CrossingsJoined} crossings joined; {graph?.Pieces} pieces, " +
                  $"{graph?.Dropped} stray points dropped); {squad.Agents.Count} in the stable window, walking its beat {patrolAway:0} m away; " +
                  "the tool circle stays down (no Overwriter near, Integrity full)");
            if (patroller != null)
            {
                var cam = Camera.main;
                var rig = cam.GetComponent<ThirdPersonCamera>();
                if (rig != null) rig.enabled = false;
                var pp = patroller.transform.position;
                cam.transform.position = pp - patroller.transform.forward * 9f + Vector3.up * 6f;
                cam.transform.LookAt(pp + Vector3.up * 1.2f);
                yield return 0.3f;
                Shot("ow-patrol.png");
                if (rig != null) rig.enabled = true;
            }

            // One on its beat, walking his way: it sees him, its meter fills, it chases and touches him.
            var him = player.transform.position;
            bool lined = SightLine(him, player.transform.forward, 15f, out var beat);
            var toBeat = beat - him;
            toBeat.y = 0f;
            player.Teleport(him + Vector3.up * 0.1f, Quaternion.LookRotation(toBeat.normalized)); // facing it, the camera behind him
            yield return 0.4f;
            var walker = squad.Spawn(beat, new List<Vector3> { beat, him });
            if (walker == null) { Check(false, "an Overwriter can be put on the street"); yield break; }
            int integrityBefore = session.Integrity, carriedBefore = session.Memory.Count, hitsBefore = squad.Hits;
            var states = new List<string>();
            var heard = new List<string>();
            string sound = GameSounds.Last;
            bool saidFirst = false, spottedHud = false, shot = false;
            for (int i = 0; i < 160 && squad.Hits == hitsBefore; i++)
            {
                string now = walker.Current.ToString();
                if (states.Count == 0 || states[states.Count - 1] != now) states.Add(now);
                if (GameSounds.Last != sound) heard.Add(sound = GameSounds.Last);
                saidFirst |= runs.Said.Contains("ow.first") && CommBox.Instance != null && CommBox.Instance.HasSaid("revert.tutorial");
                spottedHud |= game.RunHudText.Contains("SPOTTED");
                if (!shot && walker.Current == Overwriter.State.Suspicious && walker.Detection > 0.3f) { shot = true; GameViewShot("ow-suspicious.png"); }
                yield return 0.05f;
            }
            if (GameSounds.Last != sound) heard.Add(GameSounds.Last);
            Check(lined && states.Contains("Suspicious") && states.Contains("Chase") && squad.Hits == hitsBefore + 1 && saidFirst && spottedHud &&
                  session.Integrity == integrityBefore - (int)OverwriterSquad.HitDamage && session.Memory.Count == carriedBefore - 1 &&
                  session.Memory.CountOf(ItemKind.PatchModule) == 0 && runs.DroppedCount == 1 && heard.Contains("spotted") && heard.Contains("hit") &&
                  runs.LastLine == "ow.hit" && CommSaid(runs, "ow.hit"),
                  $"one walking its beat {Flat(toBeat):0} m from him sees him ({string.Join(" > ", states)}), Dispatch warns about the first, the panel says SPOTTED; " +
                  $"its touch takes {OverwriterSquad.HitDamage:0} Integrity ({integrityBefore} to {session.Integrity}) and knocks his Patch Module onto the street " +
                  $"(sounds: {string.Join(", ", heard)})");
            GameViewShot("ow-hit.png");
            yield return 0.2f;

            // F: the Revert pulse. The one on him forgets him for 4 s; pressed again, it's recharging.
            bool reverted = runs.Revert();
            yield return 0.1f;
            var afterRevert = walker.Current;
            bool again = runs.Revert();
            yield return 0.1f;
            Check(reverted && afterRevert == Overwriter.State.Stunned && !again && runs.RevertWait > RunDirector.RevertCooldown - 2f && GameSounds.Last == "revert" &&
                  runs.LastLine == "revert.cooldown" && hudOw.Wheel.Shown && hudOw.Wheel.RevertText.StartsWith("REVERT F") && hudOw.Wheel.RevertText.EndsWith(" s"),
                  $"F sends out the Revert pulse: the Overwriter on him is {afterRevert} for {Overwriter.StunSeconds:0} s; pressed again it's recharging " +
                  $"(the tool circle's Revert: \"{hudOw.Wheel.RevertText}\")");
            {
                // The tool circle (Nov 24 second batch): up while an Overwriter's on him. Q opens it: Patch and Revert fan out
                // around its middle, and Revert picked there while it recharges is as F pressed.
                var wheel = hudOw.Wheel;
                wheel.TestToggle();
                yield return 0.3f;
                int picked = wheel.Picked;
                float waitBefore = runs.RevertWait;
                wheel.TestPick(1);
                yield return 0.1f;
                Check(wheel.Shown && wheel.Open && wheel.Picked == picked + 1 && wheel.PatchText.StartsWith("PATCH R") && wheel.RevertText.StartsWith("REVERT F") &&
                      runs.RevertWait > 0f && runs.RevertWait <= waitBefore && hudOw.PromptY >= wheel.Top - 1f,
                      $"with an Overwriter on him the tool circle is up at the bottom middle; Q fans out \"{wheel.PatchText}\" and \"{wheel.RevertText}\" " +
                      "around it, and Revert picked there while it recharges does what F does");
                GameViewShot("tool-circle.png");
                yield return 0.4f;
                wheel.TestToggle();
                yield return 0.2f;
            }

            // By the dropped Patch Module, E picks it back up.
            runs.DroppedSpot(0, out var dropAt);
            player.Teleport(dropAt + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.4f;
            string pickPrompt = Prompt(player);
            player.Current?.run?.Invoke();
            yield return 0.2f;
            Check(pickPrompt.StartsWith($"E  Pick up the {Items.Name(ItemKind.PatchModule)}") && runs.DroppedCount == 0 &&
                  session.Memory.CountOf(ItemKind.PatchModule) == 1 && GameSounds.Last == "pickup",
                  $"by it the prompt reads \"{pickPrompt}\"; E puts it back in memory ({session.Memory.Used}/{session.Memory.Capacity})");

            // R: the Patch Module puts 40 Integrity back; with none left, R does nothing.
            int hurt = session.Integrity;
            // (on the tool circle: Integrity down with a Patch Module carried brings it up, Patch on its left)
            var tools = hudOw.Wheel;
            yield return 0.2f;
            bool patchUp = tools.Shown && tools.PatchText == "PATCH R x1";
            if (!tools.Open) tools.TestToggle();
            yield return 0.2f;
            tools.TestPick(0);
            bool patched = session.Integrity > hurt;
            bool none = !runs.UsePatch();
            tools.TestToggle();
            Check(patched && none && patchUp && session.Integrity == Mathf.Min(RunSession.FullIntegrity, hurt + (int)RunDirector.PatchHeal) &&
                  session.Memory.CountOf(ItemKind.PatchModule) == 0 && GameSounds.Last == "patch" && runs.LastLine == "patch.used",
                  $"hurt, with the module carried, the tool circle has Patch; picked there it uses the module: Integrity {hurt} to {session.Integrity}; " +
                  "with none left, R does nothing");

            // The escape: chased, he ducks into a tower. It can't follow: it waits at the door, then gives up.
            var doors = game.Real.Doors;
            int nearest = CityDoors.Nearest(doors, player.transform.position, 600f);
            if (nearest < 0) { Check(false, "a tower near him to duck into"); yield break; }
            var towerDoor = doors[nearest];
            var atDoor = towerDoor.position + towerDoor.outward * 1.4f;
            player.Teleport(atDoor + Vector3.up * 0.1f, Quaternion.LookRotation(-towerDoor.outward));
            yield return 0.3f;
            bool behind = SightLine(atDoor, towerDoor.outward, 20f, out var chaseFrom);
            walker.transform.position = new Vector3(chaseFrom.x, squad.Ground, chaseFrom.z);
            walker.Force(Overwriter.State.Chase, atDoor);
            int hitsDoor = squad.Hits;
            yield return 0.3f;
            var chasing = walker.Current;
            string enterPrompt = Prompt(player);
            player.Current?.run?.Invoke();
            Interior hideout = null;
            for (int i = 0; i < 60 && (hideout == null || player.Frozen); i++) { yield return 0.25f; hideout = interiorField.GetValue(game) as Interior; }
            yield return 0.3f;
            bool toDoor = walker.AtDoor && walker.Current == Overwriter.State.Search;
            Check(behind && chasing == Overwriter.State.Chase && enterPrompt.StartsWith("E  Enter") && hideout != null && toDoor && squad.Hits == hitsDoor,
                  $"chased from {Flat(chaseFrom - atDoor):0} m, he ducks into {game.city.City.repos[towerDoor.repoIndex].id}'s tower; it can't follow, " +
                  $"so it heads for the door ({walker.Current}, at the door: {walker.AtDoor})");
            if (hideout == null) yield break;
            Time.timeScale = 4f; // its 14 s at the door
            bool saidDoor = false;
            for (int i = 0; i < 100 && walker.Current == Overwriter.State.Search; i++)
            {
                saidDoor |= runs.LastLine == "ow.door";
                yield return 0.1f;
            }
            Time.timeScale = 1f;
            Check(saidDoor && runs.LastLine == "ow.lost" && (walker.Current == Overwriter.State.Return || walker.Current == Overwriter.State.Patrol) &&
                  !walker.AtDoor && squad.Hits == hitsDoor,
                  $"the escape: it waits at the door for {Overwriter.DoorSeconds:0} s (\"{StoryLines.Get("ow.door")}\"), then gives up and goes back to its beat " +
                  $"({walker.Current}): \"{StoryLines.Get("ow.lost")}\"");
            player.Teleport(hideout.exit.position + Vector3.up * 0.1f, hideout.spawnRotation);
            yield return 0.5f;
            player.Current?.run?.Invoke();
            for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;

            // The push is loud: every Overwriter heads for the ring.
            var contract = session.Contracts.Count > 0 ? session.Contracts[0].Def : null;
            session.Bus.Raise(new BugFixed { runId = session.RunId, repoId = contract?.repo ?? "smoke/test", issue = contract?.issue ?? "#ow" });
            yield return 0.3f;
            if (!runs.MarkerShown) { Check(false, "the contract's repair opens the extraction point"); yield break; }
            var ring = runs.ExtractionPoint;
            player.Teleport(ring + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.4f;
            runs.TestHold = true;
            yield return 0.3f;
            int coming = squad.Agents.FindAll(a => a.Current == Overwriter.State.Alerted || a.Current == Overwriter.State.Suspicious || a.Current == Overwriter.State.Chase).Count;
            Check(session.State == RunState.Extracting && squad.Agents.Count > 0 && coming == squad.Agents.Count && GameSounds.Last == "push" && runs.Said.Contains("push.start"),
                  $"the push is loud: all {squad.Agents.Count} Overwriters in the city head for the ring ({coming} on their way): \"{StoryLines.Get("push.start")}\"");

            // One reaches him there: the push resets, and the Commit Fragment he just earned hits the street.
            var side = ring + new Vector3(3f, 0f, 0f);
            CorruptionField.OpenGround(ref side);
            walker.transform.position = new Vector3(side.x, squad.Ground, side.z);
            walker.Force(Overwriter.State.Chase, ring);
            int hitsPush = squad.Hits;
            float held = session.Hold;
            for (int i = 0; i < 60 && squad.Hits == hitsPush; i++) { held = session.Hold; yield return 0.05f; }
            yield return 0.1f;
            Check(squad.Hits == hitsPush + 1 && session.State == RunState.Active && session.Hold == 0f && runs.Prompt == "Push rejected. Start again in a moment." &&
                  runs.LastLine == "push.reset" && CommSaid(runs, "push.reset") && runs.DroppedCount == 1 && session.Memory.Count == 0,
                  $"one reaching him in the ring resets the push ({held:0.0} s of {RunSession.HoldSeconds:0} lost) and knocks the Commit Fragment out of his memory; " +
                  $"the prompt reads \"{runs.Prompt}\"");
            GameViewShot("ow-push-reset.png");
            yield return 0.3f;

            // Then they wear him down: touch after touch, until his Integrity is gone and the run with it.
            runs.TestHold = false;
            int touchedBefore = touched;
            Time.timeScale = 3f;
            for (int i = 0; i < 120 && session.State != RunState.Failed && session.State != RunState.Hub; i++) yield return 0.1f;
            Time.timeScale = 1f;
            for (int i = 0; i < 80 && !Filed(runs); i++) yield return 0.25f;
            yield return 1.6f; // his code recompiles once he's home
            squad.HitRepoMan -= onTouch;
            // From 100 after the patch: the push's touch took 30, three more take the rest.
            Check(session.State == RunState.Hub && session.End == RunEnd.IntegrityLost && touched - touchedBefore >= 3 && squad.Agents.Count == 0 && runs.DroppedCount == 0 &&
                  !game.InRealCity && !runs.ScreenOpen && runs.ReportText.Contains("decompiled") && EndSaid(runs, "end.decompiled") && store.Data.banked[0] == bankedBefore &&
                  player.character.Body.sharedMaterial.GetFloat("_Integrity") == 1f,
                  $"a run lost to the Overwriters: {touched} touches in all ({touched - touchedBefore} after the push), Integrity 0, \"{runs.LastReport.Split('\n')[0]}\"; " +
                  $"they and what he dropped are gone, banked progress is unchanged, the loss report goes into the Logbook, and Contribution Man says \"{StoryLines.Get("end.decompiled")}\"");
            GameViewShot("ow-lost.png");
            yield return 0.6f;
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
        }

        // camtest: start a game and ride.
        // The story missions from Dispatch's Story tab (Resources/Missions/missions.json), after mission 1: Travel's free
        // roam; mission 2's two patrols, a failed try and its retry, and the Upgrade terminal it opens (purchases that
        // persist); mission 3's merge console (a bad merge sends an Overwriter to the door, a clean one fixes the crack);
        // mission 4's report pages, uplinks with conditions and losing signal, stage by stage; and the chain's end.
        // The HUD in a run (Nov 24 second batch): the run box at the top left (its own blue; the mission and the city with
        // its country on top, then the objective and the memory), the time left in big bold figures at the top middle
        // where "<city>: real streets" was, the Window and Integrity bars beside the minimap (in its corner inside a tower,
        // where the minimap's hidden), and no controls line.
        static IEnumerator HudChecks(RepoCityGame game, PlayerController player, FieldInfo interiorField, string objective)
        {
            var runs = game.Runs;
            var s = runs.Session;
            var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            var mini = game.MiniMap;
            bool squadWas = runs.Squad.enabled;
            runs.Squad.enabled = false; // the Overwriters hold still meanwhile (cleared, their streets would go too)
            yield return 0.5f;
            string place = RunDirector.PlaceName(game.Real.Manifest);
            var box = hud.RunBoxRect;
            var lines = hud.RunText.Split('\n');
            var color = hud.RunBoxColor;
            Check(box.width > 0f && box.xMin < Screen.width * 0.05f && box.yMax > Screen.height * 0.9f && color.b > color.r + 0.05f && color.b > color.g &&
                  lines.Length >= 3 && lines[0].StartsWith($"MISSION {s.Mission?.number}") && lines[0].Contains(place) && place.Contains(",") &&
                  lines[1].Contains(objective) && lines[2].StartsWith($"Memory {s.Memory.Used}/{s.Memory.Capacity}"),
                  $"the run box at the top left, in its own blue: \"{lines[0]}\" over \"{(lines.Length > 1 ? lines[1] : "")}\" and \"{(lines.Length > 2 ? lines[2] : "")}\"");
            float shown = ParseClock(hud.ClockText);
            var clock = hud.ClockRect;
            Check(hud.ClockShown && hud.ClockBold && hud.ClockFontSize >= 60 && Mathf.Abs(shown - s.Remaining) <= 1.5f &&
                  Mathf.Abs(clock.center.x - Screen.width * 0.5f) < Screen.width * 0.03f && clock.yMin > Screen.height * 0.72f &&
                  hud.TitleText.Length == 0 && !hud.AllText.Contains("real streets"),
                  $"the time left to extract, {hud.ClockText}, in big bold figures at the top middle, where \"{game.Real.Manifest?.name}: real streets\" was (gone)");
            var bars = hud.BarsRect;
            var map = mini.ScreenRect;
            Check(hud.BarsShown && mini.Shown && bars.xMin >= map.xMax && bars.xMin - map.xMax < Screen.width * 0.03f && !bars.Overlaps(map) &&
                  bars.yMin < Screen.height * 0.3f && Mathf.Abs(hud.WindowFill - s.Remaining / s.Length) < 0.02f &&
                  Mathf.Abs(hud.IntegrityFill - s.IntegrityExact / s.MaxIntegrity) < 0.02f &&
                  hud.BarsText.Contains(RunSession.StageNames[s.Stage]) && hud.BarsText.Contains($"INTEGRITY   {s.Integrity}"),
                  $"the Window and Integrity bars at the bottom left, beside the minimap: \"{hud.BarsText.Replace("\n", "\", \"")}\" " +
                  $"({hud.WindowFill:P0} of the window left, {hud.IntegrityFill:P0} Integrity)");
            Check(!hud.AllText.Contains("WASD") && !hud.AllText.Contains("Shift sprint"),
                  "no controls line along the bottom (the pause menu's Controls page has them)");
            GameViewShot("hud-run.png");
            yield return 0.4f;
            // Inside a tower the minimap's hidden: the bars slide into its corner; the clock stays, the tower's name under it.
            string repo = s.Contracts.Count > 0 ? s.Contracts[0].Def.repo : "";
            yield return EnterTower(game, player, interiorField, Array.FindIndex(game.city.City.repos, r => r.id == repo));
            yield return 0.8f;
            var inside = hud.BarsRect;
            Check(interiorField.GetValue(game) != null && !mini.Shown && hud.BarsShown && Mathf.Abs(hud.BarsX - GameHud.BarsInCorner) < 1f &&
                  inside.xMin < Screen.width * 0.03f && hud.ClockShown && hud.TitleText.Length > 0 && hud.TitleRect.yMin >= hud.ClockPlateRect.yMax - 2f,
                  $"inside {repo}'s tower the minimap's hidden and the bars slide into its corner; the clock stays, under \"{hud.TitleText}\" at the top");
            GameViewShot("hud-inside.png");
            yield return 0.4f;
            yield return LeaveTower(game, player, interiorField);
            yield return 0.8f;
            Check(interiorField.GetValue(game) == null && mini.Shown && Mathf.Abs(hud.BarsX - GameHud.BarsBesideMap) < 1f,
                  "back out on the street, they slide back beside the minimap");
            runs.Squad.enabled = squadWas;
        }

        static float ParseClock(string text)
        {
            var parts = (text ?? "").Split(':');
            return parts.Length == 2 && int.TryParse(parts[0], out int m) && int.TryParse(parts[1], out int sec) ? m * 60 + sec : -1f;
        }

        // The kiosks (Nov 24 second batch): four around a lit circle in the middle of Repo City in place of the plaza's
        // terminals and the STREAKFALL cabinet, their counters facing it, each in its colours; a keeper in each (a code
        // character in a colour of their own) at work inside, who comes to the counter for Repo Man. Solid outside,
        // hollow inside; E at a counter is its kiosk's.
        static IEnumerator KioskChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var kiosks = new[] { runs.DispatchKiosk, runs.ArchiveKiosk, runs.UpgradeKiosk, runs.ArcadeKiosk };
            bool ring = Array.TrueForAll(kiosks, k => k != null);
            var hues = new List<float>();
            var names = new List<string>();
            if (ring)
                foreach (var k in kiosks)
                {
                    var off = k.transform.position - RunDirector.RingCenter;
                    off.y = 0f;
                    ring &= Mathf.Abs(off.magnitude - RunDirector.RingRadius) < 0.1f && Vector3.Dot(k.Facing, -off.normalized) > 0.99f && k.Open;
                    Color.RGBToHSV(k.Edge, out float h, out _, out _);
                    hues.Add(h);
                    names.Add(k.Title);
                }
            bool apart = hues.Count == 4;
            for (int i = 0; i < hues.Count; i++)
                for (int j = i + 1; j < hues.Count; j++)
                    apart &= Mathf.Min(Mathf.Abs(hues[i] - hues[j]), 1f - Mathf.Abs(hues[i] - hues[j])) > 0.06f;
            Check(ring && apart, $"four kiosks around the circle in the middle of Repo City, their counters facing it: {string.Join(", ", names)}, " +
                                 $"each in its own colour (hues {string.Join(", ", hues.ConvertAll(h => h.ToString("0.00")))}), all open now");

            // The keepers: one inside each, in a colour that's theirs (not Repo Man's or Contribution Man's, nor each other's).
            var keepers = new List<KioskKeeper>();
            foreach (var k in kiosks) if (k != null && k.Keeper != null) keepers.Add(k.Keeper);
            bool inside = keepers.Count == 4, colours = keepers.Count == 4;
            var seen = new List<Color> { game.repoManColor, game.contributionManColor };
            foreach (var keeper in keepers)
            {
                var local = keeper.transform.localPosition;
                inside &= keeper.gameObject.activeInHierarchy && keeper.Character != null && Mathf.Abs(local.x) < Kiosk.Width * 0.5f && Mathf.Abs(local.z) < Kiosk.Depth * 0.5f;
                var c = keeper.Character != null && keeper.Character.Body != null ? keeper.Character.Body.sharedMaterial.GetColor("_Color") : Color.black;
                foreach (var other in seen) colours &= Mathf.Abs(c.r - other.r) + Mathf.Abs(c.g - other.g) + Mathf.Abs(c.b - other.b) > 0.5f;
                seen.Add(c);
            }
            Check(inside && colours, $"a keeper in each: {string.Join(", ", keepers.ConvertAll(k => $"{k.Name}, {k.Role}"))}, each in a colour of their own");

            // At work: with Repo Man away, they go between the shelves, the screen and the desk.
            player.Teleport(game.PlazaSpawn + Vector3.up * 0.1f, Quaternion.identity);
            var visits = keepers.ConvertAll(k => k.Visits);
            for (int i = 0; i < 60; i++)
            {
                bool all = true;
                for (int k = 0; k < keepers.Count; k++) all &= keepers[k].Visits >= visits[k] + 2;
                if (all) break;
                yield return 0.25f;
            }
            var moved = new List<string>();
            for (int k = 0; k < keepers.Count; k++) moved.Add($"{keepers[k].Name} {keepers[k].Visits - visits[k]}");
            Check(keepers.TrueForAll(k => k.Visits >= visits[keepers.IndexOf(k)] + 2 && !k.Attending),
                  $"with Repo Man away they go about their kiosks' work (places worked at in 15 s: {string.Join(", ", moved)})");
            {
                var cam = Camera.main;
                var rig = cam.GetComponent<ThirdPersonCamera>();
                if (rig != null) rig.enabled = false;
                cam.transform.position = RunDirector.RingCenter + new Vector3(0f, 7.5f, -19f);
                cam.transform.LookAt(RunDirector.RingCenter + Vector3.up * 1.5f);
                yield return 0.3f;
                Shot("kiosks.png");
                if (rig != null) rig.enabled = true;
            }

            // Repo Man walks up to Dispatch: Vela comes to the counter and faces him; E there is Dispatch's.
            var dispatch = runs.DispatchKiosk;
            var vela = dispatch.Keeper;
            player.Teleport(dispatch.Spot + Vector3.up * 0.1f, Quaternion.LookRotation(-dispatch.Facing));
            if (player.cameraRig != null) player.cameraRig.SnapBehind();
            for (int i = 0; i < 60 && !(vela.Attending && vela.Station == 0 && vela.Arrived); i++) yield return 0.1f;
            yield return 0.8f;
            var toHim = player.transform.position - vela.transform.position;
            toHim.y = 0f;
            float facing = Vector3.Angle(vela.transform.forward, toHim);
            string prompt = Prompt(player);
            Check(vela.Attending && vela.Station == 0 && vela.Arrived && facing < 30f && prompt.StartsWith("E  Dispatch"),
                  $"at Dispatch's counter {vela.Name} comes over and faces him ({facing:0} degrees off); the prompt reads \"{prompt}\"");
            GameViewShot("kiosk-dispatch.png");
            yield return 0.4f;

            // Solid: walking into the counter, he stays outside it.
            player.TestDriving = true;
            player.TestMove = new Vector2(0f, 1f);
            yield return 1.8f;
            player.TestMove = Vector2.zero;
            player.TestDriving = false;
            var local2 = dispatch.transform.InverseTransformPoint(player.transform.position);
            Check(local2.z > Kiosk.Depth * 0.5f - 0.05f, $"walking into the counter he stays outside it ({local2.z - Kiosk.Depth * 0.5f:0.00} m out from its front)");

            // Away again: back to work.
            player.Teleport(game.PlazaSpawn + Vector3.up * 0.1f, Quaternion.identity);
            for (int i = 0; i < 30 && vela.Attending; i++) yield return 0.1f;
            Check(!vela.Attending, $"when he walks off, {vela.Name} goes back to work");
        }

        // The Archive's counter (Nov 24 second batch, item 4), after mission 4 filed report pages 1 to 3, unread: five
        // things on it in place of tabs, Folio's words in a bubble, the Assessment a book up close, the Ledger a page.
        static IEnumerator ArchiveChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var store = runs.Store;
            // The Archive's kiosk, beside Dispatch: mission 4 filed report pages 1 to 3, unread. Its counter (Nov 24 second
            // batch): five things on it in place of tabs, Folio's words in a bubble, the Assessment a book up close.
            Check(runs.ArchiveShown && ArchiveBook.Has(store.Data, "doc.35014.p1") && ArchiveBook.Has(store.Data, "doc.35014.p3") &&
                  ArchiveBook.Unread(store.Data) == 3,
                  "the Archive's kiosk is open beside Dispatch, with report pages 1 to 3 from mission 4, unread");
            player.Teleport(runs.ArchiveSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.ArchiveKiosk.Facing));
            yield return 0.5f;
            Check(Prompt(player) == "E  Archive: 3 new", $"at the Archive's counter the prompt reads \"{Prompt(player)}\"");
            // His line about the Archive still playing as he comes to the counter (as on a first visit): Folio waits for him.
            var commA = CommBox.Instance;
            int overlapBefore = CommBox.OverlapFrames;
            commA.Silence();
            for (int i = 0; i < 20 && commA.IsOpen; i++) yield return 0.1f;
            commA.Say("ctx.archive", StoryLines.Get("ctx.archive"), 4f, 0f, CommBox.Kind.Event);
            for (int i = 0; i < 30 && !commA.VoicePlaying; i++) yield return 0.1f;
            player.Current?.run?.Invoke();
            yield return 1.2f;
            bool sheWaited = commA.VoicePlaying && runs.KeeperWaiting != null && !runs.ArchiveKiosk.Keeper.Speaking && runs.KeeperSaid.Length == 0;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
            yield return 0.4f;
            Check(sheWaited && runs.ArchiveKiosk.Keeper.Speaking && runs.KeeperSaid.Length > 0 && CommBox.OverlapFrames == overlapBefore,
                  $"his Archive line still playing as he comes to the counter, Folio waits for him, then greets him: never two voices at once " +
                  $"(waited {sheWaited}, overlapping frames {CommBox.OverlapFrames - overlapBefore})");
            var hudA = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            var items = runs.ArchiveItems;
            Check(runs.ArchiveOpen && runs.CounterOpen && runs.CounterPicked == "report" && items != null && items.Count == 5 &&
                  items[ArchiveBook.Report].TagText.Contains("3 new") && runs.KeeperSaid.Length > 0 && string.IsNullOrEmpty(runs.ScreenText) &&
                  !player.character.Body.enabled,
                  $"E at the counter: his view goes to it, with five things on it ({string.Join(", ", new List<CounterItem>(items ?? new List<CounterItem>()).ConvertAll(i => i.TagText))}), " +
                  $"the Assessment picked out; Folio says \"{runs.KeeperSaid}\" in her bubble, and nothing's on a screen panel");
            GameViewShot("archive-counter.png");
            {
                // Her voice (Willow's, the user's pick): every one of her lines recorded, and her greeting playing now.
                var hers = new List<string>();
                foreach (var id in StoryLines.Ids) if (StoryLines.IsKeepers(id) == "Folio") hers.Add(id);
                var silent = hers.FindAll(id => !VoiceLines.Has(id));
                Check(hers.Count >= 14 && silent.Count == 0 && runs.ArchiveKiosk.Keeper.Speaking,
                      $"Folio speaks in her own voice: all {hers.Count} of her lines are recorded{(silent.Count > 0 ? $" (not: {string.Join(", ", silent)})" : "")}, " +
                      "and her greeting is playing");
            }
            yield return 0.4f;
            runs.CounterPress("open");
            yield return 1.2f;
            var book = runs.ArchiveBookOpen;
            var blur = Camera.main.GetComponent<FocusBlur>();
            Check(runs.CounterFocus == "report" && book != null && book.gameObject.activeInHierarchy && book.LeftText.Contains(StoryLines.Get("doc.35014.p1")) &&
                  book.RightText.Contains(StoryLines.Get("doc.35014.p2")) && ArchiveBook.Unread(store.Data) == 1 && blur != null && blur.Amount > 0.5f &&
                  runs.KeeperSaid == StoryLines.Get("folio.report"),
                  "E takes the Assessment up close: it opens as a book at pages 1 and 2 (read now), what's around it blurs, and Folio says what it is");
            Check(runs.BubbleInView(out var bubbleBook), $"Folio's bubble is wholly on screen beside the book, clear of it ({bubbleBook})");
            GameViewShot("archive-book.png");
            yield return 0.4f;
            runs.CounterPress("right");
            yield return 1.0f;
            Check(book.LeftPage == 2 && book.LeftText.Contains(StoryLines.Get("doc.35014.p3")) && book.RightText.Contains(StoryLines.Get("archive.page.missing")) &&
                  ArchiveBook.Unread(store.Data) == 0,
                  "D turns the page: 3 and 4 (4 not recovered yet), and every page found is read");
            // The Relay: its receiver's sheet lists the packets caught, each opening as a note; or it says there are none.
            runs.ArchiveShow(ArchiveBook.Relay);
            yield return 1.4f;
            var relay = ArchiveBook.In(store.Data, ArchiveBook.Relay);
            bool relayShown;
            if (relay.Count > 0)
            {
                runs.CounterPress("open");
                yield return 0.6f;
                relayShown = runs.ArchiveSheet.Shown && runs.ArchiveSheet.TitleText == ArchiveBook.Title(relay[0].id) && relay[0].read;
            }
            else relayShown = runs.ArchiveSheet.Shown && runs.ArchiveSheet.BodyText == StoryLines.Get("archive.empty.relay");
            Check(runs.CounterFocus == "relay" && relayShown && runs.KeeperSaid == StoryLines.Get("folio.relay"),
                  relay.Count > 0 ? $"the Relay's receiver lists {relay.Count} packets; E opens the first as a note, read now"
                                  : "the Relay's receiver, up close: nothing caught yet, and it says so; Folio says what it's for");
            Check(runs.BubbleInView(out var bubbleRelay), $"Folio's bubble is wholly on screen beside the sheet, clear of it ({bubbleRelay})");
            GameViewShot("archive-relay.png");
            yield return 0.4f;
            runs.ArchiveShow(4);
            yield return 1.6f;
            var sheet = runs.ArchiveSheet;
            Check(runs.CounterFocus == "ledger" && sheet != null && sheet.Shown && sheet.BodyText.Contains("docs(new-york-city): recover 3 report pages") && blur.Amount > 0.5f,
                  "the Ledger, up close: a page listing the last runs, mission 4's commit among them");
            Check(runs.BubbleInView(out var bubbleLedger), $"Folio's bubble is wholly on screen beside the Ledger, clear of it ({bubbleLedger})");
            GameViewShot("archive-ledger.png");
            yield return 0.4f;
            runs.ArchiveClose();
            for (int i = 0; i < 20 && (runs.ArchiveOpen || player.Frozen); i++) yield return 0.25f;
            yield return 0.6f;
            Check(!runs.ArchiveOpen && !runs.CounterOpen && !player.Frozen && blur.Amount < 0.05f && player.character.Body.enabled,
                  "Esc puts it back and leaves the counter: his own view again, the blur gone");
        }

        // What a run could leave in the save, for Return to Repo City's check that it leaves none of it.
        static string SaveState(SaveData d) =>
            $"score {d.score}, extractions {d.extractions}, banked [{string.Join(",", d.banked)}], " +
            $"archive [{string.Join(",", d.archive.ConvertAll(e => e.id + (e.read ? "*" : "")))}], masts [{string.Join(",", d.silenced)}], " +
            $"leads [{string.Join(",", d.leads)}], sides [{string.Join(",", d.sidesDone)}], no-hint {d.noHintSolves}, " +
            $"last try #{(d.history.Count > 0 ? d.history[d.history.Count - 1].runId : 0)}, missions [{string.Join(",", d.missionsDone)}], " +
            $"unlocked [{string.Join(",", d.unlocked)}], tracked '{d.tracked}'";

        // Return to Repo City, from the pause menu during mission 2 (Dispatch is open on it). The first time with a
        // loadout, a repair carried and the kinds of things a run writes to the save on its way; the second at once.
        static IEnumerator ReturnToCityChecks(RepoCityGame game, PlayerController player, FieldInfo interiorField, MissionDef m)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            var d = store.Data;
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            // A Patch Module in the stash for the loadout (taken out again at the end: later checks count the stash).
            d.banked[(int)ItemKind.PatchModule]++;
            store.Save();
            string before = SaveState(d);
            runs.DispatchLoadout(1, 0);
            yield return 0.3f;
            runs.DispatchStory();
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            int runId = session.RunId;
            bool loadout = session.Loadout.Count == 1 && d.banked[(int)ItemKind.PatchModule] == 0;
            yield return FixFirstContract(game, player, interiorField);
            yield return 0.5f;
            // What a run can write to the save on its way: a mast silenced, an Archive entry, a lead, a side mission, a no-hint solve.
            d.silenced.Add("test:mast");
            d.archive.Add(new ArchiveEntry { id = "test.entry", when = "now" });
            d.leads.Add("test.lead");
            d.sidesDone.Add("test.side");
            d.noHintSolves++;
            store.Save();
            int carried = session.Memory.Count;
            bool open = session.ExtractionOpen;
            int toasts = hud != null ? hud.Toasts.Count : 0;

            game.SetPaused(true);
            yield return 0.3f;
            Check(menu != null && menu.ReturnShown && loadout && carried >= 2 && open,
                  $"mid-mission (a Patch Module from the stash and a repair carried, {carried} things, the uplink open), Pause offers Return to Repo City");
            menu.ReturnPressed();
            yield return 0.3f;
            string ask = menu.ReturnConfirmText;
            Check(menu.ReturnConfirmOpen && ask.Contains("RETURN TO REPO CITY?") && ask.Contains("Nothing from this mission is kept") &&
                  ask.Contains("mission stays open in Dispatch") && session.ClockRunning,
                  "it asks first: \"Nothing from this mission is kept\", the loadout goes back to the stash and the mission stays open in Dispatch");
            GameViewShot("pause-return.png");
            yield return 0.4f; // (the shot is taken at the frame's end)
            menu.AnswerReturn(false);
            yield return 0.3f;
            Check(menu.IsOpen && !menu.ReturnConfirmOpen && menu.ReturnShown && session.ClockRunning && session.RunId == runId,
                  "Keep going: back to the pause menu, the run as it was");
            menu.ReturnPressed();
            yield return 0.2f;
            float t0 = Time.realtimeSinceStartup;
            menu.AnswerReturn(true);
            for (int i = 0; i < 100 && (session.State != RunState.Hub || game.InRealCity || player.Frozen); i++) yield return 0.05f;
            float took = Time.realtimeSinceStartup - t0;
            yield return WaitReport(runs);
            yield return 0.3f;
            string after = SaveState(d);
            string line1 = d.lastReturn;
            var page = runs.Logbook.Count > 0 ? runs.Logbook[runs.Logbook.Count - 1] : null;
            bool toast = hud != null && hud.Toasts.Count > toasts && hud.Toasts.FindIndex(toasts, t => t.StartsWith("BACK IN REPO CITY")) >= 0 &&
                         hud.Toasts.FindIndex(toasts, t => t.Contains("WORKING TREE")) < 0;
            Check(session.State == RunState.Hub && !game.InRealCity && !menu.IsOpen && !game.Paused && took < 4f && session.End == RunEnd.Withdrawn &&
                  after == before && store.Settled(runId) && d.activeRunId == 0 && MissionBook.Next(d) == m && toast,
                  $"Return to Repo City: home in {took:0.0} s, and the save is as it was before the run ({after}): the Patch Module back in the stash, " +
                  "the repair and the run's writes undone, no try recorded, mission 2 still next");
            Check(Array.IndexOf(RunDirector.ReturnLines, line1) >= 0 && EndSaid(runs, line1) && !EndSaid(runs, "end.abandoned") &&
                  runs.ReportText.StartsWith("BACK IN REPO CITY") && !runs.ReportText.Contains("WORKING TREE") && runs.ReportText.Contains("Left behind") &&
                  runs.ReportText.Contains("loadout went back") && runs.ReportText.Contains("Mission 2 (Root access) is still open") &&
                  page != null && page.report == runs.ReportText,
                  $"it isn't a loss: no loss report; he says \"{StoryLines.Get(line1)}\" ({line1}), and the Logbook's page says what was left behind");
            yield return 1.5f;
            GameViewShot("return-home.png");
            yield return 0.4f;

            // Dispatch's last try is still the real one, and a second return gets another of his lines.
            yield return OpenDispatch(game, player);
            Check(runs.ScreenText.Contains("MISSION 2: ROOT ACCESS") && runs.ScreenText.Contains("Last try: the window closed"),
                  "Dispatch still shows mission 2's last real try (the window closed): coming home isn't one");
            runs.DispatchStory();
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            int run2 = session.RunId;
            game.SetPaused(true);
            yield return 0.2f;
            menu.ReturnPressed();
            yield return 0.2f;
            menu.AnswerReturn(true);
            for (int i = 0; i < 100 && (session.State != RunState.Hub || game.InRealCity || player.Frozen); i++) yield return 0.05f;
            for (int i = 0; i < 80 && runs.ReportRun != run2; i++) yield return 0.25f;
            yield return 0.3f;
            string line2 = d.lastReturn;
            Check(session.State == RunState.Hub && runs.ReportRun == run2 && Array.IndexOf(RunDirector.ReturnLines, line2) >= 0 && line2 != line1 &&
                  EndSaid(runs, line2) && SaveState(d) == before,
                  $"the second time he says another of his five: \"{StoryLines.Get(line2)}\" ({line2}), and the save is still as it was");
            game.SetPaused(true);
            yield return 0.3f;
            Check(menu.IsOpen && !menu.ReturnShown, "in Repo City, Pause has no Return to Repo City");
            game.SetPaused(false);
            yield return 0.2f;
            d.banked[(int)ItemKind.PatchModule]--;
            store.Save();
            runs.Squad.enabled = true;
        }

        static IEnumerator MissionChain(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            Check(MissionBook.All.Count >= 7 && MissionBook.Next(store.Data)?.id == "m2" && MissionBook.Unlocked(store.Data, "contracts") &&
                  MissionBook.Unlocked(store.Data, "travel") && !runs.UpgradeShown,
                  "the story so far: mission 1 done (Contracts and Travel open), mission 2 next, no Upgrade terminal yet");

            // Travel: free roam from Dispatch, and home through a tower's table.
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Travel);
            yield return 1.4f;
            Check(runs.Tab == DispatchTab.Travel && runs.ScreenText.Contains("Free roam") && runs.ScreenText.Contains("Sydney") && runs.ScreenText.Contains("Dubai"),
                  "Dispatch's Travel tab lists every city for free roam");
            GameViewShot("dispatch-travel.png");
            yield return 0.4f;
            int runBefore = session.RunId;
            runs.DispatchTravel("sydney");
            for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(game.InRealCity && game.Real.Manifest?.slug == "sydney" && !session.InRun && session.RunId == runBefore &&
                  game.RunHudText.StartsWith($"FREE ROAM   {RunDirector.PlaceName(game.Real.Manifest)}") && game.RunHudText.Contains(StoryLines.Get("free.hud")) &&
                  game.RunHudText.Contains("Noise 3"),
                  $"Travel shifts him to {game.Real.Manifest?.name} in free roam: no run, no clock; the panel reads \"{game.RunHudText}\"");
            yield return 0.3f;
            Check(game.MiniMap.Shown && game.MiniMap.ArrowShown && game.MiniMap.Draws > 0,
                  $"in {game.Real.Manifest?.name} the minimap shows its streets, {game.MiniMap.Marks} marks on it (its towers and landmarks nearby)");
            int home = game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1;
            game.StartCoroutine(game.ShiftFromRepo(null, home));
            for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(!game.InRealCity && !session.InRun && session.RunId == runBefore, "and a tower's table brings him home, nothing lost");

            // Mission 2, Root access: two Overwriters on patrol, whatever the stage.
            var m2 = MissionBook.Get("m2");
            yield return OpenDispatch(game, player);
            Check(runs.Tab == DispatchTab.Story && runs.ScreenText.Contains("MISSION 2: ROOT ACCESS") && runs.ScreenText.Contains("Palo Alto") &&
                  runs.ScreenText.Contains("2 Overwriters on patrol") && runs.DispatchTalk == null,
                  "the Story tab offers mission 2, Root access, in Palo Alto: two Overwriters on patrol (his brief waits for the landing)");
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.5f;
            {
                var m2Hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
                var m2Page = runs.LogNow;
                Check(runs.Said.Contains("m2.start") && runs.Said.Contains("m2.start.2") && CommSaid(runs, "m2.start") && !runs.Said.Contains("m2.brief.1") &&
                      m2Page != null && m2Page.kind == "mission" && m2Page.title == "Mission 2: Root access" && m2Page.brief.Contains(StoryLines.Get("m2.brief.1")) &&
                      m2Page.brief.Contains("Repairs are uncommitted") && m2Hud != null &&
                      m2Hud.Toasts.Exists(t => t.StartsWith("MISSION 2: ROOT ACCESS") && t.Contains("Brief in Logbook") && !t.Contains("\n")),
                      $"landing in Palo Alto he gives the short brief in his comm box (\"{StoryLines.Get("m2.start")}\", then a tip), one line at the top right " +
                      "names the mission, and the Logbook's new page has the whole brief (his four lines and the arrival)");
            }
            int atStart = runs.Squad.Agents.Count;
            session.SetRemaining(session.Length * (1f - 12f / 18f) - 1f); // Critical overwrite: a contract run would have 4
            yield return 1.0f;
            string fix2 = session.Contracts.Count > 0 ? StoryLines.Get("m2.obj.1", ("repo", session.Contracts[0].Def.repo)) : "(no contract)";
            Check(session.Mission == m2 && session.Length == 720f && session.Contracts.Count == 1 && runs.Squad.FixedCount == 2 && atStart == 2 &&
                  runs.Squad.Agents.Count == 2 && session.Stage == 2 && game.RunHudText.StartsWith("MISSION 2") && game.RunHudText.Contains(fix2),
                  $"mission 2 deploys to {session.City}: 12:00, 1 contract, and 2 Overwriters on patrol, still 2 in Critical overwrite; the panel reads \"{LineWith(game.RunHudText, "Fix")}\"");
            GameViewShot("m2-run.png");
            yield return 0.4f;
            yield return HudChecks(game, player, interiorField, fix2);
            // A failed try (out of time): the mission stays open, and the Story tab says how it went.
            runs.Squad.Clear();
            session.SetRemaining(1f);
            yield return WaitReport(runs);
            Check(session.End == RunEnd.OutOfTime && runs.ReportText.Contains("Mission 2 (Root access) is still open") && EndSaid(runs, "end.time") &&
                  !store.Data.missionsDone.Contains("m2") && MissionBook.Next(store.Data) == m2,
                  "out of time, mission 2 fails: the loss report (in the Logbook) says it's still open, he says the window closed, and it's still next in the save");
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            yield return OpenDispatch(game, player);
            Check(runs.ScreenText.Contains("MISSION 2: ROOT ACCESS") && runs.ScreenText.Contains("Last try: the window closed"),
                  "Dispatch offers it again, with how the last try ended");
            GameViewShot("dispatch-retry.png");
            yield return 0.4f;
            // Return to Repo City (the pause menu, mid-run): home at once, nothing kept, and not a try; twice, for two of
            // his five lines.
            yield return ReturnToCityChecks(game, player, interiorField, m2);
            yield return OpenDispatch(game, player);
            runs.DispatchStory();
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false; // the retry's repair and push, on their own
            yield return FixFirstContract(game, player, interiorField);
            Check(session.ExtractionOpen && session.ContractsDone == 1 && runs.Exits.Count == 1, "the retry: the crack is fixed and the uplink opens");
            if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
            runs.Squad.enabled = true;
            // Nov 24 playtest: "you've banked enough" only when the score covers a patch (the test's runs bank little): otherwise
            // that the terminal's open, takes score, and another extraction or so gets there.
            int spendAfter2 = Upgrades.Spendable(store.Data), cheapest = Upgrades.Cheapest(store.Data);
            string upgradeLine = spendAfter2 >= cheapest ? "upgrade.intro" : "upgrade.intro.short";
            Check(session.End == RunEnd.Extracted && !runs.ScreenOpen && runs.ReportText.Contains("MISSION 2 COMPLETE: Root access") && EndSaid(runs, "m2.debrief") &&
                  runs.ReportText.Contains("the Upgrade kiosk") && EndSaid(runs, upgradeLine) &&
                  !EndSaid(runs, upgradeLine == "upgrade.intro" ? "upgrade.intro.short" : "upgrade.intro") &&
                  store.Data.missionsDone.Contains("m2") && runs.UpgradeShown && MissionBook.Next(store.Data)?.id == "m3",
                  $"extracted, mission 2 is done: no report screen; the report goes into the Logbook, and his end brief is the debrief and the Upgrade " +
                  $"terminal, now on the plaza: with {spendAfter2} to spend and the cheapest upgrade at {cheapest}, \"{StoryLines.Get(upgradeLine)}\"");
            GameViewShot("m2-commit.png");
            yield return 0.4f;
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // The Upgrade terminal: banked score buys upgrades; they're saved, and the next mission brings them.
            bool affordBefore = runs.AffordLineDue;
            store.Data.score += 1000; // the test's runs bank little: enough to buy two
            store.Save();
            // Once the score first covers a patch, the next end brief says so (once ever, and not after something's bought).
            Check(upgradeLine == "upgrade.intro" ? !affordBefore && !runs.AffordLineDue : !affordBefore && runs.AffordLineDue,
                  $"\"{StoryLines.Get("upgrade.afford")}\" waits until the banked score first covers the cheapest upgrade (due before: {affordBefore}, after: {runs.AffordLineDue})");
            yield return UpgradeChecks(game, player);

            // Mission 3, Merge conflict: the crack is a Lights Out console, and a bad merge is loud.
            yield return OpenDispatch(game, player);
            Check(runs.ScreenText.Contains("MISSION 3: MERGE CONFLICT") && runs.ScreenText.Contains("a merge console at the crack"),
                  "the Story tab offers mission 3, Merge conflict, with a merge console at the crack");
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.0f;
            Check(session.Mission?.id == "m3" && session.Memory.Capacity == 12 && session.Integrity == 120 && session.Contracts.Count == 1 &&
                  runs.Squad.Graph != null && runs.Squad.FixedCount == 0,
                  $"mission 3 deploys to {session.City} with the upgrades: memory {session.Memory.Capacity}, Integrity {session.Integrity}; Overwriters by stage");
            string crackRepo = session.Contracts.Count > 0 ? session.Contracts[0].Def.repo : "";
            int crackIndex = Array.FindIndex(game.city.City.repos, r => r.id == crackRepo);
            yield return EnterTower(game, player, interiorField, crackIndex);
            var inside = interiorField.GetValue(game) as Interior;
            var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
            if (crack == null) { Check(false, $"inside {crackRepo}, the crack to resolve"); yield break; }
            player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            // The hint's solver, on its own: the fewest presses to a clean merge (all on or all off) from any board.
            var solverCounts = new List<int>();
            bool allSolve = true;
            for (int i = 0; i < LightsOutBoard.Layouts.Length; i++)
            {
                var lb = new LightsOutBoard(i);
                var lpath = lb.Shortest();
                if (lpath != null) foreach (var lp in lpath) lb.Press(lp.x, lp.y);
                allSolve &= lpath != null && lb.Solved && lpath.Count <= LightsOutBoard.Layouts[i].Length;
                solverCounts.Add(lpath?.Count ?? -1);
            }
            var playtestBoard = LightsOutBoard.FromRows("11000 11110 11111 11101 11011");
            var playtestPath = playtestBoard.Shortest(out bool playtestToOn);
            if (playtestPath != null) foreach (var lp in playtestPath) playtestBoard.Press(lp.x, lp.y);
            Check(allSolve && playtestPath != null && playtestPath.Count == 8 && !playtestToOn && playtestBoard.Solved && playtestBoard.Lit == 0,
                  $"the hint's solver clears all 4 layouts (in {string.Join(", ", solverCounts)} presses) and the playtest's board " +
                  $"(11000 11110 11111 11101 11011) in {playtestPath?.Count} presses, to all off");

            player.Current?.run?.Invoke();
            yield return 0.5f;
            var m3console = runs.Console;
            Check(runs.PuzzleOpen && m3console.Board != null && !m3console.Board.Solved && runs.MenuOpen,
                  $"E at the crack opens the merge console: {m3console.Board?.Lit} of 25 lights on");
            yield return 0.6f;
            var commAt = CommBox.Instance;
            Check(m3console.HelperLine == "m3.help.rule" && m3console.HelperText.Contains(StoryLines.Get("m3.help.rule")) && commAt.LineId == "m3.help.rule" &&
                  commAt.CurrentMode == CommBox.Mode.Console && ThirdPersonCamera.PointerLent && UnityEngine.Cursor.lockState == CursorLockMode.None,
                  $"Contribution Man gives the rule in his comm box: \"{StoryLines.Get("m3.help.rule")}\"; the pointer is the console's (free, and the camera leaves it alone)");
            Check(!game.MiniMap.Shown && !m3console.ScreenRect.Overlaps(commAt.ScreenRect) && !m3console.ScreenRect.Overlaps(commAt.FaceRect),
                  $"the minimap hides under the console, and the comm box and his face stay clear of the board and its footer " +
                  $"(console {m3console.ScreenRect.yMin:0} px up, box top {commAt.ScreenRect.yMax:0})");
            GameViewShot("m3-console.png");
            yield return 0.4f;
            // The mouse and the preview: over a corner, an edge and the middle light, the outline marks exactly the
            // lights a press there flips, each in the color it'll turn; a click presses it, and Z takes it back quietly.
            var m3board = m3console.Board;
            int alarmsBefore = runs.Alarms;
            foreach (var spot in new[] { new Vector2Int(0, 0), new Vector2Int(4, 2), new Vector2Int(2, 2) })
            {
                m3console.TestHover(spot.x, spot.y);
                yield return null;
                yield return null;
                var outlined = new List<Vector2Int>();
                var lightsBefore = new bool[LightsOutBoard.Size * LightsOutBoard.Size];
                bool colorsRight = true;
                for (int y = 0; y < LightsOutBoard.Size; y++)
                    for (int x = 0; x < LightsOutBoard.Size; x++)
                    {
                        lightsBefore[y * LightsOutBoard.Size + x] = m3board[x, y];
                        if (!m3console.OutlineShown(x, y, out var outlineColor)) continue;
                        outlined.Add(new Vector2Int(x, y));
                        colorsRight &= outlineColor == (m3board[x, y] ? LightsOutConsole.WillOff : LightsOutConsole.WillOn);
                    }
                bool hovered = m3console.Cursor == spot && m3console.PointerOnBoard;
                if (spot.x == 0) GameViewShot("m3-console-preview.png");
                m3console.TestClick(spot.x, spot.y);
                yield return null;
                yield return null;
                var flipped = new List<Vector2Int>();
                for (int y = 0; y < LightsOutBoard.Size; y++)
                    for (int x = 0; x < LightsOutBoard.Size; x++)
                        if (m3board[x, y] != lightsBefore[y * LightsOutBoard.Size + x]) flipped.Add(new Vector2Int(x, y));
                bool same = outlined.Count == flipped.Count && outlined.TrueForAll(flipped.Contains);
                int movesAfterClick = m3board.Moves;
                m3console.TestUndo();
                yield return null;
                yield return null;
                bool restored = m3board.Moves == 0;
                for (int y = 0; y < LightsOutBoard.Size; y++)
                    for (int x = 0; x < LightsOutBoard.Size; x++)
                        restored &= m3board[x, y] == lightsBefore[y * LightsOutBoard.Size + x];
                string kind = spot.x == 2 ? "the middle light" : spot.y == 0 ? "a corner" : "an edge";
                Check(hovered && same && colorsRight && movesAfterClick == 1 && restored && m3console.Noises == 0 && runs.Alarms == alarmsBefore,
                      $"the mouse over {kind} ({spot.x}, {spot.y}) outlines the {outlined.Count} lights a press flips, each in the color it'll turn; " +
                      $"a click flips exactly those {flipped.Count}, and Z takes it back with no noise");
            }
            m3console.TestClick(1, 3);
            yield return null;
            yield return null;
            m3console.TestRightClick();
            yield return null;
            yield return null;
            Check(m3board.Moves == 0 && m3console.Undos == 4 && m3console.Noises == 0 && runs.Alarms == alarmsBefore && m3console.HasSaid("m3.help.undo") &&
                  m3console.HasSaid("m3.help.method"),
                  $"a right click takes a press back too (4 taken back: no noise, no Overwriters sent). Contribution Man: \"{StoryLines.Get("m3.help.undo")}\", " +
                  $"and after a few presses, the method: \"{StoryLines.Get("m3.help.method")}\"");
            // Going in circles (the same light, again and again): he offers the hint key.
            for (int i = 0; i < 12; i++)
            {
                m3console.TestPress(0, 4);
                yield return null;
                yield return null;
            }
            Check(m3console.HelperLine == "m3.help.stuck" && m3console.HelperText.Contains("Press H") && runs.Alarms == alarmsBefore,
                  $"12 presses that get no closer, and he offers the hint key: \"{StoryLines.Get("m3.help.stuck")}\"");
            // Starting over is a bad merge: the alarm, and the Overwriter on its beat heads for the tower's door.
            var walker = runs.Squad.Agents.Count > 0 ? runs.Squad.Agents[0] : null;
            runs.Console.TestReset();
            yield return 0.3f;
            Check(runs.Alarms == 1 && runs.Said.Contains("m3.puzzle.fail") && walker != null && walker.Current == Overwriter.State.Alerted,
                  $"starting over is a bad merge: \"{StoryLines.Get("m3.puzzle.fail")}\", and the Overwriter on patrol heads for the door ({walker?.Current})");
            runs.Console.TestQuit();
            yield return 0.5f;
            Check(!runs.PuzzleOpen && runs.Alarms == 2 && !crack.bug.Fixed && session.ContractsDone == 0 && !player.Frozen,
                  "walking away is another bad merge, and the crack stays open");
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            // A clean merge, following the hints: H marks one light of the shortest way from the board as it is, and
            // pressing it marks the next.
            player.Current?.run?.Invoke();
            yield return 0.5f;
            var board = runs.Console.Board;
            int shortest = board != null ? board.PressesLeft : -1;
            int alarmsNow = runs.Alarms;
            runs.Console.TestHint();
            yield return 0.3f;
            string hintStatus = runs.Console.Status;
            bool hintShown = runs.Console.Hint.HasValue && hintStatus == $"{shortest} press{(shortest == 1 ? "" : "es")} from a clean merge" &&
                             runs.Console.HelperLine == "m3.help.hint";
            GameViewShot("m3-console-hint.png");
            for (int i = 0; i < 30 && board != null && !board.Solved && runs.Console.Hint.HasValue; i++)
            {
                var h = runs.Console.Hint.Value;
                runs.Console.TestPress(h.x, h.y);
                yield return 0.2f;
            }
            for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.25f;
            Check(hintShown && board != null && board.Solved && board.Moves == shortest && runs.Alarms == alarmsNow && session.PuzzleBonus == 0,
                  $"H marks a light (\"{hintStatus}\", Contribution Man: \"{StoryLines.Get("m3.help.hint")}\"); pressing each light it marks " +
                  $"solves it in exactly the fewest presses ({board?.Moves} of {shortest}), with no noise, and with a hint, no no-hint bonus");
            Check(board != null && board.Solved && runs.Said.Contains("m3.puzzle.done") && crack.bug.Fixed && session.ContractsDone == 1 && session.ExtractionOpen &&
                  !ThirdPersonCamera.PointerLent,
                  $"a clean merge (all {(board != null && board.Lit == 0 ? "off" : "on")}): \"{StoryLines.Get("m3.puzzle.done")}\", the crack is fixed and the uplink opens; " +
                  "the console gives the pointer back");
            yield return LeaveTower(game, player, interiorField);
            if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
            runs.Squad.enabled = true;
            Check(session.End == RunEnd.Extracted && runs.ReportText.Contains("MISSION 3 COMPLETE: Merge conflict") && EndSaid(runs, "m3.debrief") &&
                  EndSaid(runs, "archive.intro") && runs.ReportText.Contains("the Archive kiosk") &&
                  store.Data.missionsDone.Contains("m3") && MissionBook.Unlocked(store.Data, "archive") && runs.ArchiveShown,
                  "mission 3 is done: its debrief, and the Archive terminal opens by the Dispatch desk");
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // Mission 4, Network incident: report pages, uplinks with conditions, and losing signal.
            yield return OpenDispatch(game, player);
            Check(runs.ScreenText.Contains("MISSION 4: NETWORK INCIDENT") && runs.ScreenText.Contains("losing signal"),
                  "the Story tab offers mission 4, Network incident: report pages, uplinks with conditions, losing signal");
            runs.DispatchStory();
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            runs.Field.enabled = false; // the pages, uplinks and signal on their own (no domes)
            yield return 0.5f;
            Check(session.Mission?.id == "m4" && session.Contracts.Count == 0 && runs.PagesPlaced == 3 && runs.PagesLeft == 3 && !session.ExtractionOpen &&
                  runs.Exits.Count == 0 && game.ActiveWaypoint != null && game.ActiveWaypoint.label.StartsWith("Report page") &&
                  game.RunHudText.Contains(StoryLines.Get("m4.obj.1", ("n", "0"))),
                  $"mission 4 deploys to {session.City}: no crack, 3 report pages on towers, no uplink until they're found; the panel reads \"{LineWith(game.RunHudText, "pages")}\"");
            runs.PageSpot(0, out var page0);
            player.Teleport(page0 + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  Recover report page 1 of 3"), $"at the first page's tower the prompt reads \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            yield return 0.4f;
            Check(session.PagesFound == 1 && session.Memory.CountOf(ItemKind.ArchiveData) == 1 && GameSounds.Last == "page" && runs.LastLine == "doc.35014.p1" &&
                  runs.LogNow != null && runs.LogNow.notes.Exists(n => n.Contains(StoryLines.Get("doc.35014.p1"))),
                  "E takes it: Archive Data into memory, a line at the top right, and the page's whole text in the Logbook");
            GameViewShot("m4-page.png");
            yield return 0.4f;
            runs.TakePage(1);
            runs.TakePage(2);
            yield return 0.4f;
            var far = runs.Exits.Count > 0 ? runs.Exits[0] : null;
            var last = runs.Exits.Count > 1 ? runs.Exits[1] : null;
            Check(session.PagesFound == 3 && session.ExtractionOpen && far != null && far.kind == ExitKind.Far && far.open && last != null &&
                  last.kind == ExitKind.LastChance && !last.open && game.ActiveWaypoint?.label == "Far uplink" && Flat(far.at - last.at) > 140f,
                  $"the third page opens the uplinks: the far one ({Flat(far != null ? far.at - player.transform.position : Vector3.zero):N0} m, open) and the last-chance one (shut until the Final window)");
            // Network degradation: the compass starts lying.
            session.SetRemaining(session.Length * (1f - 7f / 18f) - 1f);
            yield return 0.6f;
            Check(runs.SignalLevel == 1 && game.compass != null && game.compass.Jitter > 0f && !game.compass.Lost && runs.Said.Contains("m4.signal.1") &&
                  !game.Map.Dark && game.ShownWaypoint != null,
                  $"Network degradation: the compass jitters: \"{StoryLines.Get("m4.signal.1")}\"");
            // Critical overwrite: the far uplink closes, the map goes dark, the waypoint goes off.
            session.SetRemaining(session.Length * (1f - 12f / 18f) - 1f);
            yield return 0.6f;
            Check(runs.SignalLevel == 2 && game.Map.Dark && game.ShownWaypoint == null && game.ActiveWaypoint != null && runs.Said.Contains("m4.signal.2") &&
                  runs.Said.Contains("exit.far.closed") && far != null && !far.open && last != null && !last.open,
                  "Critical overwrite: the far uplink closes, the map goes dark and the waypoint goes off the compass and the map");
            yield return 0.2f;
            Check(game.MiniMap.Shown && game.MiniMap.Marks == 0 && !game.MiniMap.ArrowShown && game.MiniMap.WaypointAt == null,
                  "the minimap follows the dark map: only the streets, no marks, not even Repo Man's arrow");
            game.OpenMap();
            yield return 0.8f;
            Check(game.Map.IsOpen && game.Map.RepoMarks == 0, "the dark map shows streets and names only: no towers, no waypoint, no Repo Man");
            GameViewShot("m4-map-dark.png");
            yield return 0.4f;
            game.CloseMap();
            yield return 0.3f;
            if (far != null)
            {
                player.Teleport(far.at + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.4f;
                Check(runs.Prompt != null && runs.Prompt.StartsWith("This uplink is closed") && session.State == RunState.Active,
                      $"in the far uplink's ring the prompt reads \"{runs.Prompt}\"");
            }
            // The Final window: the compass is gone, the last-chance uplink opens, only its edge marker flickers.
            session.SetRemaining(session.Length * (1f - 16f / 18f) - 1f);
            yield return 0.6f;
            Check(runs.SignalLevel == 3 && game.compass.Lost && !game.compass.Shown && last != null && last.open && runs.Said.Contains("exit.last.open") &&
                  runs.Edges.Shown == 1,
                  $"the Final window: the compass is gone, the last-chance uplink opens (\"{StoryLines.Get("exit.last.open")}\"), and its edge marker is the only one");
            if (last != null) player.Teleport(last.at + new Vector3(RunDirector.Radius + 14f, 0.1f, 0f), Quaternion.identity);
            yield return 0.4f;
            GameViewShot("m4-final.png");
            yield return 0.4f;
            if (last != null) yield return ExtractAt(game, player, last, true);
            runs.Squad.enabled = true;
            runs.Field.enabled = true;
            Check(session.End == RunEnd.Extracted && session.LastRecord?.seconds > 0f && runs.ReportText.Contains("MISSION 4 COMPLETE: Network incident") &&
                  EndSaid(runs, "m4.debrief") && runs.ReportText.Contains("Archive Data") && store.Data.missionsDone.Contains("m4") &&
                  MissionBook.Next(store.Data)?.id == "m5" && runs.SignalLevel == 0 && !game.Map.Dark && !game.WaypointDown && game.compass.Jitter == 0f && !game.compass.Lost,
                  "a 30 s push at the last chance: mission 4 is done, the pages are banked, and home again the signal's back");
            GameViewShot("m4-commit.png");
            yield return 0.4f;
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            yield return OpenDispatch(game, player);
            Check(runs.Tab == DispatchTab.Story && runs.ScreenText.Contains("MISSION 5: DEPENDENCY LINK") && runs.ScreenText.Contains(StoryLines.Get("m5.new")),
                  "the Story tab now offers mission 5, Dependency link, with what's new in it");
            runs.DispatchClose();
            for (int i = 0; i < 12 && (runs.DispatchOpen || player.Frozen); i++) yield return 0.25f;
        }

        // Block 3's systems, after the story so far: the Archive terminal (mission 4's report pages, the run history),
        // Dispatch's loadout from the stash, the weight rule, a transmitter silenced in free roam (it wakes two Overwriters
        // and lowers the city's Noise), the link console and its key uplink, and domes that roll along the streets. The
        // missions that use weight, the link and rolling domes (5 to 7) wait for their story text, so this deploys test
        // missions with those settings.
        static IEnumerator BlockThree(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            var cities = game.Real.Index.cities;
            var toronto = Array.Find(cities, c => c.slug == "toronto");

            yield return ArchiveChecks(game, player);

            // The loadout: up to two stash items (banked Patch Modules here) go with a run, and a failed run loses them.
            int stashBefore = store.Data.banked[(int)ItemKind.PatchModule];
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Contracts);
            runs.DispatchLoadout(2, 0);
            yield return 1.4f;
            Check(stashBefore >= 2 && runs.ScreenText.Contains("Loadout: 2 Patch Modules"), $"Dispatch offers a loadout from the stash ({stashBefore} Patch Modules banked)");
            GameViewShot("dispatch-loadout.png");
            yield return 0.4f;
            runs.DispatchChoose("toronto");
            yield return WaitActive(session, player);
            yield return 0.5f;
            Check(session.Mission == null && runs.Said.Contains("run.start.contract") && CommSaid(runs, "run.start.contract") && runs.LogNow != null &&
                  runs.LogNow.kind == "contract" && runs.LogNow.brief.StartsWith("RUN STARTED"),
                  $"a contract run lands with his short brief (\"{StoryLines.Get("run.start.contract")}\"); its Logbook page has the run's whole brief");
            Check(session.Loadout.Count == 2 && store.Data.banked[(int)ItemKind.PatchModule] == stashBefore - 2 && session.Memory.CountOf(ItemKind.PatchModule) == 3,
                  $"the run takes 2 Patch Modules from the stash ({stashBefore} to {store.Data.banked[(int)ItemKind.PatchModule]}) on top of the one every mission brings: memory {session.Memory.Used}/{session.Memory.Capacity}");
            float quiet = runs.Squad.NoiseScale;
            runs.Squad.Clear();
            session.SetRemaining(1f);
            yield return WaitReport(runs);
            Check(session.End == RunEnd.OutOfTime && store.Data.banked[(int)ItemKind.PatchModule] == stashBefore - 2 && Mathf.Approximately(quiet, 1f) &&
                  EndSaid(runs, "end.time") && runs.ReportText.Contains("out of time") && runs.Logbook[runs.Logbook.Count - 1].report == runs.ReportText,
                  "out of time, the loadout is lost with everything else carried (Toronto's Noise is still 3: every Overwriter comes); he says the window closed, " +
                  "and the loss report is the run's Logbook page");
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // Weight: a mission that counts it. Over 6 units he's heavy: slower, and the board won't take him.
            var weighed = new MissionDef { id = "test.weight", number = 90, city = "toronto", title = "Weight test", length = 720f, contracts = 1, weight = true,
                                           brief = new string[0], objectives = new string[0], unlocks = new string[0], debrief = new string[0], puzzle = "", exits = "", transmitter = "" };
            game.StartCoroutine(game.Deploy(toronto, weighed));
            yield return WaitActive(session, player);
            session.Reward(Items.Of(ItemKind.CoreShard, "test:shard"));
            yield return 0.3f;
            bool lightWith4 = !session.Heavy && !player.Heavy;
            session.Reward(Items.Of(ItemKind.PatchModule, "test:patch"));
            yield return 0.3f;
            Check(session.WeightRule && lightWith4 && session.Memory.Used == 7 && session.Heavy && player.Heavy && game.RunHudText.Contains("HEAVY"),
                  $"with weight counting, a Core Shard (4) is fine, and a Patch Module on top ({session.Memory.Used} units) makes him heavy: the panel says so");
            session.SetRemaining(1f);
            yield return WaitReport(runs);
            Check(!player.Heavy, "home again, he's light");
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // A transmitter in free roam: holding E wakes two Overwriters; silenced, Toronto's Noise drops to 2.
            yield return OpenDispatch(game, player);
            runs.DispatchTravel("toronto");
            for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 0.6f;
            bool mast = runs.MastSpot(0, out var mastAt, out var mastName);
            Check(mast && runs.Noise == 3 && runs.LiveMasts == 1 && game.RunHudText.Contains("Noise 3"),
                  $"Toronto has a transmitter at {mastName}; the free-roam panel shows the city's Noise: 3");
            if (mast)
            {
                player.Teleport(mastAt + new Vector3(1.2f, 0.1f, 0f), Quaternion.identity);
                yield return 0.5f;
                Check(runs.Prompt != null && runs.Prompt.StartsWith("Hold E to silence the mast") && mastName == "Nathan Phillips Square",
                      $"Toronto's mast stands at Nathan Phillips Square; by it the prompt reads \"{runs.Prompt}\"");
                Shot("transmitter.png");
                runs.TestSilence = true;
                yield return 0.4f;
                var woke = new List<Overwriter>(runs.Squad.Agents);
                Check(runs.Squad.Incident && woke.Count == 2 && woke.TrueForAll(a => a.Current == Overwriter.State.Alerted) && !session.InRun,
                      "holding E wakes two Overwriters in free roam, both heading for the mast (no run, no clock)");
                foreach (var a in woke) runs.Squad.Remove(a); // the hold on its own (a touch would start it over)
                int silences = GameSounds.Count("silence");
                for (int i = 0; i < 60 && runs.LiveMasts > 0; i++) yield return 0.25f;
                runs.TestSilence = false;
                yield return 2f;
                Check(runs.LiveMasts == 0 && runs.Noise == 2 && store.Data.silenced.Contains($"toronto:{mastName}") && GameSounds.Count("silence") > silences &&
                      !runs.Squad.Incident && game.RunHudText.Contains("Noise 2"),
                      $"after {RunDirector.SilenceSeconds:0} s it goes silent for good: Toronto's Noise drops to 2, saved, and the woken ones are gone");
                Shot("transmitter-silenced.png");
                Check(ArchiveBook.Has(store.Data, "mem.1") && runs.Said.Contains("mem.1"), "the first mast silenced anywhere frees one of Contribution Man's memories into the Archive");
            }

            // Toronto's side content (Resources/Story/world.json): a page to read at the Royal Ontario Museum, rumor
            // packets riding the streets (topic r1 and the loose ones), and the ghost Lark's route.
            Check(runs.ReadingCount == 1 && runs.GhostHere && runs.GhostName == "Lark", $"Toronto has a reading spot and its ghost, {runs.GhostName}");
            if (runs.ReadingSpot(0, out var readAt, out int readPage))
            {
                player.Teleport(readAt + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.4f;
                Check(runs.Said.Contains("reading.hint") && runs.Prompt != null && runs.Prompt.StartsWith("Reading"), $"in its ring Contribution Man says to stand still; the prompt reads \"{runs.Prompt}\"");
                for (int i = 0; i < 24 && !ArchiveBook.Has(store.Data, $"doc.35014.p{readPage}"); i++) yield return 0.25f;
                Check(readPage == 4 && ArchiveBook.Has(store.Data, "doc.35014.p4") && runs.Said.Contains("reading.done"),
                      $"standing still for {RunDirector.ReadSeconds:0} s reads page {readPage} of Assessment 35-014 into the Archive");
                GameViewShot("reading.png");
            }
            for (int i = 0; i < 16 && runs.PacketCount == 0; i++) yield return 0.25f;
            Check(runs.PacketCount > 0, $"rumor packets ride Toronto's streets ({runs.PacketCount} near him)");
            if (runs.PacketSpot(0, out var packetAt, out var packetId))
            {
                player.Teleport(packetAt + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.2f;
                bool offered = Prompt(player).StartsWith("E  Catch the rumor packet");
                Shot("rumor-packet.png");
                runs.Catch(0);
                yield return 0.3f;
                Check(offered && ArchiveBook.Has(store.Data, packetId), $"E catches one ({packetId}): it's in the Archive's Relay");
            }
            int keysBefore = store.Data.banked[(int)ItemKind.DependencyKey];
            foreach (var id in new[] { "r1.p1", "r1.p2", "r1.p3" }) runs.CatchById(id);
            yield return 0.3f;
            Check(WorldBook.Caught(store.Data, "r1") == 3 && WorldBook.SideDone(store.Data, "s2") && store.Data.banked[(int)ItemKind.DependencyKey] == keysBefore + 1 &&
                  ArchiveBook.Tag(store.Data, "r1.p1") == "archive.tag.verified" && runs.Said.Contains("r1.verdict"),
                  "all three packets on \"the quiet building\": the Archive marks it verified, side mission s2 is done, and a Dependency Key goes to the stash");
            int patchesBefore = store.Data.banked[(int)ItemKind.PatchModule];
            if (runs.GhostSpot(out var ghostAt))
            {
                player.Teleport(ghostAt + new Vector3(1.5f, 0.1f, 0f), Quaternion.identity);
                yield return 0.4f;
                Check(Prompt(player) == "E  Listen to Lark", $"by the ghost the prompt reads \"{Prompt(player)}\"");
                Shot("ghost.png");
                player.Current?.run?.Invoke();
                yield return 1.2f;
                Check(runs.GhostStep == 0 && runs.Said.Contains("ghost.toronto.intro") && WorldBook.LeadOpen(store.Data, WorldBook.Side("s1")) &&
                      game.ActiveWaypoint != null && game.ActiveWaypoint.label.StartsWith("Lark") && game.RunHudText.Contains("Follow Lark"),
                      $"E: she says her last commit and goes on ahead; the waypoint and the panel follow her (\"{LineWith(game.RunHudText, "Follow")}\")");
                var steps = new List<int>();
                for (int stop = 0; stop < 3 && runs.GhostHere; stop++)
                {
                    int was = runs.GhostStep;
                    for (int i = 0; i < 12 && runs.GhostHere && runs.GhostStep == was; i++) { runs.GhostCatchUp(); yield return 0.3f; }
                    steps.Add(runs.GhostStep);
                    yield return 0.6f;
                }
                yield return 1.5f;
                bool filed = ArchiveBook.Has(store.Data, "ghost.toronto.memory"), sideDone = WorldBook.SideDone(store.Data, "s1");
                int patchesNow = store.Data.banked[(int)ItemKind.PatchModule];
                Check(!runs.GhostHere && filed && sideDone && patchesNow == patchesBefore + 1 && runs.Said.Contains("ghost.toronto.stop.3") &&
                      (runs.Said.Contains("s1.done") || runs.Said.Contains("ghost.end")) && runs.LogNow != null && runs.LogNow.notes.Exists(n => n.StartsWith("Lark's memory")),
                      "walking her three stops, her memory goes into the Archive's last commits, side mission s1 is done, and a Patch Module goes to the stash " +
                      $"(steps {string.Join(">", steps)}, still here {runs.GhostHere}, memory {filed}, s1 {sideDone}, patches {patchesBefore}>{patchesNow}, " +
                      $"lines {string.Join(" ", runs.Said.FindAll(x => x.StartsWith("ghost.")))})");
            }
            game.StartCoroutine(game.ShiftFromRepo(null, game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1));
            for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;

            // Dispatch's Leads tab: the open side missions, done ones marked; E travels to one and follows it.
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Leads);
            yield return 1.4f;
            Check(runs.Tab == DispatchTab.Leads && runs.ScreenText.Contains("The long way") && runs.ScreenText.Contains("Halftime") && runs.ScreenText.Contains("Lightship") &&
                  WorldBook.SideDone(store.Data, "s1") && WorldBook.SideDone(store.Data, "s2"),
                  "Dispatch's Leads tab lists the open side missions, the unfinished first (The long way; Halftime and Lightship, opened by missions 2 and 4); " +
                  "Porch light and The quiet building are done");
            GameViewShot("dispatch-leads.png");
            yield return 0.4f;
            runs.DispatchLead("s5");
            for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 0.6f;
            Check(game.InRealCity && game.Real.Manifest?.slug == "san-francisco" && store.Data.tracked == "s5" && runs.GhostName == "Cable" &&
                  game.ActiveWaypoint?.label == "Cable" && game.RunHudText.Contains("Find Cable"),
                  "following \"The long way\" travels to San Francisco and points at its ghost, Cable");
            var leadVisit = runs.LogNow;
            Check(leadVisit != null && leadVisit.kind == "free" && leadVisit.title == "Free roam: The long way" && leadVisit.said.Contains(StoryLines.Get("s5.lead")) &&
                  leadVisit.brief.Contains(StoryLines.Get("s5.lead")),
                  $"the side mission's start brief: landing, he says what the lead is (\"{StoryLines.Get("s5.lead")}\"), and the visit's Logbook page has it with its objective");
            game.StartCoroutine(game.ShiftFromRepo(null, game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1));
            for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(runs.LogNow == null && leadVisit != null && leadVisit.report.StartsWith("Back to Repo City"), "home again, the visit's page closes");

            // The link console (rotating pipes) at a crack, its Dependency Key, and the key uplink that takes it.
            int keysBanked = store.Data.banked[(int)ItemKind.DependencyKey], scoreBefore = store.Data.score;
            var linked = new MissionDef { id = "test.link", number = 91, city = "toronto", title = "Link test", length = 720f, contracts = 1, overwriters = true,
                                          puzzle = "pipes", exits = "key", brief = new string[0], objectives = new string[0], unlocks = new string[0], debrief = new string[0], transmitter = "" };
            game.StartCoroutine(game.Deploy(toronto, linked));
            yield return WaitActive(session, player);
            yield return 0.8f;
            Check(Mathf.Approximately(runs.Squad.NoiseScale, CityNoise.Scale(2)) && Mathf.Approximately(runs.Field.NoiseScale, CityNoise.Scale(2)),
                  $"in Toronto now, at Noise 2, fewer Overwriters and domes come ({CityNoise.Scale(2):0.0} of them)");
            string repo = session.Contracts.Count > 0 ? session.Contracts[0].Def.repo : "";
            yield return EnterTower(game, player, interiorField, Array.FindIndex(game.city.City.repos, r => r.id == repo));
            var inside = interiorField.GetValue(game) as Interior;
            var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
            if (crack == null) { Check(false, $"inside {repo}, the crack to link"); yield break; }
            player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            player.Current?.run?.Invoke();
            yield return 0.5f;
            Check(runs.PuzzleOpen && runs.Pipes.IsOpen && runs.Pipes.Board != null && !runs.Pipes.Board.Solved &&
                  runs.Pipes.HelperLine == "pipes.help.rule" && runs.Pipes.HelperText.Contains(StoryLines.Get("pipes.help.rule")),
                  $"E at the crack opens the link console: {runs.Pipes.Board?.LitCount} of 25 tiles linked to the source; beside it, Contribution Man " +
                  $"gives the rule: \"{StoryLines.Get("pipes.help.rule")}\"");
            GameViewShot("link-console.png");
            yield return 0.4f;
            // The mouse: over a tile, a faint copy shows its pipes after a quarter turn; a click turns it, and a right
            // click turns it back, quietly.
            var pipes = runs.Pipes;
            var linkBoard = pipes.Board;
            var tile = new Vector2Int(1, 0);
            int tileBefore = linkBoard[tile.x, tile.y];
            pipes.TestHover(tile.x, tile.y);
            yield return null;
            yield return null;
            bool ghostRight = pipes.Cursor == tile && pipes.PointerOnBoard && pipes.GhostBits == PipesBoard.Turn(tileBefore) && ThirdPersonCamera.PointerLent;
            GameViewShot("link-console-preview.png");
            pipes.TestClick(tile.x, tile.y);
            yield return null;
            yield return null;
            bool turned = linkBoard[tile.x, tile.y] == PipesBoard.Turn(tileBefore) && linkBoard.Moves == 1;
            pipes.TestRightClick();
            yield return null;
            yield return null;
            bool turnedBack = linkBoard[tile.x, tile.y] == tileBefore && linkBoard.Moves == 0 && pipes.Undos == 1 && pipes.Noises == 0 && runs.Alarms == 0;
            Check(ghostRight && turned && turnedBack && pipes.HasSaid("pipes.help.undo"),
                  "the mouse over a tile shows its pipes faintly after a quarter turn; a click turns it, and a right click turns it back with no noise " +
                  $"(Contribution Man: \"{StoryLines.Get("pipes.help.undo")}\")");
            // A tile that already faces the right way, turned round and round (12 turns: back where it was). None of it
            // gets closer, so he offers the hint key; after the first few turns, the method.
            var aim = linkBoard.Nearest();
            var rightTile = new Vector2Int(-1, -1);
            for (int i = 0; i < aim.Length && rightTile.x < 0; i++)
                if (i != PipesBoard.SourceCell.y * PipesBoard.Size + PipesBoard.SourceCell.x && linkBoard[i % PipesBoard.Size, i / PipesBoard.Size] == aim[i])
                    rightTile = new Vector2Int(i % PipesBoard.Size, i / PipesBoard.Size);
            int leftBefore = linkBoard.TurnsLeft;
            for (int i = 0; i < 12 && rightTile.x >= 0; i++)
            {
                int moves = linkBoard.Moves;
                pipes.TestPress(rightTile.x, rightTile.y);
                for (int w = 0; w < 30 && linkBoard.Moves == moves; w++) yield return null;
            }
            Check(rightTile.x >= 0 && pipes.HasSaid("pipes.help.stuck") && pipes.HasSaid("pipes.help.method") && linkBoard.TurnsLeft == leftBefore && runs.Alarms == 0,
                  $"12 turns that get no closer, and he offers the hint key: \"{StoryLines.Get("pipes.help.stuck")}\" " +
                  $"(the method came first: \"{StoryLines.Get("pipes.help.method")}\")");
            runs.Pipes.TestReset();
            yield return 0.3f;
            Check(runs.Alarms == 1 && GameSounds.Last == "alarm", "starting over is loud, as at the merge console");
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            // Linked with no hint, in the fewest turns: the run earns the no-hint bonus.
            var board = runs.Pipes.Board;
            var way = board.Shortest();
            foreach (var press in way)
            {
                int moves = board.Moves;
                runs.Pipes.TestPress(press.x, press.y);
                for (int w = 0; w < 30 && board.Moves == moves && !board.Solved; w++) yield return null;
            }
            for (int i = 0; i < 20 && runs.Pipes.IsOpen; i++) yield return 0.1f;
            yield return 0.3f;
            GameViewShot("link-console-bonus.png");
            for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.25f;
            Check(board.Solved && board.Moves == way.Count && runs.Pipes.Hints == 0 && session.PuzzleBonus == RunSession.NoHintBonus,
                  $"linked with no hint, in the fewest turns ({board.Moves}): the run earns the no-hint bonus, {session.PuzzleBonus} score at the push");
            Check(board.Solved && crack.bug.Fixed && session.Memory.CountOf(ItemKind.DependencyKey) == 1 && session.ExtractionOpen,
                  $"linked in {board.Moves} turns: a Dependency Key in memory, the crack fixed, the uplinks open");
            yield return LeaveTower(game, player, interiorField);
            var keyExit = runs.Exits.Count > 0 ? runs.Exits[0] : null;
            Check(keyExit != null && keyExit.kind == ExitKind.Key && runs.Exits.Count == 2 && runs.Exits[1].kind == ExitKind.Far && game.ActiveWaypoint?.label == "Key uplink",
                  "two uplinks: the near key uplink (the waypoint, with a key carried) and the far one");
            if (keyExit != null)
            {
                // Without the key, it won't push.
                int k = -1;
                for (int i = 0; i < session.Memory.Count; i++) if (session.Memory.Carried[i].kind == ItemKind.DependencyKey) k = i;
                var key = session.Memory.RemoveAt(k);
                player.Teleport(keyExit.at + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.5f;
                Check(runs.Prompt == StoryLines.Get("exit.key.locked"), $"without a key, the key uplink's prompt reads \"{runs.Prompt}\"");
                session.Memory.TryAdd(key);
                yield return ExtractAt(game, player, keyExit);
                Check(session.End == RunEnd.Extracted && store.Data.banked[(int)ItemKind.DependencyKey] == keysBanked && !runs.ReportText.Contains("+ Dependency Key"),
                      "with it, the push goes through, and the key is used up: none banked");
                var record = session.LastRecord;
                Check(record != null && record.bonus == RunSession.NoHintBonus && record.score >= RunSession.NoHintBonus && store.Data.score == scoreBefore + record.score &&
                      runs.ReportText.Contains($"+ Solved without a hint: {RunSession.NoHintBonus} score"),
                      $"the report lists the no-hint bonus, and the push banks it with the run: +{record?.score} score");
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            }

            // The hint at the link console, on its own in Repo City: H marks the tile to turn next (status: the turns
            // left), and turning each tile it marks links it in the fewest turns.
            var hintBoard = new PipesBoard(2);
            bool hintLinked = false, hintClosed = false;
            game.StartCoroutine(runs.Pipes.Play(hintBoard, "DEPENDENCY LINK   hint test", null, r => { hintLinked = r; hintClosed = true; }));
            yield return 0.4f;
            int fewestTurns = hintBoard.TurnsLeft;
            runs.Pipes.TestHint();
            yield return 0.3f;
            string linkStatus = runs.Pipes.Status;
            bool linkHint = runs.Pipes.Hint.HasValue && linkStatus == $"{fewestTurns} turns from linked" && runs.Pipes.HelperLine == "pipes.help.hint";
            GameViewShot("link-console-hint.png");
            yield return 0.3f;
            for (int i = 0; i < 80 && !hintClosed && runs.Pipes.Hint.HasValue; i++)
            {
                var h = runs.Pipes.Hint.Value;
                int moves = hintBoard.Moves;
                runs.Pipes.TestPress(h.x, h.y);
                for (int w = 0; w < 30 && hintBoard.Moves == moves && !hintBoard.Solved; w++) yield return null;
            }
            for (int i = 0; i < 20 && !hintClosed; i++) yield return 0.25f;
            Check(linkHint && hintLinked && hintBoard.Moves == fewestTurns && runs.Pipes.Hints == 1 && runs.Pipes.Noises == 0,
                  $"at the link console, H marks a tile (\"{linkStatus}\", Contribution Man: \"{StoryLines.Get("pipes.help.hint")}\"); turning each tile " +
                  $"it marks links it in exactly the fewest turns ({hintBoard.Moves} of {fewestTurns})");
            runs.Squad.enabled = true;

            // Rolling domes: they follow the streets toward him at a walking pace.
            var storm = new MissionDef { id = "test.roll", number = 92, city = "toronto", title = "Rolling test", length = 720f, contracts = 1, overwriters = true,
                                         rolling = true, brief = new string[0], objectives = new string[0], unlocks = new string[0], debrief = new string[0], puzzle = "", exits = "", transmitter = "" };
            game.StartCoroutine(game.Deploy(toronto, storm));
            yield return WaitActive(session, player);
            foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a);
            runs.Squad.enabled = false; // no Overwriters, but the street graph stays: the domes route on it
            yield return 0.5f;
            var me = player.transform.position;
            Vector3 domeAt = me;
            bool lined = SightLine(me, player.transform.forward, 45f, out domeAt);
            var dome = runs.Field.Spawn(domeAt, 6f, warning: false);
            float before = Flat(dome.center - me);
            yield return 3f;
            float after = Flat(dome.center - player.transform.position);
            // It rolls along the streets (first to the nearest one, which can be sideways), so it's moved and is closer,
            // though not always 3 m closer in a straight line.
            float rolled = Flat(dome.center - domeAt);
            Check(runs.Field.Rolling && rolled > 4f && after < before,
                  $"a rolling dome {before:0} m away rolls {rolled:0.0} m along the streets in 3 s and ends {before - after:0.0} m closer");
            runs.Field.Clear();
            session.SetRemaining(1f);
            yield return WaitReport(runs);
            runs.Squad.enabled = true;
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // A Core Shard to carry home (mission 7's objective): taking it opens the uplinks, and with weight counting, the
            // shard and the Patch Module every mission brings (7 units) make him heavy.
            var sydney = Array.Find(cities, c => c.slug == "sydney");
            var carry = new MissionDef { id = "test.shard", number = 93, city = "sydney", title = "Shard test", length = 720f, overwriters = true, weight = true,
                                         shard = "Darling Harbour", brief = new string[0], objectives = new string[0], unlocks = new string[0], debrief = new string[0],
                                         puzzle = "", exits = "", transmitter = "" };
            int shardsBanked = store.Data.banked[(int)ItemKind.CoreShard];
            game.StartCoroutine(game.Deploy(sydney, carry));
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            yield return 0.5f;
            bool shardThere = runs.ShardSpot(out var shardAt);
            Check(shardThere && !session.ExtractionOpen && game.ActiveWaypoint?.label == "Core Shard",
                  $"in Sydney the Core Shard waits by Darling Harbour, {Flat(shardAt - player.transform.position):N0} m away; no uplink until it's taken");
            if (shardThere)
            {
                player.Teleport(shardAt + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.5f;
                Check(Prompt(player).StartsWith("E  Take the Core Shard"), $"by it the prompt reads \"{Prompt(player)}\"");
                GameViewShot("core-shard.png");
                player.Current?.run?.Invoke();
                yield return 0.4f;
                Check(session.ShardTaken && session.Memory.CountOf(ItemKind.CoreShard) == 1 && session.ExtractionOpen && session.Heavy && player.Heavy,
                      $"E takes it: memory {session.Memory.Used}/{session.Memory.Capacity}, heavy, and the uplink opens");
                if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
                Check(session.End == RunEnd.Extracted && store.Data.banked[(int)ItemKind.CoreShard] == shardsBanked + 1,
                      "carried home, the Core Shard is banked");
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            }
            else
            {
                session.SetRemaining(1f);
                yield return WaitReport(runs);
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            }
            runs.Squad.enabled = true;
        }

        // Missions 5 to 7 from the Story tab (story/Mission script batch 2.md): Hangzhou's relay at the link console and
        // the key uplink it opens; Dubai's Grounded mast at Dubai Opera, with storms rolling down the streets; and Sydney,
        // quiet until the Weaver's Core Shard is lifted from Sydney Tower.
        static IEnumerator MissionsFiveToSeven(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;

            // Mission 5, Dependency link.
            yield return OpenDispatch(game, player);
            Check(runs.ScreenText.Contains("MISSION 5: DEPENDENCY LINK") && runs.ScreenText.Contains("Hangzhou") && runs.DispatchTalk == null,
                  "the Story tab offers mission 5 in Hangzhou (his brief is for the landing)");
            runs.DispatchStory();
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            yield return 0.5f;
            Check(runs.Said.Contains("m5.start") && runs.Said.Contains("m5.start.2") && runs.LogNow?.title == "Mission 5: Dependency link" &&
                  runs.LogNow.brief.Contains(StoryLines.Get("m5.brief.4")) && runs.LogNow.brief.Contains(StoryLines.Get("m5.arrive")),
                  $"landing in Hangzhou: \"{StoryLines.Get("m5.start")}\", then a tip; the whole brief and the arrival line are in the Logbook");
            string relay = session.Contracts.Count > 0 ? session.Contracts[0].Def.repo : "";
            Check(session.Mission?.id == "m5" && relay.Length > 0 && game.RunHudText.Contains(StoryLines.Get("m5.obj.1", ("repo", relay))),
                  $"mission 5 deploys: the relay tower is {relay}; the panel reads \"{LineWith(game.RunHudText, "Relink")}\"");
            yield return EnterTower(game, player, interiorField, Array.FindIndex(game.city.City.repos, r => r.id == relay));
            var inside = interiorField.GetValue(game) as Interior;
            var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
            if (crack != null)
            {
                player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
                yield return 0.6f;
                player.Current?.run?.Invoke();
                yield return 0.5f;
                var board = runs.Pipes.Board;
                Check(runs.Pipes.IsOpen && board != null, "at the relay's crack, the link console");
                if (board != null) foreach (var press in board.Solution) { runs.Pipes.TestPress(press.x, press.y); yield return 0.12f; }
                for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.25f;
                Check(crack.bug.Fixed && session.Memory.CountOf(ItemKind.DependencyKey) == 1 && runs.Said.Contains("m5.puzzle.done") && runs.Said.Contains("m5.key"),
                      "relinked: \"" + StoryLines.Get("m5.puzzle.done") + "\", and a Dependency Key");
                yield return LeaveTower(game, player, interiorField);
                yield return 0.3f;
                // The uplinks come up as he steps out (inside, the city's streets are switched off).
                Check(runs.Exits.Count == 2 && runs.Exits[0].kind == ExitKind.Key,
                      $"out of the relay's door, the near key uplink comes up with the far one: {runs.ExitPlacement}");
                if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
            }
            else Check(false, $"inside {relay}, the crack to relink");
            Check(session.End == RunEnd.Extracted && runs.ReportText.Contains("MISSION 5 COMPLETE: Dependency link") &&
                  runs.ReportText.Contains($"fix(hangzhou): relink {relay}") && EndSaid(runs, "m5.end") &&
                  runs.ReportText.Contains(StoryLines.Get("m5.debrief.1")) && runs.ReportText.Contains(StoryLines.Get("m5.debrief.2")) &&
                  ArchiveBook.Has(store.Data, "doc.35014.p12") && WorldBook.LeadOpen(store.Data, WorldBook.Side("s10")) && MissionBook.Next(store.Data)?.id == "m6",
                  $"extracted at the key uplink: mission 5 is done, committed as \"fix(hangzhou): relink {relay}\", page 12 is in the Archive, and its leads are open");
            GameViewShot("m5-commit.png");
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // Mission 6, Dead air.
            yield return OpenDispatch(game, player);
            bool offered6 = runs.ScreenText.Contains("MISSION 6: DEAD AIR");
            Check(offered6 && runs.ScreenText.Contains(StoryLines.Get("m6.new")), "the Story tab offers mission 6 in Dubai: rumor storms");
            if (!offered6) { runs.DispatchClose(); yield return 0.5f; yield break; } // the rest needs mission 6 next
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.0f;
            Check(runs.Said.Contains("m6.start") && runs.Said.Contains("m6.start.2"), $"landing in Dubai: \"{StoryLines.Get("m6.start")}\", then a tip");
            bool mast = runs.MastSpot(0, out var mastAt, out var mastName);
            Check(session.Mission?.id == "m6" && mast && mastName == "Dubai Opera" && !session.ExtractionOpen && runs.Field.Rolling &&
                  game.RunHudText.Contains(StoryLines.Get("m6.obj.1")),
                  $"mission 6 deploys: the Grounded mast at {mastName}, no uplink until it's silenced, and the domes roll");
            yield return Landmark(game, player, "Burj Khalifa", 828f, "burj-khalifa-street.png");
            runs.Field.Spawn(player.transform.position + player.transform.forward * 40f, 6f);
            yield return 0.3f;
            Check(store.Data.seen.Contains("storm.first"), $"a storm's line is said once (block 3's rolling test heard it first): \"{StoryLines.Get("storm.first")}\"");
            runs.Field.Clear();
            if (mast)
            {
                player.Teleport(mastAt + new Vector3(1.2f, 0.1f, 0f), Quaternion.identity);
                yield return 0.6f;
                runs.TestSilence = true;
                yield return 0.4f;
                foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a);
                runs.Squad.enabled = false;
                for (int i = 0; i < 60 && runs.LiveMasts > 0; i++) yield return 0.25f;
                runs.TestSilence = false;
                yield return 0.5f;
                Check(runs.Said.Contains("m6.done") && session.ExtractionOpen && runs.Field.Calm && store.Data.silenced.Contains("dubai:Dubai Opera"),
                      $"silenced: \"{StoryLines.Get("m6.done")}\"; the uplink opens and the storms stop");
                if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
            }
            Check(session.End == RunEnd.Extracted && runs.ReportText.Contains("MISSION 6 COMPLETE: Dead air") &&
                  (EndSaid(runs, "m6.debrief.1") || EndSaid(runs, "m6.debrief.alt")) && EndSaid(runs, "m6.debrief.2") &&
                  runs.ReportText.Contains("chore(dubai): silence the Grounded mast") && ArchiveBook.Has(store.Data, "doc.35014.p9") &&
                  CityNoise.Of(store.Data, "dubai") == 2 && MissionBook.Next(store.Data)?.id == "m7",
                  "mission 6 is done: committed, page 9 in the Archive, and Dubai's Noise down to 2");
            runs.Squad.enabled = true;
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;

            // A mission 6 that didn't finish is still under way: end it, so nothing after this runs inside it.
            if (session.InRun)
            {
                session.SetRemaining(1f);
                yield return WaitReport(runs);
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            }

            // Mission 7, The quiet.
            yield return OpenDispatch(game, player);
            bool offered7 = runs.ScreenText.Contains("MISSION 7: THE QUIET");
            Check(offered7 && runs.ScreenText.Contains(StoryLines.Get("m7.new")), "the Story tab offers mission 7 in Sydney: weight");
            if (!offered7) { runs.DispatchClose(); yield return 0.5f; yield break; }
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.0f;
            Check(runs.Said.Contains("m7.start") && runs.Said.Contains("m7.start.2"), $"landing in Sydney: \"{StoryLines.Get("m7.start")}\", then a tip");
            bool shard = runs.ShardSpot(out var shardAt);
            Check(session.Mission?.id == "m7" && runs.Squad.Graph == null && shard && !session.ExtractionOpen && session.WeightRule,
                  "mission 7 deploys to Sydney: no Overwriters yet, the Weaver's Core Shard at Sydney Tower, and weight counts");
            yield return Landmark(game, player, "Sydney Tower", 309f, "sydney-tower-street.png");
            if (shard)
            {
                player.Teleport(shardAt + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.5f;
                player.Current?.run?.Invoke();
                yield return 1.6f;
                Check(runs.Said.Contains("m7.lift") && runs.Said.Contains("m7.wake") && runs.Squad.Graph != null && runs.Squad.Agents.Count > 0 &&
                      session.Heavy && runs.Said.Contains("weight.over"),
                      $"lifting it wakes the city ({runs.Squad.Agents.Count} Overwriters, all heading for it), and with the Patch Module he's heavy ({session.Memory.Used} units)");
                GameViewShot("m7-lift.png");
                runs.Squad.Clear();
                runs.Squad.enabled = false;
                if (runs.Exits.Count > 0) yield return ExtractAt(game, player, runs.Exits[0]);
            }
            Check(session.End == RunEnd.Extracted && runs.ReportText.Contains("MISSION 7 COMPLETE: The quiet") && EndSaid(runs, "m7.debrief.1") && EndSaid(runs, "m7.debrief.2") &&
                  runs.ReportText.Contains("feat(sydney): carry home the Weaver's Core Shard") && ArchiveBook.Has(store.Data, "shard.weaver") &&
                  MissionBook.Unlocked(store.Data, "weight") && MissionBook.Next(store.Data)?.id == "m8",
                  "carried home: mission 7 is done, the Weaver's memory is in the Archive, weight counts from now on, and mission 8 is next");
            GameViewShot("m7-commit.png");
            runs.Squad.enabled = true;
            if (session.InRun) { session.SetRemaining(1f); yield return WaitReport(runs); }
            runs.DismissScreen();
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            yield return MissionEight(game, player, interiorField);
        }

        // Mission 8, Page 14 (story/Mission script batch 2.md): page 14 inside the Washington Monument tower, the storms'
        // red walls in Critical overwrite (down again for the Final window), the last-chance push, then the choice of what
        // goes into Main (his debrief over it), the ending with its packets, the credits, and what the choice changes (the
        // save, the Ledger, the Archive).
        static IEnumerator MissionEight(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            int finishesBefore = store.Data.finishes.Count;

            // The (twist) lines are in lines.json, off until the user says.
            bool off = !StoryLines.Twist && !StoryLines.Has("m8.twist.1") && !StoryLines.Has("end.twist.a");
            StoryLines.Twist = true;
            bool on = StoryLines.Has("m8.twist.1") && StoryLines.Has("m8.twist.3") && StoryLines.Has("end.twist.b");
            StoryLines.Twist = false;
            Check(off && on && !StoryLines.Has("m8.twist.2"), "the twist lines stay off; \"twist\": true in lines.json switches all five on");

            yield return OpenDispatch(game, player);
            bool offered8 = runs.ScreenText.Contains("MISSION 8: PAGE 14");
            Check(offered8 && runs.ScreenText.Contains(StoryLines.Get("m8.new")) && runs.DispatchTalk == null,
                  "the Story tab offers mission 8 in Washington, D.C. (his brief is for the landing)");
            if (!offered8) { runs.DispatchClose(); yield return 0.5f; yield break; }
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.0f;
            Check(runs.Said.Contains("m8.start") && runs.Said.Contains("m8.arrive") && !StoryLines.Has("m8.start.2"),
                  $"landing in Washington: \"{StoryLines.Get("m8.start")}\", and its arrival line as the tip: \"{StoryLines.Get("m8.arrive")}\"");
            bool tower = runs.TowerPageDoor(out var pageAt, out int pageRepo);
            string towerRepo = pageRepo >= 0 ? game.city.City.repos[pageRepo].id : "none";
            Check(session.Mission?.id == "m8" && tower && !session.ExtractionOpen && runs.Field.Rolling && session.Mission.signal &&
                  game.RunHudText.Contains(StoryLines.Get("m8.obj.1")),
                  $"mission 8 deploys: page 14 waits inside the Washington Monument's tower ({towerRepo}), no uplink until it's found, the storms roll");
            yield return Monument(game, player, pageAt);

            // Critical overwrite: the storms close streets on his way with solid red walls (routed on the Overwriters'
            // street graph, so they're sent off only after, keeping the graph).
            session.SetRemaining(session.Length / 3f - 1f);
            yield return 1.6f;
            foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a);
            runs.Squad.enabled = false;
            var walls = runs.Field.Walls;
            bool solid = false;
            if (walls.Count > 0)
            {
                var w = walls[0];
                var along = w.root.transform.forward;
                solid = Physics.Raycast(w.at + Vector3.up * 1.5f - along * 4f, along, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.gameObject == w.root;
                player.Teleport(w.at - along * 14f + Vector3.up * 0.1f, Quaternion.LookRotation(along));
                yield return 0.8f;
                GameViewShot("m8-walls.png");
            }
            Check(walls.Count >= 2 && solid && runs.Said.Contains("storm.walls") && session.Stage == 2,
                  $"Critical overwrite: {walls.Count} red walls close streets on his way, and they're solid: \"{StoryLines.Get("storm.walls")}\" ({runs.Field.WallReport})");

            // In through the tower's door: the page, the alarm, and Contribution Man reading it out.
            if (tower)
            {
                yield return EnterTower(game, player, interiorField, pageRepo);
                yield return 0.5f;
                Check(session.PagesFound == 1 && session.ExtractionOpen && runs.Said.Contains("m8.found") && runs.ScreenText.Length == 0,
                      $"inside {towerRepo}: page 14 is found by going in (\"{StoryLines.Get("m8.found")}\"), and the uplinks open");
                // The alarm when he's done saying he's found it.
                for (int i = 0; i < 40 && !runs.Said.Contains("m8.alarm"); i++) yield return 0.25f;
                Check(runs.Said.Contains("m8.alarm"), $"then, when he's said it, the alarm: \"{StoryLines.Get("m8.alarm")}\"");
                yield return LeaveTower(game, player, interiorField);
            }

            // The Final window: the walls come down and the last-chance uplink opens for the loudest push.
            session.SetRemaining(session.Length / 9f - 1f);
            yield return 0.6f;
            RunDirector.Exit last = null;
            foreach (var e in runs.Exits) if (e.kind == ExitKind.LastChance && e.open) last = e;
            Check(runs.Field.Walls.Count == 0 && last != null && session.Stage == 3,
                  "the Final window: the walls are down and the last-chance uplink is open");
            if (last != null)
            {
                // The push's own dome lands on the ring (a player steps to the far side of it); the test stands still.
                runs.Field.enabled = false;
                yield return ExtractAt(game, player, last);
                runs.Field.enabled = true;
            }
            for (int i = 0; i < 80 && !runs.ChoosingEnding; i++) yield return 0.25f;
            yield return 0.3f;
            bool complete = runs.ReportText.Contains("MISSION 8 COMPLETE: Page 14"), debrief = CommSays(runs, "m8.debrief.1") && CommSaid(runs, "m8.debrief.3");
            bool choose = runs.ChoosingEnding && runs.ScreenText.Contains("Choose what goes into Main"), page14 = ArchiveBook.Has(store.Data, "doc.35014.p14");
            bool push = runs.Said.Contains("m8.push");
            Check(session.End == RunEnd.Extracted && complete && debrief && choose && page14, // the push line needs Overwriters, sent off for this test
                  $"extracted: mission 8 is done (its report in the Logbook), and the choice comes straight up with his debrief over it; page 14 is in the Archive " +
                  $"(end {session.End}, complete {complete}, debrief {debrief}, choose {choose}, page 14 {page14}, push line {push})");
            GameViewShot("m8-commit.png");

            // The choice: publish page 14 (the test's pick). Then the ending, its packets, and the credits.
            runs.TestEndingChoice = 0;
            for (int i = 0; i < 20 && store.Data.ending == ""; i++) yield return 0.25f;
            yield return 0.4f;
            var last8 = store.Data.history.Count > 0 ? store.Data.history[store.Data.history.Count - 1] : null;
            Check(store.Data.ending == "published" && CommSays(runs, "end.a.1") && CommSaid(runs, "end.a.3") && runs.ScreenText.Contains(StoryLines.Get("end.a.relay")) &&
                  last8 != null && last8.message == StoryLines.Get("m8.commit.a"),
                  $"published: saved as ending: published, the Ledger's commit reads \"{last8?.message}\", and the ending plays: his three lines in his comm box, the packets on the screen");
            GameViewShot("m8-ending.png");
            runs.DismissScreen();
            for (int i = 0; i < 20 && !CreditsRoll.Active; i++) yield return 0.1f;
            yield return 2.0f; // (their fade in)
            var endRoll = CreditsRoll.Current;
            bool endRolling = endRoll != null && endRoll.Blurred && endRoll.MainResting && GameMusic.Override == CreditsRoll.Song &&
                              RollHas(endRoll.Names, "JOHNNESKY/BEEPBOX") && RollHas(endRoll.Names, "HIGGSFIELD") && RollHas(endRoll.Details, "AI disclosure");
            Check(endRolling, $"then the end credits roll over Repo City, out of focus, to their own song (\"{GameMusic.Override}\"), with the music's credit " +
                              $"and the opening film's and the voices' AI disclosure (rolling {endRoll != null}, blurred {endRoll != null && endRoll.Blurred})");
            GameViewShot("m8-credits.png");
            runs.DismissScreen(); // skips them, as Esc does
            for (int i = 0; i < 20 && CreditsRoll.Active; i++) yield return 0.1f;
            for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            Check(runs.Said.Contains("end.after") && ArchiveBook.Tag(store.Data, "rumor.loose.4") == "rumor.loose.4.debunked",
                  $"\"{StoryLines.Get("end.after")}\"; the Rollover packet's tag now reads \"{StoryLines.Get("rumor.loose.4.debunked")}\"");
            store.Data.ending = "kept";
            Check(ArchiveBook.Tag(store.Data, "rumor.loose.4") == "rumor.loose.4.kept", $"kept instead, it would read \"{StoryLines.Get("rumor.loose.4.kept")}\"");
            store.Data.ending = "published";
            runs.Squad.enabled = true;
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Story);
            yield return 1.4f;
            Check(runs.ScreenText.Contains("The story's done") && MissionBook.Next(store.Data) == null, "after the ending, the Story tab says the story's done and Dispatch is open");
            // The finish goes into the Logbook's Records (kept when New Game erases the save), and the Story tab offers to
            // start the story over: E asks first.
            var finish = store.Data.finishes.Count > 0 ? store.Data.finishes[store.Data.finishes.Count - 1] : null;
            Check(store.Data.finishes.Count == finishesBefore + 1 && store.Data.finishRecorded && finish != null && finish.ending == "published" &&
                  finish.missions == MissionBook.All.Count && finish.runs > 0 && finish.playSeconds > 0f && finish.started.Length > 0 && finish.finished.Length > 0,
                  $"the finish goes into the Logbook's Records: story {finish?.number}, published, {finish?.missions} missions in {finish?.runs} runs " +
                  $"({finish?.extractions} extracted), {finish?.playSeconds / 60f:0} min played, score {finish?.score}, {finish?.sides} side missions");
            Check(UnityEngine.Object.FindAnyObjectByType<GameHud>().PromptText.Contains("E start the story over") && runs.ScreenText.Contains("Logbook's Records"),
                  "and the Story tab offers to start the story over (a new game; this finish stays in the Records)");
            runs.DispatchStory(); // E on it: it asks first
            yield return 0.3f;
            Check(runs.KeeperSaid == StoryLines.Get("vela.over") && MissionBook.Next(store.Data) == null && store.Data.ending == "published" && runs.DispatchOpen,
                  "E asks first (it erases the save; the Records stay); nothing's erased yet");
            GameViewShot("story-start-over.png");
            yield return 0.3f;
            runs.DispatchClose();
            for (int i = 0; i < 12 && (runs.DispatchOpen || player.Frozen); i++) yield return 0.25f;
        }

        // The places story/Mission script batch 2.md uses in this city (masts, the reading, the ghost's route, a mission's
        // shard or mast) are all labeled here, and free roam has built what's open (before any mission: its own mast, its
        // reading, and its ghost unless that one waits for mission 7).
        static void StoryPlaces(RepoCityGame game, RealCityEntry city)
        {
            var lm = game.Real.Landmarks;
            var places = new List<string>();
            foreach (var m in WorldBook.Masts) if (m.city == city.slug) places.Add(m.landmark);
            foreach (var r in WorldBook.Readings) if (r.city == city.slug) places.Add(r.landmark);
            var ghost = WorldBook.GhostIn(city.slug);
            if (ghost != null) { places.Add(ghost.start); places.AddRange(ghost.stops); }
            foreach (var m in MissionBook.All)
                if (m.city == city.slug)
                {
                    if (!string.IsNullOrEmpty(m.shard)) places.Add(m.shard);
                    if (!string.IsNullOrEmpty(m.transmitter)) places.Add(m.transmitter);
                }
            // And the four Contribution Man has a word for, the first time Repo Man is near (RunDirector.Guide.cs).
            if (RunDirector.GuideLandmarks.TryGetValue(city.slug, out var guided)) places.AddRange(guided);
            var missing = places.FindAll(n => lm == null || lm.Landmarks.Find(l => l.name == n) == null);
            var runs = game.Runs;
            bool ghostWaits = ghost != null && !string.IsNullOrEmpty(ghost.after);
            Check(missing.Count == 0 && runs.MastCount == 1 && runs.ReadingCount == 1 && runs.GhostHere == (ghost != null && !ghostWaits),
                  $"{city.name}: the story's {places.Count} places are all labeled here{(missing.Count > 0 ? $" (missing: {string.Join(", ", missing)})" : "")}; " +
                  $"free roam puts up its mast ({runs.MastCount}), its reading ({runs.ReadingCount}){(ghost != null ? ghostWaits ? $", and {ghost.name} waits for mission 7" : $" and {ghost.name} ({runs.GhostHere})" : "")}. " +
                  $"Labeled here: {(lm != null ? string.Join(" · ", lm.Landmarks.ConvertAll(l => l.name)) : "none")}");
        }

        // Tonight's last pieces: the music (which loop where), the opening film (it loads from StreamingAssets in URL
        // mode, plays with its subtitles, keeps the music quiet, and skips), the web page's title, and a save from before
        // all this still loading.
        static IEnumerator BlockFour(RepoCityGame game, PlayerController player)
        {
            var music = game.Music;
            yield return 2.5f; // the crossfade
            Check(music != null && music.Playing == "hub" && music.Sounding, $"on the plaza the hub's music plays ({music?.Playing})");

            // The opening film (silent: the editor runs in the background here).
            OpeningFilm.Silent = true;
            game.StartCoroutine(OpeningFilm.Play());
            float t0 = Time.realtimeSinceStartup;
            while ((OpeningFilm.Current == null || !OpeningFilm.Current.Started) && Time.realtimeSinceStartup - t0 < 12f) yield return 0.1f;
            yield return 2.5f;
            var film = OpeningFilm.Current;
            bool started = film != null && film.Started;
            double at = film != null ? film.FilmTime : 0;
            int cues = film != null ? film.SubtitleCount : 0;
            string sub = film != null ? film.SubtitleShown : "";
            bool quiet = music != null && music.Playing == "";
            string state = film != null ? film.PlayerState : "no film";
            GameViewShot("film.png");
            film?.Skip();
            for (int i = 0; i < 20 && OpeningFilm.Active; i++) yield return 0.25f;
            OpeningFilm.Silent = false;
            // An editor in the background holds the video at its first frame; the browser plays it (?runtest's FILM step).
            Check(started && cues == 9 && quiet && !OpeningFilm.Active && OpeningFilm.LastOutcome == "skipped",
                  $"the opening film loads from StreamingAssets in URL mode with its {cues} subtitles, the music waits, and a key skips it " +
                  $"({state}, {at:0.0} s in{(sub.Length > 0 ? ", showing \"" + sub.Replace('\n', ' ') + "\"" : "")})");
            yield return 2.5f;
            Check(music != null && music.Playing == "hub", "after the film the hub's music comes back");

            // The web page's title.
            Check(PlayerSettings.productName == "Repo City", $"the game (and its web page) is called \"{PlayerSettings.productName}\"");

            // A save from before tonight (block 2: no Archive, leads, Noise or ending) still loads, with everything new empty.
            const string oldScope = "repo-city-smoketest-oldsave";
            string oldJson = "{\"banked\":[3,1,0,0,0],\"score\":450,\"extractions\":2,\"settledRunIds\":[1,2],\"activeRunId\":0,\"nextRunId\":3," +
                             "\"history\":[{\"runId\":1,\"city\":\"Toronto\",\"end\":\"Extracted\",\"message\":\"fix(toronto): stabilized 1 repository\"}]," +
                             "\"seen\":[\"patch.tutorial\"],\"missionsDone\":[\"m1\",\"m2\"],\"unlocked\":[\"m2\",\"m3\",\"contracts\",\"travel\"]}";
            var raw = new WallstopStudios.UnityHelpers.Core.Helper.BrowserStorage(oldScope);
            raw.TrySetString("save.v1", oldJson);
            var old = new ProgressionStore(oldScope);
            old.Load();
            var d = old.Data;
            Check(d.score == 450 && d.extractions == 2 && d.missionsDone.Count == 2 && d.history.Count == 1 && d.ending == "" && d.archive != null &&
                  d.silenced != null && d.leads != null && d.sidesDone != null && MissionBook.Next(d)?.id == "m3",
                  "a save from before tonight loads: its score, missions and history kept, the new parts empty, mission 3 next");
            old.Wipe();
        }

        // The Upgrade kiosk's counter (item 4): five parts with their prices on their tags, Rivet's greeting in Rivet's own
        // voice; a part up close says what it does and E buys it; the test's shortcut buys another from the counter; both
        // are in the save when it loads again, and spending never lowers the score.
        static IEnumerator UpgradeChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var store = runs.Store;
            player.Teleport(runs.UpgradeSpot + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  Upgrades"), $"at the Upgrade kiosk's counter the prompt reads \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            yield return 1.2f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f; // (Rivet waits for his line)
            yield return 0.3f;
            int spendable = Upgrades.Spendable(store.Data);
            var parts = runs.UpgradeItems;
            Check(runs.UpgradeOpen && runs.CounterOpen && parts != null && parts.Count == 5 && runs.CounterPicked == "memory" &&
                  parts[0].TagText == "MEMORY +2\n300 score" && parts[4].TagText == "STEALTH\n400 score" && runs.KeeperSaid.Length > 0 &&
                  string.IsNullOrEmpty(runs.ScreenText) && !player.character.Body.enabled,
                  $"E at the counter: his view goes to it, with five parts on it and their prices on their tags " +
                  $"({string.Join(", ", new List<CounterItem>(parts ?? new List<CounterItem>()).ConvertAll(i => i.TagText.Replace("\n", " ")))}); " +
                  $"Rivet says \"{runs.KeeperSaid}\", and nothing's on a screen panel");
            GameViewShot("upgrade-counter.png");
            {
                // Rivet's voice: every one of the lines recorded, and the greeting playing now.
                var lines = new List<string>();
                foreach (var id in StoryLines.Ids) if (StoryLines.IsKeepers(id) == "Rivet") lines.Add(id);
                var silent = lines.FindAll(id => !VoiceLines.Has(id));
                Check(lines.Count >= 16 && silent.Count == 0 && runs.UpgradeKiosk.Keeper.Speaking,
                      $"Rivet speaks in a voice of Rivet's own: all {lines.Count} lines are recorded{(silent.Count > 0 ? $" (not: {string.Join(", ", silent)})" : "")}, " +
                      "and the greeting is playing");
            }
            yield return 0.4f;
            runs.CounterPress("open");
            yield return 1.0f;
            var card = runs.UpgradeSheet;
            var blur = Camera.main != null ? Camera.main.GetComponent<FocusBlur>() : null;
            Check(runs.CounterFocus == "memory" && card != null && card.Shown && card.TitleText == "Memory +2" && card.BodyText.Contains("Next: 300 score") &&
                  runs.KeeperSaid == StoryLines.Get("rivet.memory") && blur != null && blur.Amount > 0.5f,
                  $"E takes Memory +2 up close: its card says what it does and its next price, the rest blurred; Rivet says \"{runs.KeeperSaid}\"");
            GameViewShot("upgrade-closeup.png");
            runs.CounterPress("open");
            yield return 0.4f;
            Check(Upgrades.Tier(store.Data, "memory") == 1 && runs.KeeperSaid == StoryLines.Get("rivet.buy") && card.BodyText.Contains("Tier 1 of 2") &&
                  card.BodyText.Contains("Next: 600 score"),
                  $"E buys it: tier 1 of 2 fitted, the next at 600; Rivet says \"{runs.KeeperSaid}\"");
            runs.CounterPress("back");
            yield return 0.9f;
            Check(runs.UpgradeOpen && runs.CounterFocus == "" && parts[0].TagText == "MEMORY +2\n600 score",
                  $"Esc puts it back on the counter; its tag reads \"{parts[0].TagText.Replace("\n", " ")}\" now");
            runs.UpgradeChoose("integrity");
            yield return 0.4f;
            runs.UpgradeChoose(null);
            for (int i = 0; i < 12 && (runs.UpgradeOpen || player.Frozen); i++) yield return 0.25f;
            var reread = new ProgressionStore(SmokeSave);
            reread.Load();
            Check(!runs.UpgradeOpen && !runs.CounterOpen && Upgrades.Tier(store.Data, "memory") == 1 && Upgrades.Tier(store.Data, "integrity") == 1 &&
                  Upgrades.Spendable(store.Data) == spendable - 600 && Upgrades.Tier(reread.Data, "memory") == 1 && Upgrades.Tier(reread.Data, "integrity") == 1 &&
                  reread.Data.spent == store.Data.spent && reread.Data.score == store.Data.score && player.character.Body.enabled,
                  $"buying Memory +2 and Max Integrity +20 spends 600 of the score ({Upgrades.Spendable(store.Data):N0} left to spend, score still {store.Data.score:N0}); " +
                  "both are in the save when it loads again, and leaving gives him his own view back");
        }

        // A real city's map that won't download (the page's server stopped, the connection dropped): each request is tried
        // a few times; nothing is built (no city with holes); no run starts; and the trip says so plainly, and from Dispatch
        // that the mission hasn't started. Once downloads work again, the same city loads.
        static IEnumerator DownloadFailureChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var real = game.Real;
            var store = runs.Store;
            var entry = Array.Find(real.Index.cities, c => c.slug == "sydney") ?? real.Index.cities[0];
            if (game.InRealCity) yield break;
            // A deploy (a contract run) whose city's manifest won't come.
            int failsBefore = RealCity.FetchFailures, historyBefore = store.Data.history.Count, patchesBefore = store.Data.banked[(int)ItemKind.PatchModule];
            RealCity.TestFailCity = entry.slug;
            RealCity.TestFailFrom = 0;
            runs.Session.NextLoadout.Clear();
            if (patchesBefore > 0) runs.Session.NextLoadout.Add(ItemKind.PatchModule);
            game.StartCoroutine(game.Deploy(entry));
            yield return 0.3f;
            for (int i = 0; i < 160 && (game.Busy || player.Frozen); i++) yield return 0.25f;
            yield return 0.3f;
            Check(RealCity.FetchFailures - failsBefore == RealCity.FetchTries && !game.InRealCity && !real.Built && !runs.Session.InRun &&
                  store.Data.activeRunId == 0 && store.Data.history.Count == historyBefore && store.Data.banked[(int)ItemKind.PatchModule] == patchesBefore &&
                  game.ShiftFailure.StartsWith($"Couldn't download {entry.name}'s map") && game.ShiftFailure.Contains("The mission hasn't started") &&
                  game.ShiftFailure.Length <= GameHud.NoticeLength,
                  $"a deploy to {entry.name} whose map won't download: tried {RealCity.FetchFailures - failsBefore} times, nothing built, no run " +
                  $"(the loadout back in the stash, nothing in the Ledger), and he's told: \"{game.ShiftFailure}\"");
            GameViewShot("download-failed.png");
            // Free roam, a tile partway through won't come: still nothing built, and no mission sentence.
            failsBefore = RealCity.FetchFailures;
            RealCity.TestFailFrom = 3;
            yield return 1.0f;
            game.StartCoroutine(game.Travel(entry));
            yield return 0.3f;
            for (int i = 0; i < 160 && (game.Busy || player.Frozen); i++) yield return 0.25f;
            yield return 0.3f;
            Check(RealCity.FetchFailures - failsBefore == RealCity.FetchTries && !game.InRealCity && !real.Built && real.FailedDownload.EndsWith(".pbf") &&
                  game.ShiftFailure.StartsWith($"Couldn't download {entry.name}'s map") && !game.ShiftFailure.Contains("mission"),
                  $"free roam to {entry.name} with a tile that won't download (its manifest and two tiles came): nothing built, not a city with " +
                  $"holes; \"{game.ShiftFailure}\"");
            // Downloads working again: the same city loads.
            RealCity.TestFailCity = "";
            yield return 1.0f;
            game.StartCoroutine(game.Travel(entry));
            yield return 0.3f;
            for (int i = 0; i < 240 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(game.InRealCity && real.Built && real.Manifest != null && real.Manifest.slug == entry.slug && real.Doors.Count > 0 && game.ShiftFailure.Length == 0,
                  $"downloads working again, {entry.name} loads: {real.BuildingCount:N0} buildings, {real.Doors.Count} towers");
            int back = real.Doors.Count > 0 ? real.Doors[0].repoIndex : -1;
            game.StartCoroutine(game.ShiftFromRepo(null, back));
            for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 0.5f;
        }

        // Building parts the map left floating (the Nov 26 playtest: two towers in Hangzhou ended 20 m up, over nothing): in
        // each of the eight cities as the game builds it, what was filled in under them, and that no tower is left standing
        // on air (a part three times as tall as the gap under it or more, the kind the user saw); every repo tower's door still
        // opens onto open ground; and in Hangzhou, the two towers reach the ground (a ray at 8 m meets their walls), with a
        // picture of them from the street.
        static IEnumerator TowerBaseChecks(RepoCityGame game, PlayerController player)
        {
            RealCity.KeepParts = true;
            var real = game.Real;
            var lines = new List<string>();
            int built = 0, towersUp = 0, shut = 0, doors = 0;
            string hangzhou = "not checked";
            foreach (var entry in real.Index.cities)
            {
                game.StartCoroutine(game.Travel(entry));
                yield return 0.3f;
                for (int i = 0; i < 240 && (!game.InRealCity || player.Frozen || real.Manifest == null || real.Manifest.slug != entry.slug); i++) yield return 0.25f;
                yield return 0.5f;
                if (!game.InRealCity || real.Manifest == null || real.Manifest.slug != entry.slug || real.Parts == null) { lines.Add($"{entry.name}: not built"); continue; }
                built++;
                var still = RealSupport.Find(real.Parts, real.PartOutlines).FindAll(RealSupport.IsFloating);
                var towers = still.FindAll(f => f.b.top - f.b.bottom >= 3f * f.gap && !(real.Support.kept.TryGetValue(f.b, out var why) && why == "by a door"));
                towersUp += towers.Count;
                int blocked = 0;
                Physics.SyncTransforms();
                for (int k = 0; k < real.Doors.Count; k++)
                {
                    var d = real.Doors[k];
                    float clear = Mathf.Min(real.DoorClearance[k], 8f) - 0.5f;
                    if (Physics.Raycast(d.position + Vector3.up * 1.2f + d.outward * 0.3f, d.outward, clear, 1, QueryTriggerInteraction.Ignore)) blocked++;
                }
                shut += blocked;
                doors += real.Doors.Count;
                lines.Add($"{entry.name}: {real.Support}; {still.Count} parts still off the ground over a gap, {towers.Count} of them towers" +
                          (towers.Count > 0 ? " (" + string.Join(", ", towers.ConvertAll(f => $"({f.b.center.x:0},{f.b.center.y:0}) {f.b.bottom:0}-{f.b.top:0} m")) + ")" : "") +
                          $"; {real.Doors.Count - blocked} of {real.Doors.Count} repo towers' doors open onto open ground");
                if (entry.slug == "hangzhou") { yield return HangzhouTowers(real, player); hangzhou = hangzhouSaid; }
                // Home again (trips start from Repo City).
                int back = real.Doors.Count > 0 ? real.Doors[0].repoIndex : -1;
                game.StartCoroutine(game.ShiftFromRepo(null, back));
                for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                yield return 0.5f;
            }
            RealCity.KeepParts = false;
            foreach (var l in lines) report.AppendLine("INFO  towers: " + l);
            Check(built == 8 && towersUp == 0 && shut == 0,
                  $"in all {built} cities, no tower stands on air any more (the map's floating parts filled in down to what's under them), and all {doors - shut} " +
                  $"of {doors} repo towers' doors still open onto open ground{(towersUp > 0 ? $"; {towersUp} towers still up" : "")}");
            Check(hangzhou.StartsWith("ok"), $"in Hangzhou, the two towers the user saw floating reach the ground: {hangzhou}");
        }

        // Hangzhou's two round towers (the playtest's picture: parts from 20 m up, their podiums only in the buildings'
        // hidden outlines): a ray at 8 m from just outside each meets its wall; and a picture from the street between them.
        static string hangzhouSaid = "";

        static IEnumerator HangzhouTowers(RealCity real, PlayerController player)
        {
            var spots = new[] { new Vector2(36f, -533f), new Vector2(83f, -483f) };
            var said = new List<string>();
            bool ok = true;
            foreach (var at in spots)
            {
                RealBuilding tower = null;
                foreach (var b in real.Parts)
                    if ((b.center - at).magnitude < 15f && b.top > 80f && (tower == null || b.top > tower.top)) tower = b;
                if (tower == null) { ok = false; said.Add($"no tower at ({at.x:0},{at.y:0})"); continue; }
                // Held up all the way down: no longer floating by the game's own measure (it stands on parts that stand on
                // the ground), and solid at street level: a ray at 8 m from 80 m out meets a wall of what stands on the
                // ground under it (its base, or itself), from one side or another.
                bool held = !RealSupport.Find(real.Parts, real.PartOutlines).Exists(f => f.b == tower && RealSupport.IsFloating(f));
                RealBuilding foot = tower.bottom < 1f ? tower : null;
                foreach (var b in real.Parts)
                    if (foot == null && b.bottom < 1f && b.top > 5f && RealSupport.Contains(b, tower.center)) foot = b;
                bool hit = false;
                if (foot != null)
                {
                    float reach = 0f;
                    foreach (var v in foot.rings[0]) reach = Mathf.Max(reach, (v - tower.center).magnitude);
                    var middle = RealCity.Origin + new Vector3(tower.center.x, 8f, tower.center.y);
                    for (int k = 0; k < 8 && !hit; k++)
                    {
                        var dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                        hit = Physics.Raycast(middle + dir * 80f, -dir, out var h, 80f, 1, QueryTriggerInteraction.Ignore) &&
                              Vector3.Distance(h.point, middle) <= reach + 1f;
                    }
                }
                ok &= held && hit;
                said.Add($"the {tower.top:0} m tower at ({tower.center.x:0},{tower.center.y:0}) {(held ? "is held up all the way down" : "still floats")}" +
                         (foot != null ? $" on the {foot.bottom:0}-{foot.top:0} m part under it, whose wall a ray at 8 m {(hit ? "meets" : "misses")}" : ", with nothing standing on the ground under it"));
            }
            // A picture from the street between them, looking up (as the playtest's).
            var mid = (spots[0] + spots[1]) * 0.5f;
            var across = new Vector2(spots[1].y - spots[0].y, -(spots[1].x - spots[0].x)).normalized;
            var cam = Camera.main;
            var rig = player.cameraRig;
            if (cam != null)
            {
                if (rig != null) rig.enabled = false;
                var eye = RealCity.Origin + new Vector3(mid.x + across.x * 95f, 3f, mid.y + across.y * 95f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(RealCity.Origin + new Vector3(mid.x, 45f, mid.y) - eye));
                yield return 0.4f;
                GameViewShot("hangzhou-towers.png");
                yield return 0.6f;
                if (rig != null) { rig.enabled = true; rig.SnapBehind(); }
            }
            hangzhouSaid = (ok ? "ok: " : "") + string.Join("; ", said);
        }

        // One of Vela's send-offs by mission or city (not her general two).
        static bool IsSendOff(string id) => id.StartsWith("vela.deploy.") || id.StartsWith("vela.travel.go.");

        // Vela's send-offs (the Nov 26 playtest: she said the same two things every time): each story mission, each city's
        // contract run and each city's trip has its own line, all different (mumbo sauce on mission 8, as the user asked);
        // one not recorded yet gives way to her general one, which is; then a trip from her counter, in play.
        static IEnumerator SendOffChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var cities = game.Real.Index.cities;
            var ids = new List<string>();
            RunDirector.SendOffsNeedVoice = false;
            foreach (var m in MissionBook.All) ids.Add(RunDirector.SendOff(false, m.city, m));
            foreach (var c in cities) ids.Add(RunDirector.SendOff(false, c.slug));
            foreach (var c in cities) ids.Add(RunDirector.SendOff(true, c.slug));
            var texts = new HashSet<string>(ids.ConvertAll(id => StoryLines.Get(id)));
            bool own = ids.TrueForAll(id => IsSendOff(id)) && texts.Count == ids.Count && !texts.Contains(StoryLines.Get("vela.deploy")) &&
                       !texts.Contains(StoryLines.Get("vela.travel.go"));
            var m8 = MissionBook.Get("m8");
            Check(MissionBook.All.Count == 8 && cities.Length == 8 && own && StoryLines.Get(RunDirector.SendOff(false, m8.city, m8)).Contains("mumbo sauce"),
                  $"Vela has a send-off of her own for each of the 8 missions, each city's contracts and each city's trips ({texts.Count} different lines); " +
                  $"mission 8's: \"{StoryLines.Get(RunDirector.SendOff(false, m8.city, m8))}\"");
            RunDirector.SendOffsNeedVoice = true;
            var unrecorded = ids.FindAll(id => !VoiceLines.Has(id));
            var fallbacks = ids.ConvertAll(id => RunDirector.SendOff(id.StartsWith("vela.travel.go."), id.Substring(id.LastIndexOf('.') + 1),
                                                                     id.StartsWith("vela.deploy.m") && id.Length == 14 ? MissionBook.Get(id.Substring(12)) : null));
            bool fallsBack = true;
            for (int i = 0; i < ids.Count; i++)
                fallsBack &= VoiceLines.Has(ids[i]) ? fallbacks[i] == ids[i] : fallbacks[i] == (ids[i].StartsWith("vela.travel.go.") ? "vela.travel.go" : "vela.deploy");
            Check(fallsBack && unrecorded.Count == 0 && VoiceLines.Has("vela.deploy") && VoiceLines.Has("vela.travel.go"),
                  $"all {ids.Count - unrecorded.Count} of her {ids.Count} send-offs are recorded, so each is the one she says (one without a recording would " +
                  "give way to her recorded general one: she never says a line in silence)");
            // In play, from her counter: a trip to Sydney, in her own Sydney line and its recording.
            yield return OpenDispatch(game, player);
            runs.DispatchTravel("sydney");
            yield return 0.3f;
            bool saidIt = runs.Said.Contains("vela.travel.go.sydney") && runs.DispatchKiosk.Keeper.Speaking;
            for (int i = 0; i < 240 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(saidIt && game.InRealCity && game.Real.Manifest != null && game.Real.Manifest.slug == "sydney",
                  $"E on Sydney at her Travel sheet: she sends him off with \"{StoryLines.Get("vela.travel.go.sydney")}\", and he's in Sydney");
            int back = game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1;
            game.StartCoroutine(game.ShiftFromRepo(null, back));
            for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 0.5f;
        }

        // Nothing drawn over a counter's sheet (the Nov 26 playtest: Dispatch's travel globe stood through the Travel sheet,
        // over the last cities): at each of the four counters, every thing on it taken up close in turn, and rays from the
        // camera over all of what opens (the sheet, or the Archive's book) against every mesh at the kiosk.
        static IEnumerator SheetChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var counters = new (string name, Kiosk kiosk, Vector3 spot, Func<IReadOnlyList<CounterItem>> items, int from)[]
            {
                ("Dispatch", runs.DispatchKiosk, runs.DispatchSpot, () => runs.DispatchItems, 0),
                ("the Archive", runs.ArchiveKiosk, runs.ArchiveSpot, () => runs.ArchiveItems, 0),
                ("Upgrades", runs.UpgradeKiosk, runs.UpgradeSpot, () => runs.UpgradeItems, 0),
                ("STREAKFALL", runs.ArcadeKiosk, game.Arcade != null ? game.Arcade.Spot : runs.ArcadeKiosk.Spot, () => runs.ArcadeItems, 1), // (PLAY opens the game)
            };
            foreach (var c in counters)
            {
                player.Teleport(c.spot + Vector3.up * 0.1f, Quaternion.LookRotation(-c.kiosk.Facing));
                yield return 0.5f;
                player.Current?.run?.Invoke();
                for (int i = 0; i < 20 && !runs.CounterOpen; i++) yield return 0.1f;
                yield return 0.8f;
                if (runs.CounterFocus.Length > 0) { runs.CounterPress("back"); yield return 0.8f; } // (Dispatch opens its first thing itself)
                var items = c.items();
                int count = items != null ? items.Count : 0;
                for (int i = 0; i < 6; i++) { runs.CounterPress("left"); yield return 0.12f; }
                for (int i = 0; i < c.from; i++) { runs.CounterPress("right"); yield return 0.12f; }
                var blocked = new List<string>();
                int looked = 0;
                for (int k = c.from; k < count; k++)
                {
                    runs.CounterPress("open");
                    yield return 1.1f;
                    var shown = OpenSheet(runs);
                    if (shown != null)
                    {
                        looked++;
                        var hits = SheetBlockers(shown, c.kiosk, player);
                        if (hits.Count > 0) blocked.Add($"{runs.CounterFocus}: {string.Join(", ", hits)}");
                        if (c.name == "Dispatch" && runs.CounterFocus == "travel") GameViewShot("sheet-dispatch-travel.png");
                        if (c.name == "the Archive" && runs.CounterFocus == "relay") GameViewShot("sheet-archive-relay.png");
                        yield return 0.3f; // (a shot lands a frame or two later: before the sheet's put back)
                    }
                    runs.CounterPress("back");
                    yield return 0.8f;
                    runs.CounterPress("right");
                    yield return 0.15f;
                }
                Check(looked == count - c.from && blocked.Count == 0,
                      $"at {c.name}'s counter, nothing is drawn over what opens: {looked} of its {count - c.from} things up close, each whole" +
                      (blocked.Count > 0 ? $"; in front: {string.Join("; ", blocked)}" : ""));
                runs.CounterPress("back");
                for (int i = 0; i < 20 && runs.CounterOpen; i++) yield return 0.25f;
                yield return 0.6f;
            }
        }

        // The sheet or book open up close at whichever counter is open (null none).
        static RectTransform OpenSheet(RunDirector runs)
        {
            if (runs.DispatchSheet != null && runs.DispatchSheet.Shown) return runs.DispatchSheet.Rect;
            if (runs.ArchiveBookOpen != null && runs.ArchiveBookOpen.gameObject.activeInHierarchy) return runs.ArchiveBookOpen.Rect;
            if (runs.ArchiveSheet != null && runs.ArchiveSheet.Shown) return runs.ArchiveSheet.Rect;
            if (runs.UpgradeSheet != null && runs.UpgradeSheet.Shown) return runs.UpgradeSheet.Rect;
            if (runs.ArcadeSheet != null && runs.ArcadeSheet.Shown) return runs.ArcadeSheet.Rect;
            return null;
        }

        /// <summary>
        /// What's drawn in front of a sheet held up close, as the camera sees it: rays from the camera through 9 x 11 points
        /// spread over it, each against every mesh drawn at the kiosk (its booth, the things on its counter, the keeper's
        /// body) and Repo Man's. The names of those a ray meets before the sheet; none, and the sheet shows whole.
        /// </summary>
        static List<string> SheetBlockers(RectTransform sheet, Kiosk kiosk, PlayerController player)
        {
            var found = new List<string>();
            var cam = Camera.main;
            if (cam == null || sheet == null) return found;
            var meshes = new List<(string name, Vector3[] v, int[] t, Matrix4x4 toLocal)>();
            var baked = new List<Mesh>();
            void Add(Renderer r, Mesh mesh, Matrix4x4 toWorld)
            {
                if (mesh == null || !r.enabled || !r.gameObject.activeInHierarchy) return;
                var at = r.transform;
                string name = at.name;
                for (var up = at.parent; up != null && up != kiosk.transform; up = up.parent) name = up.name + "/" + name;
                meshes.Add((name, mesh.vertices, mesh.triangles, toWorld.inverse));
            }
            foreach (var r in kiosk.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) Add(r, mf.sharedMesh, r.transform.localToWorldMatrix);
            }
            var skinned = new List<SkinnedMeshRenderer>(kiosk.GetComponentsInChildren<SkinnedMeshRenderer>());
            if (player.character != null && player.character.Body != null) skinned.Add(player.character.Body);
            foreach (var s in skinned)
            {
                var m = new Mesh();
                s.BakeMesh(m, true);
                baked.Add(m);
                Add(s, m, Matrix4x4.TRS(s.transform.position, s.transform.rotation, Vector3.one));
            }
            var c = new Vector3[4];
            sheet.GetWorldCorners(c); // bottom left, top left, top right, bottom right
            var eye = cam.transform.position;
            for (int i = 0; i < 9; i++)
                for (int j = 0; j < 11; j++)
                {
                    float u = 0.02f + 0.96f * i / 8f, w = 0.02f + 0.96f * j / 10f;
                    var p = Vector3.Lerp(Vector3.Lerp(c[0], c[3], u), Vector3.Lerp(c[1], c[2], u), w);
                    foreach (var (name, v, t, toLocal) in meshes)
                        if (!found.Contains(name) && SegmentHits(v, t, toLocal.MultiplyPoint3x4(eye), toLocal.MultiplyPoint3x4(p))) found.Add(name);
                }
            foreach (var m in baked) Object.DestroyImmediate(m);
            return found;
        }

        // Whether a segment (its start, and its end just short of it) crosses any of a mesh's triangles.
        static bool SegmentHits(Vector3[] v, int[] t, Vector3 from, Vector3 to)
        {
            var d = to - from;
            float len = d.magnitude;
            if (len < 1e-5f) return false;
            float stop = 1f - 0.003f / len; // (a hair short of the sheet itself)
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                Vector3 a = v[t[k]], e1 = v[t[k + 1]] - a, e2 = v[t[k + 2]] - a;
                var pv = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, pv);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                var tv = from - a;
                float bu = Vector3.Dot(tv, pv) * inv;
                if (bu < 0f || bu > 1f) continue;
                var qv = Vector3.Cross(tv, e1);
                float bv = Vector3.Dot(d, qv) * inv;
                if (bv < 0f || bu + bv > 1f) continue;
                float s = Vector3.Dot(e2, qv) * inv;
                if (s > 0f && s < stop) return true;
            }
            return false;
        }

        // Going into buildings (the Nov 26 playtest: he hung in the air on coming in, then settled): three of Repo City's
        // towers on foot and one from the board, then two of Toronto's the same ways, each a first visit. From the frame he's
        // inside, his feet (his body as drawn) against the lobby's floor, frame by frame. And from the frame he can move there,
        // out of the door-opening and walking (the Nov 29 playtest: he glided into every lobby, still opening the door).
        static IEnumerator EntryChecks(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var doors = game.city.Doors;
            var results = new List<string>();
            float worst = 0f, leastSwing = float.MaxValue;
            int entries = 0, walking = 0;
            for (int k = 0; k < 4 && doors != null && doors.Count > 0; k++)
            {
                var door = doors[(k * doors.Count / 4 + 3) % doors.Count];
                var probe = new EntryProbe();
                yield return probe.Run(game, player, interiorField, door, ride: k == 3);
                results.Add($"{game.city.City.repos[door.repoIndex].id} {(k == 3 ? "from the board" : "on foot")}: {probe}");
                worst = Mathf.Max(worst, probe.Off);
                entries += probe.Inside ? 1 : 0;
                walking += probe.Walking ? 1 : 0;
                leastSwing = Mathf.Min(leastSwing, probe.Swing);
                yield return LeaveTower(game, player, interiorField);
                yield return 0.5f;
            }
            var toronto = System.Array.Find(game.Real.Index.cities, c => c.slug == "toronto");
            game.StartCoroutine(game.Travel(toronto));
            yield return 0.3f;
            for (int i = 0; i < 240 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 1.0f;
            for (int k = 0; k < 2 && game.InRealCity && k < game.Real.Doors.Count; k++)
            {
                var door = game.Real.Doors[k];
                var probe = new EntryProbe();
                yield return probe.Run(game, player, interiorField, door, ride: k == 1);
                results.Add($"Toronto, {game.city.City.repos[door.repoIndex].id} {(k == 1 ? "from the board" : "on foot")}: {probe}");
                worst = Mathf.Max(worst, probe.Off);
                entries += probe.Inside ? 1 : 0;
                walking += probe.Walking ? 1 : 0;
                leastSwing = Mathf.Min(leastSwing, probe.Swing);
                yield return LeaveTower(game, player, interiorField);
                yield return 0.5f;
            }
            foreach (var r in results) report.AppendLine("INFO  entry: " + r);
            Check(entries == 6 && worst <= EntryProbe.Standing,
                  $"in through six doors (Repo City and Toronto, on foot and stepping off the board), his feet are on the floor: on the street (its surface, 3 cm up), from " +
                  $"the first frame inside the lobby, and after a few steps (at most {worst * 100f:0.0} cm off it; within {EntryProbe.Standing * 100f:0} cm is standing)");
            if (entries == 0) leastSwing = 0f;
            Check(entries == 6 && walking == 6 && leastSwing >= EntryProbe.Stride,
                  $"through the same six doors, from the frame he can move in the lobby he's out of the door-opening, standing in the walk blend " +
                  $"({walking} of 6), and his first steps there are a walk, not a glide: his feet swing {leastSwing * 100f:0} cm or more front to back " +
                  $"(a pose held while he moves swings under {EntryProbe.Stride * 100f:0})");
        }

        /// <summary>One way in through a door, as a player goes in: 1.4 m out from it, E; then his feet over the floor, from
        /// the first frame inside for 1.5 s (as drawn: his body baked each frame, its lowest point); and from the frame he can
        /// move inside, whether he's in the walk blend, and how far his feet swing in his first steps.</summary>
        class EntryProbe
        {
            /// <summary>His feet this near the floor (over or into it) are standing on it: the idle pose's own foot lift.</summary>
            public const float Standing = 0.03f;
            /// <summary>Walking, his feet pass each other at least this far front to back over his first steps; a pose held
            /// while he moves (the door-opening, gliding) swings them far less.</summary>
            public const float Stride = 0.25f;
            /// <summary>In the walk blend from the first frame he can move inside, every frame after it through his first steps.</summary>
            public bool Walking => Inside && ControlSeen && WalkingAtControl && OutOfWalk == 0;
            public bool ControlSeen, WalkingAtControl;
            public int OutOfWalk, ControlFrames;
            public float ControlAfter, Swing;
            public string ClipAtControl = "-";
            public bool Inside;
            public float Highest = float.MinValue, Lowest = float.MaxValue, First, SettledAfter = -1f;
            /// <summary>The farthest his feet were off the floor (over or under it) anywhere it measured.</summary>
            public float Off => !Inside ? 1f : Mathf.Max(Mathf.Max(Highest, -Lowest), Mathf.Max(Mathf.Abs(Street - RepoCityGame.StreetRaise), Mathf.Abs(Walked)));
            public int Frames, Airborne;
            readonly StringBuilder trace = new StringBuilder();

            public IEnumerator Run(RepoCityGame game, PlayerController player, FieldInfo interiorField, CityDoors.Door door, bool ride)
            {
                player.SetRiding(false);
                var cc = player.GetComponent<CharacterController>();
                var baked = new Mesh();
                var body = player.character != null ? player.character.Body : null;
                // Up to the door: on foot from 6 m out, or on the board from 14 m out, stepping off at the door (H, then E).
                player.Teleport(door.position + door.outward * (ride ? 14f : 6f) + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                yield return 0.4f;
                if (ride) { player.SetRiding(true); yield return 0.4f; }
                player.TestDriving = true;
                player.TestMove = new Vector2(0f, 1f);
                double walk = EditorApplication.timeSinceStartup;
                while (EditorApplication.timeSinceStartup - walk < 6.0 && Vector3.Distance(Flat(player.transform.position), Flat(door.position)) > 1.6f) yield return null;
                player.TestMove = Vector2.zero;
                yield return 0.4f;
                player.TestDriving = false;
                if (ride) { player.SetRiding(false); yield return null; }
                Street = Feet(body, baked) - Ground(player.transform.position);
                StreetY = player.transform.position.y - Ground(player.transform.position);
                player.Current?.run?.Invoke();
                for (int i = 0; i < 600 && interiorField.GetValue(game) == null; i++) yield return null;
                var inside = interiorField.GetValue(game) as Interior;
                Inside = inside != null;
                if (!Inside) yield break;
                float floor = inside.spawn.y - 0.05f;
                double t0 = EditorApplication.timeSinceStartup;
                while (EditorApplication.timeSinceStartup - t0 < 1.5)
                {
                    float feet = Feet(body, baked) - floor;
                    if (Frames == 0) First = feet;
                    Highest = Mathf.Max(Highest, feet);
                    Lowest = Mathf.Min(Lowest, feet);
                    if (!cc.isGrounded) Airborne++;
                    if (Mathf.Abs(feet) > Standing) SettledAfter = -1f;
                    else if (SettledAfter < 0f) SettledAfter = (float)(EditorApplication.timeSinceStartup - t0);
                    if (Frames < 12 || Frames % 10 == 0)
                        trace.Append($"{(EditorApplication.timeSinceStartup - t0) * 1000:0}ms {feet * 100f:0.0}cm{(cc.isGrounded ? "" : " air")} " +
                                     $"y{(player.transform.position.y - floor) * 100f:0.0}; ");
                    Control(player, t0);
                    Frames++;
                    yield return null;
                }
                for (double w = EditorApplication.timeSinceStartup; player.Frozen && EditorApplication.timeSinceStartup - w < 2.0; ) yield return null;
                Control(player, t0);
                // A few steps into the lobby, then standing again: his feet's gap front to back each frame as he goes (walking,
                // they pass each other; a pose held while he moves keeps them where they are).
                var footL = Bone(player.character, "foot_l");
                var footR = Bone(player.character, "foot_r");
                float ahead = 0f, behind = 0f;
                bool gaps = false;
                player.TestDriving = true;
                player.TestMove = new Vector2(0f, 1f);
                double s0 = EditorApplication.timeSinceStartup;
                while (EditorApplication.timeSinceStartup - s0 < 0.7)
                {
                    yield return null;
                    Control(player, t0);
                    if (footL == null || footR == null) continue;
                    float gap = Vector3.Dot(footL.position - footR.position, player.transform.forward);
                    if (!gaps) { ahead = behind = gap; gaps = true; }
                    ahead = Mathf.Max(ahead, gap);
                    behind = Mathf.Min(behind, gap);
                }
                Swing = ahead - behind;
                player.TestMove = Vector2.zero;
                yield return 0.5f;
                player.TestDriving = false;
                Walked = Feet(body, baked) - floor;
                WalkedY = player.transform.position.y - floor;
                Object.DestroyImmediate(baked);
            }

            public float Street, StreetY, Walked, WalkedY;

            // Each frame from the first he can move inside: whether he's in the walk blend (CodeCharacter.Standing: no action
            // playing, nor blending into or out of one).
            void Control(PlayerController player, double t0)
            {
                if (player.Frozen) return;
                var c = player.character;
                bool walking = c == null || c.Standing;
                ControlFrames++;
                if (ControlSeen) { if (!walking) OutOfWalk++; return; }
                ControlSeen = true;
                ControlAfter = (float)(EditorApplication.timeSinceStartup - t0);
                WalkingAtControl = walking;
                ClipAtControl = Clip(c);
            }

            // What his animator's playing: the walk blend, or the door-opening and how far through it.
            static string Clip(CodeCharacter c)
            {
                if (c == null || c.Animator == null) return "-";
                var s = c.Animator.GetCurrentAnimatorStateInfo(0);
                string clip = s.IsName("Locomotion") ? "the walk blend" : s.IsName("open-door") ? $"the door-opening, {s.normalizedTime * 100f:0}% through" : "another clip";
                return c.Animator.IsInTransition(0) ? clip + ", blending" : clip;
            }

            static Transform Bone(CodeCharacter c, string name)
            {
                if (c == null || c.Body == null) return null;
                foreach (var b in c.Body.bones) if (b != null && b.name == name) return b;
                return null;
            }

            static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

            // The ground under a point (the top of whatever's under it).
            static float Ground(Vector3 at) =>
                Physics.Raycast(at + Vector3.up * 1.0f, Vector3.down, out var hit, 5f, ~(1 << 8), QueryTriggerInteraction.Ignore) ? hit.point.y : at.y;

            // The lowest point of his body as drawn this frame (world height).
            static float Feet(SkinnedMeshRenderer body, Mesh baked)
            {
                if (body == null) return 0f;
                body.BakeMesh(baked, true);
                var m = Matrix4x4.TRS(body.transform.position, body.transform.rotation, Vector3.one);
                float low = float.MaxValue;
                foreach (var v in baked.vertices) low = Mathf.Min(low, m.MultiplyPoint3x4(v).y);
                return low;
            }

            public override string ToString() =>
                !Inside ? "never got inside" :
                $"on the street before: feet {Street * 100f:0.0} cm (him {StreetY * 100f:0.0}); inside, feet {First * 100f:0.0} cm over the floor at first, {Lowest * 100f:0.0} to {Highest * 100f:0.0} cm, " +
                $"standing after {(SettledAfter < 0f ? "never" : $"{SettledAfter:0.00} s")}, after a few steps {Walked * 100f:0.0} cm (him {WalkedY * 100f:0.0}), " +
                $"{Airborne} of {Frames} frames off the ground; he can move {(ControlSeen ? $"{ControlAfter:0.00} s in, in {ClipAtControl} then" : "never")}, " +
                $"out of the walk blend {OutOfWalk} of {ControlFrames} frames since, his feet swinging {Swing * 100f:0} cm front to back in his first steps; {trace}";
        }

        // STREAKFALL, the plaza's arcade machine: E at the cabinet plays it (the commits are the city's real open issues), a
        // full week ships into the year graph, SHIFT stashes once a drop, the quarter fills, and the best goes in the save.
        static IEnumerator Arcade(RepoCityGame game, PlayerController player)
        {
            var machine = game.Arcade;
            if (machine == null) { Check(false, "the STREAKFALL cabinet is on the plaza"); yield break; }
            var runs = game.Runs;
            player.Teleport(machine.Spot + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  STREAKFALL"), $"at the STREAKFALL kiosk's counter the prompt reads \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            yield return 1.2f;
            for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f; // (Combo waits for his line)
            yield return 0.3f;
            var things = runs.ArcadeItems;
            var combo = runs.ArcadeKiosk.Keeper;
            for (int i = 0; i < 20 && !(combo.Attending && combo.AtCounter); i++) yield return 0.25f;
            Check(runs.ArcadeCounterOpen && runs.CounterOpen && things != null && things.Count == 3 && runs.CounterPicked == "play" &&
                  runs.KeeperSaid.Length > 0 && !StreakfallMachine.IsOpen && !player.character.Body.enabled && combo.Attending && combo.AtCounter &&
                  combo.Character.Animator.cullingMode == AnimatorCullingMode.AlwaysAnimate && runs.KeeperSpokeAway == 0,
                  $"E at the counter: his view goes to it, with PLAY, BEST and HOW TO on it; Combo comes to the counter " +
                  $"({combo.transform.localPosition.x:0.00}, {combo.transform.localPosition.z:0.00}), drawn there (always animated while attending), " +
                  $"and only then says \"{runs.KeeperSaid}\"");
            GameViewShot("arcade-counter.png");
            {
                // Combo's voice: every one of the lines recorded, and the greeting playing now.
                var lines = new List<string>();
                foreach (var id in StoryLines.Ids) if (StoryLines.IsKeepers(id) == "Combo") lines.Add(id);
                var silent = lines.FindAll(id => !VoiceLines.Has(id));
                Check(lines.Count >= 15 && silent.Count == 0 && runs.ArcadeKiosk.Keeper.Speaking,
                      $"Combo speaks in a voice of Combo's own: all {lines.Count} lines are recorded{(silent.Count > 0 ? $" (not: {string.Join(", ", silent)})" : "")}, " +
                      "and the greeting is playing");
            }
            yield return 0.4f;
            runs.CounterPress("open");
            yield return 0.6f;
            var play = machine.Game;
            {
                // A Chinese title (a repo's real open issue) falls in Repo City Han: a browser can't lend the Latin font its glyphs.
                string falling = play?.Current?.message;
                string han = machine.TestShowHan();
                yield return 0.2f;
                Check(han.Length > 0 && machine.NowFont == GameFonts.Han,
                      $"a commit with a Chinese title draws in Repo City Han (\"{han}\"); titles with emoji are left out of the cabinet");
                if (play?.Current != null && falling != null) play.Current.message = falling;
            }
            Check(StreakfallMachine.IsOpen && play != null && player.Frozen && game.Runs.MenuOpen && play.Current != null && play.Current.message.Contains("#") &&
                  runs.KeeperSaid == StoryLines.Get("combo.play"),
                  $"E on PLAY opens the game over everything, as before; the first commit is a real open issue: \"{play?.Current?.hash} {play?.Current?.message}\"");
            GameViewShot("arcade.png");
            if (play == null) yield break;
            // A week ships: the bottom row full but one cell, and a one-cell commit dropped into the gap.
            play.TestAlmostFull(0, 3);
            play.Current.cells = new[] { new Streakfall.Cell(0, 0) };
            play.Current.shades = new byte[] { 4 };
            for (int i = 0; i < 6 && play.X != 3; i++) play.Move(play.X < 3 ? 1 : -1);
            play.HardDrop();
            yield return 0.7f;
            Check(play.WeeksShipped == 1 && play.Year.Count == 1 && play.Contributions > 0 && play.Streak == 1,
                  $"a full week ships into the year graph: {play.Contributions} contributions, a streak of {play.Streak}");
            GameViewShot("arcade-week.png");
            var held = play.Current;
            Check(play.Stash() && play.Stashed == held && !play.Stash(), "SHIFT stashes the commit, once a drop");
            for (int i = 0; i < 400 && !play.Over; i++) { play.HardDrop(); yield return 0.03f; }
            Check(play.Over, $"dropping without looking fills the quarter: over after {play.Commits} commits");
            int score = play.Contributions;
            machine.TestClose();
            yield return 0.6f;
            Check(!StreakfallMachine.IsOpen && runs.ArcadeCounterOpen && player.Frozen && game.Runs.Store.Data.arcadeBest >= score &&
                  runs.KeeperSaid == StoryLines.Get("combo.newbest") && things[1].TagText.Contains($"{game.Runs.Store.Data.arcadeBest:N0}"),
                  $"Esc leaves the game for the counter; the best game ({game.Runs.Store.Data.arcadeBest} contributions) is in the save and on BEST's tag, " +
                  $"and Combo says \"{runs.KeeperSaid}\"");
            runs.CounterPress("right");
            yield return 0.2f;
            runs.CounterPress("open");
            yield return 1.0f;
            var card = runs.ArcadeSheet;
            Check(runs.CounterFocus == "best" && card != null && card.Shown && card.BodyText.Contains($"Best game: {game.Runs.Store.Data.arcadeBest:N0} contributions"),
                  $"BEST up close: \"{card?.BodyText.Split('\n')[0]}\"");
            GameViewShot("arcade-best.png");
            yield return 0.4f;
            runs.CounterPress("back");
            yield return 0.8f;
            runs.CounterPress("right");
            yield return 0.2f;
            runs.CounterPress("open");
            yield return 1.0f;
            var howto = runs.ArcadeSheet;
            Check(runs.CounterFocus == "how" && howto != null && howto.Shown && howto.TitleText == "How to play" && runs.KeeperSaid == StoryLines.Get("combo.howto"),
                  $"HOW TO up close: the keys on a card; Combo says \"{runs.KeeperSaid}\"");
            GameViewShot("arcade-howto.png");
            yield return 0.4f;
            runs.CounterPress("back");
            yield return 0.8f;
            runs.CounterPress("back");
            for (int i = 0; i < 12 && (runs.ArcadeCounterOpen || player.Frozen); i++) yield return 0.25f;
            Check(!runs.ArcadeCounterOpen && !runs.CounterOpen && !player.Frozen && player.character.Body.enabled,
                  "Esc puts the card back, and again leaves the counter: his own view again");
        }

        // ---------- the simulation (parttest sim): every level played the way a player gets around ----------

        // Every puzzle layout is solvable (its own solution solves it, and Lights Out's also by elimination), every story
        // mission is played from Dispatch to its commit with Repo Man riding and walking (never teleported) to each
        // objective and each uplink, and in every city each mast, reading and ghost stop of the side content is walked to.
        static IEnumerator Simulation(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            SimPuzzles();
            var store = game.Runs.Store;
            for (int i = 0; i < 8 && MissionBook.Next(store.Data) != null; i++)
            {
                var m = MissionBook.Next(store.Data);
                yield return SimMission(game, player, interiorField, m);
                if (!store.Data.missionsDone.Contains(m.id)) { MissionBook.Complete(store.Data, m); store.Save(); } // on to the next anyway
            }
            foreach (var slug in new[] { "toronto", "palo-alto", "san-francisco", "new-york-city", "hangzhou", "dubai", "sydney", "washington-dc" })
            {
                var entry = game.Real.Index?.cities == null ? null : Array.Find(game.Real.Index.cities, c => c.slug == slug);
                if (entry == null) { Check(false, $"{slug} is baked"); continue; }
                yield return SimCity(game, player, entry);
            }
        }

        static void SimPuzzles()
        {
            for (int i = 0; i < LightsOutBoard.Layouts.Length; i++)
            {
                var b = new LightsOutBoard(i);
                bool startsSolved = b.Solved;
                var elimination = LightsOutByElimination(b);
                foreach (var p in b.Solution) b.Press(p.x, p.y);
                var c = new LightsOutBoard(i);
                if (elimination != null) foreach (var p in elimination) c.Press(p.x, p.y);
                Check(!startsSolved && b.Solved && elimination != null && c.Solved,
                      $"merge console (Lights Out) layout {i + 1}: solved by its {b.Solution.Count} presses, and by elimination in {elimination?.Count ?? 0}");
            }
            for (int i = 0; i < PipesBoard.LayoutCount; i++)
            {
                var b = new PipesBoard(i);
                bool startsSolved = b.Solved;
                var solution = b.Solution;
                foreach (var p in solution) b.Press(p.x, p.y);
                Check(!startsSolved && b.Solved && b.LitCount == PipesBoard.Size * PipesBoard.Size,
                      $"link console (Net) layout {i + 1}: starts broken, and {solution.Count} turns light every tile with no loose ends");
                // The hints' solver against a search of every way the board links: the same fewest turns, and following
                // its way links it.
                var c = new PipesBoard(i);
                int ways = LinkedWays(c, out int fewest);
                var path = c.Shortest();
                foreach (var p in path) c.Press(p.x, p.y);
                Check(ways == 1 && path.Count == fewest && c.Solved && c.TurnsLeft == 0,
                      $"link console layout {i + 1}: links exactly {ways} way; the hints' way is {path.Count} turns (a full search's fewest: {fewest}), and it links");
            }
            // The playtest's link board (Nov 23: layout 2, 241 turns in, 1 of 25 linked), tile by tile from the screenshot.
            var seen = new[] { 6, 10, 10, 10, 12, 3, 12, 6, 10, 12, 6, 3, 4, 2, 9, 6, 9, 2, 13, 14, 1, 11, 10, 9, 2 };
            var played = new PipesBoard(1);
            bool matches = true;
            for (int k = 0; k < seen.Length; k++)
            {
                int x = k % PipesBoard.Size, y = k / PipesBoard.Size, turns = PipesBoard.TurnsBetween(played[x, y], seen[k]);
                matches &= turns >= 0;
                for (int t = 0; t < turns; t++) played.Press(x, y);
            }
            int playedLeft = played.TurnsLeft;
            foreach (var p in played.Shortest()) played.Press(p.x, p.y);
            Check(matches && playedLeft == 23 && played.Solved,
                  $"the playtest's link board (241 turns in, 1 of 25 linked) was {playedLeft} turns from linked, and the hints' way links it");
            // An island: on a linked board, four corner tiles turned into a closed square that links to nothing else.
            var isle = new PipesBoard(1);
            foreach (var p in isle.Shortest()) isle.Press(p.x, p.y);
            bool linkedNoIsland = isle.Solved && !isle.HasIsland;
            foreach (var (x, y, faces) in new[] { (0, 1, PipesBoard.Right | PipesBoard.Down), (1, 1, PipesBoard.Down | PipesBoard.Left),
                                                  (0, 2, PipesBoard.Up | PipesBoard.Right), (1, 2, PipesBoard.Up | PipesBoard.Left) })
                for (int t = PipesBoard.TurnsBetween(isle[x, y], faces); t > 0; t--) isle.Press(x, y);
            Check(linkedNoIsland && isle.HasIsland && !isle.Lit(0, 1) && !isle.Solved,
                  "a linked board has no island; four corners turned into a closed square make one (dark, linked only to each other)");
        }

        // Every way a link board's tiles can face that links them all, searched without PipesBoard's own solver: each
        // tile in each distinct way it can face, row by row, meeting the tiles above and to its left and pointing nowhere
        // off the board, then every tile reached from the source. How many ways, and the fewest turns to one.
        static int LinkedWays(PipesBoard board, out int fewest)
        {
            const int n = PipesBoard.Size;
            var faces = new int[n * n];
            int ways = 0, best = int.MaxValue;
            void Place(int i, int cost)
            {
                if (i == n * n)
                {
                    if (ReachesEveryTile(faces)) { ways++; best = Mathf.Min(best, cost); }
                    return;
                }
                int x = i % n, y = i / n, t = board[x, y];
                var tried = new HashSet<int>();
                for (int k = 0; k < 4; k++, t = PipesBoard.Turn(t))
                {
                    if (!tried.Add(t)) continue; // fewer turns face this way already
                    bool up = (t & PipesBoard.Up) != 0, right = (t & PipesBoard.Right) != 0, down = (t & PipesBoard.Down) != 0, left = (t & PipesBoard.Left) != 0;
                    if ((y == 0 && up) || (y == n - 1 && down) || (x == 0 && left) || (x == n - 1 && right)) continue;
                    if (x > 0 && left != ((faces[i - 1] & PipesBoard.Right) != 0)) continue;
                    if (y > 0 && up != ((faces[i - n] & PipesBoard.Down) != 0)) continue;
                    faces[i] = t;
                    Place(i + 1, cost + k);
                }
            }
            Place(0, 0);
            fewest = best;
            return ways;
        }

        // From the source through pipe ends that meet (the search keeps every end on the board and met), every tile.
        static bool ReachesEveryTile(int[] faces)
        {
            const int n = PipesBoard.Size;
            var seen = new bool[n * n];
            var stack = new Stack<int>();
            int source = PipesBoard.SourceCell.y * n + PipesBoard.SourceCell.x, count = 1;
            seen[source] = true;
            stack.Push(source);
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % n, y = i / n;
                foreach (var (bit, dx, dy) in new[] { (PipesBoard.Up, 0, -1), (PipesBoard.Right, 1, 0), (PipesBoard.Down, 0, 1), (PipesBoard.Left, -1, 0) })
                {
                    if ((faces[i] & bit) == 0) continue;
                    int j = (y + dy) * n + x + dx;
                    if (seen[j]) continue;
                    seen[j] = true;
                    count++;
                    stack.Push(j);
                }
            }
            return count == n * n;
        }

        // Lights Out over GF(2): the presses that clear this board, found without its stored solution (null if none).
        static List<Vector2Int> LightsOutByElimination(LightsOutBoard board)
        {
            const int n = LightsOutBoard.Size, cells = n * n;
            var rows = new bool[cells, cells + 1];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int r = y * n + x;
                    foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int px = x + dx, py = y + dy;
                        if (px >= 0 && py >= 0 && px < n && py < n) rows[r, py * n + px] = true;
                    }
                    rows[r, cells] = board[x, y];
                }
            int row = 0;
            var pivotOf = new int[cells];
            for (int i = 0; i < cells; i++) pivotOf[i] = -1;
            for (int col = 0; col < cells && row < cells; col++)
            {
                int pick = -1;
                for (int r = row; r < cells; r++) if (rows[r, col]) { pick = r; break; }
                if (pick < 0) continue;
                for (int k = 0; k <= cells; k++) { bool t = rows[row, k]; rows[row, k] = rows[pick, k]; rows[pick, k] = t; }
                for (int r = 0; r < cells; r++)
                    if (r != row && rows[r, col])
                        for (int k = 0; k <= cells; k++) rows[r, k] ^= rows[row, k];
                pivotOf[col] = row;
                row++;
            }
            for (int r = row; r < cells; r++) if (rows[r, cells]) return null; // no solution
            var presses = new List<Vector2Int>();
            for (int col = 0; col < cells; col++)
                if (pivotOf[col] >= 0 && rows[pivotOf[col], cells]) presses.Add(new Vector2Int(col % n, col / n));
            return presses;
        }

        static int simShots;
        /// <summary>How fast the simulation's walks run (2: twice as fast; the timing audit walks at 1, the way a player does,
        /// so his lines keep their real pace against Repo Man's).</summary>
        static float SimScale = 2f;

        // One walk, the way a player gets there; its line in the report.
        static IEnumerator SimWalk(PlayerController player, StreetGraph graph, string name, Vector3 target, float reach, List<string> failed)
        {
            var r = new RouteWalker.Result { name = name };
            Time.timeScale = SimScale;
            yield return RouteWalker.Go(player, graph, target, reach, r);
            Time.timeScale = 1f;
            if (!r.reached)
            {
                simShots++;
                GameViewShot($"sim-stuck-{simShots}.png");
                failed.Add(r.ToString() + $" [Screenshots/sim-stuck-{simShots}.png]");
                yield return null; // the shot is taken at the frame's end: before whatever comes next changes the view
            }
            Check(r.reached, r.reached ? r.ToString() : failed[failed.Count - 1]);
        }

        static IEnumerator SimMission(RepoCityGame game, PlayerController player, FieldInfo interiorField, MissionDef m)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            var failed = new List<string>();
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Story);
            yield return 1.4f;
            runs.DispatchStory();
            yield return WaitActive(session, player);
            yield return 1.2f;
            if (session.Mission?.id != m.id || !game.InRealCity) { Check(false, $"mission {m.number} ({m.title}) deploys"); yield break; }
            // The way, not the fight: no Overwriters and no storms while he walks.
            foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a);
            runs.Squad.enabled = false;
            runs.Field.enabled = false;
            var graph = runs.Streets;
            string where = $"mission {m.number} ({m.city})";

            // The objectives: contracts (in through the tower's door, the fix inside, any console solved), pages, the
            // tower page, the mast, the shard.
            foreach (var contract in new List<ContractInstance>(session.Contracts))
            {
                if (contract.Complete) continue;
                int repo = Array.FindIndex(game.city.City.repos, r => r.id == contract.Def.repo);
                if (repo < 0 || !game.Real.TryDoor(repo, out var door)) { Check(false, $"{where}: {contract.Def.repo}'s tower has a door"); continue; }
                yield return SimWalk(player, graph, $"{where}: to the door of {contract.Def.repo}", door.position + door.outward * 1.4f, 1.6f, failed);
                yield return EnterTower(game, player, interiorField, repo);
                var inside = interiorField.GetValue(game) as Interior;
                var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
                if (crack != null)
                {
                    player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation); // inside: our own floors, always walkable
                    yield return 0.6f;
                    player.Current?.run?.Invoke();
                    yield return 0.6f;
                    if (runs.Console != null && runs.Console.IsOpen && runs.Console.Board != null)
                        foreach (var press in runs.Console.Board.Solution) { runs.Console.TestPress(press.x, press.y); yield return 0.15f; }
                    if (runs.Pipes != null && runs.Pipes.IsOpen && runs.Pipes.Board != null)
                        foreach (var press in runs.Pipes.Board.Solution) { runs.Pipes.TestPress(press.x, press.y); yield return 0.1f; }
                    for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.25f;
                    Check(crack.bug.Fixed, $"{where}: {contract.Def.repo}'s crack is fixed{(m.HasPuzzle ? $" at its {m.puzzle} console" : "")}");
                }
                else Check(false, $"{where}: inside {contract.Def.repo}, a crack to fix");
                yield return LeaveTower(game, player, interiorField);
            }
            if (session.PagesNeeded > 0 && m.TowerPage && runs.TowerPageDoor(out var pageDoor, out int pageRepo))
            {
                yield return SimWalk(player, graph, $"{where}: to the {m.pageTower} tower's door", pageDoor, 2.2f, failed);
                yield return EnterTower(game, player, interiorField, pageRepo);
                yield return 0.6f;
                Check(session.PagesFound >= 1, $"{where}: page {m.pageNumber} is found inside");
                yield return LeaveTower(game, player, interiorField);
            }
            else if (session.PagesNeeded > 0)
                for (int i = 0; i < runs.PagesPlaced; i++)
                    if (runs.PageSpot(i, out var pageAt))
                    {
                        yield return SimWalk(player, graph, $"{where}: to report page {i + 1}", pageAt, 2f, failed);
                        runs.TakePage(i);
                        yield return 0.3f;
                    }
            if (session.TransmitterNeeded && runs.MastSpot(0, out var mastAt, out var mastName))
            {
                yield return SimWalk(player, graph, $"{where}: to the mast at {mastName}", mastAt, 2.8f, failed);
                runs.TestSilence = true;
                for (int i = 0; i < 80 && session.TransmitterNeeded && !session.ExtractionOpen; i++) yield return 0.25f;
                runs.TestSilence = false;
            }
            if (session.ShardNeeded && runs.ShardSpot(out var shardAt))
            {
                yield return SimWalk(player, graph, $"{where}: to the Core Shard at {m.shard}", shardAt, 2.2f, failed);
                runs.TakeShard();
                yield return 1.5f;
                foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a); // the quiet breaks: send them off again
                runs.Squad.enabled = false;
                graph = runs.Streets;
            }
            for (int i = 0; i < 20 && !session.ExtractionOpen; i++) yield return 0.25f;
            Check(session.ExtractionOpen && runs.Exits.Count > 0, $"{where}: the objectives open {runs.Exits.Count} uplink(s): {runs.ExitPlacement}");

            // Every uplink, walked to from where the objectives left him (the far and last-chance ones too, open or not).
            RunDirector.Exit pushAt = null;
            foreach (var e in new List<RunDirector.Exit>(runs.Exits))
            {
                yield return SimWalk(player, graph, $"{where}: to the {e.Name.ToLowerInvariant()}", e.at, RunDirector.Radius - 0.8f, failed);
                if (e.open && Flat(player.transform.position - e.at) < RunDirector.Radius) pushAt = e;
            }
            // The push where he stands (or, with only the last-chance one, in the Final window).
            if (pushAt == null)
            {
                session.SetRemaining(session.Length / 9f - 1f);
                yield return 0.5f;
                pushAt = runs.Exits.Count > 0 ? runs.Exits[0] : null;
                foreach (var e in runs.Exits) if (e.open) pushAt = e;
            }
            if (pushAt != null)
            {
                if (m.ending) runs.TestEndingChoice = 0;
                yield return ExtractAt(game, player, pushAt);
            }
            Check(session.End == RunEnd.Extracted && store.Data.missionsDone.Contains(m.id),
                  $"{where}: extracted and complete{(failed.Count > 0 ? $" (NOT reached on foot: {failed.Count})" : ", every step reached on foot or board")}");
            // After mission 8: the choice, the ending and the credits.
            for (int i = 0; i < 6 && (runs.ScreenOpen || runs.ChoosingEnding); i++)
            {
                runs.DismissScreen();
                yield return 0.6f;
            }
            for (int i = 0; i < 20 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
            runs.Squad.enabled = true;
            runs.Field.enabled = true;
        }

        // A city's side content, walked from where free roam lets him out: every mast the story puts here (the side
        // masts too, built or not), the landmark reading, the ghost's start and each stop of its walk.
        static IEnumerator SimCity(RepoCityGame game, PlayerController player, RealCityEntry city)
        {
            var runs = game.Runs;
            var failed = new List<string>();
            game.StartCoroutine(game.Travel(city));
            for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 2.0f;
            if (!game.InRealCity) { Check(false, $"{city.name}: free roam starts"); yield break; }
            var arrival = player.transform.position;
            var arrivalTurn = player.transform.rotation;
            var graph = new StreetGraph(game.Real.Roads, RealCity.Origin, arrival, 6000f, joinPieces: true); // the whole city's streets, its pieces joined over open ground
            var places = new List<(string name, Vector3 at, float reach)>();
            foreach (var mast in WorldBook.Masts)
                if (mast.city == city.slug && runs.PlaceSpot(mast.landmark, out var at)) places.Add(($"{city.name}: the mast at {mast.landmark}", at, 2.8f));
            for (int i = 0; i < runs.ReadingCount; i++)
                if (runs.ReadingSpot(i, out var at, out int page)) places.Add(($"{city.name}: the reading (page {page})", at, 2.2f));
            var ghost = WorldBook.GhostIn(city.slug);
            if (ghost != null)
            {
                if (runs.PlaceSpot(ghost.start, out var start)) places.Add(($"{city.name}: {ghost.name} at {ghost.start}", start, 2.6f));
                foreach (var stop in ghost.stops)
                    if (runs.PlaceSpot(stop, out var at)) places.Add(($"{city.name}: {ghost.name}'s stop at {stop}", at, 5f));
                    else Check(false, $"{city.name}: {ghost.name}'s stop \"{stop}\" has a spot");
            }
            // Each from where free roam lets him out, so a spot that fails doesn't fail the ones after it.
            foreach (var (name, at, reach) in places)
            {
                player.Teleport(arrival, arrivalTurn);
                yield return 0.4f;
                yield return SimWalk(player, graph, name, at, reach, failed);
            }
            player.Teleport(arrival, arrivalTurn);
            yield return 0.4f;
            Check(failed.Count == 0, $"{city.name}: all {places.Count} side-content places reached on foot or board{(failed.Count > 0 ? $"; NOT: {string.Join("; ", failed)}" : "")}");

            // The city's side missions, finished the way a player does them (every lead is open after mission 8).
            var store = runs.Store;
            foreach (var side in WorldBook.Sides)
            {
                if (side.city != city.slug) continue;
                if (!WorldBook.SideDone(store.Data, side.id))
                {
                    if (side.kind == "ghost") yield return SimGhost(game, player, graph, city, failed);
                    else if (side.kind == "mast") yield return SimSideMast(game, player, graph, city, side, failed);
                    else if (side.kind == "rumor") yield return SimRumor(game, city, side);
                    yield return 0.8f;
                }
                Check(WorldBook.SideDone(store.Data, side.id), $"{city.name}: side mission {side.id}, {side.title} (a {side.kind}), completes");
            }
            game.StartCoroutine(game.ShiftFromRepo(null, game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1));
            for (int i = 0; i < 80 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
        }

        // A ghost's walk: to the ghost, listen, then after it from stop to stop until it's done.
        static IEnumerator SimGhost(RepoCityGame game, PlayerController player, StreetGraph graph, RealCityEntry city, List<string> failed)
        {
            var runs = game.Runs;
            if (!runs.GhostHere || !runs.GhostSpot(out var at)) { Check(false, $"{city.name}: the ghost is here to meet"); yield break; }
            string name = runs.GhostName;
            yield return SimWalk(player, graph, $"{city.name}: to {name}", at, 2.4f, failed);
            yield return 0.4f;
            var listen = player.Current;
            if (listen != null && listen.prompt.Contains("Listen")) listen.run();
            else { Check(false, $"{city.name}: by {name} the prompt offers to listen (it reads \"{listen?.prompt}\")"); yield break; }
            yield return 2f;
            for (int k = 0; k < 6 && runs.GhostHere && runs.GhostStep >= 0; k++)
            {
                int was = runs.GhostStep;
                if (!runs.GhostSpot(out var next)) break;
                yield return SimWalk(player, graph, $"{city.name}: after {name} to stop {was + 1}", next, 4.5f, failed);
                for (int i = 0; i < 24 && runs.GhostHere && runs.GhostStep == was; i++) yield return 0.25f;
            }
            yield return 2.5f;
        }

        // A side mast: built once its lead is open; walked to and silenced (it wakes two Overwriters: sent off here).
        static IEnumerator SimSideMast(RepoCityGame game, PlayerController player, StreetGraph graph, RealCityEntry city, SideDef side, List<string> failed)
        {
            var runs = game.Runs;
            var def = System.Linq.Enumerable.FirstOrDefault(WorldBook.Masts, x => x.side == side.id);
            int index = -1;
            for (int i = 0; i < runs.MastCount; i++) if (runs.MastSpot(i, out _, out var lm) && def != null && lm == def.landmark) index = i;
            if (index < 0 || !runs.MastSpot(index, out var at, out var landmark)) { Check(false, $"{city.name}: {side.id}'s mast stands (its lead is open)"); yield break; }
            yield return SimWalk(player, graph, $"{city.name}: to {side.id}'s mast at {landmark}", at, 2.8f, failed);
            runs.TestSilence = true;
            for (int i = 0; i < 80 && !WorldBook.SideDone(runs.Store.Data, side.id); i++)
            {
                foreach (var a in new List<Overwriter>(runs.Squad.Agents)) runs.Squad.Remove(a);
                yield return 0.25f;
            }
            runs.TestSilence = false;
        }

        // A rumor topic: its packets ride the streets toward him (one is caught the moment it's in reach); all three caught.
        static IEnumerator SimRumor(RepoCityGame game, RealCityEntry city, SideDef side)
        {
            var runs = game.Runs;
            var rumor = System.Linq.Enumerable.FirstOrDefault(WorldBook.Rumors, r => r.side == side.id);
            if (rumor == null) { Check(false, $"{city.name}: {side.id}'s rumor topic"); yield break; }
            for (int i = 0; i < 40 && runs.PacketCount == 0; i++) yield return 0.25f;
            Check(runs.PacketCount > 0, $"{city.name}: rumor packets ride the streets here ({runs.PacketCount})");
            for (int p = 1; p <= 3; p++) { runs.CatchById($"{rumor.topic}.p{p}"); yield return 0.5f; }
        }

        static IEnumerator OpenDispatch(RepoCityGame game, PlayerController player)
        {
            player.Teleport(game.Runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-game.Runs.DispatchKiosk.Facing));
            yield return 0.5f;
            player.Current?.run?.Invoke();
            // (Dispatch is a counter now: his view goes to it, then the thing picked out first comes up close)
            for (int i = 0; i < 20 && !game.Runs.CounterOpen; i++) yield return 0.1f;
            yield return 0.6f;
            game.Runs.CounterPress("open");
            yield return 0.9f;
            for (int i = 0; i < 60 && game.Runs.KeeperWaiting != null; i++) yield return 0.25f;
        }

        // His unprompted lines (RunDirector.Guide.cs). In free roam: a landmark the first time he's near it, nothing more
        // until the gap has passed, each one once a visit. On a run: a hint when he's stuck (not while the map's open), the
        // next only after the gap, the clock's warning at once; the run's Logbook page keeps them. On the plaza: the arcade.
        static IEnumerator GuideChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var comm = CommBox.Instance;
            IEnumerator Quiet()
            {
                comm.Silence();
                for (int i = 0; i < 20 && comm.IsOpen; i++) yield return 0.1f;
            }
            IEnumerator Heard(string id, float seconds, int start)
            {
                for (float t = 0f; t < seconds && runs.GuideLog.FindIndex(start, g => g.id == id) < 0; t += 0.25f) yield return 0.25f;
            }

            // Free roam in Toronto.
            yield return OpenDispatch(game, player);
            runs.DispatchTravel("toronto");
            for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            // A line already up (one of the plaza's, on the way to Dispatch) goes first: his word on the city waits its turn.
            string upFirst = comm.LineId;
            var visit = runs.LogNow;
            for (int i = 0; i < 60 && visit != null && !visit.said.Contains(StoryLines.Get("arrive.toronto")); i++) yield return 0.25f;
            Check(visit != null && visit.kind == "free" && visit.city == "Toronto" && visit.said.Contains(StoryLines.Get("arrive.toronto")),
                  $"free roam in Toronto opens a Logbook page, and he says where he is: \"{StoryLines.Get("arrive.toronto")}\"" +
                  (upFirst != null ? $" (after \"{upFirst}\", already up)" : "") + $" (page: {visit?.kind}, {visit?.city}, {visit?.said.Count} lines)");
            var marks = game.Real.Landmarks?.Landmarks;
            var cn = marks?.Find(l => l.name == "CN Tower");
            var square = marks?.Find(l => l.name == "Nathan Phillips Square");
            if (cn == null || square == null) { Check(false, "Toronto labels the CN Tower and Nathan Phillips Square"); yield break; }
            int since = runs.GuideLog.Count;
            yield return Quiet();
            player.Teleport(cn.position + new Vector3(20f, 0.3f, 0f), Quaternion.identity);
            runs.TestGuideNow(false, true);
            yield return Heard("lm.toronto.1", 4f, since);
            bool first = runs.GuideLog.FindIndex(since, g => g.id == "lm.toronto.1") >= 0 && comm.HasShown("lm.toronto.1");
            int logged = runs.GuideLog.Count;
            yield return Quiet();
            player.Teleport(square.position + new Vector3(15f, 0.3f, 0f), Quaternion.identity);
            yield return 3f;
            bool held = runs.GuideLog.Count == logged;
            // The gap over while he's still standing there: its moment has passed, so it isn't said late.
            runs.TestGuideNow(false, true);
            yield return 2.5f;
            bool notLate = runs.GuideLog.Count == logged;
            // Away and back: a new moment.
            var away = square.position + (square.position - cn.position).normalized * 240f;
            player.Teleport(away + new Vector3(0f, 0.3f, 0f), Quaternion.identity);
            yield return 1.2f;
            player.Teleport(square.position + new Vector3(15f, 0.3f, 0f), Quaternion.identity);
            yield return Heard("lm.toronto.2", 4f, since);
            bool second = runs.GuideLog.FindIndex(since, g => g.id == "lm.toronto.2") >= 0;
            yield return Quiet();
            player.Teleport(cn.position + new Vector3(20f, 0.3f, 0f), Quaternion.identity);
            runs.TestGuideNow(false, true);
            yield return 2.5f;
            bool once = runs.GuideLog.FindAll(g => g.id == "lm.toronto.1").Count - runs.GuideLog.GetRange(0, since).FindAll(g => g.id == "lm.toronto.1").Count == 1;
            Check(first && held && notLate && second && once && visit.said.Contains(StoryLines.Get("lm.toronto.1")),
                  $"near the CN Tower he says \"{StoryLines.Get("lm.toronto.1")}\"; at Nathan Phillips Square right after, nothing (within {RunDirector.GuideGap:0} s " +
                  $"of the last), and nothing late once the gap's over; coming up to it again, its line; back at the tower, not again this visit " +
                  $"(first {first}, held {held}, not late {notLate}, second {second}, once {once})");
            yield return Quiet();
            game.StartCoroutine(game.ShiftFromRepo(null, game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1));
            for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;

            // A contract run in Toronto, stuck on purpose.
            yield return OpenDispatch(game, player);
            runs.DispatchShow(DispatchTab.Contracts);
            runs.DispatchChoose("toronto");
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            runs.Field.enabled = false;
            yield return 0.6f;
            yield return Quiet();
            since = runs.GuideLog.Count;
            game.OpenMap();
            runs.TestGuideNow(true, true);
            yield return 2.5f;
            bool notOverMap = game.Map.IsOpen && runs.GuideLog.Count == since;
            game.CloseMap();
            yield return Heard("hint.run.1.1", 4f, since);
            bool hint1 = runs.GuideLog.FindIndex(since, g => g.id == "hint.run.1.1") >= 0 && comm.HasShown("hint.run.1.1");
            yield return Quiet();
            runs.TestGuideNow(true, false);
            yield return 3f;
            bool paced = runs.GuideLog.FindIndex(since, g => g.id == "hint.run.1.2") < 0;
            runs.TestGuideNow(true, true);
            yield return Heard("hint.run.1.2", 4f, since);
            bool hint2 = runs.GuideLog.FindIndex(since, g => g.id == "hint.run.1.2") >= 0;
            Check(notOverMap && hint1 && paced && hint2,
                  $"stuck on a contract run: no hint while the map's open, then \"{StoryLines.Get("hint.run.1.1")}\"; the next hint waits out the gap, then " +
                  $"\"{StoryLines.Get("hint.run.1.2")}\" (map {notOverMap}, first {hint1}, paced {paced}, second {hint2})");
            yield return Quiet();
            session.SetRemaining(175f);
            yield return 0.6f;
            yield return Quiet();
            yield return Heard("hint.time.3", 4f, since);
            int warn = runs.GuideLog.FindIndex(since, g => g.id == "hint.time.3");
            Check(warn >= 0 && runs.GuideLog[warn].urgent,
                  $"at three minutes left the clock's warning comes at once, gap or not: \"{StoryLines.Get("hint.time.3")}\"");
            yield return Quiet();
            // A line of the run's on screen as it ends, and one still waiting: the waiting one never plays at home.
            comm.Say("test.run.1", "A line from the run, on screen as it ends: long enough that it's still typing out when the report is " +
                                   "filed at home, so it has to stop there, mid-sentence, instead of finishing over the end brief, which comes next " +
                                   "and in its own time.", 8f); // (still typing all through the trip home)
            comm.Say("test.run.2", "A line from the run, still waiting when it ends.", 3f);
            session.SetRemaining(1f);
            yield return WaitReport(runs);
            for (int i = 0; i < 80 && comm.LineId != "end.time"; i++) yield return 0.25f;
            Check(comm.LineId == "end.time" && comm.HasShown("test.run.1") && !comm.HasShown("test.run.2"),
                  $"as the run ends, what he was saying about it stops at home (the line on screen and the one waiting), and the end brief comes next (now \"{comm.LineId}\")");
            var contractPage = runs.Logbook.Count > 0 ? runs.Logbook[runs.Logbook.Count - 1] : null;
            Check(contractPage != null && contractPage.kind == "contract" && contractPage.said.Contains(StoryLines.Get("hint.run.1.1")) &&
                  contractPage.said.Contains(StoryLines.Get("hint.time.3")) && contractPage.report.Contains("out of time") && EndSaid(runs, "end.time"),
                  "the run's Logbook page keeps every line he said, hints too, and the loss report; he gives the end brief");
            runs.Squad.enabled = true;
            runs.Field.enabled = true;
            for (int i = 0; i < 12 && player.Frozen; i++) yield return 0.25f;

            // On the plaza, the arcade: once ever, when he walks up to it (Nov 24 playtest: it came at the start of the game).
            if (game.Arcade != null)
            {
                var arcade = game.Arcade;
                for (int i = 0; i < 80 && runs.TutorialStep.Length > 0; i++) yield return 0.25f; // the tutorial's last tip shows first
                yield return Quiet();
                runs.Store.Data.seen.Remove("ctx.arcade");
                int before = runs.GuideLog.Count;
                // Where a game starts, 9 m off and facing north: nothing.
                player.Teleport(game.PlazaSpawn + Vector3.up * 0.1f, Quaternion.identity);
                runs.TestGuideNow(false, true);
                yield return 2.5f;
                bool notAtStart = runs.GuideLog.FindIndex(before, g => g.id == "ctx.arcade") < 0;
                // Close by but facing away: nothing.
                player.Teleport(arcade.Front + arcade.Facing * 2.5f + Vector3.up * 0.1f, Quaternion.LookRotation(arcade.Facing));
                runs.TestGuideNow(false, true);
                yield return 2.5f;
                bool notFacingAway = runs.GuideLog.FindIndex(before, g => g.id == "ctx.arcade") < 0;
                // Walked up to its front, facing it: its line.
                player.Teleport(arcade.Front + arcade.Facing * 2.5f + Vector3.up * 0.1f, Quaternion.LookRotation(-arcade.Facing));
                runs.TestGuideNow(false, true);
                yield return Heard("ctx.arcade", 4f, before);
                for (int i = 0; i < 12 && !runs.Store.Data.seen.Contains("ctx.arcade"); i++) yield return 0.25f;
                Check(notAtStart && notFacingAway && runs.Store.Data.seen.Contains("ctx.arcade") && comm.HasShown("ctx.arcade"),
                      $"the arcade's line waits until he walks up to it: not where a game starts, not facing away, then at its front " +
                      $"({RunDirector.ArcadeReach:0} m) facing it, once ever: \"{StoryLines.Get("ctx.arcade")}\" " +
                      $"(start {notAtStart}, facing away {notFacingAway})");
            }
        }

        // The elevator panel (Nov 24 playtest: its left side was cut off): open, wholly on screen and clear of what's along
        // the bottom; and at every window size the layout sees (1280 x 720, 1366 x 768, 1920 x 1080, narrow and short
        // browser windows), inside the HUD's canvas and above the comm box, minimap and face.
        static IEnumerator ElevatorPanel(RepoCityGame game, PlayerController player)
        {
            var hud = Object.FindAnyObjectByType<GameHud>();
            player.Current?.run?.Invoke();
            for (int i = 0; i < 12 && !game.ElevatorOpen; i++) yield return 0.1f;
            yield return 0.3f;
            var r = hud != null ? hud.MenuRect : Rect.zero;
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            var mini = game.MiniMap != null ? game.MiniMap.ScreenRect : Rect.zero;
            var comm = game.Comm;
            bool inside = r.width > 0f && r.xMin >= 0f && r.yMin >= 0f && r.xMax <= screen.width && r.yMax <= screen.height;
            bool clear = !r.Overlaps(mini) && (comm == null || (!r.Overlaps(comm.ScreenRect) && !r.Overlaps(comm.FaceRect)));
            string text = hud != null ? hud.MenuText : "";
            Check(game.ElevatorOpen && inside && clear && text.StartsWith("ELEVATOR") && text.Contains("W/S or 0-9"),
                  $"the elevator panel is wholly on screen ({r.xMin:0},{r.yMin:0} to {r.xMax:0},{r.yMax:0} of {screen.width:0} x {screen.height:0}), its " +
                  $"first line and its keys line whole, clear of the minimap, the comm box and his face");
            GameViewShot("elevator-panel.png");
            yield return 0.4f;
            game.TestCancelElevator();
            for (int i = 0; i < 12 && game.ElevatorOpen; i++) yield return 0.1f;
            Check(!game.ElevatorOpen && hud != null && hud.MenuRect.width == 0f && !player.Frozen, "Esc closes it");
            // The layout at other window sizes: the HUD's canvas follows the window (scale with screen size, 1920 x 1080
            // reference, matched half width, half height).
            var size = new Vector2(560f, 520f); // about the tallest list: 10 floors
            var bad = new List<string>();
            foreach (var (w, h) in new[] { (1280, 720), (1366, 768), (1920, 1080), (1280, 760), (800, 900), (480, 800), (1600, 500), (2560, 1080) })
            {
                float scaleFactor = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w / 1920f, 2f), Mathf.Log(h / 1080f, 2f), 0.5f));
                var canvas = new Vector2(w / scaleFactor, h / scaleFactor);
                var at = GameHud.MenuLayout(canvas, size, out float s);
                var half = size * s * 0.5f;
                var c = canvas * 0.5f + at;
                bool ok = c.x - half.x >= 0f && c.x + half.x <= canvas.x && c.y + half.y <= canvas.y - ConsoleUi.BandTop + 0.5f &&
                          c.y - half.y >= GameHud.MenuBottom - 0.5f;
                if (!ok) bad.Add($"{w}x{h}");
            }
            Check(bad.Count == 0, $"at 1280 x 720, 1366 x 768, 1920 x 1080 and narrow, short and wide windows the panel fits between the bottom's " +
                                  $"comm box, minimap and face and the title{(bad.Count > 0 ? $" (not at {string.Join(", ", bad)})" : "")}");
        }

        // The Washington Monument in its real shape (Nov 24 playtest: it was a box with rows of windows): the obelisk's tip
        // 169.29 m up and its base 16.80 m across (NPS), its own collider, still the tower page 14 waits in; one shot from
        // the street where mission 8 lands, one closer, one from the map.
        static IEnumerator Monument(RepoCityGame game, PlayerController player, Vector3 pageAt)
        {
            var shape = game.Real.Shaped.Find(s => s.name == "Washington Monument").shape;
            float top = -1f, width = -1f;
            if (shape != null)
            {
                var vs = shape.GetComponent<MeshFilter>().sharedMesh.vertices;
                var foot = new List<Vector3>();
                foreach (var p in vs) { top = Mathf.Max(top, p.y); if (p.y < 0.01f) foot.Add(p); }
                float diagonal = 0f;
                foreach (var a in foot) foreach (var b in foot) diagonal = Mathf.Max(diagonal, Flat(a - b));
                width = diagonal / Mathf.Sqrt(2f);
            }
            var collider = shape != null ? shape.GetComponent<MeshCollider>() : null;
            var at = shape != null ? shape.transform.position : Vector3.zero;
            bool door = shape != null && Flat(pageAt - at) < 8.4f + 4.5f + 2f;
            bool solid = collider != null && Physics.Raycast(at + new Vector3(30f, 60f, 0f), Vector3.left, out var hit, 40f) && hit.collider == collider;
            Check(shape != null && Mathf.Abs(top - 169.29f) <= 0.5f && Mathf.Abs(width - 16.80f) <= 0.05f && solid && door,
                  $"the Washington Monument is its real obelisk: its tip {top:0.00} m up, its base {width:0.00} m across, solid to walk into, " +
                  $"and page 14's tower door is at its foot ({Flat(pageAt - at):0.0} m from its middle)");
            if (shape == null) yield break;
            var cam = Camera.main;
            var rig = cam.GetComponent<ThirdPersonCamera>();
            player.enabled = false;
            if (rig != null) rig.enabled = false;
            var from = player.transform.position + Vector3.up * 1.7f;
            cam.transform.position = from;
            cam.transform.LookAt(at + Vector3.up * 75f);
            yield return 0.8f;
            GameViewShot("monument-street.png");
            yield return 0.4f;
            var near = at + (from - at).normalized * 110f;
            cam.transform.position = new Vector3(near.x, 1.7f, near.z);
            cam.transform.LookAt(at + Vector3.up * 95f);
            yield return 0.6f;
            GameViewShot("monument-near.png");
            yield return 0.4f;
            if (rig != null) rig.enabled = true;
            player.enabled = true;
            game.OpenMap();
            yield return 0.4f;
            game.Map.CenterOn(at, 180f);
            yield return 0.8f;
            GameViewShot("monument-map.png");
            yield return 0.4f;
            game.CloseMap();
            yield return 0.4f;
        }

        // Tier 2 of the Nov 26 evening playtest's landmarks, in its order.
        static readonly string[] Tier2Landmarks = { "Rogers Centre", "Toronto City Hall", "Lincoln Memorial", "White House", "Jefferson Memorial",
                                                    "Old Post Office Tower", "ANZAC Bridge", "St Mary's Cathedral", "Manhattan Bridge", "Dubai Opera",
                                                    "Dubai Fountain", "San Francisco City Hall", "Grace Cathedral", "El Palo Alto", "HP Garage",
                                                    "Stanford Stadium", "Hangzhou Olympic Sports Expo Centre Stadium" };

        // A landmark in its real shape (Nov 24: "Yes, both"): its top, what a ray finds at its sides (Sydney Tower: its 6.7 m
        // shaft; the Burj Khalifa: narrower high up, its setbacks), its repo's door at its foot; one shot from the street
        // where the mission lands.
        static IEnumerator Landmark(RepoCityGame game, PlayerController player, string name, float top, string shot)
        {
            var real = game.Real;
            var shaped = real.Shaped.Find(s => s.name == name);
            var l = real.Landmarks?.Landmarks.Find(x => x.name == name);
            if (shaped.name == null || l == null) { Check(false, $"{name} is built to its real shape"); yield break; }
            Vector3 at = shaped.shape != null ? shaped.shape.transform.position : l.position;
            float tip = shaped.top;
            var filter = shaped.shape != null ? shaped.shape.GetComponent<MeshFilter>() : null;
            if (filter != null)
            {
                tip = -1f;
                foreach (var p in filter.sharedMesh.vertices) tip = Mathf.Max(tip, p.y);
            }
            // From 60 m off toward its middle, low and high.
            float Side(float y, Vector3 from)
            {
                var o = new Vector3(from.x, y, from.z);
                var d = new Vector3(at.x, y, at.z) - o;
                return Physics.Raycast(o, d.normalized, out var hit, d.magnitude + 5f) ? d.magnitude - hit.distance : -1f;
            }
            var off = at + Vector3.right * 25f;
            string detail;
            bool ok;
            if (name == "Sydney Tower")
            {
                float shaft = Side(100f, off), turret = Side(250f, off);
                ok = Mathf.Abs(shaft - 3.35f) < 0.4f && turret > 12f;
                detail = $"its shaft {shaft * 2f:0.0} m across at 100 m, its turret {turret * 2f:0.0} m across at 250 m";
            }
            else if (name == "Burj Khalifa")
            {
                // Its wings step back: from 900 m up, straight down at points round its spire, the tower is met at many
                // heights (the outline the map drew over it all stopped at 597 m), and nothing reaches the spire's 828 m but
                // the spire.
                var heights = new List<float>();
                foreach (float reach in new[] { 20f, 35f, 50f, 65f })
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI / 6f;
                        var o = at + new Vector3(Mathf.Cos(a) * reach, 900f, Mathf.Sin(a) * reach);
                        if (Physics.Raycast(o, Vector3.down, out var hit, 900f) && hit.point.y > 20f) heights.Add(Mathf.Round(hit.point.y / 10f) * 10f);
                    }
                var steps = new HashSet<float>(heights);
                float highest = heights.Count > 0 ? Mathf.Max(heights.ToArray()) : 0f;
                ok = steps.Count >= 6 && highest < 828f;
                detail = $"its wings step back: straight down round its spire, the tower is met at {steps.Count} different heights " +
                         $"({heights.Count} hits, highest {highest:0} m)";
            }
            else if (name == "CN Tower")
            {
                // (the Nov 26 evening playtest's landmarks, from here: in place of the map's parts)
                var far = at + Vector3.right * 60f;
                float pod = Side(RealLandmarkShapes.CNLookOut, far), core = Side(250f, far);
                ok = Mathf.Abs(pod - RealLandmarkShapes.CNPodWidest) < 1.5f && core > 7.5f && core < 11.5f;
                detail = $"its main pod {pod * 2f:0.0} m across at the LookOut ({RealLandmarkShapes.CNLookOut:0} m), its core {core * 2f:0.0} m across at 250 m";
            }
            else if (name == "Hoover Tower")
            {
                var far = at + Vector3.right * 60f;
                float shaft = Side(30f, far), belfry = Side(70f, far);
                ok = shaft > 9f && shaft < 13.6f && belfry > 6.6f && belfry < 8f;
                detail = $"its square shaft {shaft * 2f:0.0} m across at 30 m (as the ray meets it), its octagonal belfry {belfry * 2f:0.0} m across at 70 m";
            }
            else if (name == "Coit Tower")
            {
                var far = at + Vector3.right * 60f;
                float column = Side(30f, far), arcade = Side(56f, far);
                ok = column > 4.7f && column < 5.7f && arcade > 4.8f && arcade < 5.6f;
                detail = $"its fluted column {column * 2f:0.0} m across at 30 m, its arcade {arcade * 2f:0.0} m across at 56 m";
            }
            else if (name == "Brooklyn Bridge")
            {
                // The far tower's base solid gives the span; through an arch at 50 m nothing's met, the middle pier is.
                var far = shaped.shape.transform.Find("Tower (far) base")?.GetComponent<MeshCollider>()?.sharedMesh;
                var span = Vector3.zero;
                if (far != null) { foreach (var q in far.vertices) span += q; span /= far.vertexCount; span.y = 0f; }
                var along = span.sqrMagnitude > 1f ? span.normalized : Vector3.forward;
                var across = new Vector3(-along.z, 0f, along.x);
                bool Through(float x) => !Physics.Raycast(at + across * x - along * 30f + Vector3.up * 50f, along, 60f);
                bool archOpen = Through(8.8f) && Through(-8.8f), pierSolid = !Through(0f);
                ok = archOpen && pierSolid && span.magnitude > 450f && span.magnitude < 520f;
                detail = $"its towers {span.magnitude:0} m apart, the arches open through them at 50 m ({archOpen}) between solid piers ({pierSolid})";
            }
            else if (name == "Hangzhou Grand Theatre")
            {
                ok = shaped.shape != null && shaped.shape.GetComponent<MeshCollider>() != null;
                detail = $"its crescent shell lofted through the map's slices, {shaped.baseWidth:0} m across at its foot";
            }
            else if (Array.IndexOf(Tier2Landmarks, name) >= 0)
            {
                // Tier 2: something solid at its foot (a ray 1.5 m up, from any of eight ways in toward its middle, meets
                // something there), but the fountain's jets, which nothing collides with.
                int met = 0;
                float r = Mathf.Max(6f, shaped.baseWidth * 0.5f) + 4f;
                for (int k = 0; k < 8; k++)
                {
                    var dir = new Vector3(Mathf.Cos(k * Mathf.PI / 4f), 0f, Mathf.Sin(k * Mathf.PI / 4f));
                    var from = at + Vector3.up * 1.5f + dir * (r + 40f);
                    if (Physics.Raycast(from, -dir, out var hit, r + 40f) && Flat(hit.point - at) <= r) met++;
                }
                bool seenOnly = name is "Dubai Fountain" or "ANZAC Bridge";
                // (City Hall's dome stands on the map's block: straight down onto its shoulder, 8 m out from its middle, it's
                // met high up)
                bool overDome = name == "San Francisco City Hall";
                float metAt = overDome && Physics.Raycast(at + new Vector3(8f, 150f, 0f), Vector3.down, out var down, 150f) ? down.point.y : -1f;
                ok = seenOnly ? shaped.shape != null && shaped.shape.GetComponent<Collider>() == null : overDome ? metAt > top - 26f : met > 0;
                detail = name == "Dubai Fountain" ? "its jets in the lake (nothing collides with water)"
                       : name == "ANZAC Bridge" ? "over its road (nothing collides: the road runs on the water where its deck is)"
                       : overDome ? $"its dome over the map's block: straight down onto its shoulder it's met {metAt:0} m up"
                       : $"solid at its foot ({met} of 8 rays in toward its middle meet it within {r:0} m)";
            }
            else
            {
                ok = true;
                detail = "its obelisk";
            }
            int repo = l.towerRepo;
            float doorAway = repo >= 0 && real.TryDoor(repo, out var d0) ? Flat(d0.position - at) : -1f;
            bool door = repo < 0 || (doorAway >= 0f && doorAway < (name == "Sydney Tower" ? 4.5f : 120f)); // (no repo: no door to be at its foot)
            // Its triangles (the spec of the Nov 26 evening playtest: about 3,000 for a tier 1 landmark, the five built for it).
            int tris = filter != null ? filter.sharedMesh.triangles.Length / 3 : -1;
            bool tier1 = name is "CN Tower" or "Hoover Tower" or "Coit Tower" or "Brooklyn Bridge" or "Hangzhou Grand Theatre";
            bool tier2 = Array.IndexOf(Tier2Landmarks, name) >= 0; // ("less for the rest")
            bool budget = tier2 ? tris > 0 && tris < 3000 : !tier1 || (tris > 0 && tris <= 3300);
            Check(ok && Mathf.Abs(tip - top) <= 1f && door && budget,
                  $"{name} is built to its real shape: its top {tip:0.0} m up (real {top:0} m), {detail}; {tris} triangles" +
                  $"{(tier1 ? " (budget: about 3,000)" : tier2 ? " (budget: under 3,000)" : "")}; " +
                  (repo >= 0 ? $"its repo's door at its foot ({game.city.City.repos[repo].id}, {doorAway:0.0} m from its middle)" : "no repo of its own, so no door"));
            var cam = Camera.main;
            var rig = cam.GetComponent<ThirdPersonCamera>();
            player.enabled = false;
            if (rig != null) rig.enabled = false;
            // A spot on the street a few hundred meters off with nothing between it and the landmark's upper half.
            var eye = player.transform.position + Vector3.up * 1.7f;
            // (a sight line may end on the landmark itself; a wide or low one is seen from far enough to take it all in)
            float self = name == "Burj Khalifa" ? 90f : Mathf.Max(20f, shaped.baseWidth * 0.5f + 10f);
            bool Blocked(Vector3 from, Vector3 to) => Physics.Linecast(from, to, out var h) && Flat(h.point - at) > self;
            bool found = false;
            float nearest = Mathf.Max(top * 0.9f, shaped.baseWidth * 0.7f + 25f), furthest = Mathf.Max(top * 2.2f, shaped.baseWidth * 1.4f + 150f);
            for (float d = nearest; d <= furthest && !found; d += (furthest - nearest) / 9f)
                for (int k = 0; k < 24 && !found; k++)
                {
                    float a = k * Mathf.PI / 12f;
                    var p = new Vector3(at.x + Mathf.Cos(a) * d, 1.7f, at.z + Mathf.Sin(a) * d);
                    // On the street: nothing overhead (inside a building's shell would be), and a clear view of its upper half.
                    if (Physics.Raycast(p + Vector3.up * 900f, Vector3.down, out var roof, 899f) && roof.point.y > 2f) continue;
                    if (Blocked(p, new Vector3(at.x, top * 0.5f, at.z)) || Blocked(p, new Vector3(at.x, top * 0.85f, at.z))) continue;
                    eye = p;
                    found = true;
                }
            cam.transform.position = eye;
            cam.transform.LookAt(new Vector3(at.x, Mathf.Min(top * 0.45f, Flat(at - eye) * 0.5f), at.z));
            yield return 0.8f;
            GameViewShot(shot);
            yield return 0.4f;
            if (rig != null) rig.enabled = true;
            player.enabled = true;
        }

        static IEnumerator WaitActive(RunSession session, PlayerController player)
        {
            for (int i = 0; i < 200 && (session.State != RunState.Active || player.Frozen); i++)
            {
                // (a mission that starts in its tower's lobby, mission 4: out of the door, and its clock starts)
                var game = UnityEngine.Object.FindAnyObjectByType<RepoCityGame>();
                if (game != null && game.ClockWaitsForStreet && game.Inside && !game.Busy && !player.Frozen)
                {
                    yield return 1.0f;
                    yield return game.LeaveBuilding();
                }
                yield return 0.25f;
            }
        }

        // Until the run is over and its report filed in the Logbook.
        static IEnumerator WaitReport(RunDirector runs)
        {
            for (int i = 0; i < 80 && !Filed(runs); i++) yield return 0.25f;
        }

        // In through a tower's door in the real city (the repo's own tower), and out again by its exit.
        static IEnumerator EnterTower(RepoCityGame game, PlayerController player, FieldInfo interiorField, int repoIndex)
        {
            if (repoIndex < 0 || !game.Real.TryDoor(repoIndex, out var door)) yield break;
            player.Teleport(door.position + door.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
            yield return 0.5f;
            player.Current?.run?.Invoke();
            for (int i = 0; i < 60 && (interiorField.GetValue(game) == null || player.Frozen); i++) yield return 0.25f;
        }

        static IEnumerator LeaveTower(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var inside = interiorField.GetValue(game) as Interior;
            if (inside == null) yield break;
            player.Teleport(inside.exit.position + Vector3.up * 0.1f, inside.spawnRotation);
            yield return 0.5f;
            player.Current?.run?.Invoke();
            for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;
        }

        // The run's first contract: into its tower, fix the crack, and back out to the street.
        static IEnumerator FixFirstContract(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var session = game.Runs.Session;
            if (session.Contracts.Count == 0) yield break;
            string repo = session.Contracts[0].Def.repo;
            yield return EnterTower(game, player, interiorField, Array.FindIndex(game.city.City.repos, r => r.id == repo));
            var inside = interiorField.GetValue(game) as Interior;
            var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
            if (crack == null) yield break;
            player.Teleport(crack.position + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            player.Current?.run?.Invoke();
            for (int i = 0; i < 60 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.25f;
            yield return LeaveTower(game, player, interiorField);
        }

        // The push (the user's Nov 26 amendments), at this run's open uplink: Shift (RT) in the ring starts it; holding it fills
        // the SHIFT bar right under the clock in a third of the push, letting go keeps what it has, and once it's full he only
        // has to stay in the ring till the countdown's out (which waits at zero for a bar that isn't full). Time runs 4x; it
        // leaves the run extracted, time back at 1x and Shift let go.
        static IEnumerator ShiftPushChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var ring = runs.ExtractionPoint;
            var shiftHud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            player.Teleport(ring + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            Rect clockPlate = shiftHud.ClockPlateRect, shiftBar = shiftHud.ShiftBarRect;
            Check(runs.Prompt != null && runs.Prompt.StartsWith("Hold Shift  Extract") && game.ActiveWaypoint?.label == "Extraction point" &&
                  shiftHud.ShiftBarShown && shiftHud.ShiftBarText == "HOLD SHIFT" && shiftHud.ShiftBarDrawn == 0f &&
                  shiftBar.yMax <= clockPlate.yMin + 0.5f && clockPlate.yMin - shiftBar.yMax < 20f &&
                  Mathf.Abs(shiftBar.center.x - clockPlate.center.x) < 2f && Mathf.Abs(shiftBar.width - clockPlate.width) < 2f,
                  $"in the ring the prompt reads \"{runs.Prompt}\", the extraction waypoint stays put, and the SHIFT bar is up right under the " +
                  $"clock, as wide as it and empty (\"{shiftHud.ShiftBarText}\", {clockPlate.yMin - shiftBar.yMax:0} px under it)");
            player.TestDriving = true;
            player.TestMove = Vector2.zero;
            player.TestBoost = true;
            yield return 0.15f;
            bool sprintInRing = player.Sprinting;
            player.TestBoost = false;
            player.TestDriving = false;
            Check(player.ShiftTaken && !sprintInRing && session.State == RunState.Active,
                  "in an open ring Shift (RT) is the push's: it doesn't sprint or boost there");
            GameViewShot("run-ring.png");
            yield return 0.6f;
            int stingsBefore = GameMusic.StingCount;
            runs.TestHold = true;
            Time.timeScale = 4f;
            yield return 0.6f;
            float charge1 = session.Charge, hold1 = session.Hold;
            float drawn1 = shiftHud.ShiftBarDrawn;
            string barText1 = shiftHud.ShiftBarText;
            Check(session.State == RunState.Extracting && hold1 > 0.5f && charge1 > 0.5f && !session.Charged &&
                  Mathf.Abs(session.ChargeTarget - session.HoldTarget / 3f) < 0.01f && drawn1 > 0.05f && drawn1 < 1f &&
                  barText1.StartsWith("HOLD SHIFT") && barText1.EndsWith(" s") && runs.Prompt.Contains("Keep holding Shift"),
                  $"holding Shift starts the push ({hold1:0.0} s of {session.HoldTarget:0}) and fills the SHIFT bar ({charge1:0.0} s of the " +
                  $"{session.ChargeTarget:0.0} that fill it, a third of the push): \"{barText1}\", \"{runs.Prompt}\"");
            GameViewShot("run-shift-bar.png");
            runs.TestHold = false;
            yield return 0.8f;
            Check(session.State == RunState.Extracting && Mathf.Abs(session.Charge - charge1) < 0.3f && session.Hold > hold1 + 1f &&
                  runs.Prompt.Contains("Hold Shift") && runs.Said.Contains("push.letgo"),
                  $"letting go keeps the bar ({session.Charge:0.0} s) while the countdown runs on ({session.Hold:0.0} s), and he says to keep " +
                  $"holding: \"{StoryLines.Get("push.letgo")}\" (the prompt: \"{runs.Prompt}\")");
            // The countdown out with the bar short: it waits at zero.
            for (int i = 0; i < 100 && session.State == RunState.Extracting && session.Hold < session.HoldTarget; i++) yield return 0.1f;
            yield return 0.4f;
            Check(session.State == RunState.Extracting && session.Hold >= session.HoldTarget - 0.001f && !session.Charged &&
                  runs.Prompt.StartsWith("Extracting... 0 s") && shiftHud.ShiftBarText.EndsWith("0 s"),
                  $"with the bar short, the countdown waits at zero: \"{runs.Prompt}\" (the bar: \"{shiftHud.ShiftBarText}\")");
            player.Teleport(ring + new Vector3(RunDirector.Radius + 6f, 0.1f, 0f), Quaternion.identity);
            yield return 0.4f;
            Check(session.State == RunState.Active && session.Hold == 0f && session.Charge == 0f && !shiftHud.ShiftBarShown && !player.ShiftTaken,
                  "stepping out of the ring stops the push: the bar and the countdown both start again, and out there Shift sprints again");
            // A whole push: hold till the bar's full, then let go and stay.
            player.Teleport(ring + Vector3.up * 0.1f, Quaternion.identity);
            runs.TestHold = true;
            for (int i = 0; i < 80 && !session.Charged && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.05f;
            yield return 0.1f;
            runs.TestHold = false;
            float holdAtFull = session.Hold;
            Check(session.State == RunState.Extracting && session.Charged && holdAtFull < session.HoldTarget * 0.5f &&
                  shiftHud.ShiftBarText.StartsWith("SHIFTED") && shiftHud.ShiftBarDrawn > 0.99f && runs.Said.Contains("push.full") &&
                  GameMusic.StingCount > stingsBefore && GameMusic.LastSting == $"full.{game.Real.Manifest?.slug}" && runs.Prompt.Contains("Stay in the ring"),
                  $"held for a third of the push, the bar is full ({holdAtFull:0.0} s in): \"{shiftHud.ShiftBarText}\", its sting ({GameMusic.LastSting}: a rise to the " +
                  $"city's SHIFT note), and his \"{StoryLines.Get("push.full")}\"");
            GameViewShot("run-shifted.png");
            for (int i = 0; i < 120 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.1f;
            Time.timeScale = 1f;
            runs.TestHold = false;
        }

        // Where he comes out in a real city (the Nov 26 evening playtest, item 6: mission 4 started him inside a building he
        // couldn't see till he'd walked out). Each story mission deployed in its own city, a contract run in each city and a
        // trip to each: the spot he's put at, and the camera, against every building outline there (RealCity.Parts: the
        // walls draw from outside only, so a spot inside one shows the street through it) and the colliders he'd touch.
        static IEnumerator ArrivalChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            var cities = game.Real.Index?.cities;
            if (cities == null) { Check(false, "the real cities' index is loaded"); yield break; }
            RealCity.KeepParts = true;
            var arrivals = new List<(string what, string slug, MissionDef mission, bool travel)>();
            foreach (var m in MissionBook.All) arrivals.Add(($"mission {m.number}", m.city, m, false));
            foreach (var c in cities) arrivals.Add(($"a contract run in {c.name}", c.slug, null, false));
            foreach (var c in cities) arrivals.Add(($"a trip to {c.name}", c.slug, null, true));
            foreach (var a in arrivals)
            {
                var city = Array.Find(cities, c => c.slug == a.slug);
                if (city == null) { Check(false, $"{a.what}: {a.slug} is baked"); continue; }
                game.StartCoroutine(a.travel ? game.Travel(city) : game.Deploy(city, a.mission));
                for (int i = 0; i < 240 && !(game.InRealCity && !game.Busy && !player.Frozen); i++) yield return 0.1f;
                yield return 0.6f;
                var door = game.LastDoor;
                bool opens = game.Real.OpensClear(door);
                if (a.mission != null && a.mission.startInside)
                {
                    // Mission 4: in its tower's lobby, facing the door, the clock stopped while his brief plays; out of the
                    // door onto clear ground, and the clock starts.
                    float left0 = session.Remaining;
                    yield return 3.0f;
                    var toDoor = game.CurrentInterior != null ? game.CurrentInterior.exit.position - player.transform.position : Vector3.zero;
                    toDoor.y = 0f;
                    bool facing = toDoor.sqrMagnitude < 0.01f || Vector3.Dot(player.transform.forward, toDoor.normalized) > 0.7f;
                    Check(game.Inside && game.ClockWaitsForStreet && !session.ClockRunning && Mathf.Approximately(session.Remaining, left0) &&
                          runs.Said.Contains($"{a.mission.id}.start") && facing && opens,
                          $"{a.what}: he starts in {game.city.City.repos[door.repoIndex].id}'s lobby, facing its door, the clock stopped " +
                          $"({RunDirector.Clock(session.Remaining)}) while he gives the brief (\"{StoryLines.Get($"{a.mission.id}.start")}\"); the door opens onto clear ground");
                    GameViewShot($"arrival-{a.mission.id}-lobby.png");
                    yield return game.LeaveBuilding();
                    yield return 0.8f;
                    string outside = InsideWhat(game, player.transform.position, true);
                    Check(!game.Inside && outside.Length == 0 && session.ClockRunning && session.Remaining < left0,
                          $"{a.what}: out of the door onto clear ground{(outside.Length > 0 ? $" (not: in {outside})" : "")}, and the clock's running " +
                          $"({RunDirector.Clock(session.Remaining)})");
                    GameViewShot($"arrival-{a.mission.id}-street.png");
                }
                else
                {
                    var at = player.transform.position;
                    var cam = Camera.main != null ? Camera.main.transform.position : at;
                    string him = InsideWhat(game, at, true), camera = InsideWhat(game, cam, false);
                    Check(game.InRealCity && !game.Inside && him.Length == 0 && camera.Length == 0 && opens,
                          $"{a.what}: he comes out of {game.city.City.repos[door.repoIndex].id}'s tower onto clear ground " +
                          $"({(him.Length > 0 ? "him in " + him : "him clear")}; {(camera.Length > 0 ? "the camera in " + camera : "the camera clear")}; " +
                          $"the door {(opens ? "opens clear" : "opens inside another building")})");
                    if (him.Length > 0 || camera.Length > 0) GameViewShot($"arrival-{a.slug}-{(a.mission != null ? a.mission.id : a.travel ? "trip" : "run")}.png");
                }
                if (a.travel)
                {
                    // Every tower door in the city: where coming out of it puts him (past whatever it opens into) is clear of
                    // every other building; and how many open into one (a podium, another part: they stay as they are).
                    var bad = new List<string>();
                    var doors = game.Real.Doors;
                    int into = 0;
                    for (int i = 0; i < doors.Count; i++)
                    {
                        var dr = doors[i];
                        if (!game.Real.OpensClear(dr)) into++;
                        var spot = game.Real.ExitSpot(dr, 2.2f, out _);
                        string inWhat = InsideWhat(game, spot, true, dr.repoIndex);
                        if (inWhat.Length > 0) bad.Add($"{game.city.City.repos[dr.repoIndex].id} ({(spot - dr.position).magnitude:0.0} m from its door: {inWhat})");
                    }
                    Check(bad.Count == 0, $"{city.name}: coming out of any of its {doors.Count} towers puts him on clear ground " +
                                          $"({into} of their doors open into another building, and he's put past it){(bad.Count > 0 ? $" (not: {string.Join(" | ", bad)})" : "")}");
                }
                // Home again.
                if (game.Inside) yield return game.LeaveBuilding();
                if (a.travel)
                {
                    int home = game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1;
                    game.StartCoroutine(game.ShiftFromRepo(null, home));
                }
                else
                {
                    game.SetPaused(true);
                    yield return 0.3f;
                    menu.ReturnPressed();
                    yield return 0.3f;
                    menu.AnswerReturn(true);
                }
                for (int i = 0; i < 160 && (game.InRealCity || player.Frozen || session.State != RunState.Hub); i++) yield return 0.25f;
                runs.DismissScreen();
                yield return 0.8f;
            }
            RealCity.KeepParts = false;
        }

        // A way home from free roam (the Nov 26 evening playtest, item 4). The pause menu's Return to Repo City in free roam, with
        // its own question, home with nothing lost; the uplink he calls with U: a gold ring on open street 25 to 40 m off with
        // its waypoint, calling again pointing to it, closing when he walks 150 m off, and Shift in it filling the bar in 3 s,
        // then home; and U doing nothing on a run.
        static IEnumerator FreeHomeChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            var d = runs.Store.Data;
            MissionBook.Complete(d, MissionBook.Get("m1"));
            d.extractions = 1;
            runs.Store.Save();
            runs.RefreshTerminals();
            var toronto = Array.Find(game.Real.Index.cities, c => c.slug == "toronto");
            IEnumerator Trip()
            {
                game.StartCoroutine(game.Travel(toronto));
                for (int i = 0; i < 240 && !(game.InRealCity && !game.Busy && !player.Frozen); i++) yield return 0.1f;
                yield return 1.0f;
            }
            IEnumerator Home()
            {
                for (int i = 0; i < 160 && (game.InRealCity || player.Frozen || game.Busy); i++) yield return 0.25f;
                yield return 0.6f;
            }

            // 1. The pause menu.
            yield return Trip();
            int score0 = d.score, banked0 = 0;
            foreach (var n in d.banked) banked0 += n;
            game.SetPaused(true);
            yield return 0.4f;
            bool offered = menu.ReturnShown;
            menu.ReturnPressed();
            yield return 0.3f;
            string question = menu.ReturnConfirmText;
            Check(offered && menu.ReturnFreeOpen && question.Contains("HEAD HOME?") && question.Contains("Free roam keeps what you found.") &&
                  question.Contains("Return to Repo City") && question.Contains("Keep exploring"),
                  $"in free roam the pause menu offers Return to Repo City, with its own question: \"{question.Replace("\n", " / ").Trim()}\"");
            GameViewShot("free-return.png");
            menu.AnswerReturn(true);
            yield return Home();
            int banked1 = 0;
            foreach (var n in d.banked) banked1 += n;
            Check(!game.InRealCity && runs.Said.Contains("free.leave") && d.score == score0 && banked1 == banked0 && !session.InRun,
                  $"home on the plaza, the visit's end said (\"{StoryLines.Get("free.leave")}\"), nothing lost (score {d.score}, {banked1} banked)");

            // 2. The uplink.
            yield return Trip();
            var from = player.transform.position;
            runs.TestCallUplink();
            yield return 0.6f;
            var at = runs.FreeUplinkAt;
            float away = new Vector2(at.x - from.x, at.z - from.z).magnitude;
            string inWhat = InsideWhat(game, at, true);
            var wp = game.ActiveWaypoint;
            Check(runs.FreeUplinkOpen && away >= RunDirector.FreeNear - 0.5f && away <= RunDirector.FreeFar + 0.5f && inWhat.Length == 0 &&
                  wp != null && wp.label == "Uplink home" && (wp.position - at).sqrMagnitude < 0.01f && runs.Said.Contains("free.uplink.open"),
                  $"U: a gold ring opens on open street {away:0} m off ({(inWhat.Length > 0 ? "in " + inWhat : "clear")}), the waypoint on it, and " +
                  $"\"{StoryLines.Get("free.uplink.open")}\"");
            GameViewShot("free-uplink.png");
            runs.TestCallUplink();
            yield return 0.6f;
            Check(runs.FreeUplinkOpen && (runs.FreeUplinkAt - at).sqrMagnitude < 0.01f && runs.Said.Contains("free.uplink.already"),
                  $"U again while it's open points to it: \"{StoryLines.Get("free.uplink.already")}\"");
            player.Teleport(at + (at - from).normalized * (RunDirector.FreeDrop + 15f) + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            Check(!runs.FreeUplinkOpen && (game.ActiveWaypoint == null || game.ActiveWaypoint.label != "Uplink home"),
                  $"walking {RunDirector.FreeDrop:0} m off closes it, and its waypoint goes");
            player.Teleport(from + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            runs.TestCallUplink();
            yield return 0.6f;
            at = runs.FreeUplinkAt;
            player.Teleport(at + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            string prompt = UnityEngine.Object.FindAnyObjectByType<GameHud>().PromptText;
            float t0 = Time.realtimeSinceStartup, fullAt = -1f;
            RunDirector.TestFreeHold = true;
            for (int i = 0; i < 120 && game.InRealCity; i++)
            {
                if (fullAt < 0f && runs.FreeUplinkFill >= 0.999f) fullAt = Time.realtimeSinceStartup - t0;
                yield return 0.05f;
            }
            RunDirector.TestFreeHold = false;
            yield return Home();
            Check(prompt.StartsWith("Hold Shift") && fullAt > 2.5f && fullAt < 3.8f && !game.InRealCity && !runs.FreeUplinkOpen,
                  $"in it, \"{prompt}\": held Shift fills the bar in {fullAt:0.0} s, with no countdown, and he's home");

            // 3. On a run, U does nothing.
            game.StartCoroutine(game.Deploy(toronto));
            yield return WaitActive(session, player);
            runs.TestCallUplink();
            yield return 0.6f;
            Check(session.ClockRunning && !runs.FreeUplinkOpen, "on a run, U does nothing (runs keep their own uplinks)");
            game.SetPaused(true);
            yield return 0.3f;
            menu.ReturnPressed();
            yield return 0.3f;
            Check(menu.ReturnConfirmOpen && !menu.ReturnFreeOpen, "and on a run Return to Repo City asks the run's own question");
            menu.AnswerReturn(true);
            for (int i = 0; i < 160 && (game.InRealCity || player.Frozen || session.State != RunState.Hub); i++) yield return 0.25f;
            runs.DismissScreen();
        }

        // A look at what the map has where a landmark's label is (the Nov 26 evening playtest, item 2: build the landmarks
        // themselves): the buildings holding its point, the tallest near it, and, for a bridge, the tall slender parts along
        // the river near it (its towers).
        static IEnumerator LandmarkProbe(RepoCityGame game, PlayerController player)
        {
            var real = game.Real;
            RealCity.KeepParts = true;
            // The Nov 26 evening playtest's landmarks: tier 1, then tier 2 in its order, each city's at one visit.
            foreach (var (slug, names) in new[] {
                         ("toronto", new[] { "CN Tower", "Rogers Centre", "Toronto City Hall" }),
                         ("washington-dc", new[] { "Lincoln Memorial", "White House", "Jefferson Memorial", "Old Post Office Tower" }),
                         ("sydney", new[] { "ANZAC Bridge", "St Mary's Cathedral" }),
                         ("new-york-city", new[] { "Brooklyn Bridge", "Manhattan Bridge" }),
                         ("dubai", new[] { "Dubai Opera", "Dubai Fountain" }),
                         ("san-francisco", new[] { "Coit Tower", "San Francisco City Hall", "Grace Cathedral" }),
                         ("palo-alto", new[] { "Hoover Tower", "El Palo Alto", "HP Garage", "Stanford Stadium" }),
                         ("hangzhou", new[] { "Hangzhou Grand Theatre", "Hangzhou Olympic Sports Expo Centre Stadium" }) })
            {
                var entry = Array.Find(real.Index.cities, c => c.slug == slug);
                game.StartCoroutine(game.Travel(entry));
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen || real.Manifest?.slug != slug); i++) yield return 0.25f;
                yield return 1f;
                Check(true, $"{slug}'s labels: {(real.Landmarks != null ? string.Join(" · ", real.Landmarks.Landmarks.ConvertAll(x => $"{x.name} ({x.kind})")) : "none")}");
                foreach (var name in names)
                {
                    var l = real.Landmarks?.Landmarks.Find(x => x.name == name);
                    if (l == null) { Check(false, $"{name}: no label"); continue; }
                    var p = new Vector2(l.position.x - RealCity.Origin.x, l.position.z - RealCity.Origin.z);
                    bool bridge = name.EndsWith("Bridge");
                    bool wide = name is "Rogers Centre" or "Toronto City Hall" or "White House" or "Dubai Opera" or "Dubai Fountain" or
                                "San Francisco City Hall" or "Stanford Stadium" or "Hangzhou Olympic Sports Expo Centre Stadium" or
                                "Hangzhou Grand Theatre" or "Lincoln Memorial" or "Jefferson Memorial";
                    float reach = bridge ? 700f : wide ? 250f : 90f;
                    string Describe(RealBuilding b)
                    {
                        var r = b.rings[0];
                        Vector2 min = r[0], max = r[0];
                        foreach (var q in r) { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
                        float longest = 0f, angle = 0f;
                        for (int i = 0; i < r.Length; i++) { var e = r[(i + 1) % r.Length] - r[i]; if (e.magnitude > longest) { longest = e.magnitude; angle = Mathf.Atan2(e.y, e.x) * Mathf.Rad2Deg; } }
                        return $"{(b.repo >= 0 ? game.city.City.repos[b.repo].id : "building")} {b.area:0} m², {b.bottom:0}-{b.top:0} m, {r.Length} pts, " +
                               $"{max.x - min.x:0}x{max.y - min.y:0} m box, longest edge {longest:0} m at {angle:0}°, middle ({b.center.x:0}, {b.center.y:0}), {(b.center - p).magnitude:0} m off";
                    }
                    var holding = real.Parts.FindAll(b => b.rings.Count > 0 && RealCity.Contains(b.rings[0], p));
                    var near = real.Parts.FindAll(b => b.rings.Count > 0 && (b.center - p).magnitude < 60f);
                    near.Sort((a, b) => b.top.CompareTo(a.top));
                    string text = $"{name} ({l.kind}) at ({p.x:0}, {p.y:0}), on {(l.towerRepo >= 0 ? game.city.City.repos[l.towerRepo].id + "'s tower" : "no repo's tower")}: " +
                                  $"held by {holding.Count}: {string.Join(" | ", holding.ConvertAll(Describe))}; " +
                                  $"near (60 m), tallest: {string.Join(" | ", near.GetRange(0, Mathf.Min(3, near.Count)).ConvertAll(Describe))}";
                    if (bridge)
                    {
                        var towers = real.Parts.FindAll(b => b.rings.Count > 0 && b.top > 40f && b.top < 160f && b.area > 50f && b.area < 2500f && (b.center - p).magnitude < 1500f);
                        towers.Sort((a, b) => (a.center - p).magnitude.CompareTo((b.center - p).magnitude));
                        text += $"; 40-160 m tall, 50-2500 m² within 1.5 km: {string.Join(" | ", towers.GetRange(0, Mathf.Min(6, towers.Count)).ConvertAll(Describe))}";
                    }
                    Check(true, text);
                    // Every part near it, for the shapes (to a file: Library/RepoCityCommands/landprobe-<city>-<landmark>.txt).
                    var lines = new List<string>();
                    foreach (var b in real.Parts)
                    {
                        if (b.rings.Count == 0 || (b.center - p).magnitude > reach) continue;
                        if (bridge && b.top < 20f) continue;
                        var r = b.rings[0];
                        // (its long axis: the principal axis of its points)
                        double sxx = 0, syy = 0, sxy = 0;
                        foreach (var q in r) { var d = q - b.center; sxx += d.x * d.x; syy += d.y * d.y; sxy += d.x * d.y; }
                        float ang = 0.5f * Mathf.Atan2(2f * (float)sxy, (float)(sxx - syy));
                        var ax = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        var ay = new Vector2(-ax.y, ax.x);
                        float lo = 1e9f, hi = -1e9f, lo2 = 1e9f, hi2 = -1e9f;
                        foreach (var q in r) { var d = q - b.center; float u = Vector2.Dot(d, ax), v = Vector2.Dot(d, ay); lo = Mathf.Min(lo, u); hi = Mathf.Max(hi, u); lo2 = Mathf.Min(lo2, v); hi2 = Mathf.Max(hi2, v); }
                        lines.Add($"{(b.center - p).magnitude,6:0.0} m off  middle ({b.center.x:0.0}, {b.center.y:0.0})  {b.bottom,5:0.0}-{b.top,5:0.0} m  {b.area,6:0} m2  {r.Length,3} pts  " +
                                  $"{hi - lo:0.0} x {hi2 - lo2:0.0} m along {ang * Mathf.Rad2Deg:0} deg  repo {b.repo}  rings {b.rings.Count}  fill {b.filledFrom:0.0}  tile {b.tile}");
                    }
                    lines.Sort();
                    string file = $"landprobe-{slug}-{System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-')}";
                    System.IO.File.WriteAllLines($"Library/RepoCityCommands/{file}.txt", lines);
                    // A look at it from the street, 200 m off, the camera tipped up to take in its height.
                    float tall = 60f;
                    foreach (var b in holding) tall = Mathf.Max(tall, b.top);
                    var see = l.position + new Vector3(0f, 0f, -Mathf.Clamp(tall * 0.55f, 120f, 320f));
                    player.Teleport(new Vector3(see.x, l.position.y + 0.2f, see.z), Quaternion.LookRotation(Vector3.forward));
                    if (player.cameraRig != null) { player.cameraRig.SnapBehind(); player.cameraRig.SetPitch(-Mathf.Clamp(tall / 18f, 8f, 28f)); }
                    yield return 1.5f;
                    GameViewShot($"{file}.png");
                    yield return 0.5f;
                    if (player.cameraRig != null) player.cameraRig.SetPitch(-12f);
                }
                game.StartCoroutine(game.ShiftFromRepo(null, real.Doors.Count > 0 ? real.Doors[0].repoIndex : -1));
                for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            }
            RealCity.KeepParts = false;
        }

        // Tier 3 of the Nov 26 evening playtest's landmarks ("no sign may point at empty ground"): in every city, every label
        // not built to its own shape: its building holds its point, or a marker stands there (a plinth and slab, a plain block:
        // straight down onto its point, it's met), or it's a street, square, park, district, campus or open-air field whose
        // sign stands alone. A shot of a marker in each city that has one.
        static IEnumerator MarkerChecks(RepoCityGame game, PlayerController player)
        {
            var real = game.Real;
            foreach (var slug in new[] { "toronto", "washington-dc", "sydney", "new-york-city", "dubai", "san-francisco", "palo-alto", "hangzhou" })
            {
                var entry = Array.Find(real.Index.cities, c => c.slug == slug);
                game.StartCoroutine(game.Travel(entry));
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen || real.Manifest?.slug != slug); i++) yield return 0.25f;
                yield return 1.5f;
                int held = 0, marked = 0, alone = 0;
                var bad = new List<string>();
                var each = new List<string>();
                GameObject one = null;
                foreach (var (name, what, marker) in real.Markers)
                {
                    if (marker != null)
                    {
                        var p = marker.transform.position;
                        bool met = Physics.Raycast(p + Vector3.up * 60f + new Vector3(0.2f, 0f, 0.2f), Vector3.down, out var hit, 61f) && hit.collider.gameObject == marker;
                        if (met) { marked++; if (one == null) one = marker; }
                        else bad.Add(name);
                    }
                    else if (what.StartsWith("its building")) held++;
                    else alone++;
                    each.Add($"{name}: {what}");
                }
                Check(bad.Count == 0 && real.Markers.Count > 0,
                      $"{slug}'s other {real.Markers.Count} labels: {held} held by their building, {marked} markers, {alone} signs alone" +
                      (bad.Count > 0 ? $"; nothing met at: {string.Join(", ", bad)}" : "") + $" ({string.Join("; ", each)})");
                if (one != null)
                {
                    var cam = Camera.main;
                    var rig = cam.GetComponent<ThirdPersonCamera>();
                    player.enabled = false;
                    if (rig != null) rig.enabled = false;
                    var p = one.transform.position;
                    cam.transform.position = p + new Vector3(14f, 6f, -14f);
                    cam.transform.LookAt(p + Vector3.up * 3f);
                    yield return 0.8f;
                    GameViewShot($"marker-{slug}.png");
                    yield return 0.3f;
                    if (rig != null) rig.enabled = true;
                    player.enabled = true;
                }
                game.StartCoroutine(game.ShiftFromRepo(null, real.Doors.Count > 0 ? real.Doors[0].repoIndex : -1));
                for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            }
        }

        // What holds a spot in the real city: the building outlines around it (parts standing from below head height to above
        // the knees there, for him; any part for the camera), and, for him, the colliders a person there would touch.
        static string InsideWhat(RepoCityGame game, Vector3 at, bool person, int notRepo = -1)
        {
            var real = game.Real;
            var hits = new List<string>();
            if (real.Parts != null)
            {
                var p = new Vector2(at.x - RealCity.Origin.x, at.z - RealCity.Origin.z);
                foreach (var b in real.Parts)
                {
                    if (b.rings.Count == 0 || (notRepo >= 0 && b.repo == notRepo)) continue;
                    float y = at.y - RealCity.Origin.y;
                    bool spans = person ? b.bottom < y + 1.8f && b.top > y + 0.3f : b.bottom < y && b.top > y;
                    if (spans && RealCity.Contains(b.rings[0], p))
                        hits.Add($"{(b.repo >= 0 ? game.city.City.repos[b.repo].id + "'s tower" : "a building")} ({b.area:0} m², {b.bottom:0.0} to {b.top:0.0} m" +
                                 $"{(b.shape != null ? ", " + b.shape : "")}{(b.filledFrom >= 0f ? ", filled in" : "")})");
                }
            }
            if (person && notRepo < 0)
                foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.45f, at + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(game.Player.transform)) hits.Add("collider " + c.name);
            return string.Join("; ", hits);
        }

        // The kiosk keepers remember him (the Nov 26 evening playtest: Vela said "First time at the counter?" every visit).
        // A fresh save: three visits to Dispatch before mission 1 (her introduction and first-time word once; then two
        // returning lines, not the same; never the first-time word again, even after the save's read back from storage;
        // her goodbyes never the last one); then the other three keepers twice each; and New Game forgets it all.
        static IEnumerator KeeperChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            const string first = "vela.greet.early.2";
            var visits = new List<List<string>>();
            for (int v = 0; v < 3; v++)
            {
                if (v == 2) runs.UseSaveScope(SmokeSave); // (read back from storage, as a new session would)
                var said = new List<string>();
                yield return KeeperVisit(game, player, runs.DispatchKiosk, runs.DispatchSpot, said);
                visits.Add(said);
            }
            string Greet(List<string> s) => s.Find(id => id.StartsWith("vela.greet.")) ?? "";
            string Bye(List<string> s) => s.FindLast(id => id.StartsWith("vela.bye")) ?? "";
            var d = runs.Store.Data;
            Check(visits[0].Contains("vela.greet.early.1") && visits[0].Contains(first) &&
                  visits[0].IndexOf("vela.greet.early.1") < visits[0].IndexOf(first) && d.keepersMet.Contains("vela"),
                  $"the first visit ever: Vela introduces herself, then her first-time word ({string.Join(", ", visits[0])})");
            bool back1 = Greet(visits[1]).StartsWith("vela.greet.back."), back2 = Greet(visits[2]).StartsWith("vela.greet.back.");
            Check(back1 && back2 && Greet(visits[1]) != Greet(visits[2]) && !visits[1].Contains(first) && !visits[2].Contains(first) &&
                  !visits[1].Contains("vela.greet.early.1") && !visits[2].Contains("vela.greet.early.1"),
                  $"then returning lines, never the same twice and never \"First time at the counter\" again, the third after the save's " +
                  $"read back: \"{StoryLines.Get(Greet(visits[1]))}\", \"{StoryLines.Get(Greet(visits[2]))}\"");
            Check(Bye(visits[0]).Length > 0 && Bye(visits[1]) != Bye(visits[0]) && Bye(visits[2]) != Bye(visits[1]),
                  $"her goodbyes never repeat the last one ({Bye(visits[0])}, {Bye(visits[1])}, {Bye(visits[2])})");

            // Folio, Rivet and Combo (their kiosks open after mission 3): each introduces herself once (Combo with her
            // first-time word), then a returning line.
            foreach (var id in new[] { "m1", "m2", "m3" }) MissionBook.Complete(d, MissionBook.Get(id));
            runs.Store.Save();
            runs.RefreshTerminals();
            yield return 0.5f;
            var others = new (string keeper, Kiosk kiosk, Vector3 spot)[]
            {
                ("folio", runs.ArchiveKiosk, runs.ArchiveSpot),
                ("rivet", runs.UpgradeKiosk, runs.UpgradeSpot),
                ("combo", runs.ArcadeKiosk, game.Arcade != null ? game.Arcade.Spot : runs.ArcadeKiosk.Spot),
            };
            foreach (var o in others)
            {
                var one = new List<string>();
                var two = new List<string>();
                yield return KeeperVisit(game, player, o.kiosk, o.spot, one);
                yield return KeeperVisit(game, player, o.kiosk, o.spot, two);
                string g2 = two.Find(id => id.StartsWith(o.keeper + ".greet.")) ?? "";
                bool intro = one.Contains($"{o.keeper}.greet.early.1") && (o.keeper != "combo" || one.Contains("combo.greet.early.2"));
                bool backLine = o.keeper == "combo" ? g2.StartsWith("combo.greet.back.") : g2 == $"{o.keeper}.greet.early.2" || g2.StartsWith($"{o.keeper}.greet.back.");
                Check(intro && backLine && !two.Contains($"{o.keeper}.greet.early.1") && d.keepersMet.Contains(o.keeper),
                      $"{o.keeper}: introduced once ({string.Join(", ", one.FindAll(id => id.StartsWith(o.keeper + ".greet.")))}), then \"{StoryLines.Get(g2)}\"");
            }
            runs.Store.StartOver();
            Check(runs.Store.Data.keepersMet.Count == 0 && runs.Store.Data.keeperLast.Count == 0 && !runs.KeeperMet("vela"),
                  "New Game forgets who he's met and what they last said");
        }

        // One visit to a kiosk's counter: E at it, her greeting (and the word queued after it) said, then Esc away. <said>
        // gets the lines said meanwhile.
        static IEnumerator KeeperVisit(RepoCityGame game, PlayerController player, Kiosk kiosk, Vector3 spot, List<string> said)
        {
            var runs = game.Runs;
            int from = runs.Said.Count;
            player.Teleport(spot + Vector3.up * 0.1f, Quaternion.LookRotation(-kiosk.Facing));
            yield return 0.5f;
            player.Current?.run?.Invoke();
            for (int i = 0; i < 20 && !runs.CounterOpen; i++) yield return 0.1f;
            yield return 0.5f;
            for (int i = 0; i < 100 && (runs.KeeperWaiting != null || runs.KeeperThen != null); i++) yield return 0.25f;
            yield return 0.5f;
            for (int i = 0; i < 4 && runs.CounterOpen; i++) { runs.CounterPress("back"); yield return 0.6f; }
            for (int i = 0; i < 20 && runs.CounterOpen; i++) yield return 0.1f;
            yield return 0.6f;
            for (int i = from; i < runs.Said.Count; i++) said.Add(runs.Said[i]);
        }

        // Vela's shift at Dispatch (the user's Nov 26 amendments, items 1 and 3). On a fresh save, mission 1 (the first deploy
        // ever: a handshake, all of it): the two-shot across the counter (side on, both waist up, no blur), her hand out and
        // her ask, Shift not taking till she's asked; Esc ("not yet") back to the counter with nothing taken; then again, her
        // waiting line after 12 s, his hand to hers, the glyphs, her countdown and the black, and mission 1 under way. Then,
        // the story on: each other gesture rehearsed (palm to palm, a fist bump, a high five, mission 8's handshake), Shift
        // taking as soon as her hand's out.
        static IEnumerator ShiftSceneChecks(RepoCityGame game, PlayerController player)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var k = runs.DispatchKiosk;
            var keeper = k.Keeper;
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            var gameHud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            RunDirector.AutoShift = false;
            yield return OpenDispatch(game, player);
            var spot = player.transform.position;
            runs.DispatchStory();
            for (int i = 0; i < 60 && runs.ShiftScene != "ask"; i++) yield return 0.1f;
            yield return 0.3f;
            var cam = Camera.main;
            bool takesEarly = runs.ShiftTakes;
            Vector3 View(Vector3 at) => cam.WorldToViewportPoint(at);
            bool InFrame(Vector3 v) => v.z > 0f && v.x > 0.03f && v.x < 0.97f && v.y > 0.03f && v.y < 0.97f;
            var his = player.transform.position;
            var hers = keeper.transform.position;
            var blur = FocusBlur.Of(cam);
            Check(runs.ShiftScene == "ask" && runs.ShiftGesture == RunDirector.Gesture.Handshake && runs.ShiftAsk == "vela.shift.ask.first" &&
                  runs.ShiftCount == "vela.shift.go.count" && session.State == RunState.Hub && !takesEarly,
                  $"stamped, mission 1 (the first deploy ever) is a handshake: \"{StoryLines.Get("vela.shift.ask.first")}\", counted down with " +
                  $"\"{StoryLines.Get("vela.shift.go.count")}\"; Shift doesn't take till she's asked");
            Check(Mathf.Abs(Vector3.Dot(cam.transform.forward, k.transform.right)) > 0.9f && InFrame(View(his + Vector3.up * 1.3f)) &&
                  InFrame(View(hers + Vector3.up * 1.3f)) && InFrame(View(his + Vector3.up * 1.0f)) && InFrame(View(his + Vector3.up * 1.75f)) &&
                  (blur == null || blur.Target == 0f) && player.character.Body.enabled && (his - spot).magnitude > 0.4f,
                  $"the camera's side on across the counter, both of them in it waist up (his head at {View(his + Vector3.up * 1.75f).y:0.00} up the " +
                  $"picture, his waist at {View(his + Vector3.up * 1.0f).y:0.00}), no blur; he's stepped up to the counter ({(his - spot).magnitude:0.00} m)");
            Check(runs.HerHand.Weight > 0.9f && (runs.HerHand.Palm - runs.HerHand.Target).magnitude < 0.06f &&
                  Vector3.Dot(runs.HerHand.PalmNow, runs.HerHand.PalmFacing.normalized) > 0.8f,
                  $"her hand's out over the counter for a handshake (her palm {(runs.HerHand.Palm - runs.HerHand.Target).magnitude * 100f:0} cm " +
                  $"from its spot, facing his way; her arm {runs.HerHand.Length:0.00} m, her shoulder {(runs.HerHand.Shoulder - runs.ShiftMeet).magnitude:0.00} m " +
                  $"from where they meet, his {(runs.HisHand.Shoulder - runs.ShiftMeet).magnitude:0.00} m); his isn't yet");
            // Standing at the counter (the Nov 26 evening playtest: he looked to be walking on the spot): his legs still, his
            // hips steady for a second; his left hand on the counter, and his right till he reaches; her left on hers.
            Transform Hips(CodeCharacter c) { foreach (var b in c.Body.bones) if (b != null && (b.name == "pelvis" || b.name.ToLowerInvariant() == "hips")) return b; return c.Body.rootBone; }
            var hips = Hips(player.character);
            var across = player.transform.right;
            float hip0 = Vector3.Dot(hips.position, across), hipMost = 0f, speedMost = 0f;
            for (float t = 0f; t < 1f; t += 0.05f)
            {
                speedMost = Mathf.Max(speedMost, Mathf.Abs(player.character.Speed));
                hipMost = Mathf.Max(hipMost, Mathf.Abs(Vector3.Dot(hips.position, across) - hip0));
                yield return 0.05f;
            }
            float top = runs.CounterTopY;
            bool OnCounter(Vector3 p) { var l = k.transform.InverseTransformPoint(p); return l.z > Kiosk.Depth * 0.5f - 0.55f && l.z < Kiosk.Depth * 0.5f + 0.11f && Mathf.Abs(l.x) < Kiosk.Width * 0.5f; }
            float hisLeft = runs.HisHand.Left.Palm.y - top, hisRight = runs.HisHand.Palm.y - top, herLeft = runs.HerHand.Left.Palm.y - top;
            Check(speedMost == 0f && hipMost < 0.01f && player.character.Body.enabled,
                  $"he stands still at the counter: his legs' speed {speedMost:0.000}, his hips {hipMost * 100f:0.0} cm sideways over a second ({hips.name})");
            Check(runs.HisHand.Left.Ready && Mathf.Abs(hisLeft) < 0.03f && OnCounter(runs.HisHand.Left.Palm) && Mathf.Abs(hisRight) < 0.03f && OnCounter(runs.HisHand.Palm) &&
                  runs.HerHand.Left.Ready && Mathf.Abs(herLeft) < 0.03f && OnCounter(runs.HerHand.Left.Palm),
                  $"hands on the counter: his left {hisLeft * 100f:0.0} cm over its top, his right {hisRight * 100f:0.0} cm (till he reaches), her left {herLeft * 100f:0.0} cm");
            GameViewShot("shift-rest.png");
            for (int i = 0; i < 80 && !runs.ShiftTakes; i++) yield return 0.1f;
            yield return 0.2f;
            string prompt = gameHud.PromptText;
            Check(runs.ShiftTakes && runs.Said.Contains("vela.shift.ask.first") && prompt.StartsWith("Hold Shift  SHIFT TO TORONTO") && prompt.Contains("Backspace not yet"),
                  $"once she's asked, Shift takes, held (the handshake's a held shift): \"{prompt}\"");
            GameViewShot("shift-ask.png");
            yield return 0.4f;
            runs.ShiftScenePress(back: true);
            for (int i = 0; i < 40 && runs.ShiftScene != ""; i++) yield return 0.1f;
            yield return 0.4f;
            Check(runs.ShiftScene == "" && runs.Said.Contains("vela.shift.cancel") && runs.DispatchOpen && runs.CounterOpen && session.State == RunState.Hub &&
                  (player.transform.position - spot).magnitude < 0.3f && !player.character.Body.enabled && !player.Posed && runs.HerHand.Weight == 0f,
                  $"Esc: \"{StoryLines.Get("vela.shift.cancel")}\", her hand comes down, and he's at the counter again where he stood, nothing deployed");

            // Again, starting while she's still at her work at the far end of her rounds (the shelves, her back to him, down
            // on one knee over a fix) and on her way back to the counter: she stands, comes to the counter's edge and turns
            // to him before her hand goes out, so it meets his wherever she was (Nov 28: once, the meeting point was taken
            // from her shoulder while she was still in her work, and her hand stopped 8 cm short of it). Then she waits, and
            // his hand comes to hers.
            var farSpot = new Vector3(-1.0f, 0.08f, -0.55f); // (KioskKeeper's shelves: of its work spots, the farthest from the counter)
            keeper.transform.localPosition = farSpot;
            keeper.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            keeper.Character.Play(CodeCharacter.Action.FixBug);
            keeper.PoseAt = null; // (on her way back to the counter for him)
            var farFrom = keeper.transform.position;
            yield return 0.4f;
            var herAnim = keeper.Character.Animator;
            bool walking = !keeper.Arrived, kneeling = herAnim.GetCurrentAnimatorStateInfo(0).IsName("fixing-kneeling") ||
                                                       herAnim.GetNextAnimatorStateInfo(0).IsName("fixing-kneeling");
            runs.DispatchStory();
            for (int i = 0; i < 80 && runs.ShiftScene != "ask"; i++) yield return 0.1f;
            for (int i = 0; i < 20 && runs.HerHand.Weight < 0.92f; i++) yield return 0.05f;
            yield return 0.3f;
            float farOff = (runs.HerHand.Palm - runs.HerHand.Target).magnitude;
            float herReach = (runs.HerHand.Shoulder - runs.ShiftMeet).magnitude, hisReach = (runs.HisHand.Shoulder - runs.ShiftMeet).magnitude;
            bool standing = herAnim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion") && !herAnim.IsInTransition(0);
            Check(walking && kneeling && runs.ShiftScene == "ask" && keeper.Posed && standing && runs.HerHand.Weight > 0.9f && farOff < 0.06f &&
                  herReach < runs.HerHand.Length && hisReach < runs.HisHand.Length,
                  $"started with her kneeling at the far end of her rounds and walking ({walking}, {kneeling}): she stands, walks " +
                  $"{(keeper.transform.position - farFrom).magnitude:0.0} m to the counter's edge first (standing {standing}), then her hand's out to where " +
                  $"they meet (her palm {farOff * 100f:0} cm from its spot; her shoulder {herReach:0.00} m from it, his {hisReach:0.00} m, their arms " +
                  $"{runs.HerHand.Length:0.00} m and {runs.HisHand.Length:0.00} m)");
            for (int i = 0; i < 60 && !runs.ShiftTakes; i++) yield return 0.1f;
            int waitsBefore = runs.Said.FindAll(id => id == "vela.shift.wait").Count;
            for (int i = 0; i < 160 && runs.Said.FindAll(id => id == "vela.shift.wait").Count == waitsBefore; i++) yield return 0.1f;
            yield return 2.0f;
            int waits = runs.Said.FindAll(id => id == "vela.shift.wait").Count - waitsBefore;
            Check(waits == 1 && runs.ShiftScene == "ask", $"left hanging {RunDirector.ShiftWait:0} s after her ask, she says so, once: \"{StoryLines.Get("vela.shift.wait")}\"");
            // Held half a second and let go: his hand goes back to the counter and the bar empties, nothing taken.
            runs.ShiftSceneHold(true);
            yield return 0.5f;
            float halfFill = runs.HoldFill;
            runs.ShiftSceneHold(false);
            yield return 0.8f;
            float backOnCounter = Mathf.Abs(runs.HisHand.Palm.y - runs.CounterTopY);
            Check(halfFill > 0.3f && halfFill < 0.8f && runs.ShiftScene == "ask" && runs.HoldFill < 0.01f && backOnCounter < 0.04f && session.State == RunState.Hub,
                  $"held half a second the bar by their hands is part full ({halfFill * 100f:0}%); let go, his hand's back on the counter ({backOnCounter * 100f:0} cm " +
                  "over it) and the bar's empty, nothing taken");
            // The full second: it takes.
            runs.ShiftSceneHold(true);
            for (int i = 0; i < 40 && runs.ShiftScene != "count"; i++) yield return 0.05f;
            runs.ShiftSceneHold(false);
            yield return 0.15f;
            float apart = (runs.HisHand.Palm - runs.HerHand.Palm).magnitude;
            Check(runs.ShiftScene == "count" && runs.HisHand.Weight > 0.95f && apart < 0.08f && runs.Said.Contains("vela.shift.go.count") &&
                  Vector3.Dot(runs.HisHand.PalmNow, runs.HerHand.PalmNow) < -0.5f,
                  $"Shift: his hand to hers, palm to palm in a handshake ({apart * 100f:0} cm apart), and she counts it down: \"{StoryLines.Get("vela.shift.go.count")}\"");
            GameViewShot("shift-handshake.png");
            for (int i = 0; i < 60 && runs.ShiftScene != "gone"; i++) yield return 0.1f;
            Check(runs.ShiftScene == "gone" && gameHud.Fade > 0.99f && GameMusic.LastSting == "shift.toronto",
                  $"on her last word the screen glitches and goes black, with the shift's sting into Toronto's key ({GameMusic.LastSting})");
            yield return WaitActive(session, player);
            Check(session.State == RunState.Active && session.Mission?.id == "m1" && game.InRealCity && !player.Posed && runs.HerHand.Weight == 0f,
                  "and he's in Toronto on mission 1");
            // Home again (Return to Repo City), and the story on, with mission 1 done.
            game.SetPaused(true);
            yield return 0.3f;
            menu.ReturnPressed();
            yield return 0.3f;
            menu.AnswerReturn(true);
            for (int i = 0; i < 80 && (session.State != RunState.Hub || game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 1.0f;
            var d = runs.Store.Data;
            MissionBook.Complete(d, MissionBook.Get("m1"));
            d.extractions = Mathf.Max(d.extractions, 1);
            runs.Store.Save();
            runs.RefreshTerminals();

            // Each other shift, rehearsed (the touch held a moment, then backed out of): every story mission's own (the Nov 26
            // evening playtest, item 3), a contract run's twice and a trip's twice (taking turns, never the last one again), and
            // a lead's card.
            RunDirector.RehearseTouch = 1.4f;
            yield return OpenDispatch(game, player);
            var rehearsals = new List<(string what, string mission, RunDirector.Gesture gesture, string ask)>
            {
                ("mission 2", "m2", RunDirector.Gesture.Note, "vela.shift.ask.m2"),
                ("mission 3", "m3", RunDirector.Gesture.Token, "vela.shift.ask.m3"),
                ("mission 4", "m4", RunDirector.Gesture.Signal, "vela.shift.ask.m4"),
                ("mission 5", "m5", RunDirector.Gesture.Link, "vela.shift.ask.m5"),
                ("mission 6", "m6", RunDirector.Gesture.Clasp, "vela.shift.ask.m6"),
                ("mission 7", "m7", RunDirector.Gesture.Pinky, "vela.shift.ask.m7"),
                ("mission 8", "m8", RunDirector.Gesture.TwoHand, "vela.shift.ask.last"),
                ("a contract run", "contract", default, ""),
                ("another contract run", "contract", default, ""),
                ("a trip", "travel", default, ""),
                ("another trip", "travel", default, ""),
                ("a lead", "lead", RunDirector.Gesture.LeadCard, "vela.shift.ask.lead.1"),
            };
            var contractGestures = new List<RunDirector.Gesture>();
            var tripGestures = new List<RunDirector.Gesture>();
            foreach (var r in rehearsals)
            {
                if (r.mission.StartsWith("m"))
                {
                    int n = int.Parse(r.mission.Substring(1));
                    foreach (var m in MissionBook.All) if (m.number < n) MissionBook.Complete(d, m);
                    runs.Store.Save();
                    runs.DispatchStory();
                }
                else if (r.mission == "contract") runs.DispatchChoose("toronto");
                else if (r.mission == "travel") runs.DispatchTravel("sydney");
                else runs.DispatchLead("s5");
                for (int i = 0; i < 60 && runs.ShiftScene != "ask"; i++) yield return 0.1f;
                for (int i = 0; i < 20 && runs.HerHand.Weight < 0.92f; i++) yield return 0.05f;
                yield return 0.2f;
                var gesture = runs.ShiftGesture;
                string ask = runs.ShiftAsk;
                bool hold = RunDirector.Holds(gesture);
                bool noteHeld = runs.PropNote != null, tokenHers = runs.PropHers != null, orderOut = runs.PropOrder != null;
                if (r.mission == "contract") contractGestures.Add(gesture);
                if (r.mission == "travel") tripGestures.Add(gesture);
                if (hold) runs.ShiftSceneHold(true); else runs.ShiftScenePress();
                // The touch: how near each hand comes to its mark, and the shift's own contact (fingertips, the token's
                // halves, the thumb on the order, her left hand over both).
                float hisOff = float.MaxValue, herOff = float.MaxValue, contact = float.MaxValue, cover = float.MaxValue;
                bool printed = false, noteGone = false;
                for (int i = 0; i < 50 && runs.ShiftScene != "back" && runs.ShiftScene != ""; i++)
                {
                    if (runs.ShiftScene == "touch")
                    {
                        hisOff = Mathf.Min(hisOff, (runs.HisHand.Palm - runs.HisHand.Target).magnitude);
                        herOff = Mathf.Min(herOff, (runs.HerHand.Palm - runs.HerHand.Target).magnitude);
                        if (gesture == RunDirector.Gesture.Signal) contact = Mathf.Min(contact, (runs.HisHand.Right.Tip(0) - runs.HerHand.Right.Tip(0)).magnitude);
                        if (gesture == RunDirector.Gesture.Token && runs.PropHers != null && runs.PropHis != null)
                            contact = Mathf.Min(contact, (runs.PropHers.transform.position - runs.PropHis.transform.position).magnitude);
                        if (gesture == RunDirector.Gesture.TwoHand && runs.HerHand.Left.Ready)
                            cover = Mathf.Min(cover, (runs.HerHand.Left.Palm - (runs.ShiftMeet + Vector3.up * 0.07f)).magnitude);
                        printed |= runs.PropPrint != null;
                        noteGone |= noteHeld && runs.PropNote == null;
                    }
                    if (i == 14) GameViewShot($"shift-{gesture.ToString().ToLowerInvariant()}.png");
                    yield return 0.05f;
                }
                runs.ShiftSceneHold(false);
                bool own = r.ask.Length == 0 || (gesture == r.gesture && ask == r.ask);
                bool reached = hisOff < 0.03f && herOff < 0.03f;
                bool touched = gesture switch
                {
                    RunDirector.Gesture.Signal => contact < 0.03f,
                    RunDirector.Gesture.Token => tokenHers && contact < 0.015f,
                    RunDirector.Gesture.Note or RunDirector.Gesture.LeadCard => noteHeld && noteGone,
                    RunDirector.Gesture.Thumbprint => orderOut && printed,
                    RunDirector.Gesture.TwoHand => cover < 0.05f,
                    _ => true,
                };
                Check(own && reached && touched,
                      $"{r.what}: {gesture} ({(hold ? "held" : "a press")}), \"{StoryLines.Get(ask)}\"; each hand reaches its mark (his {hisOff * 100f:0} cm off, " +
                      $"hers {herOff * 100f:0} cm)" + (gesture == RunDirector.Gesture.Signal ? $", fingertips {contact * 100f:0} cm apart" :
                      gesture == RunDirector.Gesture.Token ? $", the halves {contact * 100f:0.0} cm apart" :
                      gesture == RunDirector.Gesture.Note || gesture == RunDirector.Gesture.LeadCard ? ", the note held by both, then gone into glyphs" :
                      gesture == RunDirector.Gesture.Thumbprint ? ", the work order slid over and the thumbprint glowing" :
                      gesture == RunDirector.Gesture.TwoHand ? $", her left hand over both ({cover * 100f:0} cm)" : ""));
                for (int i = 0; i < 60 && runs.ShiftScene != ""; i++) yield return 0.1f;
                yield return 0.3f;
            }
            bool turns(List<RunDirector.Gesture> g, RunDirector.Gesture a, RunDirector.Gesture b) => g.Count == 2 && g[0] != g[1] && (g[0] == a || g[0] == b) && (g[1] == a || g[1] == b);
            Check(turns(contractGestures, RunDirector.Gesture.FistBump, RunDirector.Gesture.Thumbprint) && turns(tripGestures, RunDirector.Gesture.HighFive, RunDirector.Gesture.LowFive),
                  $"contract runs and trips take turns, never the last one again: {string.Join(", ", contractGestures)}; {string.Join(", ", tripGestures)}");
            RunDirector.RehearseTouch = 0f;
            Check(runs.DispatchOpen && session.State == RunState.Hub, "each rehearsal ends back at the counter, nothing deployed");
            runs.DispatchClose();
            for (int i = 0; i < 20 && (runs.DispatchOpen || player.Frozen); i++) yield return 0.25f;
            RunDirector.AutoShift = true;
        }

        // Contribution Man on how far you've got (the user's Nov 26 amendments, items 5 and 6). On the plaza after loading in:
        // nothing before mission 1 (the tutorial shows the way), then the next mission's line and a nudge (a lead's reminder,
        // one he's been to first; not the same one again within three); an affordable upgrade always nudged; the story done.
        // In a push: what he'd say once the bar's full, case by case (never a lead, this city's lead open, this city's leads
        // all closed and another's open, STREAKFALL never played), and one said for real once the bar fills.
        static IEnumerator ProgressChecks(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var d = runs.Store.Data;
            RunDirector.NudgeChance = 1f;
            RunDirector.HomeChance = 1f;
            // An arrival, and (when there's something to say) his line and then the nudge after it.
            IEnumerator Arrive(bool lines = true)
            {
                int before = runs.Arrivals;
                runs.TestArrive();
                for (int i = 0; i < 40 && runs.Arrivals == before; i++) yield return 0.1f;
                if (!lines) { yield return 4f; yield break; }
                for (int i = 0; i < 60 && runs.ArrivalStage.Length == 0; i++) yield return 0.1f;
                for (int i = 0; i < 200 && runs.ArrivalNudge.Length == 0; i++) yield return 0.1f;
                yield return 0.5f;
            }
            yield return Arrive(false);
            Check(runs.ArrivalStage == "" && runs.ArrivalNudge == "", "a new save's arrival: no word on the next mission and no nudge (the tutorial shows the way to Dispatch)");

            MissionBook.Complete(d, MissionBook.Get("m1"));
            d.extractions = 1;
            runs.Store.Save();
            runs.RefreshTerminals();
            runs.TestForgetNudges();
            yield return Arrive();
            string first = runs.ArrivalNudge;
            Check(runs.ArrivalStage == "p.next.m2" && first == "n.s1" && runs.Said.Contains("p.next.m2") && runs.Said.Contains("n.s1"),
                  $"after mission 1: \"{StoryLines.Get("p.next.m2")}\", then a nudge about a lead in a city he's been to: \"{StoryLines.Get(first)}\"");
            GameViewShot("progress-arrival.png");
            yield return 0.3f;
            yield return Arrive();
            Check(runs.ArrivalStage == "p.next.m2" && runs.ArrivalNudge.Length > 0 && runs.ArrivalNudge != first,
                  $"arriving again, the nudge isn't the same one: {runs.ArrivalNudge}");

            foreach (var id in new[] { "m2", "m3" }) MissionBook.Complete(d, MissionBook.Get(id));
            d.extractions = 3;
            d.score += 5000;
            runs.Store.Save();
            runs.RefreshTerminals();
            runs.TestForgetNudges();
            RunDirector.NudgeChance = 0f; // (an affordable upgrade is nudged anyway)
            yield return Arrive();
            Check(runs.ArrivalStage == "p.next.m4" && runs.ArrivalNudge == "upgrade.afford",
                  $"after mission 3 with score to spend, the next mission's line and always the upgrade: \"{StoryLines.Get("upgrade.afford")}\"");
            d.spent = d.score; // (spent: no upgrade affordable)
            runs.Store.Save();
            runs.TestForgetNudges();
            string never = runs.TestNudge();
            Check(never == "n.side.never.1", $"after mission 2 with no lead taken and some open, the nudge is \"{StoryLines.Get("n.side.never.1")}\" ({never})");

            // In a push in Toronto (a contract run): what he'd say once the bar's full, case by case.
            RunDirector.NudgeChance = 1f;
            yield return OpenDispatch(game, player);
            runs.DispatchChoose("toronto");
            yield return WaitActive(session, player);
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            yield return 1.0f;
            runs.TestForgetNudges();
            string neverHome = runs.TestHomeLine();
            d.sidesDone.Add("s3");
            string here = runs.TestHomeLine();
            d.sidesDone.Clear();
            d.sidesDone.AddRange(new[] { "s1", "s2" });
            string cleared = runs.TestHomeLine();
            d.sidesDone.Clear();
            foreach (var s in WorldBook.Sides) d.sidesDone.Add(s.id);
            string arcade = runs.TestHomeLine();
            d.sidesDone.Clear();
            Check(neverHome == "x.side.never" && here == "x.side.here.1" && cleared.StartsWith("n.clear.toronto + n.s") && arcade == "x.arcade",
                  $"in a push in Toronto he'd say: never a lead done \"{neverHome}\"; a lead open here \"{here}\"; Toronto's closed and another's open " +
                  $"\"{cleared}\"; every lead closed and STREAKFALL never played \"{arcade}\"");
            // And for real: the bar full, his "when we're home".
            yield return FixFirstContract(game, player, interiorField);
            for (int i = 0; i < 20 && !runs.MarkerShown; i++) yield return 0.25f;
            if (runs.MarkerShown)
            {
                player.Teleport(runs.ExtractionPoint + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.5f;
                runs.TestHold = true;
                Time.timeScale = 2f;
                for (int i = 0; i < 80 && !session.Charged && session.State != RunState.Success; i++) yield return 0.1f;
                runs.TestHold = false;
                for (int i = 0; i < 60 && runs.PushHome.Length == 0 && session.State == RunState.Extracting; i++) yield return 0.1f;
                string said = runs.PushHome;
                Check(said == "x.side.never" && runs.Said.Contains("x.side.never"),
                      $"with the bar full, he says it while the push runs out: \"{StoryLines.Get("x.side.never")}\" ({said})");
                GameViewShot("progress-push.png");
                for (int i = 0; i < 120 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.1f;
                Time.timeScale = 1f;
                yield return WaitReport(runs);
            }
            else Check(false, "the contract's fix opens an uplink");
            RunDirector.NudgeChance = 2f / 3f;
            RunDirector.HomeChance = 0.5f;
        }

        // The music (the user's Nov 26 amendments, item 4): the main theme on the plaza (80 bars, about 3:33); on a trip to
        // Toronto its own theme, calm, loaded with the city (the two arrangements the same length, in step); home again, the
        // main theme; on a contract run there, the full arrangement; the stings (the shift, the SHIFT bar, coming home).
        static IEnumerator MusicChecks(RepoCityGame game, PlayerController player, FieldInfo interiorField)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var music = game.Music;
            var d = runs.Store.Data;
            yield return 2.0f;
            var theme = music.PlayingClip;
            Check(music.Playing == "hub" && theme != null && Mathf.Abs(theme.length - 213.33f) < 0.5f,
                  $"on the plaza, the main theme ({music.Playing}: {theme?.length:0.0} s, 80 bars at 90 bpm)");
            MissionBook.Complete(d, MissionBook.Get("m1"));
            d.extractions = 1;
            runs.Store.Save();
            runs.RefreshTerminals();
            yield return OpenDispatch(game, player);
            runs.DispatchTravel("toronto");
            for (int i = 0; i < 120 && !(game.InRealCity && music.Playing == "city"); i++) yield return 0.25f;
            yield return 2.5f;
            var calm = music.CityCalm;
            var full = music.CityFull;
            Check(music.Playing == "city" && music.CitySlug == "toronto" && music.CitySounding && music.FullWeight < 0.01f && calm != null && full != null &&
                  Mathf.Abs(calm.length - full.length) < 0.01f && Mathf.Abs(calm.length - 53.33f) < 0.2f && GameMusic.LastSting == "shift.toronto",
                  $"a trip to Toronto: the shift's sting into its key, then Toronto's own theme, calm (Travel), loaded with the city: " +
                  $"calm {calm?.length:0.00} s and full {full?.length:0.00} s, the same length");
            yield return 0.5f;
            int home = game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1;
            game.StartCoroutine(game.ShiftFromRepo(null, home));
            for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            yield return 2.5f;
            Check(!game.InRealCity && music.Playing == "hub" && !music.CitySounding, $"home again, the main theme ({music.Playing})");
            yield return OpenDispatch(game, player);
            runs.DispatchChoose("toronto");
            yield return WaitActive(session, player);
            yield return 2.5f;
            Check(music.Playing == "city" && music.CitySlug == "toronto" && music.FullWeight > 0.99f,
                  $"a contract run in Toronto: its theme's full arrangement ({music.FullWeight:0.00}), and it was loaded already");
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            yield return FixFirstContract(game, player, interiorField);
            for (int i = 0; i < 20 && !runs.MarkerShown; i++) yield return 0.25f;
            if (runs.MarkerShown)
            {
                var exit = runs.Exits[0];
                yield return ExtractAt(game, player, exit);
                Check(session.End == RunEnd.Extracted && GameMusic.LastSting == "home", $"extracted: the sting of coming home ({GameMusic.LastSting}: the whole motif in A minor)");
            }
            else Check(false, "the contract's fix opens an uplink");
        }

        // Into an uplink's ring, holding Shift with time at 4x, until the run is extracted and its report filed.
        static IEnumerator ExtractAt(RepoCityGame game, PlayerController player, RunDirector.Exit exit, bool checkHold = false)
        {
            var runs = game.Runs;
            var session = runs.Session;
            player.Teleport(exit.at + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            runs.TestHold = true;
            Time.timeScale = 4f;
            yield return 0.4f;
            if (checkHold)
                Check(session.State == RunState.Extracting && Mathf.Approximately(session.HoldTarget, RunDirector.LastChanceHold),
                      $"the last-chance push is {session.HoldTarget:0} s");
            for (int i = 0; i < 200 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 0.1f;
            Time.timeScale = 1f;
            runs.TestHold = false;
            yield return WaitReport(runs);
        }

        // One part on a fresh save: mission 8 (with missions 1-7 marked done), the new pieces, or the arcade.
        // The end credits from the title (Nov 26, CreditsRoll): what's in them (CreditsContentChecks), the city blurred
        // behind by their own camera while the main view rests, their own song, a steady roll; then Esc goes back to the
        // title with the main view, the cursor, Repo Man and the music as they were.
        static IEnumerator TitleCreditsChecks(RepoCityGame game, PlayerController player, MainMenu menu)
        {
            var main = Camera.main;
            int mask = main != null ? main.cullingMask : -1;
            bool cursor = UnityEngine.Cursor.visible;
            menu.CreditsPressed();
            for (int i = 0; i < 20 && !CreditsRoll.Active; i++) yield return 0.1f;
            yield return 2.0f; // (their fade in)
            var roll = CreditsRoll.Current;
            Check(roll != null && !menu.IsOpen, "the title's Credits plays the end credits");
            if (roll == null) yield break;
            CreditsContentChecks(roll);
            var rt = roll.CityCamera != null ? roll.CityCamera.targetTexture : null;
            bool hidden = player.character == null || player.character.Body == null || !player.character.Body.enabled;
            Check(roll.Blurred && roll.MainResting && main != null && main.cullingMask == 0 && GameMusic.Override == CreditsRoll.Song && hidden &&
                  rt != null && rt.width == Mathf.Max(64, Screen.width / 2),
                  $"behind them, Repo City out of focus: drawn at half size ({(rt != null ? rt.width : 0)}x{(rt != null ? rt.height : 0)}) by their own camera " +
                  $"and blurred, the main view resting and Repo Man hidden; their own song (\"{GameMusic.Override}\")");
            GameViewShot("credits-open.png");
            yield return 6.0f;
            float scrolled = roll.Scroll;
            GameViewShot("credits-rolling.png");
            Check(scrolled > 150f && scrolled < 800f && scrolled < roll.Length,
                  $"they roll up at a steady pace: {scrolled:0} of {roll.Length:0} units, 8 s in (after the fade and the REPO CITY card's hold)");
            var web = GameObject.Find(WebPage.ObjectName)?.GetComponent<WebPage>();
            if (web != null) web.BrowserEscape(); else roll.Skip();
            for (int i = 0; i < 25 && CreditsRoll.Active; i++) yield return 0.1f;
            yield return 0.3f;
            bool shown = player.character == null || player.character.Body == null || player.character.Body.enabled;
            Check(!CreditsRoll.Active && menu.IsOpen && main != null && main.cullingMask == mask && GameMusic.Override == null &&
                  UnityEngine.Cursor.visible == cursor && shown,
                  "Esc skips them, back to the title: the main view, the cursor, Repo Man and the music as they were");
        }

        // What's in the end credits: all of CREDITS.md (the game's copy equals it): every section; every credit's words,
        // license and everything it links; names in capitals (but the makers, as written) a fifth larger than the role titles; the maker's credit
        // first, with no account name anywhere; REPO CITY at both ends; every line centered.
        static void CreditsContentChecks(CreditsRoll roll)
        {
            string md = File.Exists("CREDITS.md") ? File.ReadAllText("CREDITS.md").Replace("\r\n", "\n") : "";
            var copy = Resources.Load<TextAsset>("Credits");
            Check(md.Length > 0 && copy != null && copy.text.Replace("\r\n", "\n") == md,
                  "the game's copy of the credits (Resources/Credits.txt) is CREDITS.md as it stands");
            var shown = new List<string>();
            foreach (var t in roll.All) shown.Add(t.text);
            var link = new System.Text.RegularExpressions.Regex(@"\[([^\]]+)\]\(([^)]+)\)");
            var separator = new System.Text.RegularExpressions.Regex(@"^\|(\s*:?-{3,}:?\s*\|)+$");
            var lines = md.Split('\n');
            int credits = 0, sections = 0;
            var missing = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("## "))
                {
                    sections++;
                    if (!shown.Contains(CreditsRoll.Clean(line.Substring(3)).ToUpperInvariant())) missing.Add(line);
                    continue;
                }
                bool header = i + 1 < lines.Length && separator.IsMatch(lines[i + 1].Trim());
                bool row = line.StartsWith("|") && !separator.IsMatch(line) && !header;
                bool item = line.StartsWith("- ");
                if (!row && !item) continue;
                credits++;
                var cells = new List<string>();
                if (row) foreach (var c in line.Trim().Trim('|').Split('|')) cells.Add(c.Trim());
                else cells.Add(line.Substring(2));
                var words = new List<string>();
                if (row)
                {
                    words.Add(CreditsRoll.Clean(cells[0]));
                    if (cells.Count > 2) words.Add(CreditsRoll.Clean(cells[2]));
                }
                foreach (System.Text.RegularExpressions.Match m in link.Matches(row ? cells[1] : cells[0])) words.Add(m.Groups[1].Value.Replace("`", ""));
                foreach (var w in words)
                {
                    if (w.Length == 0) continue;
                    bool found = false;
                    foreach (var s in shown) if (s.Contains(w) || s.Contains(w.ToUpperInvariant())) { found = true; break; }
                    if (!found) missing.Add(w);
                }
            }
            Check(missing.Count == 0 && credits >= 40 && roll.Heads.Count == sections,
                  $"every credit in CREDITS.md is in them ({credits} credits in {sections} sections: their words, licenses and everything linked)" +
                  (missing.Count > 0 ? $"; MISSING: {string.Join(" | ", missing)}" : ""));
            bool caps = roll.Names.Count > 0, sizes = roll.Roles.Count > 0, centered = true;
            foreach (var t in roll.Names)
            {
                if (t != roll.Maker && t.text != t.text.ToUpperInvariant()) caps = false; // the makers keep their own spelling
                if (t != roll.Maker && t.fontSize != CreditsRoll.NameSize) sizes = false;
            }
            foreach (var t in roll.Roles) if (t.fontSize != CreditsRoll.TitleSize) sizes = false;
            foreach (var t in roll.All) if (t.alignment != TextAnchor.UpperCenter) centered = false;
            float ratio = CreditsRoll.NameSize / (float)CreditsRoll.TitleSize;
            Check(caps && sizes && ratio > 1.15f && ratio < 1.25f && roll.Roles.Count > 30,
                  $"names in capitals (the makers as written), {ratio:0.00} times the size of the role titles, which are in mixed case ({roll.Names.Count} names, {roll.Roles.Count} role titles)");
            bool lines3 = shown.Exists(s => s.Contains("Every building is a real public repo")) && shown.Exists(s => s.Contains("Made with Unity 6 for GitHub Game Off 2026")) &&
                          shown.Exists(s => s.Contains("THIRD_PARTY_NOTICES"));
            Check(roll.MakerTitle != null && roll.MakerTitle.text == "A game by" && roll.Maker != null && roll.Maker.text == "Blaze & BongyJr" &&
                  roll.OpeningCard.text == "REPO CITY" && roll.ClosingCard.text == "REPO CITY" && centered && lines3 &&
                  !shown.Exists(s => System.Array.Exists(System.IO.File.Exists("UserSettings/RepoCity.private-names.txt") ? System.IO.File.ReadAllLines("UserSettings/RepoCity.private-names.txt") : new string[0], n => n.Trim().Length > 0 && s.ToLowerInvariant().Contains(n.Trim().ToLowerInvariant()))),
                  "they open and close on a REPO CITY card; the first credit is \"A game by\" over Blaze & BongyJr, as written (no account name anywhere); " +
                  "the real-repos, Unity and license-texts lines are there; every line centered");
        }

        static bool RollHas(List<UnityEngine.UI.Text> lines, string words)
        {
            foreach (var t in lines) if (t.text.Contains(words)) return true;
            return false;
        }

        static IEnumerator PartSteps(string part)
        {
            Application.runInBackground = true;
            RepoCityGame game = null;
            PlayerController player = null;
            for (int i = 0; i < 120 && player == null; i++)
            {
                game = Object.FindAnyObjectByType<RepoCityGame>();
                player = Object.FindAnyObjectByType<PlayerController>();
                if (player == null) yield return 0.25f;
            }
            Check(game != null && player != null, $"the game starts and Repo Man spawns (part: {part})");
            if (game == null || player == null) yield break;
            game.Runs.UseSaveScope(SmokeSave, fresh: true);
            yield return 1.0f;
            if (part == "pads")
            {
                // From the title, on a pad alone (RepoCitySmokeTest.Pads.cs).
                yield return PadRun(game, player, typeof(RepoCityGame).GetField("interior", BindingFlags.NonPublic | BindingFlags.Instance));
                yield break;
            }
            if (part == "touchtap")
            {
                // Every screen by touch, from the title (RepoCitySmokeTest.TouchTap.cs).
                yield return TouchTapRun(game, player);
                yield break;
            }
            if (part == "touch")
            {
                // From the title, on a touch screen alone (RepoCitySmokeTest.Touch.cs).
                yield return TouchRun(game, player, typeof(RepoCityGame).GetField("interior", BindingFlags.NonPublic | BindingFlags.Instance));
                yield break;
            }
            game.StartGame(true);
            yield return 1.5f;
            var interiorField = typeof(RepoCityGame).GetField("interior", BindingFlags.NonPublic | BindingFlags.Instance);
            var real = game.Real;
            for (int i = 0; i < 40 && real.Index == null; i++) yield return 0.25f;
            if (part == "m8")
            {
                var d = game.Runs.Store.Data;
                foreach (var m in MissionBook.All) if (m.id != "m8") MissionBook.Complete(d, m);
                d.extractions = 7;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return MissionEight(game, player, interiorField);
            }
            else if (part == "four") yield return BlockFour(game, player);
            else if (part == "arcade") yield return Arcade(game, player);
            else if (part == "hud")
            {
                // The HUD in mission 2, and the tool circle with an Overwriter put near him.
                var runs = game.Runs;
                var d = runs.Store.Data;
                MissionBook.Complete(d, MissionBook.Get("m1"));
                d.extractions = 1;
                runs.Store.Save();
                runs.RefreshTerminals();
                yield return OpenDispatch(game, player);
                runs.DispatchStory();
                yield return WaitActive(runs.Session, player);
                yield return 1.0f;
                string fix = runs.Session.Contracts.Count > 0 ? StoryLines.Get("m2.obj.1", ("repo", runs.Session.Contracts[0].Def.repo)) : "";
                yield return HudChecks(game, player, interiorField, fix);
                var hud = Object.FindAnyObjectByType<GameHud>();
                var at = player.transform.position;
                var near = at + player.transform.forward * 12f;
                runs.Squad.Spawn(near, new List<Vector3> { near, at });
                for (int i = 0; i < 20 && !hud.Wheel.Shown; i++) yield return 0.1f;
                hud.Wheel.TestToggle();
                yield return 0.5f;
                Check(hud.Wheel.Shown && hud.Wheel.Open && hud.Wheel.RevertText.StartsWith("REVERT F") && hud.PromptY >= hud.Wheel.Top - 1f,
                      $"an Overwriter 12 m off brings the tool circle up; open, it shows \"{hud.Wheel.PatchText}\" and \"{hud.Wheel.RevertText}\"");
                GameViewShot("tool-circle.png");
                yield return 0.5f;
            }
            else if (part == "kioskback")
            {
                // Backspace and a right click at the kiosks, with real key and button events (RepoCitySmokeTest.KioskBack.cs).
                var d = game.Runs.Store.Data;
                foreach (var id in new[] { "m1", "m2", "m3" }) MissionBook.Complete(d, MissionBook.Get(id));
                d.extractions = 3;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return KioskBackChecks(game, player);
            }
            else if (part == "kiosks")
            {
                // The kiosks with all four open (missions 1 to 3 done).
                var d = game.Runs.Store.Data;
                foreach (var id in new[] { "m1", "m2", "m3" }) MissionBook.Complete(d, MissionBook.Get(id));
                d.extractions = 3;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return KioskChecks(game, player);
            }
            else if (part == "dispatch")
            {
                // Dispatch's counter after mission 1: the dossier, the clipboard with a loadout, the globe, and leaving.
                var runs = game.Runs;
                var d = runs.Store.Data;
                MissionBook.Complete(d, MissionBook.Get("m1"));
                d.extractions = 1;
                d.banked[(int)ItemKind.PatchModule] += 2;
                runs.Store.Save();
                runs.RefreshTerminals();
                yield return OpenDispatch(game, player);
                var blur = Camera.main.GetComponent<FocusBlur>();
                Check(runs.CounterOpen && runs.CounterFocus == "story" && runs.ScreenText.Contains("MISSION 2: ROOT ACCESS") &&
                      runs.KeeperSaid == StoryLines.Get("vela.story") && blur != null && blur.Amount > 0.5f && string.IsNullOrEmpty(Object.FindAnyObjectByType<GameHud>().ScreenText),
                      "at Dispatch's counter the dossier comes up close first: mission 2, Root access, on its green screen; Vela says what it is");
                GameViewShot("dispatch-dossier.png");
                yield return 0.4f;
                runs.DispatchShow(DispatchTab.Contracts);
                runs.DispatchLoadout(2, 0);
                yield return 1.4f;
                Check(runs.CounterFocus == "contracts" && runs.ScreenText.Contains("Loadout: 2 Patch Modules") && runs.ScreenText.Contains("Toronto"),
                      "the contracts clipboard lists the cities and their contracts, with the loadout from the stash (2 Patch Modules)");
                GameViewShot("dispatch-contracts.png");
                yield return 0.4f;
                runs.DispatchShow(DispatchTab.Travel);
                yield return 1.4f;
                Check(runs.CounterFocus == "travel" && runs.ScreenText.Contains("Free roam") && runs.ScreenText.Contains("Sydney") && runs.ScreenText.Contains("Dubai"),
                      "the travel globe lists every city for free roam");
                runs.DispatchClose();
                for (int i = 0; i < 20 && (runs.DispatchOpen || player.Frozen); i++) yield return 0.25f;
                yield return 0.5f;
                Check(!runs.DispatchOpen && !runs.CounterOpen && !player.Frozen && blur.Amount < 0.05f, "Esc leaves Dispatch's counter: his own view again");
            }
            else if (part == "downloads")
            {
                // A city's downloads failing on purpose, on a fresh save after mission 1 (Dispatch's contracts open).
                var d = game.Runs.Store.Data;
                MissionBook.Complete(d, MissionBook.Get("m1"));
                d.extractions = 1;
                d.banked[(int)ItemKind.PatchModule] += 1;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return DownloadFailureChecks(game, player);
            }
            else if (part == "webesc")
            {
                // The web page passes on an Esc the browser kept (leaving full screen): the game takes it as its own Esc.
                var web = GameObject.Find(WebPage.ObjectName)?.GetComponent<WebPage>();
                Check(web != null, "the web page's way in is there (" + WebPage.ObjectName + ")");
                if (web != null)
                {
                    yield return 1.0f;
                    bool before = game.Paused;
                    web.BrowserEscape();
                    yield return 0.6f;
                    bool paused = game.Paused;
                    GameViewShot("webesc-paused.png");
                    web.BrowserEscape();
                    yield return 0.6f;
                    Check(!before && paused && !game.Paused && Camera.main != null && Camera.main.enabled,
                          $"a passed-on Esc pauses the game as Esc does (paused {paused}), and another resumes it (paused {game.Paused})");
                }
            }
            else if (part == "entry") yield return EntryChecks(game, player, interiorField);
            else if (part == "shift") yield return ShiftSceneChecks(game, player);
            else if (part == "progress") yield return ProgressChecks(game, player, interiorField);
            else if (part == "music") yield return MusicChecks(game, player, interiorField);
            else if (part == "keepers") yield return KeeperChecks(game, player);
            else if (part == "arrivals") yield return ArrivalChecks(game, player);
            else if (part == "freehome") yield return FreeHomeChecks(game, player);
            else if (part == "landprobe") yield return LandmarkProbe(game, player);
            else if (part == "markers") yield return MarkerChecks(game, player);
            else if (part == "push")
            {
                // The push on a held Shift (the Nov 26 amendments): mission 1 on a fresh save, its crack fixed, then the ring.
                var runs = game.Runs;
                yield return OpenDispatch(game, player);
                runs.DispatchStory();
                yield return WaitActive(runs.Session, player);
                yield return 1.0f;
                yield return FixFirstContract(game, player, interiorField);
                for (int i = 0; i < 20 && !runs.MarkerShown; i++) yield return 0.25f;
                Check(runs.MarkerShown && runs.Session.Mission?.id == "m1", "mission 1's crack is fixed and its uplink is open");
                if (runs.MarkerShown)
                {
                    yield return ShiftPushChecks(game, player);
                    yield return WaitReport(runs);
                    Check(runs.Session.End == RunEnd.Extracted && runs.Store.Data.missionsDone.Contains("m1"), "and the push takes him home: mission 1 extracted");
                }
            }
            else if (part == "towers") yield return TowerBaseChecks(game, player);
            else if (part == "sheets")
            {
                // Every counter with every tab open (missions 1 to 4 done), 1,000 more score, and something in the stash.
                var d = game.Runs.Store.Data;
                foreach (var id in new[] { "m1", "m2", "m3", "m4" }) MissionBook.Complete(d, MissionBook.Get(id));
                d.extractions = 4;
                d.score += 1000;
                d.banked[(int)ItemKind.PatchModule] += 1;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return SheetChecks(game, player);
                yield return SendOffChecks(game, player);
            }
            else if (part == "credits")
            {
                // The end credits as the ending plays them (in play), to look at: all of it checked, three shots on the way,
                // then Esc.
                var main = Camera.main;
                int mask = main != null ? main.cullingMask : -1;
                game.StartCoroutine(CreditsRoll.Play(game));
                yield return 2.0f;
                var roll = CreditsRoll.Current;
                Check(roll != null && roll.Blurred && roll.MainResting, "the end credits roll over the city, out of focus");
                if (roll != null)
                {
                    CreditsContentChecks(roll);
                    GameViewShot("credits-1.png");
                    yield return 6f;
                    GameViewShot("credits-2.png");
                    yield return 20f;
                    GameViewShot("credits-3.png");
                    var web = GameObject.Find(WebPage.ObjectName)?.GetComponent<WebPage>();
                    if (web != null) web.BrowserEscape(); else roll.Skip();
                    for (int i = 0; i < 25 && CreditsRoll.Active; i++) yield return 0.1f;
                    yield return 0.3f;
                    Check(!CreditsRoll.Active && main != null && main.cullingMask == mask && GameMusic.Override == null && Camera.main == main,
                          "Esc skips them; the main view and the music are as they were");
                }
            }
            else if (part == "upgrades")
            {
                // The Upgrade kiosk's counter, the save as after mission 2 with 1,000 more banked.
                var d = game.Runs.Store.Data;
                foreach (var id in new[] { "m1", "m2" }) MissionBook.Complete(d, MissionBook.Get(id));
                d.extractions = 2;
                d.score += 1000;
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return UpgradeChecks(game, player);
            }
            else if (part == "archive")
            {
                // The Archive's counter, the save as after mission 4: pages 1 to 3 filed and unread, its run in the Ledger.
                var d = game.Runs.Store.Data;
                foreach (var id in new[] { "m1", "m2", "m3", "m4" }) MissionBook.Complete(d, MissionBook.Get(id));
                foreach (var e in d.archive) e.read = !e.id.StartsWith("doc.35014.p");
                d.extractions = 4;
                d.history.Add(new RunRecord { runId = 4, city = "New York City", end = "Extracted", message = "docs(new-york-city): recover 3 report pages", score = 300, mission = "m4" });
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                yield return ArchiveChecks(game, player);
            }
            else if (part == "return")
            {
                // Return to Repo City during mission 2, after a try that ran out of time (as in the full test).
                var runs = game.Runs;
                var d = runs.Store.Data;
                MissionBook.Complete(d, MissionBook.Get("m1"));
                d.extractions = 1;
                runs.Store.Save();
                runs.RefreshTerminals();
                yield return OpenDispatch(game, player);
                runs.DispatchStory();
                yield return WaitActive(runs.Session, player);
                runs.Squad.Clear();
                runs.Session.SetRemaining(1f);
                yield return WaitReport(runs);
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
                yield return OpenDispatch(game, player);
                yield return ReturnToCityChecks(game, player, interiorField, MissionBook.Get("m2"));
            }
            else if (part == "sim") yield return Simulation(game, player, interiorField);
            else if (part == "shapes")
            {
                // The landmarks in their real shape, in free roam: each checked and shot from where the city lets him out
                // (the frame rate is the web tour's, ?cities).
                // (each city's in one visit: its signature landmark first, then tier 2's, the Nov 26 evening playtest's)
                foreach (var (slug, list) in new[] {
                             ("washington-dc", new[] { ("Washington Monument", 169.29f), ("Lincoln Memorial", RealLandmarkShapes.LincolnTop),
                                                       ("White House", RealLandmarkShapes.WhiteHouseTop), ("Jefferson Memorial", RealLandmarkShapes.JeffersonTop),
                                                       ("Old Post Office Tower", RealLandmarkShapes.PostTowerTop) }),
                             ("sydney", new[] { ("Sydney Tower", 309f), ("ANZAC Bridge", RealLandmarkShapes.AnzacTop), ("St Mary's Cathedral", RealLandmarkShapes.StMarysTop) }),
                             ("dubai", new[] { ("Burj Khalifa", 828f), ("Dubai Opera", RealLandmarkShapes.OperaTop), ("Dubai Fountain", RealLandmarkShapes.FountainTop) }),
                             ("toronto", new[] { ("CN Tower", RealLandmarkShapes.CNTop), ("Rogers Centre", RealLandmarkShapes.RogersTop), ("Toronto City Hall", RealLandmarkShapes.SaucerTop) }),
                             ("palo-alto", new[] { ("Hoover Tower", RealLandmarkShapes.HooverTop), ("El Palo Alto", RealLandmarkShapes.RedwoodTop),
                                                   ("HP Garage", RealLandmarkShapes.GarageTop), ("Stanford Stadium", RealLandmarkShapes.StadiumTop) }),
                             ("san-francisco", new[] { ("Coit Tower", RealLandmarkShapes.CoitTop), ("San Francisco City Hall", RealLandmarkShapes.CityHallTop),
                                                       ("Grace Cathedral", RealLandmarkShapes.GraceTop) }),
                             ("new-york-city", new[] { ("Brooklyn Bridge", RealLandmarkShapes.BridgeTop), ("Manhattan Bridge", RealLandmarkShapes.ManhattanTop) }),
                             ("hangzhou", new[] { ("Hangzhou Grand Theatre", RealLandmarkShapes.TheatreTop),
                                                  ("Hangzhou Olympic Sports Expo Centre Stadium", RealLandmarkShapes.LotusTop) }) })
                {
                    var entry = Array.Find(real.Index.cities, c => c.slug == slug);
                    game.StartCoroutine(game.Travel(entry));
                    for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen || real.Manifest?.slug != slug); i++) yield return 0.25f;
                    yield return 2f;
                    foreach (var (name, top) in list)
                        yield return Landmark(game, player, name, top, $"shape-{slug}-{System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-')}.png");
                    game.StartCoroutine(game.ShiftFromRepo(null, real.Doors.Count > 0 ? real.Doors[0].repoIndex : -1));
                    for (int i = 0; i < 120 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                }
            }
            else if (part.StartsWith("simmission:"))
            {
                // One main mission, the ones before it marked done.
                int n = int.Parse(part.Substring("simmission:".Length));
                var store = game.Runs.Store;
                for (int i = 0; i < 8 && MissionBook.Next(store.Data) != null && MissionBook.Next(store.Data).number < n; i++)
                    MissionBook.Complete(store.Data, MissionBook.Next(store.Data));
                store.Save();
                var m = MissionBook.Next(store.Data);
                if (m != null && m.number == n) yield return SimMission(game, player, interiorField, m);
                else Check(false, $"mission {n} is the next to play");
            }
            else if (part == "simmissions" || part == "auditmissions")
            {
                SimScale = part == "auditmissions" ? 1f : 2f; // the audit: at a player's pace (its timing in linetiming-auditmissions.txt)
                SimPuzzles();
                var store = game.Runs.Store;
                for (int i = 0; i < 8 && MissionBook.Next(store.Data) != null; i++)
                {
                    var m = MissionBook.Next(store.Data);
                    yield return SimMission(game, player, interiorField, m);
                    if (!store.Data.missionsDone.Contains(m.id)) { MissionBook.Complete(store.Data, m); store.Save(); }
                }
                CommSweep(game, "all eight missions");
            }
            else if (part.StartsWith("audit:"))
            {
                // Without walking: the walker's plan to each of a city's side-content places (from where free roam lets
                // him out, and the ghost's walk stop to stop), every step checked for a wall across it. For a step that
                // isn't clear: what's in the way, why the street graph kept it, and a map of the ground around it.
                var data = game.Runs.Store.Data;
                foreach (var m in MissionBook.All) MissionBook.Complete(data, m);
                data.ending = "published";
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                var entry = Array.Find(game.Real.Index.cities, c => c.slug == part.Substring(6));
                game.StartCoroutine(game.Travel(entry));
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
                yield return 2.0f;
                var runs = game.Runs;
                var at = player.transform.position;
                var graph = new StreetGraph(game.Real.Roads, RealCity.Origin, at, 6000f, joinPieces: true);
                Check(true, $"audit {entry.name}: arrival {Here(at)}; graph {graph.NodeCount} nodes, {graph.Blocked} links cut, {graph.Pieces} pieces after {graph.PiecesJoined} joined over open ground");
                var legs = new List<(string name, Vector3 from, Vector3 to)>();
                foreach (var mast in WorldBook.Masts)
                    if (mast.city == entry.slug && runs.PlaceSpot(mast.landmark, out var spot)) legs.Add(($"the mast at {mast.landmark}", at, spot));
                for (int i = 0; i < runs.ReadingCount; i++)
                    if (runs.ReadingSpot(i, out var spot, out int page)) legs.Add(($"the reading (page {page})", at, spot));
                var ghost = WorldBook.GhostIn(entry.slug);
                if (ghost != null && runs.PlaceSpot(ghost.start, out var ghostAt))
                {
                    legs.Add(($"{ghost.name} at {ghost.start}", at, ghostAt));
                    var prev = ghostAt;
                    for (int k = 0; k < ghost.stops.Length; k++)
                    {
                        if (!runs.PlaceSpot(ghost.stops[k], out var stopAt)) { Check(false, $"audit {entry.name}: {ghost.name}'s stop {ghost.stops[k]} has a spot"); continue; }
                        legs.Add(($"{ghost.stops[k]} (stop {k + 1})", at, stopAt));
                        legs.Add(($"after {ghost.name} to stop {k + 1}", prev, stopAt));
                        prev = stopAt;
                    }
                }
                foreach (var (name, from, to) in legs)
                {
                    var r = new RouteWalker.Result();
                    var plan = RouteWalker.Plan(graph, from, to, r);
                    int bad = 0;
                    var sb = new StringBuilder();
                    string map = null;
                    for (int i = 1; i < plan.Count; i++)
                    {
                        if (Walkability.Clear(plan[i - 1], plan[i])) continue;
                        if (++bad > 3) continue;
                        Vector3 a = plan[i - 1], b = plan[i], dir = b - a;
                        dir.y = 0f;
                        string what = "?";
                        var hitAt = (a + b) * 0.5f;
                        if (Physics.SphereCast(a + Vector3.up * 1.1f, 0.45f, dir.normalized, out var hit, dir.magnitude, 1, QueryTriggerInteraction.Ignore))
                        {
                            what = hit.collider.transform.parent != null ? $"{hit.collider.transform.parent.name}/{hit.collider.name}" : hit.collider.name;
                            hitAt = hit.point;
                        }
                        sb.Append($"\n      step {i - 1}>{i} of {plan.Count}: {Here(a)} to {Here(b)} ({Flat(dir):0} m), meets {what} at {Here(hitAt)}; {StreetGraph.Explain(a, b)}");
                        map ??= GroundMap(hitAt, plan, graph);
                    }
                    // How far he can walk from the spot (the game asks for 100 m: a closed square bigger than that passes).
                    var walks = new StringBuilder();
                    foreach (float away in new[] { 100f, 300f })
                    {
                        bool gets = Walkability.Escapes(to, away, out float farthest, out int cells);
                        walks.Append($" {away:0} m: {(gets ? "yes" : $"NO (got {farthest:0} m)")} in {cells} cells;");
                    }
                    Check(bad == 0, $"audit {entry.name}: plan to {name}: {plan.Count} points, {(r.routed ? "routed" : "NOT routed")}, {bad} steps not clear; walks away from the spot:{walks}{sb}{(map != null ? "\n" + map : "")}");
                    // No street route: the country around the spot, 10 m a cell, to see what cuts its streets off.
                    if (!r.routed)
                    {
                        // The street point nearest the spot, where the walk on foot starts: how far he can walk from
                        // there, and whether a wide search finds a way.
                        if (graph.NearestStreet(to, 4000f, out var near))
                        {
                            bool gets = Walkability.Escapes(near, 300f, out float farthest, out int cells);
                            var way = Walkability.Path(near, to, 400f, 3000000);
                            Check(true, $"audit {entry.name}: nearest street point to {name}: {Here(near)}, {Flat(near - to):0} m off; walks 300 m away: {(gets ? "yes" : $"NO (got {farthest:0} m)")} in {cells} cells; " +
                                        $"a way on foot within 400 m of the line: {(way == null ? "none" : way.Count == 0 ? "box too big" : $"{way.Count} points")}");
                        }
                        Check(true, $"audit {entry.name}: around {name} ({Here(to)}), 10 m a cell (\":\" a map road not in the graph, \"B\" inside a building):\n{GroundMap(to, plan, graph, 10f, 30, game.Real.Roads)}");
                    }
                }
            }
            else if (part.StartsWith("probe:"))
            {
                // Can he move where free roam lets him out? Each of 8 directions for a second, and what could hold him.
                var entry = Array.Find(game.Real.Index.cities, c => c.slug == part.Substring(6));
                game.StartCoroutine(game.Travel(entry));
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
                yield return 2.0f;
                var rig = Camera.main.GetComponent<ThirdPersonCamera>();
                var cc = player.GetComponent<CharacterController>();
                var at = player.transform.position;
                Check(true, $"probe {entry.name}: at {(at - RealCity.Origin).x:0},{(at - RealCity.Origin).z:0}; frozen {player.Frozen}, paused {game.Paused}, busy {game.Busy}, " +
                            $"inside {game.Inside}, rig {(rig != null && rig.enabled)}, timeScale {Time.timeScale}, riding {player.Riding}, controller {(cc != null && cc.enabled)}, " +
                            $"menu {game.Runs.MenuOpen}, arcade {StreakfallMachine.IsOpen}, film {OpeningFilm.Active}");
                for (int k = 0; k < 8; k++)
                {
                    player.Teleport(at, Quaternion.identity);
                    yield return 0.3f;
                    rig.SetYaw(k * 45f);
                    player.TestDriving = true;
                    player.TestMove = new Vector2(0f, 1f);
                    yield return 1.0f;
                    player.TestMove = Vector2.zero;
                    player.TestDriving = false;
                    var moved = player.transform.position - at;
                    Check(true, $"probe {entry.name}: heading {k * 45}: moved {new Vector2(moved.x, moved.z).magnitude:0.0} m (yaw now {rig.Yaw:0}, frozen {player.Frozen})");
                }
                // The walker's plan to the city's first mast: its first points, and whether each step is walkable.
                player.Teleport(at, Quaternion.identity);
                yield return 0.3f;
                var graph = new StreetGraph(game.Real.Roads, RealCity.Origin, at, 6000f);
                var first = System.Linq.Enumerable.FirstOrDefault(WorldBook.Masts, x => x.city == entry.slug);
                if (first != null && game.Runs.PlaceSpot(first.landmark, out var mastAt))
                {
                    var r = new RouteWalker.Result();
                    var plan = RouteWalker.Plan(graph, at, mastAt, r);
                    var sb = new StringBuilder();
                    var prev = at;
                    for (int i = 0; i < plan.Count && i < 10; i++)
                    {
                        var q = plan[i] - RealCity.Origin;
                        sb.Append($" [{i}] {q.x:0},{q.z:0} ({Flat(plan[i] - prev):0} m, clear {Walkability.Clear(prev, plan[i])})");
                        prev = plan[i];
                    }
                    Check(true, $"probe {entry.name}: plan to {first.landmark}: {plan.Count} points, routed {r.routed}:{sb}");
                }
                // And the graph's own nearest node, and the nearest road point by the roads themselves.
                var n = graph.NearestStreet(at, 150f, out var ns);
                Walkability.NearestRoad(game.Real.Roads, RealCity.Origin, at, 150f, out var road);
                Check(true, $"probe {entry.name}: nearest street node {(ns - RealCity.Origin).x:0},{(ns - RealCity.Origin).z:0} ({Flat(ns - at):0} m, clear {Walkability.Clear(at, ns)}); " +
                            $"nearest road {(road - RealCity.Origin).x:0},{(road - RealCity.Origin).z:0} ({Flat(road - at):0} m, clear {Walkability.Clear(at, road)}); " +
                            $"graph {graph.NodeCount} nodes, {graph.Blocked} links cut by buildings, {graph.Pieces} pieces, {graph.Dropped} points dropped");
                // The roads beside him: their points near here, whether each made it into the graph, and why not.
                var near = graph.NodesNear(at, 45f);
                var roadsNear = new StringBuilder();
                foreach (var line in game.Real.Roads)
                {
                    var pts = line.points;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        var w = RealCity.Origin + new Vector3(pts[i].x, 0f, pts[i].y);
                        if (Flat(w - at) > 35f) continue;
                        roadsNear.Append($" [{pts[i].x:0},{pts[i].y:0}: graph {near.Exists(q => Flat(q - w) < 2f)}, inside {StreetGraph.InsideBuilding(w)}");
                        if (i + 1 < pts.Length)
                            roadsNear.Append($", to {pts[i + 1].x:0},{pts[i + 1].y:0} blocked {StreetGraph.LinkBlocked(w, RealCity.Origin + new Vector3(pts[i + 1].x, 0f, pts[i + 1].y))}");
                        roadsNear.Append("]");
                    }
                }
                Check(true, $"probe {entry.name}: {near.Count} graph nodes within 45 m; road points within 35 m:{roadsNear}");
                foreach (float away in new[] { 40f, 80f, 150f })
                {
                    bool escapes = Walkability.Escapes(at, away, out float farthest, out int cells);
                    Check(true, $"probe {entry.name}: from the arrival, {(escapes ? "gets" : "does NOT get")} {away:0} m away (got {farthest:0} m, {cells} cells looked at)");
                }
                // What the checks cost (the web build is slower again): a run's street graph, and the open-to-the-city
                // check on the city's first 40 doors.
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var runGraph = new StreetGraph(game.Real.Roads, RealCity.Origin, at, OverwriterSquad.GraphRadius);
                long graphMs = watch.ElapsedMilliseconds;
                watch.Restart();
                int open = 0, doorsChecked = Mathf.Min(40, game.Real.Doors.Count);
                long worst = 0;
                for (int i = 0; i < doorsChecked; i++)
                {
                    long t0 = watch.ElapsedMilliseconds;
                    var d = game.Real.Doors[i];
                    if (Walkability.ToStreet(game.Real.Roads, RealCity.Origin, d.position + d.outward * 1.6f)) open++;
                    worst = Math.Max(worst, watch.ElapsedMilliseconds - t0);
                }
                Check(true, $"probe {entry.name}: a run's street graph ({OverwriterSquad.GraphRadius:0} m, {runGraph.NodeCount} nodes, {runGraph.Blocked} links cut) builds in {graphMs} ms ({runGraph.BlockedMs} ms finding the cuts); " +
                            $"{open} of {doorsChecked} doors open to the city, checked in {watch.ElapsedMilliseconds} ms (worst {worst} ms)");
                // What a ray from the sky and one up from his chest meet, where he stands (in the open) and at a road
                // point beside him.
                foreach (var spot in new[] { at, RealCity.Origin + new Vector3(184f, 0f, -533f), RealCity.Origin + new Vector3(192f, 0f, -559f) })
                {
                    var body = new Vector3(spot.x, 1.1f, spot.z);
                    var rays = new StringBuilder();
                    foreach (var h in Physics.RaycastAll(body + Vector3.up * 800f, Vector3.down, 799f, 1, QueryTriggerInteraction.Ignore))
                        rays.Append($" down: {h.collider.name} at {h.point.y:0.0} (normal y {h.normal.y:0.00}, convex {(h.collider is MeshCollider mc ? mc.convex.ToString() : h.collider.GetType().Name)});");
                    foreach (var h in Physics.RaycastAll(body, Vector3.up, 800f, 1, QueryTriggerInteraction.Ignore))
                        rays.Append($" up: {h.collider.name} at {h.point.y:0.0} (normal y {h.normal.y:0.00});");
                    foreach (var dir in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
                        if (Physics.Raycast(body, dir, out var h, 60f, 1, QueryTriggerInteraction.Ignore))
                            rays.Append($" {dir}: {h.collider.name} {h.distance:0.0} m (normal {h.normal.x:0.00},{h.normal.z:0.00});");
                    // The same with the walls' insides seen too: the first wall each way, and whether it's seen from inside.
                    Physics.queriesHitBackfaces = true;
                    for (int k = 0; k < 8; k++)
                    {
                        var dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                        if (Physics.Raycast(body, dir, out var h, 3000f, 1, QueryTriggerInteraction.Ignore))
                            rays.Append($" both-sided {k * 45}: {h.distance:0.0} m{(Vector3.Dot(h.normal, dir) > 0f ? " FROM INSIDE" : "")};");
                    }
                    var upHits = Physics.RaycastAll(body, Vector3.up, 800f, 1, QueryTriggerInteraction.Ignore);
                    foreach (var h in upHits) rays.Append($" both-sided up: {h.point.y:0.0}{(h.normal.y > 0f ? " FROM INSIDE" : "")};");
                    Physics.queriesHitBackfaces = false;
                    var q = spot - RealCity.Origin;
                    Check(true, $"probe {entry.name}: rays at {q.x:0},{q.z:0} (ground y {spot.y:0.00}):{rays}");
                }
            }
            else if (part == "simcities" || part.StartsWith("simcity:"))
            {
                // Every lead open: the story done.
                var d = game.Runs.Store.Data;
                foreach (var m in MissionBook.All) MissionBook.Complete(d, m);
                d.ending = "published";
                game.Runs.Store.Save();
                game.Runs.RefreshTerminals();
                foreach (var slug in part == "simcities" ? new[] { "toronto", "palo-alto", "san-francisco", "new-york-city", "hangzhou", "dubai", "sydney", "washington-dc" }
                                                         : new[] { part.Substring(8) })
                {
                    var entry = game.Real.Index?.cities == null ? null : Array.Find(game.Real.Index.cities, c => c.slug == slug);
                    if (entry == null) { Check(false, $"{slug} is baked"); continue; }
                    yield return SimCity(game, player, entry);
                }
                CommSweep(game, "the side content");
            }
            else Check(false, $"a part called \"{part}\"");
        }

        static IEnumerator CameraSteps()
        {
            Application.runInBackground = true;
            RepoCityGame game = null;
            PlayerController player = null;
            for (int i = 0; i < 120 && player == null; i++)
            {
                game = Object.FindAnyObjectByType<RepoCityGame>();
                player = Object.FindAnyObjectByType<PlayerController>();
                if (player == null) yield return 0.25f;
            }
            Check(game != null && player != null, "the game starts and Repo Man spawns");
            if (game == null || player == null) yield break;
            game.Runs.UseSaveScope(SmokeSave, fresh: true);
            yield return 1.0f;
            game.StartGame(true);
            yield return 1.5f;
            yield return CameraChecks(game, player);
        }

        // The board camera (Scripts/Player/ThirdPersonCamera.cs) while riding: around Repo City's third ring road at boost,
        // then through Toronto's and New York City's downtown streets (narrow, with tall walls) at cruise and at boost,
        // steering like a player. Every frame the camera must stay out of the walls (nothing between it and Repo Man, its
        // near plane touching nothing) and never jump more than a meter in or out.
        static IEnumerator CameraChecks(RepoCityGame game, PlayerController player)
        {
            if (CommBox.Instance != null) CommBox.Instance.Silence(); // the camera's timed on its own
            if (game.Runs != null) game.Runs.GuideMuted = true;       // and so are his unprompted lines
            int slow = CameraOnly ? CameraSlowMs : 0;
            CameraRide.PadFrameMs = slow;
            if (slow > 0) report.AppendLine($"camslow: each riding frame held 0 to {slow} ms longer, a different amount each frame");
            var hub = CameraRide.HubRoute(game.city.Layout);
            if (slow == 0) yield return RideAndCheck(game, player, "Repo City's ring road at boost", hub, true);

            var real = game.Real;
            for (int i = 0; i < 40 && real.Index == null; i++) yield return 0.25f;
            foreach (var slug in slow > 0 ? new[] { "toronto" } : new[] { "toronto", "new-york-city" })
            {
                var entry = real.Index?.cities == null ? null : Array.Find(real.Index.cities, c => c.slug == slug);
                int repo = -1;
                if (entry != null)
                    foreach (var id in entry.repoIds)
                    {
                        int ri = Array.FindIndex(game.city.City.repos, r => r.id == id);
                        if (ri >= 0 && game.city.Doors.Exists(d => d.repoIndex == ri)) { repo = ri; break; }
                    }
                if (repo < 0) { Check(false, $"{slug} is baked, with a repo to shift from"); continue; }
                game.StartCoroutine(game.ShiftFromRepo(entry, repo));
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
                if (!game.InRealCity) { Check(false, $"shifted into {entry.name} to ride"); continue; }
                yield return 1.0f;
                var route = CameraRide.CityRoute(real, player.transform.position, out var door);
                yield return 1.0f; // the street graph's garbage collected before riding
                float length = 0f;
                for (int k = 1; k < route.Count; k++) length += Flat(route[k] - route[k - 1]);
                Check(route.Count > 5 && length > 250f, $"{entry.name}: a street route of {length:0} m ({route.Count} points) to {game.city.City.repos[door.repoIndex].id}'s tower");
                if (route.Count > 5)
                {
                    yield return RideAndCheck(game, player, $"{entry.name} at cruise", route, false);
                    route.Reverse();
                    yield return RideAndCheck(game, player, $"{entry.name} at boost", route, true);
                }
                game.StartCoroutine(game.ShiftFromRepo(null, repo));
                for (int i = 0; i < 80 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            }
            if (game.Runs != null) game.Runs.GuideMuted = false;
        }

        static IEnumerator RideAndCheck(RepoCityGame game, PlayerController player, string name, List<Vector3> route, bool boost)
        {
            var r = new CameraRide.Result { name = name };
            string shot = CameraOnly ? Path.Combine(RepoCityMenu.ScreenshotDir(), "cam-pop-" + name.Replace(' ', '-').Replace("'", "")) : null;
            game.StartCoroutine(CameraRide.Ride(player, route, boost, r, 40f, shot));
            for (int i = 0; i < 240 && !r.done; i++) yield return 0.25f;
            Check(r.done && r.frames > 100 && r.meters > 150f && r.Clean, $"the board camera, {r}");
            if (!r.done) player.TestDriving = false;
            yield return 0.3f;
        }

        static IEnumerator Steps()
        {
            // Keep the game running while the editor is in the background (this session only; not saved).
            Application.runInBackground = true;

            RepoCityGame game = null;
            PlayerController player = null;
            for (int i = 0; i < 120 && player == null; i++)
            {
                game = Object.FindAnyObjectByType<RepoCityGame>();
                player = Object.FindAnyObjectByType<PlayerController>();
                if (player == null) yield return 0.25f;
            }
            Check(game != null && player != null, "the game starts and Repo Man spawns");
            if (game == null || player == null) yield break;
            // Runs save their results; the test uses a save of its own, emptied, so the player's is never touched.
            game.Runs.UseSaveScope(SmokeSave, fresh: true);
            yield return 1.0f;

            // The title screen comes first; New Game (with its fade) starts play.
            var mainMenu = Object.FindAnyObjectByType<MainMenu>();
            Check(mainMenu != null && mainMenu.IsOpen && !game.Started && player.Frozen, "the title screen shows first, with Repo Man waiting");
            yield return 1.0f;
            GameViewShot("play-title.png");
            yield return 0.6f;
            // The title's Credits: the end credits roll over the city, out of focus, with all of CREDITS.md (the run
            // packages, the hazards' shaders, the map search and the consoles' designs among them); Esc goes back.
            yield return TitleCreditsChecks(game, player, mainMenu);
            yield return 0.3f;
            game.StartGame();
            // New Game plays the opening film first; any key skips it (the test skips it once it's playing).
            for (int i = 0; i < 40 && OpeningFilm.Current == null; i++) yield return 0.1f;
            bool filmOnNewGame = OpeningFilm.Current != null;
            for (int i = 0; i < 60 && OpeningFilm.Active && (OpeningFilm.Current == null || !OpeningFilm.Current.Started); i++) yield return 0.25f;
            yield return 0.7f;
            OpeningFilm.Current?.Skip();
            for (int i = 0; i < 40 && (!game.Started || player.Frozen); i++) yield return 0.25f;
            Check(filmOnNewGame && game.Started && !player.Frozen && mainMenu != null && !mainMenu.IsOpen,
                  $"New Game plays the opening film ({OpeningFilm.LastOutcome}), then closes the menu and Repo Man can move");
            yield return 1.0f;

            var city = game.city;

            // The compass strip (CommanderFoo/Unity-Horizontal-Compass): heading, and waypoints for the repos with a real city.
            var compass = game.compass;
            Check(compass != null && compass.Shown, "the compass strip shows at the top once play starts");
            if (compass != null)
            {
                Check(compass.HeadingText == "000°", $"Repo Man starts facing north: the compass reads {compass.HeadingText}");
                int portals = 0;
                if (game.Real.Index?.cities != null)
                    foreach (var c in game.Real.Index.cities)
                        foreach (var id in c.repoIds)
                        {
                            int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                            if (ri >= 0 && city.Doors.Exists(d => d.repoIndex == ri)) portals++;
                        }
                Check(portals > 0 && compass.PortalMarkers == Mathf.Min(RepoCompass.NearestPortals, portals) && compass.BugMarkers == city.Bugs.FlaggedCount,
                      $"it marks the {compass.PortalMarkers} nearest of the {portals} repos whose table shifts into a real city, and {compass.BugMarkers} flagged bugs");
                player.Teleport(player.transform.position, Quaternion.Euler(0f, 300f, 0f));
                yield return 0.5f;
                Check(compass.HeadingText == "300°" && compass.VisibleMarkers > 0,
                      $"turned toward 10 o'clock, the strip turns with him: it reads {compass.HeadingText}, {compass.VisibleMarkers} waypoints in view");
                GameViewShot("play-compass.png");
                yield return 0.6f;
                player.Teleport(player.transform.position, Quaternion.identity);
                yield return 0.3f;
            }

            // The map (M): the whole city from straight above, north up, with Repo Man, the real-city repos and the districts.
            var map = game.Map;
            game.OpenMap();
            yield return 0.6f;
            Check(map != null && map.IsOpen && map.MapCamera.enabled && player.Frozen && (compass == null || !compass.Shown),
                  $"M opens the map: the whole city from straight above ({(map != null ? map.Zoom * 2f : 0f):N0} m top to bottom), Repo Man waiting, the compass put away");
            if (map != null && map.IsOpen)
            {
                Check(map.ShownMarkers >= 11 && map.ShownLabels >= 11,
                      $"it marks Repo Man, the repos with a real city and the districts ({map.ShownMarkers} marks, {map.ShownLabels} labels)");
                GameViewShot("play-map.png");
                yield return 0.6f;

                // Hover a building: its repo. Click it: a waypoint.
                int target = -1;
                var cities = game.Real.Index?.cities;
                if (cities != null && cities.Length > 0)
                    foreach (var id in cities[0].repoIds)
                    {
                        int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                        if (ri >= 0 && city.Layout.lots.Exists(l => l.repoIndex == ri)) { target = ri; break; }
                    }
                if (target >= 0)
                {
                    var targetLot = city.Layout.lots.Find(l => l.repoIndex == target);
                    map.PointAt(targetLot.position);
                    yield return 0.3f;
                    string tip = map.HoverText;
                    Check(map.HoverRepo == target && tip.Contains(city.City.repos[target].id),
                          $"hovering its building names the repo: \"{tip.Split('\n')[0].Replace("<b>", "").Replace("</b>", "")}\"");
                    GameViewShot("play-map-hover.png");
                    yield return 0.6f;
                    map.ClickAt(targetLot.position);
                    yield return 0.2f;
                    var set = game.ActiveWaypoint;
                    Check(set != null && set.repoIndex == target, $"clicking it sets a waypoint: {set?.label}");
                    map.PointAt(null);
                }

                // The search filter: districts, languages, places, real cities and repos, picked or typed.
                var mf = map.Filter;
                var filterPanel = map.Panel;
                var repos = city.City.repos;
                Check(mf.Built && !mf.Active && mf.Count == repos.Length && Shader.GetGlobalFloat("_RepoFilterOn") == 0f,
                      $"the map's filter starts empty: all {mf.Total:N0} repos");
                string Top(List<MapFilter.Suggestion> list) =>
                    list.Count == 0 ? "nothing" : string.Join(", ", list.GetRange(0, Math.Min(3, list.Count)).ConvertAll(s => s.chip.Label + (s.typo ? " (typo)" : "")));
                var fuzzy = new List<MapFilter.Suggestion>(mf.Suggest("jenkns", 8));
                Check(fuzzy.Count > 0 && fuzzy[0].chip.key == "jenkinsci/jenkins" && !fuzzy[0].typo,
                      $"typing \"jenkns\" suggests {Top(fuzzy)}: the letters in order (fts_fuzzy_match)");
                var typo = new List<MapFilter.Suggestion>(mf.Suggest("jankins", 8));
                Check(typo.Exists(s => s.chip.key == "jenkinsci/jenkins" && s.typo), $"a typo, \"jankins\", still finds jenkinsci/jenkins (Fastenshtein): {Top(typo)}");
                var place = new List<MapFilter.Suggestion>(mf.Suggest("berlin", 8));
                Check(place.Count > 0 && place[0].chip.kind == MapFilter.Kind.City && place[0].chip.key.StartsWith("Berlin"),
                      $"\"berlin\" suggests the city first: {Top(place)} ({(place.Count > 0 ? place[0].detail : "")})");
                var langs = new List<MapFilter.Suggestion>(mf.Suggest("language:type", 8));
                Check(langs.Count > 0 && langs.TrueForAll(s => s.chip.kind == MapFilter.Kind.Language) && langs.Exists(s => s.chip.key == "TypeScript"),
                      $"a qualifier, as in GitHub search, narrows it: \"language:type\" gives {Top(langs)}");

                var rust = mf.Quick(MapFilter.Kind.District).Find(c => c.key == "rs");
                int rustRepos = Array.FindAll(repos, r => r.group == "rs").Length;
                mf.Add(rust);
                yield return 0.4f;
                Check(mf.Count == rustRepos && Shader.GetGlobalFloat("_RepoFilterOn") == 1f && filterPanel.ChipLabels.Contains($"district:{rust.name}") &&
                      map.FilterMarks > 0,
                      $"the Rust district's toggle narrows the map to its {mf.Count} repos (the rest dim; {map.FilterMarks} marked, chip \"{rust.Label}\")");
                GameViewShot("map-filter-rust.png");
                yield return 0.6f;
                bool InGermany(RepoInfo r) => r.HasPlace && r.place.Substring(r.place.LastIndexOf(',') + 1).Trim() == "Germany";
                int rustGermany = Array.FindAll(repos, r => r.group == "rs" && InGermany(r)).Length;
                mf.Add(new MapFilter.Chip(MapFilter.Kind.Country, "Germany", "Germany"));
                yield return 0.3f;
                Check(mf.Count == rustGermany && mf.Count < rustRepos, $"adding country:Germany narrows it again: {mf.Count} Rust repos from Germany");
                mf.Clear();
                yield return 0.2f;
                Check(!mf.Active && mf.Count == repos.Length && Shader.GetGlobalFloat("_RepoFilterOn") == 0f, "clearing the filter shows every repo again");

                var torontoChip = mf.Quick(MapFilter.Kind.RealCity).Find(c => c.key == "toronto");
                var torontoEntry = Array.Find(game.Real.Index.cities, c => c.slug == "toronto");
                int torontoRepos = torontoEntry == null ? -1 : Array.FindAll(torontoEntry.repoIds, id => Array.Exists(repos, r => r.id == id)).Length;
                mf.Add(torontoChip);
                yield return 0.3f;
                Check(torontoChip.key == "toronto" && mf.Count == torontoRepos, $"the Toronto toggle (real cities) shows the {mf.Count} repos whose tables shift into Toronto");
                mf.Clear();

                // Typing in the search box: suggestions as you type, the map narrowing with them; Enter takes one.
                filterPanel.Focus();
                yield return 0.3f;
                filterPanel.SetText("jenkns");
                yield return 0.3f;
                Check(map.TakesKeys && filterPanel.SuggestionsOpen && filterPanel.Shown.Count > 0 && filterPanel.Shown[0].chip.key == "jenkinsci/jenkins" && mf.Active,
                      $"typing \"jenkns\" in the search box (it has the keys, so M, Tab and Esc are text) lists {filterPanel.Shown.Count} suggestions, jenkinsci/jenkins first");
                GameViewShot("map-filter-typing.png");
                yield return 0.6f;
                filterPanel.AcceptSelected();
                yield return 0.4f;
                int jenkins = mf.RepoIndex("jenkinsci/jenkins");
                var jenkinsLot = city.Layout.lots.Find(l => l.repoIndex == jenkins);
                var offCenter = map.Center - new Vector3(jenkinsLot.position.x, 0f, jenkinsLot.position.z);
                Check(mf.Count == 1 && mf.Chips.Count == 1 && filterPanel.Text.Length == 0 && offCenter.magnitude < 1f,
                      $"Enter takes it: chip \"{(mf.Chips.Count > 0 ? mf.Chips[0].Label : "none")}\", 1 repo shown, the map flies to it");
                GameViewShot("map-filter-repo.png");
                yield return 0.6f;
                filterPanel.SetText("python");
                yield return 0.2f;
                int live = mf.Count;
                filterPanel.SetText("");
                yield return 0.2f;
                Check(live == 0 && mf.Count == 1, $"text typed but not taken narrows further as you type (\"python\" with the jenkins chip: {live} repos); clearing it goes back to {mf.Count}");
                mf.RemoveLast();
                filterPanel.Blur();
                yield return 0.2f;
                Check(!mf.Active && !map.TakesKeys, "dropping the last filter and leaving the box hands the keys back to the map");
                game.CloseMap();
                yield return 0.5f;
                Check(!map.IsOpen && !player.Frozen && (compass == null || (compass.Shown && compass.WaypointMarkers == (game.ActiveWaypoint != null ? 1 : 0))),
                      $"M again closes it; the compass shows the waypoint ({compass?.WaypointMarkers} gold marker)");
                var way = game.ActiveWaypoint;
                if (way != null)
                {
                    var wayDoor = city.Doors.Find(d => d.repoIndex == way.repoIndex);
                    player.Teleport(wayDoor.position + wayDoor.outward * 3f + Vector3.up * 0.1f, Quaternion.LookRotation(-wayDoor.outward));
                    yield return 0.4f;
                    Check(game.ActiveWaypoint == null, $"walking up to {way.label} reaches the waypoint and clears it");
                }
            }
            Check(!city.City.sample && city.City.repos.Length > 900,
                  $"the city is live GitHub data: {city.City.repos.Length} repos, source \"{city.City.source}\"");
            Shot("play-start.png");

            // Where each repo comes from.
            int placed = 0, fromOwner = 0, fromCrew = 0;
            foreach (var r in city.City.repos)
            {
                if (!r.HasPlace) continue;
                placed++;
                if (r.geoFrom == "owner") fromOwner++; else fromCrew++;
            }
            int total = city.City.repos.Length;
            Check(placed >= total * 0.85f, $"{placed} of {total} buildings have a place on the map ({fromOwner} from the owner's profile, {fromCrew} from top contributors)");
            Check(WorldMap.Loaded, "the world outline (world.json) is loaded");

            // H: the hoverboard.
            var deck = player.transform.Find("Hoverboard");
            Check(player.board != null && deck != null && !deck.gameObject.activeSelf, "the hoverboard is there, put away");
            player.SetRiding(true);
            yield return 0.8f;
            Check(player.Riding && deck != null && deck.gameObject.activeSelf, "H: the board comes up and he's riding it");
            Shot("play-board.png");
            player.SetRiding(false);
            yield return 0.3f;
            Check(!player.Riding && !deck.gameObject.activeSelf, "H again: he steps off and the board goes away");

            // E at a door: into torvalds/linux (the most folders), or the first building.
            int linux = Array.FindIndex(city.City.repos, r => r.id == "torvalds/linux");
            int door = Mathf.Max(0, city.Doors.FindIndex(d => d.repoIndex == linux));
            var at = city.Doors[door];
            string repoId = city.City.repos[at.repoIndex].id;
            player.Teleport(at.position + at.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-at.outward));
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  Enter"), $"at the door of {repoId} the prompt reads \"{Prompt(player)}\"");
            var doorRepo = city.City.repos[at.repoIndex];
            Check(Prompt(player).Contains(doorRepo.ShortPlace), $"the door prompt says where it comes from: {doorRepo.ShortPlace} (from {(doorRepo.HasPlace ? doorRepo.geoFrom : "nowhere: The Cloud")})");
            player.Current?.run?.Invoke();

            var interiorField = typeof(RepoCityGame).GetField("interior", BindingFlags.NonPublic | BindingFlags.Instance);
            Interior interior = null;
            for (int i = 0; i < 60 && (interior == null || player.Frozen); i++)
            {
                yield return 0.25f;
                interior = interiorField.GetValue(game) as Interior;
            }
            Check(interior != null && player.transform.position.y < -1000f, $"E goes inside {repoId}: lobby built, Repo Man in it");
            if (interior == null) yield break;
            yield return 0.5f;
            Check(compass == null || !compass.Shown, "inside a building the compass is put away");
            Shot("play-lobby.png");

            // The origin table by the entrance: map, pin, and what it says.
            var originMap = interior.root.transform.Find("Origin Map");
            Check(originMap != null && originMap.Find("Lines") != null, "the lobby has the origin table with the world map");
            Check(!doorRepo.HasPlace || (originMap != null && originMap.Find("Origin Pin") != null), $"its pin marks {doorRepo.place}");
            var standAt = InteriorBuilder.OriginTableAt + new Vector3(-1.6f, 0.05f, -3.0f);
            var toTable = InteriorBuilder.OriginTableAt - standAt;
            toTable.y = 0f;
            player.Teleport(Origin(standAt), Quaternion.LookRotation(toTable));
            yield return 0.8f;
            Shot("play-origin.png");

            // Every floor: arrive where the elevator drops you, stay on the floor, and find the elevator again.
            for (int k = 0; k < interior.floors.Count; k++)
            {
                var f = interior.floors[k];
                player.Teleport(f.arrival, f.arrivalRotation);
                yield return 0.8f;
                float drop = f.arrival.y - player.transform.position.y;
                string where = k == 0 ? "lobby" : $"floor {k} ({f.name})";
                Check(drop < 0.6f, $"{where}: stands on the floor after arriving (moved {drop:0.00} m down)");
                if (f.elevator == null) { Check(false, $"{where}: has no elevator"); continue; }
                if (Prompt(player) != "E  Elevator")
                {
                    player.Teleport(f.elevator.position + Vector3.up * 0.1f, f.arrivalRotation);
                    yield return 0.4f;
                }
                Check(Prompt(player) == "E  Elevator" && f.elevator.elevatorFloor == k,
                      $"{where}: the elevator answers (\"{Prompt(player)}\", goes from floor {f.elevator.elevatorFloor})");
                if (k == 0) yield return ElevatorPanel(game, player);
                if (k == 1) { player.Teleport(f.arrival, f.arrivalRotation); yield return 0.6f; Shot("play-floor1.png"); }
            }

            // Bugs inside are the repo's open good first issues (torvalds/linux has none).
            var bugs = city.Bugs;
            int inside = interior.spots.FindAll(s => s.bug != null).Count;
            Check(inside == bugs.Remaining(at.repoIndex), $"{repoId}: {bugs.Remaining(at.repoIndex)} open good first issues, {inside} bugs inside");

            // E at the exit: back to the street, where the board works again.
            player.Teleport(interior.exit.position + Vector3.up * 0.1f, interior.spawnRotation);
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  Leave"), $"at the exit the prompt reads \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;
            Check(interiorField.GetValue(game) == null && player.transform.position.y > -100f, "E at the exit goes back out to the street");
            player.SetRiding(true);
            yield return 0.8f;
            Check(player.Riding, "outside again, H brings the board back");
            Shot("play-street.png");
            player.SetRiding(false);
            yield return 0.3f;

            // Bug and fix states, on the nearest building whose repo has exactly one open good first issue.
            int bugDoor = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < city.Doors.Count; i++)
            {
                int r = city.Doors[i].repoIndex;
                if (bugs.Remaining(r) != 1 || bugs.IsFlagged(r)) continue;
                float dist = Vector3.Distance(player.transform.position, city.Doors[i].position);
                if (dist < nearest) { nearest = dist; bugDoor = i; }
            }
            Check(bugDoor >= 0, "a building has exactly one open good first issue");
            if (bugDoor < 0) yield break;
            var bd = city.Doors[bugDoor];
            int br = bd.repoIndex;
            string bid = city.City.repos[br].id;
            var lot = city.Layout.lots[city.Layout.lots.FindIndex(l => l.repoIndex == br)];
            var cam = Camera.main;
            var rig = cam.GetComponent<ThirdPersonCamera>();

            // Bug found: Contribution Man's highlight, done here directly.
            Check(bugs.Highlight(br) && bugs.IsFlagged(br), $"{bid}: its bug is flagged ({bugs.NextLabel(br)})");
            yield return 0.2f;
            Check(bugs.HasBeacon(br), "a red beacon rises from its roof");
            player.enabled = false;
            if (rig != null) rig.enabled = false;
            var window = bugs.WindowPosition(br);
            cam.transform.position = window + bd.outward * 13f + Vector3.up * (1.8f - window.y);
            cam.transform.LookAt(window);
            yield return 0.6f;
            Shot("play-bug.png");
            if (rig != null) rig.enabled = true;
            player.enabled = true;

            // Repo Man goes in and fixes it.
            player.Teleport(bd.position + bd.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-bd.outward));
            yield return 0.5f;
            Check(Prompt(player).Contains("1 bug, flagged"), $"its door says so: \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            interior = null;
            for (int i = 0; i < 60 && (interior == null || player.Frozen); i++)
            {
                yield return 0.25f;
                interior = interiorField.GetValue(game) as Interior;
            }
            Check(interior != null, $"E goes inside {bid}");
            if (interior == null) yield break;
            var bugSpot = interior.spots.Find(s => s.bug != null && !s.bug.Fixed);
            string expected = bugs.NextLabel(br);
            string shown = bugSpot?.bug.label?.text?.Replace("\n", " ").Trim();
            Check(bugSpot != null && shown == expected.Trim(), $"the bug inside is the real issue: \"{shown}\"");
            if (bugSpot == null) yield break;
            // Stand back from it first, for a look at the bug and its issue.
            var toBug = bugSpot.position - player.transform.position;
            toBug.y = 0f;
            if (toBug.sqrMagnitude > 0.01f)
            {
                // Off to one side, so the camera sees past Repo Man's shoulder.
                var stand = bugSpot.position - toBug.normalized * 3.6f + Vector3.Cross(Vector3.up, toBug.normalized) * 1.4f;
                var face = bugSpot.position - stand;
                face.y = 0f;
                player.Teleport(stand + Vector3.up * 0.1f, Quaternion.LookRotation(face));
                yield return 0.8f;
                Shot("play-bug-inside.png");
            }
            player.Teleport(bugSpot.position + Vector3.up * 0.1f, player.transform.rotation);
            yield return 0.6f;
            Check(Prompt(player) == "E  Fix this bug", $"next to it the prompt reads \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            for (int i = 0; i < 60 && !bugSpot.bug.Fixed; i++) yield return 0.25f;
            Check(bugSpot.bug.Fixed && bugs.StateOf(br) == CityBugs.State.Fixed && bugs.AllClear(br), "E fixes it: the building is fixed, and all clear");
            for (int i = 0; i < 40 && player.Frozen; i++) yield return 0.25f;

            // Out again, facing the building: the window turns green, the floor slides back, a pulse runs up.
            player.Teleport(interior.exit.position + Vector3.up * 0.1f, interior.spawnRotation);
            yield return 0.5f;
            player.Current?.run?.Invoke();
            // The fix cam: the camera leaves Repo Man to frame the building while the fix lands.
            for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || rig == null || rig.enabled); i++) yield return 0.25f;
            Check(rig != null && !rig.enabled, "coming out, the camera frames the building (the fix cam)");
            yield return 1.3f;
            Shot("play-fixed.png");
            for (int i = 0; i < 40 && player.Frozen; i++) yield return 0.25f;
            Check(rig != null && rig.enabled && !player.Frozen, "then the camera comes back to Repo Man");
            Check(Vector3.Dot(player.transform.forward, -bd.outward) > 0.9f, "he stands across the street, facing the building");
            Check(!bugs.HasBeacon(br), "the beacon is gone");
            player.enabled = false;
            if (rig != null) rig.enabled = false;
            var roof = lot.position + Vector3.up * lot.height;
            cam.transform.position = roof + bd.outward * 22f + Vector3.up * 14f;
            cam.transform.LookAt(roof);
            yield return 0.3f;
            Shot("play-allclear.png");
            if (rig != null) rig.enabled = true;
            player.enabled = true;

            // Contribution Man flags buildings on his own (he waits 12 to 20 s between rounds).
            int flagsBefore = bugs.HighlightCount;
            for (int i = 0; i < 120 && bugs.HighlightCount == flagsBefore; i++) yield return 0.25f;
            Check(bugs.HighlightCount > flagsBefore, $"Contribution Man flags a building on his own ({bugs.FlaggedCount} waiting, {bugs.HighlightCount} flagged so far)");
            yield return 0.2f;
            Check(compass == null || (compass.Shown && compass.BugMarkers == bugs.FlaggedCount && bugs.FlaggedCount > 0),
                  $"the compass marks each flagged building with a red dot ({compass?.BugMarkers} for {bugs.FlaggedCount})");

            // A real city: from a repo's origin table into its real city (real OpenStreetMap streets in code), and back.
            var real = game.Real;
            for (int i = 0; i < 40 && real.Index == null; i++) yield return 0.25f;
            var entry = real.Index?.cities != null && real.Index.cities.Length > 0 ? real.Index.cities[0] : null;
            Check(entry != null, $"baked real cities: {(entry != null ? string.Join(", ", Array.ConvertAll(real.Index.cities, c => c.name)) : "none")}");
            if (entry == null) yield break;
            int liveIn = -1;
            CityDoors.Door liveDoor = default;
            foreach (var id in entry.repoIds)
            {
                int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                int di = ri < 0 ? -1 : city.Doors.FindIndex(dd => dd.repoIndex == ri);
                if (di >= 0) { liveIn = ri; liveDoor = city.Doors[di]; break; }
            }
            Check(liveIn >= 0, $"a repo that lives in {entry.name}: {(liveIn >= 0 ? city.City.repos[liveIn].id : "none")}");
            if (liveIn < 0) yield break;
            int runsBefore = game.Runs.Session.RunId;
            player.Teleport(liveDoor.position + liveDoor.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-liveDoor.outward));
            yield return 0.5f;
            player.Current?.run?.Invoke();
            interior = null;
            for (int i = 0; i < 60 && (interior == null || player.Frozen); i++) { yield return 0.25f; interior = interiorField.GetValue(game) as Interior; }
            if (interior == null) { Check(false, "went inside to reach the origin table"); yield break; }
            player.Teleport(interior.origin.position + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            Check(Prompt(player).StartsWith($"E  Shift to {entry.name}"), $"at its origin table: \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            for (int i = 0; i < 160 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
            Check(game.InRealCity && real.Built && real.BuildingCount > 2000,
                  $"shifted into {entry.name}: {real.BuildingCount:N0} real buildings, {real.StreetCount:N0} streets, {real.Doors.Count} repo towers, {real.Size.x / 1000f:0.0} x {real.Size.y / 1000f:0.0} km");
            yield return 1.2f;
            // A table's shift is free roam: no run, no clock, no Overwriters; only the Dispatch terminal starts a mission.
            Check(!game.Runs.Session.InRun && !game.Runs.Session.ClockRunning && game.Runs.Session.RunId == runsBefore &&
                  game.Runs.Squad.Agents.Count == 0 && game.RunHudText.StartsWith($"FREE ROAM   {RunDirector.PlaceName(game.Real.Manifest)}") &&
                  game.RunHudText.Contains(StoryLines.Get("free.hud")),
                  $"a table's shift is free roam: no run, no clock, no Overwriters; the panel reads \"{game.RunHudText}\"");
            StoryPlaces(game, entry);
            var standing = player.transform.position;
            Check(standing.z > RealCity.Origin.z - 10000f && Mathf.Abs(standing.y) < 1.5f, $"Repo Man stands on {entry.name}'s ground (y = {standing.y:0.00}), outside his repo's tower");
            float minClear = real.DoorClearance.Count > 0 ? Mathf.Min(real.DoorClearance.ToArray()) : 0f;
            Check(real.DoorClearance.Count == real.Doors.Count && real.Doors.Count > 0 && minClear >= 8f,
                  $"every repo tower's door opens onto open ground (the closest wall in front of a door: {minClear:0.0} m)");
            Check(compass == null || (compass.Shown && compass.PortalMarkers == Mathf.Min(RepoCompass.NearestPortals, real.Doors.Count) && compass.BugMarkers == 0),
                  $"in {entry.name} the compass marks the {compass?.PortalMarkers} nearest of its {real.Doors.Count} repo towers");
            yield return 0.4f; // the street signs follow the camera every quarter second
            var names = real.Names;
            string onStreet = names != null ? names.NameAt(player.transform.position, 120f, out float toStreet) : null;
            Check(names != null && names.NameCount > 50 && names.Corners.Count > 50 && names.SignsShown > 0 && onStreet != null,
                  $"{entry.name}'s real street names: {names?.NameCount} streets, {names?.Corners.Count} named corners, {names?.SignsShown} signs up around Repo Man, the nearest street {onStreet}; the HUD says \"{game.LocationText.Replace('\n', ' ')}\"");
            Shot("real-street.png");
            GameViewShot("real-compass.png");
            yield return 0.6f;
            if (names != null && names.NearestSign(player.transform.position, out var paSign, out var paCrossing))
            {
                // A street sign up close, seen from the middle of the crossing it names.
                player.enabled = false;
                if (rig != null) rig.enabled = false;
                cam.transform.position = paCrossing + (paCrossing - paSign).normalized * 2f + Vector3.up * 2.4f;
                cam.transform.LookAt(paSign + Vector3.up * 3f);
                yield return 0.3f;
                Shot("real-sign.png");
                if (rig != null) rig.enabled = true;
                player.enabled = true;
            }
            game.OpenMap();
            yield return 0.6f;
            Check(map != null && map.IsOpen && map.ShownMarkers >= 2 && map.ShownStreetNames > 0,
                  $"in {entry.name} the map shows the real streets around Repo Man ({map?.Zoom * 2f:N0} m top to bottom, {map?.ShownMarkers} marks, {map?.ShownStreetNames} street names)");
            GameViewShot("real-map.png");
            yield return 0.6f;
            // The filter in a real city: only the matching towers stay marked (and lit, on the map).
            if (map != null && map.IsOpen && game.Real.Doors.Count > 0)
            {
                int towers = map.RepoMarks;
                var firstTower = city.City.repos[game.Real.Doors[0].repoIndex];
                var towerDistrict = map.Filter.Quick(MapFilter.Kind.District).Find(c => c.key == firstTower.group);
                int sameDistrict = 0;
                foreach (var d in game.Real.Doors) if (city.City.repos[d.repoIndex].group == firstTower.group) sameDistrict++;
                map.Filter.Add(towerDistrict);
                yield return 0.3f;
                Check(towers == game.Real.Doors.Count && map.RepoMarks == sameDistrict && sameDistrict < towers,
                      $"in {entry.name} the filter keeps only the matching towers marked: {towerDistrict.Label} leaves {map.RepoMarks} of {towers}");
                GameViewShot("real-map-filter.png");
                yield return 0.6f;
                map.Filter.Clear();
            }
            game.CloseMap();
            yield return 0.3f;

            player.enabled = false;
            if (rig != null) rig.enabled = false;
            if (!real.TryDoor(liveIn, out var home)) home = real.Doors[0];
            cam.transform.position = home.position + Quaternion.Euler(0f, 35f, 0f) * home.outward * 420f + Vector3.up * 170f;
            cam.transform.LookAt(home.position + Vector3.up * 15f);
            yield return 0.3f;
            Shot("real-overview.png");
            var tower = real.Doors[0];
            cam.transform.position = tower.position + tower.outward * 34f + Vector3.up * 16f;
            cam.transform.LookAt(tower.position + Vector3.up * 12f);
            yield return 0.3f;
            Shot("real-tower.png");
            if (rig != null) rig.enabled = true;
            player.enabled = true;

            // Into one of the city's repo towers, and back to Repo City from its table.
            player.Teleport(tower.position + tower.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-tower.outward));
            yield return 0.5f;
            Check(Prompt(player).StartsWith("E  Enter"), $"at a tower's door in {entry.name}: \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            interior = null;
            for (int i = 0; i < 60 && (interior == null || player.Frozen); i++) { yield return 0.25f; interior = interiorField.GetValue(game) as Interior; }
            Check(interior != null, "the tower opens into its repo's lobby");
            if (interior == null) yield break;
            player.Teleport(interior.origin.position + Vector3.up * 0.1f, Quaternion.identity);
            yield return 0.5f;
            // Free roam: the way back costs nothing, and he comes out of the same repo's building in Repo City.
            Check(Prompt(player) == "E  Shift back to Repo City", $"its origin table offers the way back, free: \"{Prompt(player)}\"");
            player.Current?.run?.Invoke();
            for (int i = 0; i < 80 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
            int towerHome = city.Doors.FindIndex(dd => dd.repoIndex == tower.repoIndex);
            float fromHome = towerHome >= 0 ? Flat(player.transform.position - city.Doors[towerHome].position) : -1f;
            Check(!game.InRealCity && !player.Frozen && towerHome >= 0 && fromHome < 6f && !game.Runs.Session.InRun && game.Runs.Session.RunId == runsBefore,
                  $"shifted back to Repo City out of {city.City.repos[tower.repoIndex].id}'s door ({fromHome:0.0} m from it): no run was started or lost");

            // Every other baked city: in through one of its repos, its real streets and street names, and back.
            foreach (var other in real.Index.cities)
            {
                if (other.slug == entry.slug) continue;
                int tRepo = -1;
                CityDoors.Door tDoor = default;
                foreach (var id in other.repoIds)
                {
                    int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                    int di = ri < 0 ? -1 : city.Doors.FindIndex(dd => dd.repoIndex == ri);
                    if (di >= 0) { tRepo = ri; tDoor = city.Doors[di]; break; }
                }
                Check(tRepo >= 0, $"{other.name} is baked with {other.repoIds.Length} repos; in Repo City, {(tRepo >= 0 ? city.City.repos[tRepo].id : "none of them")} has a door");
                if (tRepo < 0) continue;
                player.Teleport(tDoor.position + tDoor.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-tDoor.outward));
                yield return 0.5f;
                player.Current?.run?.Invoke();
                interior = null;
                for (int i = 0; i < 60 && (interior == null || player.Frozen); i++) { yield return 0.25f; interior = interiorField.GetValue(game) as Interior; }
                if (interior == null) { Check(false, $"went inside {city.City.repos[tRepo].id} to reach its table"); continue; }
                player.Teleport(interior.origin.position + Vector3.up * 0.1f, Quaternion.identity);
                yield return 0.5f;
                Check(Prompt(player).StartsWith($"E  Shift to {other.name}"), $"{city.City.repos[tRepo].id}'s origin table: \"{Prompt(player)}\"");
                player.Current?.run?.Invoke();
                for (int i = 0; i < 200 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
                Check(game.InRealCity && real.Built && real.Manifest.slug == other.slug && real.BuildingCount > 300 && real.Doors.Count > 0,
                      $"shifted into {other.name}: {real.BuildingCount:N0} real buildings, {real.StreetCount:N0} streets, " +
                      $"{real.Doors.Count} of its {other.repoIds.Length} repos in towers, {real.Size.x / 1000f:0.0} x {real.Size.y / 1000f:0.0} km");
                if (!game.InRealCity) continue;
                yield return 1.4f;
                var tNames = real.Names;
                Check(tNames != null && tNames.NameCount > 20 && tNames.Corners.Count > 0,
                      $"{other.name}'s real street names: {tNames?.NameCount} streets, {tNames?.Corners.Count} named corners, {tNames?.SignsShown} signs up around Repo Man; the HUD says \"{game.LocationText.Replace('\n', ' ')}\"");
                if (GameFonts.NeedsHan(game.LocationText))
                    Check(GameFonts.Han != null && game.LocationFont == GameFonts.Han,
                          $"{other.name}'s Chinese street name is drawn in Repo City Han, so the web build shows it too ({game.LocationFont?.name})");
                float tClear = real.DoorClearance.Count > 0 ? Mathf.Min(real.DoorClearance.ToArray()) : 0f;
                Check(real.DoorClearance.Count > 0 && tClear >= 8f,
                      $"every tower door in {other.name} opens onto open ground (closest wall in front: {tClear:0.0} m; {real.PassedOver} buildings passed over)");
                Shot($"{other.slug}-street.png");
                GameViewShot($"{other.slug}-hud.png");
                yield return 0.6f;
                game.OpenMap();
                yield return 0.6f;
                Check(map != null && map.IsOpen && map.ShownStreetNames > 0 && map.LandmarkMarks > 0,
                      $"{other.name}'s map writes {map?.ShownStreetNames} street names along its streets and marks {map?.LandmarkMarks} landmarks");
                GameViewShot($"{other.slug}-map.png");
                yield return 0.6f;
                game.CloseMap();
                yield return 0.3f;

                // Its landmarks, named from OpenStreetMap's points of interest: on the map, and as signs at street level.
                var lm = real.Landmarks;
                int signed = lm != null ? lm.Landmarks.FindAll(l => l.hasSign).Count : 0;
                var onTowers = lm != null ? lm.Landmarks.FindAll(l => l.towerRepo >= 0).ConvertAll(l => $"{l.name} is {city.City.repos[l.towerRepo].id}'s tower") : new List<string>();
                Check(lm != null && lm.Landmarks.Count >= 3 && signed * 2 >= lm.Landmarks.Count,
                      $"{other.name}'s landmarks ({lm?.Landmarks.Count}, {signed} with a street sign): {(lm != null ? string.Join(", ", lm.Landmarks.ConvertAll(l => l.name)) : "")}" +
                      (onTowers.Count > 0 ? $". On repo towers: {string.Join("; ", onTowers)}" : ". None stands on a repo's tower"));
                StoryPlaces(game, other);
                if (other.slug == "washington-dc" && lm != null)
                {
                    var p = real.Projection.FromLatLon(38.8977, -77.0365);
                    var whiteHouseAt = RealCity.Origin + new Vector3(p.x, 0f, p.y);
                    var wh = lm.Find("White House", whiteHouseAt, 60f);
                    string street = wh != null && real.Names.NearestStreet(wh.sign, 40f, out _, out _, out var signStreet) ? signStreet : "no street";
                    Check(wh != null && wh.hasSign,
                          $"the White House is labeled: \"{wh?.name}\", {(wh != null ? Flat(wh.position - whiteHouseAt) : -1f):0} m from 38.8977, -77.0365, " +
                          $"its sign {(wh != null ? Flat(wh.sign - wh.position) : -1f):0} m away by {street}{(wh != null && wh.towerRepo >= 0 ? $" (it is {city.City.repos[wh.towerRepo].id}'s tower)" : "")}");
                    if (wh != null && wh.hasSign)
                    {
                        // In front of its sign, looking at it, the White House behind it.
                        player.Teleport(wh.sign + wh.facing * 7f + Vector3.up * 0.2f, Quaternion.LookRotation(-wh.facing));
                        yield return 0.6f;
                        lm.Refresh();
                        yield return 0.4f;
                        Check(lm.SignUp(wh), $"standing by it, its sign is up ({lm.SignsShown} landmark signs around Repo Man)");
                        Object.FindAnyObjectByType<GameHud>()?.Toast("", 0f); // the drill's toast would cover the sign
                        yield return 0.2f;
                        GameViewShot("dc-white-house-sign.png");
                        yield return 0.6f;
                        game.OpenMap();
                        yield return 0.4f;
                        map.CenterOn(wh.position, 330f);
                        yield return 0.4f;
                        GameViewShot("dc-landmarks-map.png");
                        yield return 0.6f;
                        game.CloseMap();
                        yield return 0.3f;
                    }
                }

                player.enabled = false;
                if (rig != null) rig.enabled = false;
                if (tNames != null && tNames.NearestSign(player.transform.position, out var tSign, out var tCrossing))
                {
                    cam.transform.position = tCrossing + (tCrossing - tSign).normalized * 2f + Vector3.up * 2.4f;
                    cam.transform.LookAt(tSign + Vector3.up * 3f);
                    yield return 0.3f;
                    Shot($"{other.slug}-sign.png");
                }
                // The skyline from high over the south-west.
                var top = real.Doors[0];
                cam.transform.position = top.position + new Vector3(-330f, 420f, -520f);
                cam.transform.LookAt(top.position + Vector3.up * 60f);
                yield return 0.3f;
                Shot($"{other.slug}-overview.png");
                if (rig != null) rig.enabled = true;
                player.enabled = true;

                player.Teleport(top.position + top.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-top.outward));
                yield return 0.5f;
                Check(Prompt(player).StartsWith("E  Enter"), $"at a tower's door in {other.name}: \"{Prompt(player)}\"");
                player.Current?.run?.Invoke();
                interior = null;
                for (int i = 0; i < 60 && (interior == null || player.Frozen); i++) { yield return 0.25f; interior = interiorField.GetValue(game) as Interior; }
                if (interior != null)
                {
                    player.Teleport(interior.origin.position + Vector3.up * 0.1f, Quaternion.identity);
                    yield return 0.5f;
                    player.Current?.run?.Invoke();
                    for (int i = 0; i < 80 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                }
                Check(!game.InRealCity && !player.Frozen && !game.Runs.Session.InRun && game.Runs.Session.RunId == runsBefore,
                      $"and back from {other.name} to Repo City through one of its towers' tables: free roam, no run");
            }

            // The Extraction Protocol (the team's brief): runs, Uncommitted Memory, banking, and the save.
            var runs = game.Runs;
            var session = runs.Session;
            var store = runs.Store;
            Check(!session.InRun && !session.ClockRunning && runs.Prompt == null && (game.RunHudText.Length == 0 || game.RunHudText.StartsWith("TIP")),
                  $"in Repo City there's no run and no clock (the panel shows the tutorial's hint at most: \"{game.RunHudText}\")");

            // Uncommitted Memory on its own: integer units, capped at 10.
            var mem = new MemoryInventory();
            bool fiveFit = true;
            for (int i = 0; i < 5; i++) fiveFit &= mem.TryAdd(Items.ForRepair($"t:a#{i}", "a", $"#{i}"));
            var archive = new MemoryItem { id = "t:archive", kind = ItemKind.ArchiveData, weight = 1, value = 60, repo = "b" };
            var core = new MemoryItem { id = "t:core", kind = ItemKind.CoreShard, weight = 4, value = 400, repo = "c" };
            bool full = mem.Used == 10 && !mem.CanFit(1) && !mem.TryAdd(archive);
            bool swapFits = mem.TryReplace(0, archive, out var droppedFragment) && droppedFragment.kind == ItemKind.CommitFragment && mem.Used == 9;
            bool swapRefused = !mem.CanReplace(0, core.weight) && !mem.TryReplace(1, core, out _) && mem.Used == 9;
            Check(fiveFit && full && swapFits && swapRefused,
                  "Uncommitted Memory holds 10 units: 5 Commit Fragments fit exactly, nothing more does, a swap that frees enough works, one that doesn't is refused");

            var drillCity = game.Real.Index?.cities == null ? null : Array.Find(game.Real.Index.cities, c => c.slug == "toronto");
            int drillRepo = -1;
            if (drillCity != null)
                foreach (var id in drillCity.repoIds)
                {
                    int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                    if (ri >= 0 && city.Doors.Exists(d => d.repoIndex == ri)) { drillRepo = ri; break; }
                }
            if (drillCity == null || drillRepo < 0) Check(false, "Toronto is baked, with a repo in Repo City to deploy from");
            else
            {
                // The contracts, baked by Tools/bake/contracts.mjs from the real open issues of the repos placed in each city.
                var torontoContracts = ContractBook.For("toronto");
                int bakedContracts = 0;
                foreach (var c in ContractBook.Manifest.cities) bakedContracts += c.contracts.Length;
                Check(torontoContracts != null && torontoContracts.contracts.Length >= 2 && bakedContracts > 20,
                      $"contracts are baked for {ContractBook.Manifest.cities.Length} cities, {bakedContracts} in all (Toronto {torontoContracts?.contracts.Length})");

                // The Dispatch terminal on the plaza, with three tabs. A new save has only the Story tab: mission 1, the drill.
                int lastRun = session.RunId; // the city visits above were free roam: no runs
                yield return 0.3f;
                Check(runs.TutorialStep == "tut.dispatch" && game.RunHudText.Contains("TIP  " + StoryLines.Get("tut.dispatch").Substring(0, 20)),
                      $"a new save's first hint points to Dispatch: \"{StoryLines.Get("tut.dispatch")}\"");
                yield return 0.3f;
                var mini = game.MiniMap;
                Check(mini.Shown && mini.ArrowShown && mini.Draws > 0 && mini.ScreenRect.xMin < Screen.width * 0.2f && mini.ScreenRect.yMin < Screen.height * 0.1f &&
                      !UnityEngine.Object.FindAnyObjectByType<GameHud>().AllText.Contains("WASD"),
                      $"on the plaza the minimap is up in the bottom-left corner, Repo Man's arrow in its middle, {mini.Marks} marks on it " +
                      $"(drawn {mini.Draws} times), and no controls line along the bottom");
                {
                    // His voice: every line of his in lines.json has a recording, each loads, and a line whose words
                    // change picks the recording made for its words (or the one that leaves the changing part out).
                    var unvoiced = new List<string>();
                    foreach (var id in StoryLines.Ids) if (StoryLines.IsHis(id) && !VoiceLines.Has(id)) unvoiced.Add(id);
                    // The lines written Nov 24 (his short briefs, hints and word on what's near) wait for the go-ahead on
                    // their recordings; until then they type out without his voice.
                    // (And the Nov 26 amendments' new and reworded ones: the push on Shift's, and his word on progress.)
                    static bool Waiting(string id) => id.StartsWith("hint.") || id.StartsWith("ctx.") || id.StartsWith("lm.") || id.StartsWith("run.") ||
                                                      id == "hub.bugs" || id == "m5.end" || id.EndsWith(".start") || id.EndsWith(".start.2") ||
                                                      id == "push.full" || id == "push.letgo" || id.StartsWith("p.") || id.StartsWith("x.") || id.StartsWith("n.");
                    var waiting = unvoiced.FindAll(Waiting);
                    unvoiced.RemoveAll(Waiting);
                    int clips = 0, badClips = 0;
                    float longest = 0f;
                    foreach (var key in VoiceLines.Keys)
                    {
                        clips++;
                        var clip = VoiceLines.Load(key);
                        if (clip == null || clip.length < 0.3f) badClips++;
                        else longest = Mathf.Max(longest, clip.length);
                    }
                    string cityKey = VoiceLines.KeyFor("tx.noise.2", StoryLines.Get("tx.noise.2", ("city", "Toronto")));
                    string page = VoiceLines.KeyFor("reading.done", StoryLines.Get("reading.done", ("n", "4")));
                    string time = VoiceLines.KeyFor("stage.1", StoryLines.Get("stage.1", ("left", "4:40")));
                    Check(unvoiced.Count == 0 && clips >= 221 && badClips == 0 && cityKey == "tx_noise_2__toronto" && page == "reading_done__4" && time == "stage_1",
                          $"every line of Contribution Man's has his voice: {clips} recordings load (the longest {longest:0.0} s)" +
                          (unvoiced.Count > 0 ? $"; none for {string.Join(", ", unvoiced)}" : "") +
                          (waiting.Count > 0 ? $"; {waiting.Count} new lines wait for their recordings and type out silently" : "") +
                          $"; a city's line picks its own ({cityKey}), a page's its own ({page}), and a line with the time left the one without it ({time})");
                }
                player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
                yield return 0.5f;
                Check(Prompt(player).StartsWith("E  Dispatch"), $"at Dispatch's counter on the plaza the prompt reads \"{Prompt(player)}\"");
                player.Current?.run?.Invoke();
                yield return 1.2f;
                for (int i = 0; i < 60 && runs.KeeperWaiting != null; i++) yield return 0.25f;
                var m1 = MissionBook.Get("m1");
                var things = runs.DispatchItems;
                Check(m1 != null && runs.DispatchOpen && runs.CounterOpen && runs.Tab == DispatchTab.Story && things != null && things.Count == 5 &&
                      things[0].TagText.Contains("MISSION 1") && things[1].TagText.Contains("later") && things[2].TagText.Contains("later") &&
                      runs.DispatchTalk == null && !runs.Said.Contains("m1.brief.1") && runs.KeeperSaid.Length > 0,
                      $"E at Dispatch's counter: Vela greets him (\"{runs.KeeperSaid}\"), the mission dossier picked out (\"{things?[0].TagText.Replace("\n", " ")}\"), " +
                      "Contracts and Travel on the counter for later");
                GameViewShot("dispatch-counter.png");
                {
                    // Her voice (Helena's, the user's pick): every one of her lines recorded (her 24 send-offs by mission and
                    // city, her shifts, her returning greetings and goodbyes: all in the keepers' re-voice in their new voices,
                    // one delivery for every line), and her greeting playing now.
                    var hers = new List<string>();
                    foreach (var id in StoryLines.Ids)
                        if (StoryLines.IsKeepers(id) == "Vela") hers.Add(id);
                    var silent = hers.FindAll(id => !VoiceLines.Has(id));
                    Check(hers.Count >= 69 && silent.Count == 0 && runs.DispatchKiosk.Keeper.Speaking,
                          $"Vela speaks in her own voice: all {hers.Count} of her lines are recorded{(silent.Count > 0 ? $" (not: {string.Join(", ", silent)})" : "")}, " +
                          "and her greeting is playing");
                }
                yield return 0.4f;
                runs.CounterPress("open");
                yield return 1.0f;
                Check(runs.CounterFocus == "story" && runs.ScreenText.Contains("MISSION 1: FIRST PATCH") && runs.ScreenText.Contains("Toronto") &&
                      !runs.ScreenText.Contains("Contribution Man") && runs.KeeperSaid == StoryLines.Get("vela.story"),
                      "E takes the dossier up close: mission 1, First patch, in Toronto, on Dispatch's green screen (his brief waits for the landing; " +
                      "the Logbook keeps all of it); Vela says what it is");
                Check(runs.BubbleInView(out var bubbleDossier), $"Vela's bubble is wholly on screen beside the dossier, clear of it ({bubbleDossier})");
                GameViewShot("run-dispatch.png");

                // His comm box over a screen (the test gives him mission 1's whole brief over Dispatch as a screen's lines, the
                // way the ending's choice has his debrief): it comes up with its sound and his face (the portrait camera drawing
                // only now); the line comes in word by word; the skip key shows the rest at once, and again goes to his next
                // line; after his last, it closes with its own sound, his face goes, and Dispatch is still open under it.
                var comm = CommBox.Instance;
                comm.Silence();
                for (int i = 0; i < 20 && comm.IsOpen; i++) yield return 0.1f;
                for (int i = 0; i < 40 && runs.DispatchKiosk.Keeper.Speaking; i++) yield return 0.25f;
                comm.SayOver("test.box", ("m1.brief.1", StoryLines.Get("m1.brief.1")), ("m1.brief.2", StoryLines.Get("m1.brief.2")),
                             ("m1.brief.3", StoryLines.Get("m1.brief.3")));
                yield return null;
                yield return null;
                yield return null;
                int c1 = comm.CharsShown, sounds = GameSounds.Total;
                float x1 = comm.CursorAt.x;
                bool cursorSeen = false;
                for (float t = 0f; t < 1.15f; t += Time.unscaledDeltaTime) { yield return null; cursorSeen |= comm.CursorShown; } // a whole blink
                int c2 = comm.CharsShown, letters = comm.CharsTotal;
                float x2 = comm.CursorAt.x;
                Check(comm.IsOpen && comm.Opens > 0 && GameSounds.Count("comm-open") > 0 && comm.Portrait.Rendering && comm.Portrait.Head != null &&
                      comm.CurrentMode == CommBox.Mode.Screen && comm.LineId == "m1.brief.1" && c2 > c1 + 3 && c2 < letters && cursorSeen && x2 != x1 &&
                      GameSounds.Total == sounds,
                      $"his comm box opened with the comm-open sound and his face (the portrait camera on, framing {comm.Portrait.Head?.name}); " +
                      $"\"m1.brief.1\" types out letter by letter: {c1}, then {c2} of {letters} ({CommBox.CharsPerSecond:0} a second), the block cursor " +
                      $"blinking at the end and moving with it ({x1:0} to {x2:0}; seen {cursorSeen}), and no sound for the letters ({GameSounds.Total - sounds} played)");
                var hudNow = UnityEngine.Object.FindAnyObjectByType<GameHud>();
                Check(comm.VoiceKey == "m1_brief_1" && comm.VoicePlaying && GameMusic.Duck < 1f,
                      $"he says the line too: \"{comm.VoiceKey}\" plays while it types, and the music dips under him (to {GameMusic.Duck:0.00})");
                Check(!game.MiniMap.Shown && !hudNow.PanelRect.Overlaps(comm.ScreenRect) && !hudNow.PanelRect.Overlaps(comm.FaceRect),
                      $"the minimap hides under Dispatch, and the comm box and his face stay clear of its panel (panel {hudNow.PanelRect.yMin:0} px up, box top {comm.ScreenRect.yMax:0})");
                comm.TestSkip();
                yield return null;
                yield return null;
                bool whole = comm.LineId == "m1.brief.1" && comm.CharsShown == comm.CharsTotal && comm.HintText.Contains("next");
                comm.TestSkip();
                yield return null;
                yield return null;
                bool nextLine = comm.LineId == "m1.brief.2" && comm.CharsShown < comm.CharsTotal && comm.VoiceKey == "m1_brief_2";
                Check(whole && nextLine && runs.DispatchOpen,
                      $"the skip key (Space, Enter or a click) shows the rest of the line at once (\"{comm.HintText}\"), and again goes to his next line, \"m1.brief.2\"");
                int closes = comm.Closes, closeSounds = GameSounds.Count("comm-close");
                for (int i = 0; i < 12 && comm.LineId != null; i++) { comm.TestSkip(); yield return null; yield return null; }
                yield return 0.6f;
                Check(comm.LineId == null && !comm.IsOpen && comm.Closes == closes + 1 && GameSounds.Count("comm-close") == closeSounds + 1 &&
                      !comm.Portrait.Rendering && !comm.VoicePlaying && GameMusic.Duck == 1f && runs.DispatchOpen && runs.ScreenText.Contains("MISSION 1: FIRST PATCH"),
                      "after his last line the next press closes the box: the comm-close sound, his face decompiles and the portrait camera stops; Dispatch stays open");
                yield return 0.3f;
                Check(runs.TutorialStep == "tut.deploy", $"with Dispatch open, the hint says how to deploy: \"{StoryLines.Get("tut.deploy")}\"");
                yield return 0.3f;
                runs.DispatchShow(DispatchTab.Contracts);
                yield return 1.4f;
                Check(runs.Tab == DispatchTab.Contracts && runs.ScreenText.Contains("Opens after mission 1") && runs.KeeperSaid == StoryLines.Get("vela.locked"),
                      "the contracts clipboard, not open yet, says what opens it, and Vela says not yet");
                runs.DispatchShow(DispatchTab.Story);
                yield return 1.4f;
                runs.DispatchStory();
                for (int i = 0; i < 200 && (session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
                yield return null; // the run panel shows the run from the next frame
                var firstContract = session.Contracts.Count > 0 ? session.Contracts[0].Def : null;
                Check(session.State == RunState.Active && session.Mission == m1 && session.City == "Toronto" && session.Drill && session.RunId == lastRun + 1 &&
                      session.Integrity == 100 && session.Memory.Count == 0 && store.Data.activeRunId == session.RunId && session.Contracts.Count == 1 &&
                      runs.BeaconCount == 1 && runs.Squad.Graph == null && game.ActiveWaypoint != null && game.ActiveWaypoint.label.StartsWith("Contract: ") &&
                      game.RunHudText.StartsWith("MISSION 1") && game.RunHudText.Contains(StoryLines.Get("m1.obj.1", ("repo", firstContract?.repo))),
                      $"the Story tab deploys mission 1 as run #{session.RunId} to Toronto: the {RunDirector.Clock(session.Length)} drill with 1 contract ({firstContract?.repo}: " +
                      $"a red beacon and the waypoint), no Overwriters, memory empty, written ahead to the save; the run panel reads \"{game.RunHudText.Replace('\n', ' ')}\"");
                GameViewShot("run-contract.png");
                Check(runs.Said.Contains("m1.start") && runs.Said.Contains("m1.start.2") && runs.LogNow?.title == "Mission 1: First patch" &&
                      runs.LogNow.brief.Contains(StoryLines.Get("m1.brief.3")),
                      $"landing in Toronto he gives the short brief, \"{StoryLines.Get("m1.start")}\", then a tip; the Logbook's page has the whole brief");
                yield return 0.6f;
                {
                    var mm = game.MiniMap;
                    var wp = game.ShownWaypoint;
                    var me = player.transform.position;
                    float yaw = Camera.main.transform.eulerAngles.y;
                    var bearing = (Vector2)(Quaternion.Euler(0f, 0f, yaw) * new Vector2(wp != null ? wp.position.x - me.x : 0f, wp != null ? wp.position.z - me.z : 0f));
                    float off = wp != null ? Vector2.Angle(bearing, mm.WaypointOnMap) : 180f;
                    Check(mm.Shown && wp != null && mm.WaypointAt.HasValue && (mm.WaypointAt.Value - wp.position).sqrMagnitude < 0.01f && off < 4f && !game.Map.Dark,
                          $"on the run the minimap is up, and its waypoint mark is the full map's waypoint (\"{wp?.label}\"), {off:0.0} degrees off its bearing " +
                          "with the map turned to the camera");
                }
                for (int i = 0; i < 40 && game.Music.Playing != "city"; i++) yield return 0.25f; // (Toronto's own theme loads with the city)
                Check(runs.TutorialStep == "tut.beacon" && game.RunHudText.Contains("TIP") && game.Music.Playing == "city" && game.Music.CitySlug == "toronto",
                      $"in mission 1 the hint says to follow the red beacon, and Toronto's own theme plays ({game.Music.Playing}, {game.Music.CitySlug}, " +
                      $"{game.Music.FullWeight:0.00} of the way to its full arrangement)");
                // Mission 1's first dome gets Contribution Man's warning (once ever).
                var domeAt = player.transform.position + player.transform.forward * 40f;
                runs.Field.Spawn(domeAt, 5f);
                yield return 0.2f;
                Check(runs.Said.Contains("m1.dome") && comm.HasSaid("m1.dome"), $"the first dome of mission 1 gets its warning, in his comm box: \"{StoryLines.Get("m1.dome")}\"");
                runs.Field.Clear();
                // In play his lines take their turn and move on by themselves: no key, and Repo Man is never held for them.
                comm.Say("test.play.1", "One line in play, after the dome's.", 0f);
                comm.Say("test.play.2", "And the next one, after that.", 0f);
                bool inPlay = comm.IsOpen && comm.CurrentMode == CommBox.Mode.Play && !player.Frozen;
                float waited = 0f;
                while (waited < 20f && !comm.HasShown("test.play.2")) { yield return 0.25f; waited += 0.25f; }
                Check(inPlay && comm.HasShown("test.play.1") && comm.HasShown("test.play.2"),
                      $"in a run his lines move on by themselves: the dome's warning, then two more, the last up {waited:0.0} s later with no key pressed, " +
                      "and Repo Man is free to move all the while");
                comm.Say("test.play.layout", "The minimap, my face and this box, all at once.", 6f);
                yield return 0.8f;
                {
                    Rect boxR = comm.ScreenRect, faceR = comm.FaceRect, miniR = game.MiniMap.ScreenRect;
                    Check(comm.IsOpen && game.MiniMap.Shown && !boxR.Overlaps(faceR) && !boxR.Overlaps(miniR) && !faceR.Overlaps(miniR) &&
                          miniR.xMax < boxR.xMin && boxR.xMax < faceR.xMin,
                          $"on a run the minimap (bottom left), the comm box (between) and his face (bottom right) are all up, none over another " +
                          $"(minimap to x {miniR.xMax:0}, box {boxR.xMin:0} to {boxR.xMax:0}, face from {faceR.xMin:0})");
                    GameViewShot("comm-run.png");
                }
                float before = session.Remaining;
                yield return 1.2f;
                Check(session.Remaining < before - 0.5f, $"its clock counts down: {RunDirector.Clock(before)} to {RunDirector.Clock(session.Remaining)}");
                game.SetPaused(true);
                yield return 0.1f;
                float frozenAt = session.Remaining;
                yield return 1.0f;
                Check(session.Remaining == frozenAt, "pausing freezes the run clock");
                game.SetPaused(false);
                yield return 0.3f;
                Check(!session.ExtractionOpen && !runs.MarkerShown, "the extraction point stays shut until a repair");
                GameViewShot("run-started.png");
                yield return 0.6f;

                // The first repair: a Commit Fragment into memory, and the exit opens.
                var toronto = game.Real;
                int contractRepo = firstContract == null ? -1 : Array.FindIndex(city.City.repos, r => r.id == firstContract.repo);
                CityDoors.Door runDoor = default;
                if (contractRepo < 0 || !toronto.TryDoor(contractRepo, out runDoor)) Check(false, "the drill's contract repo has a tower in Toronto");
                else
                {
                    var walk = runDoor.position - player.transform.position;
                    walk.y = 0f;
                    Check(walk.magnitude > 100f && walk.magnitude < 400f, $"Repo Man comes out {walk.magnitude:N0} m from the contract's tower: a short walk");
                    string bugRepo = city.City.repos[runDoor.repoIndex].id;
                    player.Teleport(runDoor.position + runDoor.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-runDoor.outward));
                    comm.Say("test.play.door", "Go on in. I'll keep talking.", 0f);
                    yield return 0.5f;
                    string doorPrompt = Prompt(player);
                    bool talkingAtDoor = comm.IsOpen && comm.HasSaid("test.play.door") && doorPrompt.StartsWith("E ");
                    player.Current?.run?.Invoke();
                    Interior runInside = null;
                    for (int i = 0; i < 60 && (runInside == null || player.Frozen); i++) { yield return 0.25f; runInside = interiorField.GetValue(game) as Interior; }
                    Check(talkingAtDoor && runInside != null,
                          $"E still interacts while he talks: with his box up, the tower door's prompt reads \"{doorPrompt}\" and E takes Repo Man inside");
                    var runBug = runInside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
                    yield return 0.3f;
                    Check(runs.TutorialStep == "tut.fix", $"inside the contract's tower the hint says how to fix: \"{StoryLines.Get("tut.fix")}\"");
                    if (runBug == null) Check(false, $"inside {bugRepo}, a bug to fix");
                    else
                    {
                        player.Teleport(runBug.position + Vector3.up * 0.1f, player.transform.rotation);
                        yield return 0.6f;
                        player.Current?.run?.Invoke();
                        for (int i = 0; i < 60 && (!runBug.bug.Fixed || player.Frozen); i++) yield return 0.25f;
                        Check(runs.Said.Contains("m1.fixed"), $"the fix gets mission 1's line: \"{StoryLines.Get("m1.fixed")}\"");
                        Check(session.ExtractionOpen && session.Repairs == 1 && session.ContractsDone == 1 && runs.BeaconCount == 0 &&
                              session.Memory.Count == 1 && session.Memory.Used == 2 && session.Memory.Carried[0].kind == ItemKind.CommitFragment,
                              $"fixing a bug in {bugRepo} completes the contract, puts a Commit Fragment (2 units) in memory ({session.Memory.Used}/{session.Memory.Capacity}) " +
                              "and opens the extraction");
                        var reward = session.Memory.Carried[0];
                        session.Bus.Raise(new BugFixed { runId = session.RunId, repoId = reward.repo, issue = reward.issue });
                        Check(session.Memory.Count == 1 && session.Repairs == 1, "the same repair reported twice rewards nothing more (the run's ledger)");
                        player.Teleport(runInside.exit.position + Vector3.up * 0.1f, runInside.spawnRotation);
                        yield return 0.5f;
                        player.Current?.run?.Invoke();
                        for (int i = 0; i < 40 && (interiorField.GetValue(game) != null || player.Frozen); i++) yield return 0.25f;
                        yield return 0.3f;
                        // The uplink comes up as he steps out of the door (inside, the city's streets are switched off): at
                        // a street crossing along the streets, never a dead end (the playtest found one in a courtyard).
                        var away = runs.ExtractionPoint - runDoor.position;
                        away.y = 0f;
                        Check(runs.MarkerShown && game.ActiveWaypoint?.label == "Extraction point" && away.magnitude > 60f && away.magnitude < 900f &&
                              Walkability.ToStreet(game.Real.Roads, RealCity.Origin, runs.ExtractionPoint),
                              $"out of the door, the uplink comes up: a gold ring and waypoint {away.magnitude:N0} m from its door, open to the city ({runs.ExitPlacement})");
                    }
                }

                // The extraction (the user's Nov 26 amendments): Shift (RT) in the ring starts the push; holding it fills the SHIFT
                // bar right under the clock in a third of the push, letting go keeps what it has, and once it's full he only has to
                // stay in the ring till the countdown's out (which waits at zero for a bar that isn't full). Then the commit. Time
                // runs 4x for this part of the test.
                if (runs.MarkerShown)
                {
                    yield return ShiftPushChecks(game, player);
                    for (int i = 0; i < 60 && !Filed(runs); i++) yield return 0.25f;
                    var homeOffset = player.transform.position - game.PlazaSpawn;
                    homeOffset.y = 0f;
                    Check(session.State == RunState.Hub && session.End == RunEnd.Extracted && !game.InRealCity && homeOffset.magnitude < 3f && !runs.ScreenOpen &&
                          runs.ScreenText.Length == 0 && runs.ReportText.Contains("fix(toronto): stabilized 1 repository") && runs.ReportText.Contains("+ Commit Fragment"),
                          "after 20 s in the ring: back on Repo City's plaza, and no report screen; the report has the fictional commit, " +
                          "\"fix(toronto): stabilized 1 repository\", + Commit Fragment");
                    Check(runs.ReportText.Contains("MISSION 1 COMPLETE: First patch") && EndSaid(runs, "m1.debrief") &&
                          runs.ReportText.Contains("Mission 2 (Root access)") && runs.ReportText.Contains("Dispatch's Travel tab") &&
                          store.Data.missionsDone.Contains("m1") && MissionBook.Unlocked(store.Data, "contracts") && MissionBook.Unlocked(store.Data, "travel") &&
                          MissionBook.Next(store.Data)?.id == "m2" && store.Data.history[store.Data.history.Count - 1].mission == "m1",
                          $"the report says mission 1 is complete, with what it opened (mission 2, Contracts, Travel), and his end brief is \"{StoryLines.Get("m1.debrief")}\"; " +
                          "the save has it");
                    {
                        var lbHud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
                        string lbNotice = lbHud != null ? lbHud.NoticeText : "";
                        var lbRect = lbHud != null ? lbHud.NoticeRect : default;
                        Check(lbNotice.StartsWith("MISSION 1 COMPLETE") && lbNotice.Contains("Report in Logbook") && !lbNotice.Contains("\n") &&
                              lbRect.xMin > Screen.width * 0.4f && lbRect.yMin > Screen.height * 0.7f,
                              $"one line at the top right, clear of the middle of the screen, says so: \"{lbNotice}\" " +
                              $"(from x {lbRect.xMin:0} of {Screen.width}, y {lbRect.yMin:0} of {Screen.height})");
                    }
                    GameViewShot("run-commit.png");
                    yield return 0.6f;
                    var bankedData = store.Data;
                    Check(bankedData.banked[(int)ItemKind.CommitFragment] == 1 && bankedData.score == 100 && bankedData.extractions == 1 && session.Memory.Count == 0 &&
                          store.Settled(session.RunId) && bankedData.activeRunId == 0,
                          $"the haul is banked: {bankedData.banked[0]} Commit Fragment, score {bankedData.score}, {bankedData.extractions} extraction; memory is empty again");
                    Check(!session.Settle() && store.Data.banked[0] == 1 && store.Data.score == 100, "banking the same run again does nothing");
                    var reloaded = new ProgressionStore(SmokeSave);
                    reloaded.Load();
                    var lastCommit = reloaded.Data.history.Count > 0 ? reloaded.Data.history[reloaded.Data.history.Count - 1] : null;
                    Check(reloaded.Data.banked[0] == 1 && reloaded.Data.extractions == 1 && lastCommit?.message == "fix(toronto): stabilized 1 repository",
                          $"the save reloads with the banked haul and commit {lastCommit?.hash} in the run history");
                    var lbSaved = reloaded.Data.logbook.Count > 0 ? reloaded.Data.logbook[reloaded.Data.logbook.Count - 1] : null;
                    Check(lbSaved != null && lbSaved.title == "Mission 1: First patch" && lbSaved.report == runs.ReportText && lbSaved.unlocked.Contains("Mission 2") &&
                          lbSaved.said.Contains(StoryLines.Get("m1.start")) && lbSaved.brief.Contains(StoryLines.Get("m1.brief.1")),
                          $"the Logbook is in the save: mission 1's page, with the whole brief, his lines ({lbSaved?.said.Count}), the report and what it opened");
                    for (int i = 0; i < 12 && player.Frozen; i++) yield return 0.25f;
                    Check(!runs.ScreenOpen && !player.Frozen, "nothing holds him on the plaza: he's free to move as soon as he's home");
                    // The Logbook, from the pause menu: the newest page first, the whole report on it; Page Down (or the wheel, or
                    // the right stick) scrolls it; Back returns to the pause menu, and straight to play when L opened it.
                    game.SetPaused(true);
                    yield return 0.2f;
                    mainMenu.ShowLogbook(false);
                    yield return 0.3f;
                    string lbText = mainMenu.LogbookText;
                    Check(mainMenu.LogbookOpen && mainMenu.InSubPanel && mainMenu.LogbookSelected == 0 && lbText.Contains("Mission 1: First patch") &&
                          lbText.Contains("MISSION 1 COMPLETE: First patch") && lbText.Contains("fix(toronto): stabilized 1 repository") &&
                          lbText.Contains(StoryLines.Get("m1.brief.2")) && lbText.Contains(StoryLines.Get("m1.start")) && lbText.Contains("<color=#80e3ff>Contribution Man:</color>"),
                          $"Pause, Logbook: mission 1's page on top ({mainMenu.LogbookCount} in all), with its whole brief, his lines (his name in his cyan) and the full report");
                    GameViewShot("logbook.png");
                    yield return 0.4f;
                    bool lbScrolls = mainMenu.LogbookScrolls;
                    mainMenu.ScrollEntry(1f);
                    yield return 0.2f;
                    float lbScrolled = mainMenu.LogbookScrolled;
                    mainMenu.Back();
                    yield return 0.2f;
                    Check((lbScrolled > 0f) == lbScrolls && mainMenu.IsOpen && !mainMenu.LogbookOpen && game.Paused,
                          $"Page Down scrolls a long page ({lbScrolled:0.00} of the way down; longer than the page: {lbScrolls}); Back returns to the pause menu");
                    mainMenu.ShowLogbook(true); // as L opens it in play
                    yield return 0.2f;
                    mainMenu.Back();
                    yield return 0.3f;
                    Check(!game.Paused && !mainMenu.IsOpen && Time.timeScale == 1f, "opened with L, Back (or Esc) goes straight back to play");
                }
                Time.timeScale = 1f;
                runs.TestHold = false;

                // An unreadable save starts fresh, with the broken text kept aside.
                var broken = new ProgressionStore(SmokeSave + "-broken");
                broken.WriteRaw("{ this is not a save");
                broken.Load();
                Check(broken.Data.extractions == 0 && broken.Data.nextRunId == 1 && broken.LoadNote.Length > 0, $"an unreadable save starts fresh: \"{broken.LoadNote}\"");
                broken.Wipe();

                // The next run gets the full 12 minutes. Memory fills up, and then the clock runs out.
                int doneRun = session.RunId;
                game.StartCoroutine(game.Deploy(drillCity));
                for (int i = 0; i < 200 && (session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
                bool loadout = session.Memory.Count == 1 && session.Memory.Carried[0].kind == ItemKind.PatchModule && session.Memory.Carried[0].value == 0;
                Check(session.State == RunState.Active && session.RunId == doneRun + 1 && session.Length == RunSession.RunSeconds && !session.ExtractionOpen &&
                      session.Repairs == 0 && loadout && session.Memory.Used == 3 &&
                      session.Contracts.Count >= 1 && session.Contracts.Count <= ContractBook.RunContracts,
                      $"after a first extraction the next run (#{session.RunId}) gets the full {RunDirector.Clock(session.Length)} and {session.Contracts.Count} contracts, " +
                      "with a fresh clock and the exit shut again; memory holds only the Patch Module every mission brings (3 units, scores nothing)");
                Check(!session.Deploy("Elsewhere") && session.City == "Toronto" && session.State == RunState.Active, "a second deploy during a run does nothing");
                session.Memory.RemoveAt(0); // the memory test below counts from empty
                for (int i = 1; i <= 6; i++) session.Bus.Raise(new BugFixed { runId = session.RunId, repoId = "smoke/test", issue = $"#{i}" });
                yield return 0.5f;
                Check(session.Memory.Used == 10 && session.PendingOffer.HasValue && runs.OfferOpen && runs.ScreenText.StartsWith("MEMORY FULL") &&
                      !session.ExtractionOpen && session.ContractsDone == 0,
                      "five repairs outside the run's contracts fill memory (10/10) but don't open the exit; the sixth reward waits on Replace or Leave");
                GameViewShot("run-memory-full.png");
                yield return 0.6f;
                session.ResolveOffer(-1);
                yield return 0.3f;
                Check(!session.PendingOffer.HasValue && !runs.OfferOpen && session.Memory.Used == 10 && !Carries(session.Memory, "#6"), "Leave: the sixth stays behind");
                session.Bus.Raise(new BugFixed { runId = session.RunId, repoId = "smoke/test", issue = "#7" });
                yield return 0.3f;
                session.ResolveOffer(0);
                yield return 0.3f;
                Check(session.Memory.Used == 10 && Carries(session.Memory, "#7") && !Carries(session.Memory, "#1"), "Replace: the seventh takes the first one's place");
                int bankedBefore = store.Data.banked[0], scoreBefore = store.Data.score;
                session.SetRemaining(1.5f);
                for (int i = 0; i < 80 && !Filed(runs); i++) yield return 0.25f;
                var back = player.transform.position - game.PlazaSpawn;
                back.y = 0f;
                Check(session.State == RunState.Hub && session.End == RunEnd.OutOfTime && !game.InRealCity && back.magnitude < 3f && !runs.ScreenOpen &&
                      runs.ReportText.Contains("out of time") && runs.ReportText.Contains("Lost, uncommitted") && EndSaid(runs, "end.time"),
                      $"when the clock runs out the run fails: back on the plaza, \"{runs.LastReport.Split('\n')[0]}\", and the report (in the Logbook) lists what was lost");
                Check(store.Data.banked[0] == bankedBefore && store.Data.score == scoreBefore && session.Memory.Count == 0 && store.Settled(session.RunId),
                      "the 5 fragments it carried are discarded; banked progress is unchanged");
                GameViewShot("run-failed.png");
                yield return 0.6f;
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
                Check(!session.ClockRunning && (game.RunHudText.Length == 0 || game.RunHudText.StartsWith("TIP")) && !runs.MarkerShown && !player.Frozen,
                      "in Repo City again, the run's clock and panel are gone (a tutorial hint at most)");

                // Corruption: none in the stable window; later, red domes come up on open street ahead of Repo Man (never
                // on a contract's door or where he came out), and standing in one takes Integrity until he's decompiled.
                var field = runs.Field;
                int hazardRun = session.RunId;
                game.StartCoroutine(game.Deploy(drillCity));
                for (int i = 0; i < 200 && (session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
                runs.Squad.Clear(); // the domes on their own: no Overwriters in this run (their own run is next)
                runs.Squad.enabled = false;
                var arrival = player.transform.position;
                yield return 1.0f;
                Check(session.State == RunState.Active && session.RunId == hazardRun + 1 && session.Stage == 0 && field.Hazards.Count == 0 && session.Integrity == 100,
                      $"run #{session.RunId} starts in the stable window: no corruption, Integrity 100");
                session.SetRemaining(session.Length / 3f - 1f); // into Critical overwrite (stage 2): up to 4 domes
                for (int i = 0; i < 24 && field.Hazards.Count == 0; i++) yield return 0.25f;
                var doorSpots = new List<Vector3>();
                foreach (var c in session.Contracts)
                {
                    int cr = Array.FindIndex(city.City.repos, r => r.id == c.Def.repo);
                    if (cr >= 0 && game.Real.TryDoor(cr, out var cd)) doorSpots.Add(cd.position);
                }
                bool grounded = true, clearOfDoors = true, clearOfArrival = true;
                string spots = "";
                foreach (var h in field.Hazards)
                {
                    grounded &= Physics.Raycast(h.center + Vector3.up * 1200f, Vector3.down, out var down, 1400f, ~0, QueryTriggerInteraction.Ignore) &&
                                Mathf.Abs(down.point.y - h.center.y) < 0.3f && down.point.y <= 1f;
                    foreach (var d in doorSpots) clearOfDoors &= Flat(h.center - d) >= h.radius + 6f;
                    clearOfArrival &= Flat(h.center - arrival) >= h.radius + 8f;
                    spots += $" {Flat(h.center - player.transform.position):0} m";
                }
                var first = field.Hazards.Count > 0 ? field.Hazards[0] : null;
                Check(session.Stage == 2 && first != null && grounded && clearOfDoors && clearOfArrival && first.phase == CorruptionField.Phase.Warning &&
                      !field.Hurting && field.ShieldLook,
                      $"in Critical overwrite a red dome comes up ({field.Hazards.Count}, at{spots} from him): on open ground, clear of the contract doors and his arrival, " +
                      "warning first (the energy-shield look)");
                var look = first != null ? first.center - player.transform.position : player.transform.forward;
                look.y = 0f;
                look.Normalize();
                if (first != null)
                {
                    // From the street, with a clear view of it, while it warns and once it's up.
                    bool clearView = CorruptionField.ViewSpot(first, player.transform.position, out var view);
                    var facing = first.center - view;
                    facing.y = 0f;
                    player.Teleport(view + Vector3.up * 0.3f, Quaternion.LookRotation(facing.normalized));
                    look = facing.normalized; // toward the dome from where he stands now
                    yield return 0.4f;
                    Check(clearView, $"there's a spot on the street with a clear view of the dome, {Flat(facing) - first.radius:0} m from its edge");
                    GameViewShot("run-hazard-warning.png");
                    for (int i = 0; i < 20 && first.phase == CorruptionField.Phase.Warning; i++) yield return 0.25f;
                    Check(first.phase == CorruptionField.Phase.Active, $"after {CorruptionField.WarningSeconds:0} s the dome is up");
                    GameViewShot("run-hazard.png");
                    yield return 0.6f;
                }
                // A dome right on him: Integrity drains while he's in it.
                var onHim = field.Spawn(player.transform.position, 8f, warning: false);
                var skin = player.character.Body.sharedMaterial;
                yield return 1.0f;
                int afterHit = session.Integrity;
                var hudIntegrity = System.Text.RegularExpressions.Regex.Match(UnityEngine.Object.FindAnyObjectByType<GameHud>().BarsText, @"INTEGRITY\s+(\d+)");
                Check(afterHit < 100 && afterHit > 70 && field.Hurting && skin.GetFloat("_Integrity") < 1f && runs.IntegrityLook > 0.1f &&
                      hudIntegrity.Success && Mathf.Abs(int.Parse(hudIntegrity.Groups[1].Value) - afterHit) <= 1,
                      $"inside a dome Integrity drains ({CorruptionField.DamagePerSecond[2]:0}/s in this stage): {afterHit} after a second; his code decompiles from the feet " +
                      $"(skin at {skin.GetFloat("_Integrity"):0.00}) and the screen reddens ({runs.IntegrityLook:0.00})");
                GameViewShot("run-hazard-inside.png");
                yield return 0.6f;
                // Out of it, on the side away from the first dome.
                var safe = onHim.center - look * (onHim.radius + 10f);
                foreach (var dir in new[] { -look, new Vector3(look.z, 0f, -look.x), new Vector3(-look.z, 0f, look.x) })
                    if (OpenGround(onHim.center + dir * (onHim.radius + 10f))) { safe = onHim.center + dir * (onHim.radius + 10f); break; }
                player.Teleport(safe + Vector3.up * 0.1f, player.transform.rotation);
                yield return 0.5f;
                int outside = session.Integrity;
                yield return 1.0f;
                Check(!field.Hurting && session.Integrity == outside, $"out of the dome it stops: Integrity stays at {session.Integrity}");
                player.Teleport(onHim.center + Vector3.up * 0.1f, player.transform.rotation);
                Time.timeScale = 4f;
                for (int i = 0; i < 80 && session.State != RunState.Failed && session.State != RunState.Hub; i++) yield return 0.1f;
                Time.timeScale = 1f;
                for (int i = 0; i < 80 && !Filed(runs); i++) yield return 0.25f;
                // His code recompiles once he's home (about a second and a quarter).
                for (int i = 0; i < 16 && player.character.Body.sharedMaterial.GetFloat("_Integrity") < 1f; i++) yield return 0.25f;
                Check(session.State == RunState.Hub && session.End == RunEnd.IntegrityLost && !game.InRealCity && !runs.ScreenOpen &&
                      runs.ReportText.Contains("decompiled") && EndSaid(runs, "end.decompiled") && field.Hazards.Count == 0 && store.Data.banked[0] == bankedBefore &&
                      player.character.Body.sharedMaterial.GetFloat("_Integrity") == 1f,
                      $"staying in it, Integrity hits 0 and the run fails: \"{runs.LastReport.Split('\n')[0]}\"; the domes are gone, banked progress is unchanged, " +
                      "and back home he's whole again");
                GameViewShot("run-decompiled.png");
                yield return 0.6f;
                runs.DismissScreen();
                for (int i = 0; i < 12 && (runs.ScreenOpen || player.Frozen); i++) yield return 0.25f;
                runs.Squad.enabled = true;

                // The Overwriters: a run with them, from a patrol to a loss.
                yield return OverwriterRun(game, player, drillCity, interiorField);

                // The story missions: Travel, missions 2 to 4, the Upgrade terminal.
                yield return MissionChain(game, player, interiorField);

                // Block 3: the Archive, the loadout, weight, transmitters and Noise, the link console, rolling domes.
                yield return BlockThree(game, player, interiorField);

                // Missions 5 to 8, and the ending.
                yield return MissionsFiveToSeven(game, player, interiorField);

                // The kiosks in the middle of Repo City, and their keepers (all four open by now).
                yield return KioskChecks(game, player);

                // His word on what's near, and his hints when Repo Man's stuck, at his pace.
                yield return GuideChecks(game, player);

                // The music, the opening film, the page's title, and an old save still loading.
                yield return BlockFour(game, player);

                // STREAKFALL, the arcade machine on the plaza.
                yield return Arcade(game, player);
                Check(CommBox.OverlapFrames == 0, $"his voice and a kiosk keeper's never played at once, all test long ({CommBox.OverlapFrames} frames)");
                Check(runs.KeeperSpokeAway == 0, $"no keeper spoke before standing at the counter, all test long ({runs.KeeperSpokeAway})");

                // A city's map that won't download: retried, nothing built, no run, said plainly; then it loads.
                yield return DownloadFailureChecks(game, player);

                // The board camera: riding Repo City's ring road and two dense real cities' streets.
                yield return CameraChecks(game, player);

                // A run still open in the save (the page closed mid-run) is recorded as lost on the next load, once.
                int ghost = store.Data.nextRunId++;
                store.Data.activeRunId = ghost;
                store.Save();
                runs.UseSaveScope(SmokeSave);
                var history = runs.Store.Data.history;
                var lost = history.Count > 0 ? history[history.Count - 1] : null;
                Check(runs.Store.Data.activeRunId == 0 && runs.Store.Settled(ghost) && lost?.runId == ghost && lost?.end == "Abandoned",
                      "a run the save still has open (the page closed mid-run) counts as lost when the save next loads");
                {
                    // The save loaded again: the Logbook still has the last run's whole report, from the pause menu.
                    int lbAt = -1;
                    for (int i = runs.Logbook.Count - 1, n = 0; i >= 0; i--, n++) if (runs.Logbook[i].report == runs.ReportText) { lbAt = n; break; }
                    game.SetPaused(true);
                    yield return 0.2f;
                    mainMenu.ShowLogbook(false);
                    if (lbAt >= 0) mainMenu.SelectEntry(lbAt);
                    yield return 0.3f;
                    string lbFirst = runs.ReportText.Split('\n')[0];
                    Check(lbAt >= 0 && runs.ReportText.Length > 0 && mainMenu.LogbookText.Contains(lbFirst) && runs.Logbook.Count <= LogEntry.Keep,
                          $"with the save loaded again, Pause, Logbook still has the last run's whole report (\"{lbFirst}\"), page {lbAt + 1} of {mainMenu.LogbookCount} " +
                          $"(the save keeps the last {LogEntry.Keep})");
                    mainMenu.Back();
                    game.SetPaused(false);
                    yield return 0.3f;
                    var lbHud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
                    int multi = lbHud != null ? lbHud.Toasts.FindAll(t => t.Contains("\n")).Count : -1;
                    int reportPanels = lbHud != null ? lbHud.Screens.FindAll(s => s.StartsWith("EXTRACTED") || s.StartsWith("WORKING TREE")).Count : -1;
                    Check(multi == 0 && reportPanels == 0,
                          $"no notice all game was more than one line ({lbHud?.Toasts.Count} shown), and no report screen came up mid-screen");
                }
                CommSweep(game, "the whole game");
            }

            // Pause (Esc / Start) and back.
            game.SetPaused(true);
            yield return 0.2f;
            Check(game.Paused && Time.timeScale == 0f && mainMenu.IsOpen, "pausing stops time and opens the pause menu");
            GameViewShot("play-pause.png");
            yield return 0.6f;
            game.SetPaused(false);
            yield return 0.2f;
            Check(!game.Paused && Time.timeScale == 1f && !mainMenu.IsOpen && !player.Frozen, "resuming closes it and play goes on");

            // Back to Title: a fresh city, every bug open again.
            game.SetPaused(true);
            mainMenu.onBackToTitle();
            yield return 0.5f;
            Check(mainMenu.IsOpen && !game.Started && player.Frozen && city.Bugs.HighlightCount == 0 && city.Bugs.Remaining(br) == 1 &&
                  (CommBox.Instance == null || CommBox.Instance.LineId == null),
                  "Back to Title shows the title over a fresh city (every bug open again), and Contribution Man stops talking");

            // New Game over a save with progress: Continue comes first; New Game asks, and Keep my save (or Esc) leaves it
            // alone; Erase and start begins a new game on an empty save, keeping the Logbook's Records of finished stories.
            int records = game.Runs.Store.Data.finishes.Count;
            Check(mainMenu.ContinueShown && records >= 1, $"over a save with progress the title offers Continue first, then New Game ({records} finished on record)");
            GameViewShot("title-continue.png");
            yield return 0.3f;
            mainMenu.NewGamePressed();
            yield return 0.3f;
            Check(mainMenu.ConfirmOpen && !game.Started, "New Game asks first: it would erase the save, and every finished story stays in the Records");
            GameViewShot("new-game-confirm.png");
            yield return 0.4f;
            mainMenu.Back();
            yield return 0.2f;
            Check(!mainMenu.ConfirmOpen && mainMenu.ContinueShown && game.Runs.Store.Data.missionsDone.Count > 0, "Keep my save (or Esc) goes back to the title, the save untouched");
            game.StartOver(true);
            yield return 0.6f;
            var fresh = game.Runs.Store.Data;
            Check(game.Started && fresh.missionsDone.Count == 0 && fresh.score == 0 && fresh.logbook.Count == 0 && fresh.archive.Count == 0 && fresh.nextRunId == 1 &&
                  fresh.finishes.Count == records && fresh.startedOn.Length > 0 && !fresh.finishRecorded && MissionBook.Next(fresh)?.id == "m1" &&
                  !game.Runs.UpgradeShown && !game.Runs.ArchiveShown,
                  "Erase and start: a new game on an empty save (no missions, score, Archive or Logbook pages; mission 1 next; no terminals yet), the Records kept");
            var reborn = new ProgressionStore(SmokeSave);
            reborn.Load();
            Check(reborn.Data.finishes.Count == records && reborn.Data.missionsDone.Count == 0, "and it loads that way again");
            game.SetPaused(true);
            yield return 0.2f;
            mainMenu.ShowLogbook(false);
            mainMenu.SetLogbookMode(1);
            yield return 0.3f;
            string recordText = mainMenu.LogbookText;
            Check(mainMenu.LogbookMode == 1 && mainMenu.LogbookCount == records && recordText.Contains("Story ") && recordText.Contains("Published page 14") &&
                  recordText.Contains(" played") && recordText.Contains($"Missions: {MissionBook.All.Count} of {MissionBook.All.Count}") && recordText.Contains("Side missions:"),
                  "the Logbook's Records tab has the finished story: when, the ending, the time it took and what was done along the way");
            GameViewShot("logbook-records.png");
            yield return 0.4f;
            mainMenu.SetLogbookMode(0);
            yield return 0.2f;
            Check(mainMenu.LogbookCount == 0, "and its pages tab starts empty with the new save");
            mainMenu.Back();
            game.SetPaused(false);
        }
    }
}
