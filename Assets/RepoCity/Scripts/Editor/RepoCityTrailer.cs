using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using RepoCity.Run;
using RepoCity.Arcade;
using Object = UnityEngine.Object;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The trailer's footage (Nov 25, for the planning session's YouTube trailer and vertical cut): the "trailer" watcher
    /// command plays scripted shots on a save with real progress and records each to its own MP4 through FrameTap
    /// (ffmpeg, H.264 CRF 12, 60 fps, game time locked to 60 a second), with a shot log of every line his box or a keeper
    /// begins and the frame it begins on. "trailer" records every shot at 1920x1080; "trailer v 12,2,5,7,10" the vertical
    /// cut's at 1080x1920; "trailer 2,11" just those. Editor only. Results in Library/RepoCityCommands/trailer.txt.
    /// </summary>
    static partial class RepoCitySmokeTest
    {
        const string TrailerKey = "RepoCity.SmokeTest.Trailer", TrailerVerticalKey = "RepoCity.SmokeTest.TrailerVertical",
                     TrailerSizeKey = "RepoCity.SmokeTest.TrailerSize";
        const string TrailerSave = "repo-city-trailer";
        public const string FootageDir = @"C:\Users\Blaze\Documents\Projects\Game Off 2026\video\footage-2026-11-25";
        static string Trailer => SessionState.GetString(TrailerKey, "");
        static bool Vertical => SessionState.GetBool(TrailerVerticalKey, false);
        static bool NoHud => SessionState.GetBool("RepoCity.SmokeTest.TrailerNoHud", false);
        static int ShotW => Vertical ? 1080 : 1920;
        static int ShotH => Vertical ? 1920 : 1080;
        /// <summary>The footage's clock: frames since Play, a sixtieth of a second each (Time.captureFramerate is 60).</summary>
        static float Now => Time.frameCount / 60f;
        static float rollGame, rollUnscaled, rollReal;

        /// <summary>trailer [v] [shots]: "all" or a list like "12,2,5" (the shot numbers of the planning session's list).</summary>
        public static void RunTrailer(string args)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var words = new List<string>((args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            bool vertical = words.Remove("v");
            SessionState.SetBool("RepoCity.SmokeTest.TrailerNoHud", words.Remove("nohud"));
            SessionState.SetBool(CameraFlag, false);
            SessionState.SetInt(SlowKey, 0);
            SessionState.SetString(PartKey, "");
            SessionState.SetString(TrailerKey, words.Count > 0 ? words[0] : "all");
            SessionState.SetBool(TrailerVerticalKey, vertical);
            PlayModeWindow.GetRenderingResolution(out uint w0, out uint h0);
            SessionState.SetString(TrailerSizeKey, $"{w0}x{h0}");
            PlayModeWindow.SetCustomRenderingResolution((uint)ShotW, (uint)ShotH, vertical ? "Trailer 1080x1920" : "Trailer 1920x1080");
            Start();
        }

        // After the trailer: the Game view's size back, the clock and the sound as they were.
        static void TrailerCleanup()
        {
            if (FrameTap.Instance != null) { FrameTap.Instance.End(); FrameTap.Instance.BeforeRender = null; FrameTap.Instance.AfterFrame = null; }
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            CommBox.GameTimeVoices = false;
            AudioListener.volume = 1f;
            var size = SessionState.GetString(TrailerSizeKey, "").Split('x');
            if (size.Length == 2 && uint.TryParse(size[0], out uint w) && uint.TryParse(size[1], out uint h) && w > 0 && h > 0)
                PlayModeWindow.SetCustomRenderingResolution(w, h, "Smoke test");
            SessionState.SetString(TrailerKey, "");
        }

        // ---------- the shot log ----------

        [Serializable] class ShotLine { public int frame; public string who, id, clip, text; }
        [Serializable] class ShotInfo { public string id, file, what; public int frames; public float seconds; public bool hud; public List<ShotLine> lines = new List<ShotLine>(); }
        [Serializable] class ShotLog { public int fps = 60; public string size, voices, note; public List<ShotInfo> shots = new List<ShotInfo>(); }
        static readonly List<ShotInfo> shots = new List<ShotInfo>();
        static ShotInfo shotNow;
        static int hisSeen, keeperSeen;
        static bool hudOff;
        static string creditLine = "";
        static readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        static Canvas creditCanvas;

        // Starts recording a shot (from the next frame).
        static void Roll(string id, string what, bool hud)
        {
            var tap = FrameTap.Instance;
            hud &= !NoHud;
            if (NoHud) id += "-nohud";
            shotNow = new ShotInfo { id = id, what = what, hud = hud, file = $"{id}{(Vertical ? "-vertical" : "")}.mp4" };
            hisSeen = CommBox.LastVoiceFrame;
            keeperSeen = KioskKeeper.LastFrame;
            hudOff = !hud;
            if (hud) ShowHud();
            rollGame = Time.time; rollUnscaled = Time.unscaledTime; rollReal = Time.realtimeSinceStartup;
            tap.Begin(Path.Combine(FootageDir, shotNow.file), ShotW, ShotH);
        }

        // Stops it once it's at least this long; the file's finished and the shot logged.
        static IEnumerator Cut(float atLeast)
        {
            var tap = FrameTap.Instance;
            float until = Now + atLeast + 10f;
            while (tap.Recording && tap.Frames < atLeast * 60f && Now < until) yield return 0f;
            int frames = tap.Frames;
            string clocks = $"game {Time.time - rollGame:0.0} s, unscaled {Time.unscaledTime - rollUnscaled:0.0} s, real {Time.realtimeSinceStartup - rollReal:0.0} s";
            tap.End();
            shotNow.frames = frames;
            Check(frames >= atLeast * 60f - 1 && tap.Error.Length == 0,
                  $"shot {shotNow.id} ({shotNow.what}): {frames} frames ({frames / 60f:0.0} s) to {shotNow.file}" +
                  (shotNow.lines.Count > 0 ? $"; lines: {string.Join(", ", shotNow.lines.ConvertAll(l => $"{l.who} {l.id} at {l.frame}"))}" : "") +
                  (tap.Error.Length > 0 ? $"; ffmpeg: {tap.Error}" : "") + $" ({clocks})");
            shots.Add(shotNow);
            shotNow = null;
            hudOff = false;
            ShowHud();
            WriteShotLog();
        }

        // Each frame written: any line that began (his voice, or a keeper's), at its frame in the shot.
        static void LogLines(int frame)
        {
            if (shotNow == null) return;
            if (CommBox.LastVoiceFrame != hisSeen)
            {
                hisSeen = CommBox.LastVoiceFrame;
                var comm = CommBox.Instance;
                shotNow.lines.Add(new ShotLine
                {
                    frame = Mathf.Max(0, frame - (Time.frameCount - hisSeen)), who = "Contribution Man", id = CommBox.LastVoiceLine,
                    clip = CommBox.LastVoiceKey + ".mp3",
                    text = comm != null && comm.LineId == CommBox.LastVoiceLine ? comm.FullText : StoryLines.Has(CommBox.LastVoiceLine) ? StoryLines.Get(CommBox.LastVoiceLine) : "",
                });
            }
            if (KioskKeeper.LastFrame != keeperSeen)
            {
                keeperSeen = KioskKeeper.LastFrame;
                shotNow.lines.Add(new ShotLine
                {
                    frame = Mathf.Max(0, frame - (Time.frameCount - keeperSeen)), who = KioskKeeper.LastBy, id = KioskKeeper.LastId,
                    clip = KioskKeeper.LastKey.Length > 0 ? KioskKeeper.LastKey + ".mp3" : "",
                    text = StoryLines.Has(KioskKeeper.LastId) ? StoryLines.Get(KioskKeeper.LastId) : "",
                });
            }
        }

        // The shot log next to the footage: this run's shots replace any of the same name already in it.
        static void WriteShotLog()
        {
            Directory.CreateDirectory(FootageDir);
            string path = Path.Combine(FootageDir, Vertical ? "shotlog-vertical.json" : "shotlog.json");
            ShotLog log = null;
            try { if (File.Exists(path)) log = JsonUtility.FromJson<ShotLog>(File.ReadAllText(path)); } catch { log = null; }
            if (log == null || log.shots == null) log = new ShotLog();
            log.size = $"{ShotW}x{ShotH}";
            log.voices = @"C:\Users\Blaze\Game Off 2026\Assets\RepoCity\Resources\Voice";
            log.note = "frame: the frame of the shot's file (60 a second) its line's recording begins on; clip: that recording, in the voices folder";
            foreach (var s in shots)
            {
                s.seconds = s.frames / 60f;
                log.shots.RemoveAll(x => x.id == s.id);
                log.shots.Add(s);
            }
            log.shots.Sort((x, y) => string.CompareOrdinal(x.id, y.id));
            File.WriteAllText(path, JsonUtility.ToJson(log, true));
        }

        // ---------- the HUD off (beauty shots), but the map's credit where real streets show ----------

        static RepoCompass compassStrip;

        static void EnforceHud()
        {
            if (!hudOff) return;
            if (compassStrip == null) compassStrip = Object.FindAnyObjectByType<RepoCompass>();
            if (compassStrip != null) compassStrip.SetShown(false);
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c != creditCanvas && c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && c.enabled)
                {
                    c.enabled = false;
                    hiddenCanvases.Add(c);
                }
            if (creditCanvas == null)
            {
                var go = new GameObject("Trailer credit");
                creditCanvas = go.AddComponent<Canvas>();
                creditCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                creditCanvas.sortingOrder = 500;
                var scaler = go.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = Vertical ? 0f : 1f;
                var t = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
                t.transform.SetParent(go.transform, false);
                t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                t.fontSize = 18;
                t.color = new Color(0.62f, 0.7f, 0.74f);
                t.alignment = TextAnchor.LowerRight;
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(-30f, 24f);
                rt.sizeDelta = new Vector2(1000f, 40f);
            }
            var text = creditCanvas.GetComponentInChildren<Text>();
            text.text = creditLine;
            creditCanvas.enabled = creditLine.Length > 0;
        }

        static void ShowHud()
        {
            foreach (var c in hiddenCanvases) if (c != null) c.enabled = true;
            hiddenCanvases.Clear();
            if (creditCanvas != null) creditCanvas.enabled = false;
        }

        // ---------- moving him and the camera ----------

        // The camera on its own (his rig off, him out of the shot), or back behind him.
        static void FreeCamera(PlayerController player, bool free)
        {
            var rig = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCamera>() : null;
            if (rig != null) rig.enabled = !free;
            player.enabled = !free;
            if (player.character != null) player.character.SetShown(!free);
            if (!free && rig != null) rig.SnapBehind();
        }

        // Runs (or rides) him toward each point in turn, steering as a player would with the stick, the camera behind him.
        static IEnumerator RunAlong(PlayerController player, List<Vector3> points, float reach, float maxSeconds, bool boost = false, bool mustArrive = true)
        {
            player.TestDriving = true;
            player.TestBoost = boost;
            float until = Now + maxSeconds;
            int at = 0;
            while (at < points.Count && Now < until)
            {
                var to = points[at] - player.transform.position;
                to.y = 0f;
                if (to.magnitude < reach) { at++; continue; }
                float yaw = player.cameraRig != null ? player.cameraRig.Yaw : player.transform.eulerAngles.y;
                var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                var right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                var dir = to.normalized;
                player.TestMove = new Vector2(Vector3.Dot(dir, right), Vector3.Dot(dir, fwd));
                yield return 0f;
            }
            player.TestMove = Vector2.zero;
            player.TestBoost = false;
            var left = points.Count > 0 ? points[points.Count - 1] - player.transform.position : Vector3.zero;
            left.y = 0f;
            if (at < points.Count && mustArrive) Check(false, $"he didn't get there in {maxSeconds:0} s: {left.magnitude:0.0} m to go (point {at + 1} of {points.Count})");
            yield return 0.3f;
            player.TestDriving = false;
        }

        static void Face(PlayerController player, Vector3 toward)
        {
            var d = toward;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) return;
            player.Teleport(player.transform.position + Vector3.up * 0.05f, Quaternion.LookRotation(d.normalized));
            if (player.cameraRig != null) player.cameraRig.SnapBehind();
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        // Until the keeper has said their line through (it starts, then ends), and a beat after.
        static IEnumerator Heard(KioskKeeper keeper, float beat = 0.5f)
        {
            if (keeper == null) { yield return 2.5f; yield break; }
            float until = Now + 2f;
            while (!keeper.Speaking && Now < until) yield return 0f;
            until = Now + 9f;
            while (keeper.Speaking && Now < until) yield return 0f;
            yield return beat;
        }

        // ---------- the steps ----------

        static IEnumerator TrailerSteps(string which)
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
            Check(game != null && player != null, $"the game starts (trailer: {which}{(Vertical ? ", vertical" : "")})");
            if (game == null || player == null) yield break;
            var want = which == "all" ? null : new HashSet<string>(which.Split(','));
            bool Want(params string[] ids) { if (want == null) return true; foreach (var id in ids) if (want.Contains(id)) return true; return false; }
            var interiorField = typeof(RepoCityGame).GetField("interior", BindingFlags.NonPublic | BindingFlags.Instance);
            shots.Clear();
            Time.captureFramerate = 60;
            CommBox.GameTimeVoices = true;
            AudioListener.volume = 0f;
            var tap = FrameTap.Ensure();
            tap.Ffmpeg = FindFfmpeg();
            tap.BeforeRender = EnforceHud;
            tap.AfterFrame = LogLines;
            Cursor.visible = false;
            var runs = game.Runs;

            // "trailer opening": the opening film's last shot instead (RepoCityOpeningShot.cs), on a new game's save.
            // "trailer opening-check": the film watched to its end, and how it turns into play.
            if (which == "opening") { yield return OpeningShot(game, player); yield break; }
            if (which == "opening-check") { yield return OpeningCheck(game, player); yield break; }

            // 12. The title screen, the game's first sight (for the end card).
            yield return 2.5f;
            if (Want("12"))
            {
                Roll("12-title", "the title screen", true);
                yield return Cut(6f);
            }

            // A save with real progress: missions 1-4 done (the Archive and the Upgrade kiosk open, the Assessment's first
            // pages found), two upgrades fitted, score to spend, a best on the arcade's board, two Patch Modules in the stash.
            runs.UseSaveScope(TrailerSave, fresh: true);
            yield return 1.0f;
            var d = runs.Store.Data;
            foreach (var id in new[] { "m1", "m2", "m3", "m4" }) MissionBook.Complete(d, MissionBook.Get(id));
            foreach (var e in d.archive) e.read = !e.id.StartsWith("doc.35014.p");
            d.extractions = 6;
            d.score = 3400;
            Upgrades.Buy(d, Upgrades.Get("memory"));
            Upgrades.Buy(d, Upgrades.Get("integrity"));
            d.arcadeBest = 3120;
            d.arcadeBestStreak = 5;
            d.banked[(int)ItemKind.PatchModule] += 2;
            foreach (var seen in new[] { "tut.next", "ctx.archive", "ctx.upgrade", "ctx.arcade" }) if (!d.seen.Contains(seen)) d.seen.Add(seen);
            runs.Store.Save();
            runs.RefreshTerminals();
            game.StartGame(true);
            yield return 2.0f;
            var real = game.Real;
            for (int i = 0; i < 40 && real.Index == null; i++) yield return 0.25f;
            runs.GuideMuted = true; // his unprompted lines off: each shot has its own

            // 2. The hub: in from outside the circle, past the keepers at work, to the Archive's counter; Folio greets him,
            // the Assessment opens as a book, a page turns under the blur.
            if (Want("2"))
            {
                var c = RunDirector.RingCenter;
                var gap = (runs.DispatchKiosk.transform.position + runs.UpgradeKiosk.transform.position) * 0.5f - c;
                gap.y = 0f;
                var start = c + gap.normalized * 19f;
                player.Teleport(start + Vector3.up * 0.1f, Quaternion.LookRotation((c - start).normalized));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                yield return 1.0f;
                Roll("02-hub-archive", "into the kiosk circle, to the Archive's counter: Folio, the Assessment, a page turned", true);
                yield return 0.6f;
                var spot = runs.ArchiveSpot;
                yield return RunAlong(player, new List<Vector3> { c + (spot - c) * 0.25f, spot }, 0.35f, 9f);
                Face(player, -runs.ArchiveKiosk.Facing);
                yield return 0.4f;
                player.Current?.run?.Invoke();
                yield return 0.6f;
                yield return Heard(runs.ArchiveKiosk.Keeper);
                runs.CounterPress("open");
                yield return 0.6f;
                yield return Heard(runs.ArchiveKiosk.Keeper, 0.3f);
                runs.CounterPress("right");
                yield return 2.6f;
                yield return Cut(15f);
                runs.ArchiveClose();
                for (int i = 0; i < 20 && (runs.ArchiveOpen || player.Frozen); i++) yield return 0.25f;
            }

            // 11. Upgrades: Rivet at the counter, a part up close, fitted.
            if (Want("11"))
            {
                player.Teleport(runs.UpgradeSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.UpgradeKiosk.Facing));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                yield return 1.0f;
                Roll("11-upgrades", "Rivet at the Upgrade kiosk: the push part up close, fitted", true);
                yield return 0.5f;
                player.Current?.run?.Invoke();
                yield return 0.6f;
                yield return Heard(runs.UpgradeKiosk.Keeper, 0.2f);
                runs.CounterPress("right");
                yield return 0.5f;
                runs.CounterPress("right");
                yield return 0.7f;
                runs.CounterPress("open");
                yield return 0.6f;
                yield return Heard(runs.UpgradeKiosk.Keeper, 0.2f);
                runs.CounterPress("open");
                yield return 0.4f;
                yield return Heard(runs.UpgradeKiosk.Keeper, 0.6f);
                yield return Cut(8f);
                runs.UpgradeChoose(null);
                for (int i = 0; i < 20 && (runs.UpgradeOpen || player.Frozen); i++) yield return 0.25f;
            }

            // 10. STREAKFALL: Combo at the counter, then the cabinet: a week ships.
            if (Want("10"))
            {
                var machine = game.Arcade;
                player.Teleport(machine.Spot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.ArcadeKiosk.Facing));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                yield return 1.0f;
                Roll("10-streakfall", "Combo at the STREAKFALL counter, then a few seconds of play: a week ships", true);
                yield return 0.5f;
                player.Current?.run?.Invoke();
                yield return 0.6f;
                yield return Heard(runs.ArcadeKiosk.Keeper, 0.2f);
                runs.CounterPress("open");
                yield return 1.2f;
                var play = machine.Game;
                if (play != null)
                {
                    for (int n = 0; n < 2; n++) { play.HardDrop(); yield return 0.7f; }
                    play.TestAlmostFull(0, 3);
                    play.Current.cells = new[] { new Streakfall.Cell(0, 0) };
                    play.Current.shades = new byte[] { 4 };
                    yield return 0.6f;
                    for (int n = 0; n < 6 && play.X != 3; n++) { play.Move(play.X < 3 ? 1 : -1); yield return 0.12f; }
                    play.HardDrop();
                    yield return 2.2f;
                }
                yield return Cut(9f);
                machine.TestClose();
                yield return 0.6f;
                runs.CounterPress("back");
                for (int i = 0; i < 20 && (runs.ArcadeCounterOpen || player.Frozen); i++) yield return 0.25f;
            }

            // 3. Dispatch: Vela at the counter, the dossier up close, stamped to deploy.
            if (Want("3"))
            {
                player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                yield return 1.0f;
                Roll("03-dispatch", "Vela at Dispatch: the mission dossier up close, stamped to deploy", true);
                yield return 0.5f;
                player.Current?.run?.Invoke();
                yield return 0.6f;
                yield return Heard(runs.DispatchKiosk.Keeper, 0.2f);
                runs.CounterPress("open");
                yield return 0.6f;
                yield return Heard(runs.DispatchKiosk.Keeper, 0.3f);
                runs.CounterPress("open");
                yield return 3.0f;
                yield return Cut(9f);
                // Then home again, nothing kept (Return to Repo City).
                for (int i = 0; i < 240 && (runs.Session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
                yield return 1.0f;
                runs.Withdraw();
                for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                yield return 1.0f;
                if (CommBox.Instance != null) CommBox.Instance.Silence();
            }

            // 4, 1, 9, 5: Dubai by a tower's map table, its skyline, the Burj Khalifa, the board at boost; then New York.
            var dubai = real.Index?.cities == null ? null : Array.Find(real.Index.cities, x => x.slug == "dubai");
            int dubaiRepo = RepoLivingIn(game, dubai);
            if (Want("4", "1", "9", "5") && dubai != null && dubaiRepo >= 0)
            {
                var door = game.city.Doors.Find(x => x.repoIndex == dubaiRepo);
                player.Teleport(door.position + door.outward * 1.4f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                yield return 0.5f;
                player.Current?.run?.Invoke();
                Interior inside = null;
                for (int i = 0; i < 60 && (inside == null || player.Frozen); i++) { yield return 0.25f; inside = interiorField.GetValue(game) as Interior; }
                if (inside != null)
                {
                    var table = inside.origin.position;
                    var back = (inside.exit.position - table);
                    back.y = 0f;
                    player.Teleport(table + back.normalized * 2.2f + Vector3.up * 0.1f, Quaternion.LookRotation(-back.normalized));
                    if (player.cameraRig != null) player.cameraRig.SnapBehind();
                    yield return 1.2f;
                    if (Want("4")) Roll("04-shift", "a tower's map table: Shift to Dubai, and the arrival", true);
                    yield return RunAlong(player, new List<Vector3> { table }, 0.6f, 2.5f);
                    yield return 0.3f;
                    player.Current?.run?.Invoke();
                    for (int i = 0; i < 400 && (!game.InRealCity || player.Frozen); i++) yield return 0.1f;
                    yield return 3.0f;
                    if (Want("4")) yield return Cut(6f);
                }
                if (game.InRealCity && real.Manifest != null && real.Manifest.slug == "dubai")
                {
                    creditLine = $"Map data {real.Manifest.attribution}";
                    if (Want("1")) yield return Skyline(game, player, "Burj Khalifa");
                    if (Want("9")) yield return Crane(game, player, "Burj Khalifa");
                    creditLine = "";
                    if (Want("5")) yield return Ride(game, player, "05a-board-dubai", "the board at boost through Dubai's real streets");
                }
                var nyc = Array.Find(real.Index.cities, x => x.slug == "new-york-city");
                int nycRepo = RepoLivingIn(game, nyc);
                if (Want("5") && nyc != null && nycRepo >= 0)
                {
                    game.StartCoroutine(game.ShiftFromRepo(null, dubaiRepo));
                    for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                    yield return 1.0f;
                    game.StartCoroutine(game.ShiftFromRepo(nyc, nycRepo));
                    for (int i = 0; i < 240 && (!game.InRealCity || player.Frozen); i++) yield return 0.25f;
                    yield return 2.0f;
                    yield return Ride(game, player, "05b-board-new-york", "the board at boost through New York's real streets");
                    game.StartCoroutine(game.ShiftFromRepo(null, nycRepo));
                }
                else if (game.InRealCity) game.StartCoroutine(game.ShiftFromRepo(null, dubaiRepo));
                for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
                yield return 1.0f;
            }

            // 6, 7, 8: a mission (2, Root access, in Palo Alto, a Patch Module along): the run's box and clock and the red
            // beacon; the crack fixed; the Overwriters; the push at an uplink as the clock turns, and MISSION COMPLETE.
            if (Want("6", "7", "8"))
                yield return MissionShots(game, player, interiorField, Want("6"), Want("7"), Want("8"));

            Cursor.visible = true;
            WriteShotLog();
            Check(shots.TrueForAll(s => s.frames > 0), $"{shots.Count} shots recorded to {FootageDir}");
        }

        static int RepoLivingIn(RepoCityGame game, RealCityEntry entry)
        {
            if (entry == null) return -1;
            foreach (var id in entry.repoIds)
            {
                int ri = Array.FindIndex(game.city.City.repos, r => r.id == id);
                if (ri >= 0 && game.city.Doors.Exists(dd => dd.repoIndex == ri)) return ri;
            }
            return -1;
        }

        static string FindFfmpeg()
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try { var p = Path.Combine(dir.Trim(), "ffmpeg.exe"); if (dir.Length > 0 && File.Exists(p)) return p; } catch { }
            }
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(winget))
                foreach (var p in Directory.GetFiles(winget, "ffmpeg.exe", SearchOption.AllDirectories)) return p;
            return "ffmpeg";
        }

        // The landmark's base and height (its real shape's top).
        static bool LandmarkAt(RepoCityGame game, string name, out Vector3 at, out float top)
        {
            var real = game.Real;
            var shaped = real.Shaped.Find(s => s.name == name);
            var l = real.Landmarks?.Landmarks.Find(x => x.name == name);
            at = shaped.shape != null ? shaped.shape.transform.position : l != null ? l.position : Vector3.zero;
            top = shaped.top > 0f ? shaped.top : 300f;
            return shaped.name != null || l != null;
        }

        // 1. A real city's skyline from the street: a slow push in toward the landmark, the HUD off but the map's credit.
        static IEnumerator Skyline(RepoCityGame game, PlayerController player, string name)
        {
            if (!LandmarkAt(game, name, out var at, out float top)) { Check(false, $"{name} for the skyline"); yield break; }
            float self = 90f;
            bool Blocked(Vector3 from, Vector3 to) => Physics.Linecast(from, to, out var h) && Flat(h.point - at) > self;
            Vector3 eye = Vector3.zero;
            bool found = false;
            for (float dist = top * 0.9f; dist <= top * 2.2f && !found; dist += top * 0.1f)
                for (int k = 0; k < 36 && !found; k++)
                {
                    float a = k * Mathf.PI / 18f;
                    var p = new Vector3(at.x + Mathf.Cos(a) * dist, 1.7f, at.z + Mathf.Sin(a) * dist);
                    if (Physics.Raycast(p + Vector3.up * 900f, Vector3.down, out var roof, 899f) && roof.point.y > 2f) continue;
                    if (Blocked(p, new Vector3(at.x, top * 0.35f, at.z)) || Blocked(p, new Vector3(at.x, top * 0.7f, at.z))) continue;
                    var ahead = p + (new Vector3(at.x, 1.7f, at.z) - p).normalized * 40f;
                    if (Physics.Linecast(p, ahead)) continue; // room to push in
                    eye = p;
                    found = true;
                }
            Check(found, $"a street spot with {name} in clear view ({Flat(eye - at):0} m off)");
            if (!found) yield break;
            FreeCamera(player, true);
            var cam = Camera.main;
            var look = new Vector3(at.x, Mathf.Min(top * 0.42f, Flat(at - eye) * 0.45f), at.z);
            var dir = (new Vector3(at.x, eye.y, at.z) - eye).normalized;
            cam.transform.position = eye;
            cam.transform.LookAt(look);
            if (CommBox.Instance != null) CommBox.Instance.Silence();
            yield return 0.5f;
            Roll("01-skyline-dubai", $"Dubai from the street: a slow push in toward the {name}, HUD off", false);
            float seconds = 10f, t0 = Now;
            for (float t = 0f; t < seconds; t = Now - t0)
            {
                cam.transform.position = eye + dir * (36f * Smooth(t / seconds));
                cam.transform.LookAt(look);
                yield return 0f;
            }
            yield return Cut(10f);
            FreeCamera(player, false);
        }

        // 9. Up a landmark in its real shape: the camera rises beside it from the street to near its top, turning a little.
        static IEnumerator Crane(RepoCityGame game, PlayerController player, string name)
        {
            if (!LandmarkAt(game, name, out var at, out float top)) { Check(false, $"{name} for the crane shot"); yield break; }
            // The clearest side: fewest buildings between the tower and points 330 m off, at a few heights.
            float radius = 330f, best = -1f, bestAngle = 0f;
            for (int k = 0; k < 36; k++)
            {
                float a = k * Mathf.PI / 18f;
                float clear = 0f;
                foreach (float y in new[] { 40f, 120f, 250f, 420f, 620f })
                {
                    var p = new Vector3(at.x + Mathf.Cos(a) * radius, y, at.z + Mathf.Sin(a) * radius);
                    var q = new Vector3(at.x, y, at.z);
                    if (!Physics.Linecast(p, q, out var h) || Flat(h.point - at) < 90f) clear += 1f;
                    if (Physics.CheckSphere(p, 6f)) clear -= 2f;
                }
                if (clear > best) { best = clear; bestAngle = a; }
            }
            FreeCamera(player, true);
            var cam = Camera.main;
            Vector3 Point(float t)
            {
                float a = bestAngle + Mathf.Deg2Rad * 24f * t;
                float y = Mathf.Lerp(30f, top * 0.78f, t);
                return new Vector3(at.x + Mathf.Cos(a) * radius, y, at.z + Mathf.Sin(a) * radius);
            }
            cam.transform.position = Point(0f);
            cam.transform.LookAt(new Vector3(at.x, 90f, at.z));
            if (CommBox.Instance != null) CommBox.Instance.Silence();
            yield return 0.5f;
            Roll("09-burj-rise", $"up the {name}, in its real shape, from the street to near its top", false);
            float seconds = 8f, t0 = Now;
            for (float t = 0f; t < seconds; t = Now - t0)
            {
                float k = Smooth(t / seconds);
                var p = Point(k);
                cam.transform.position = p;
                cam.transform.LookAt(new Vector3(at.x, Mathf.Lerp(90f, top * 0.86f, k), at.z));
                yield return 0f;
            }
            yield return Cut(8f);
            FreeCamera(player, false);
        }

        // 5. The board at boost along the city's streets, the HUD on.
        static IEnumerator Ride(RepoCityGame game, PlayerController player, string id, string what)
        {
            FreeCamera(player, false);
            yield return 0.6f;
            var route = CameraRide.CityRoute(game.Real, player.transform.position, out _);
            if (route.Count < 4) { Check(false, $"a route for {id}"); yield break; }
            yield return 0.6f;
            Roll(id, what, true);
            yield return CameraRide.Ride(player, route, true, new CameraRide.Result(), 9f);
            yield return Cut(8f);
            player.SetRiding(false);
            yield return 0.6f;
        }

        // 6, 7, 8 on one run of mission 2 (Root access, Palo Alto), a Patch Module along.
        static IEnumerator MissionShots(RepoCityGame game, PlayerController player, FieldInfo interiorField, bool six, bool seven, bool eight)
        {
            var runs = game.Runs;
            var session = runs.Session;
            var m2 = MissionBook.Get("m2");
            var city = Array.Find(game.Real.Index.cities, x => x.slug == m2.city);
            if (city == null) { Check(false, "mission 2's city"); yield break; }
            runs.GuideMuted = false;
            runs.Store.Data.missionsDone.Remove("m2");
            session.NextLoadout.Clear();
            session.NextLoadout.Add(ItemKind.PatchModule);
            game.StartCoroutine(game.Deploy(city, m2));
            for (int i = 0; i < 240 && (session.State != RunState.Active || player.Frozen); i++) yield return 0.25f;
            yield return 0.3f;

            // 6a. Landed: the run's box, the big clock, the red beacon; he heads for it.
            if (six)
            {
                Roll("06a-mission", "mission 2 lands: the run's box, the clock, the red beacon; he heads for it", true);
                yield return 2.5f;
                var wp = game.ActiveWaypoint;
                var path = new List<Vector3>();
                if (wp != null && runs.Squad.Graph != null && runs.Squad.Graph.Route(player.transform.position, wp.position, path) && path.Count > 1)
                {
                    Face(player, path[1] - player.transform.position);
                    yield return 0.4f;
                    yield return RunAlong(player, path, 2.5f, 6.5f, mustArrive: false);
                }
                yield return Cut(10f);
            }

            // 6b. In the tower: the crack fixed, its Commit Fragment carried.
            string repo = session.Contracts.Count > 0 ? session.Contracts[0].Def.repo : null;
            int ri = repo == null ? -1 : Array.FindIndex(game.city.City.repos, r => r.id == repo);
            yield return EnterTower(game, player, interiorField, ri);
            var inside = interiorField.GetValue(game) as Interior;
            var crack = inside?.spots.Find(sp => sp.bug != null && !sp.bug.Fixed);
            if (crack != null)
            {
                var off = crack.position - inside.exit.position;
                off.y = 0f;
                player.Teleport(crack.position - off.normalized * 3.5f + Vector3.up * 0.1f, Quaternion.LookRotation(off.normalized));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                yield return 0.8f;
                if (six) Roll("06b-crack-fixed", "the crack fixed in its tower; its Commit Fragment goes into memory", true);
                yield return RunAlong(player, new List<Vector3> { crack.position }, 0.5f, 3f);
                yield return 0.3f;
                player.Current?.run?.Invoke();
                for (int i = 0; i < 80 && (!crack.bug.Fixed || player.Frozen); i++) yield return 0.1f;
                yield return 2.5f;
                if (six) yield return Cut(6f);
            }
            yield return LeaveTower(game, player, interiorField);
            yield return 1.0f;

            // 7. The Overwriters: one on its beat sees him (SPOTTED), chases, hits; the tool circle, Revert stuns it; he picks
            // up what it knocked loose and patches up.
            if (seven)
            {
                var squad = runs.Squad;
                var him = player.transform.position;
                if (OverwriterSquad.SightSpot(him, player.transform.forward, 22f, out var beat))
                {
                    var toBeat = beat - him;
                    toBeat.y = 0f;
                    player.Teleport(him + Vector3.up * 0.1f, Quaternion.LookRotation(toBeat.normalized));
                    if (player.cameraRig != null) player.cameraRig.SnapBehind();
                    yield return 0.6f;
                    foreach (var a in squad.Agents.ToArray()) squad.Remove(a);
                    Roll("07-overwriters", "an Overwriter: SPOTTED, the chase, a hit, the tool circle, Revert, a Patch", true);
                    yield return 0.5f;
                    var walker = squad.Spawn(beat, new List<Vector3> { beat, him });
                    int hits = squad.Hits;
                    for (int i = 0; i < 300 && squad.Hits == hits; i++) yield return 1f / 30f;
                    yield return 0.6f;
                    var hud = Object.FindAnyObjectByType<GameHud>();
                    if (hud != null && hud.Wheel != null)
                    {
                        hud.Wheel.TestToggle();
                        yield return 0.6f;
                        hud.Wheel.TestPick(1); // Revert
                        yield return 0.8f;
                        hud.Wheel.TestToggle();
                    }
                    else runs.Revert();
                    yield return 1.0f;
                    if (walker != null) walker.enabled = false; // (stunned, it stays so: the shot's about him patching up)
                    if (runs.DroppedCount > 0 && runs.DroppedSpot(0, out var dropAt)) yield return RunAlong(player, new List<Vector3> { dropAt }, 0.6f, 3f);
                    yield return 0.3f;
                    if (player.Current != null && player.Current.prompt.Contains("Pick up")) player.Current.run?.Invoke();
                    yield return 0.6f;
                    runs.UsePatch();
                    yield return 0.8f;
                    if (walker != null) squad.Remove(walker);
                    yield return 1.6f;
                    yield return Cut(9f);
                }
                else Check(false, "a street ahead for the Overwriter");
            }

            // 8. The push at an uplink as the clock turns amber, then red; then MISSION COMPLETE.
            if (eight && runs.Exits.Count > 0)
            {
                runs.Field.Clear();
                runs.Field.enabled = false;
                foreach (var a in runs.Squad.Agents.ToArray()) runs.Squad.Remove(a);
                runs.Squad.enabled = false;
                session.Heal(1000f);
                var exit = runs.Exits[0];
                if (!session.ExtractionOpen)
                    for (int i = 0; i < 40 && !session.ExtractionOpen; i++) yield return 0.25f;
                var outside = exit.at + (player.transform.position - exit.at).normalized * 9f;
                outside.y = exit.at.y;
                player.Teleport(outside + Vector3.up * 0.1f, Quaternion.LookRotation((exit.at - outside).normalized));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
                session.SetRemaining(76f);
                yield return 0.8f;
                Roll("08-extraction", "the push at an uplink as the clock goes amber, then red; MISSION COMPLETE", true);
                yield return RunAlong(player, new List<Vector3> { exit.at }, 0.8f, 3f);
                runs.TestHold = true;
                Time.timeScale = 2f; // (the 16 s push in 8: the clock runs down at twice the pace)
                for (int i = 0; i < 1200 && session.State != RunState.Success && session.State != RunState.Hub; i++) yield return 1f / 60f;
                Time.timeScale = 1f;
                runs.TestHold = false;
                yield return 3.5f;
                yield return Cut(10f);
                runs.Squad.enabled = true;
                runs.Field.enabled = true;
            }
            else if (eight) Check(false, "an uplink for the extraction shot");
            for (int i = 0; i < 160 && (game.InRealCity || player.Frozen); i++) yield return 0.25f;
        }
    }
}
