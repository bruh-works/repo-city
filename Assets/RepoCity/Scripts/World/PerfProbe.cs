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

        // index.html?runtest: in Toronto, one run that ends in an extraction, one that runs out of time, one where a
        // corruption dome decompiles Repo Man, and one lost to the Overwriters (with an escape on the way), logging
        // REPO_CITY_RUN lines. Checks that the run code (UnityHFSM, GenericEventBus), the hazards (the energy-shield Shader
        // Graph, the code skin's dissolve) and the Overwriters (roy-t/AStar, SebLague/Field-of-View) work in the web build.
        static bool RunTestRequested =>
            (Application.absoluteURL ?? "").Contains("runtest") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-runtest");

        // index.html?mapfilter: the map's search filter in the browser (the facade shaders dim what doesn't match; the
        // search box takes typing and suggests), logging REPO_CITY_MAP lines.
        static bool MapFilterRequested =>
            (Application.absoluteURL ?? "").Contains("mapfilter") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-mapfilter");

        // index.html?camera: the hoverboard camera riding Repo City's ring road and Toronto's and New York City's downtown
        // streets at cruise and at boost, steered like a player, logging REPO_CITY_CAM lines: pops, frames with the camera
        // in a wall or behind one, and frame times.
        static bool CameraRequested =>
            (Application.absoluteURL ?? "").Contains("camera") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-camera");

        // index.html?filmtest (Nov 30, the user's phone test): the opening film as a phone plays it, in a browser (the web
        // tour's phone): played to its end untouched but for a tap on the picture early on, which mustn't skip it, with
        // its sound in step all the way; again, skipped by its SKIP button; then the end credits, a tap on them, then their
        // SKIP. The tour taps where the F_TAP_ASK, F_SKIP_ASK, C_TAP_ASK and C_SKIP_ASK lines say, a real touch each.
        static bool FilmTestRequested =>
            (Application.absoluteURL ?? "").Contains("filmtest") ||
            Array.Exists(Environment.GetCommandLineArgs(), a => a == "-filmtest");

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
            bool camera = CameraRequested, filmTest = FilmTestRequested;
            if (!bench && !cities && !glitch && !runTest && !mapFilter && !camera && !filmTest) yield break;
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
            if (camera && game != null) yield return CameraTest(game);
            if (filmTest && game != null) yield return PhoneFilmTest(game);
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

            // 1. Mission 1, the drill, as a new save's Story tab deploys it: the first repair opens the exit, 20 s in the
            // ring (at 4x), home, and the mission is done.
            yield return game.Deploy(toronto, Run.MissionBook.Next(runs.Store.Data)); // missions start at the Dispatch terminal
            float r0 = s.Remaining;
            yield return new WaitForSecondsRealtime(1f);
            RunLog("DEPLOYED", $"{{\"run\":{s.RunId},\"state\":\"{s.State}\",\"length\":{F(s.Length)},\"clockMoved\":{(s.Remaining < r0 ? "true" : "false")},\"panel\":\"{Esc(game.RunHudText.Replace("\n", " / "))}\"}}");
            // Toronto's own theme (the Nov 26 amendments): its calm and full arrangements (Resources/Music/Cities, AAC here)
            // load and decode in the browser, and the full one is up while the run's on. ("sounding" can be false in a
            // headless tour: a browser holds sound till a click.)
            var music = game.Music;
            for (float w = 0f; music != null && music.Playing != "city" && w < 12f; w += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            RunLog("MUSIC_CITY", $"{{\"playing\":\"{music?.Playing}\",\"city\":\"{music?.CitySlug}\",\"calm\":{F(music != null && music.CityCalm != null ? music.CityCalm.length : 0f)}," +
                                 $"\"full\":{F(music != null && music.CityFull != null ? music.CityFull.length : 0f)},\"weight\":{F(music != null ? music.FullWeight : 0f)}," +
                                 $"\"sounding\":{B(music != null && music.CitySounding)}}}");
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
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            // The save, read back fresh from the browser's localStorage.
            var reread = new RepoCity.Run.ProgressionStore(WebTestSave);
            reread.Load();
            RunLog("EXTRACTED", $"{{\"prompt\":\"{Esc(prompt)}\",\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                                $"\"commitReport\":{(runs.ReportText.Contains("+ Commit Fragment") ? "true" : "false")},\"noScreen\":{B(!runs.ScreenOpen)},\"endLine\":\"{CommBox.Instance?.LineId}\"," +
                                $"\"notice\":\"{Esc(UnityEngine.Object.FindAnyObjectByType<GameHud>()?.NoticeText)}\",\"banked\":{runs.Store.Data.banked[0]}," +
                                $"\"savedBanked\":{reread.Data.banked[0]},\"savedExtractions\":{reread.Data.extractions},\"saveWritten\":{(runs.Store.LastWriteOk ? "true" : "false")}," +
                                $"\"mission\":\"{s.LastRecord?.mission}\",\"missionDone\":{B(reread.Data.missionsDone.Contains("m1"))},\"debrief\":{B(runs.ReportText.Contains("MISSION 1 COMPLETE"))}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
            yield return new WaitForSecondsRealtime(0.5f);

            // 2. The next run: the full 12 minutes, and this one runs out of time.
            yield return game.Deploy(toronto); // missions start at the Dispatch terminal
            RunLog("DEPLOYED", $"{{\"run\":{s.RunId},\"state\":\"{s.State}\",\"length\":{F(s.Length)}}}");
            s.SetRemaining(1.5f);
            t0 = Time.realtimeSinceStartup;
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            RunLog("FAILED", $"{{\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                             $"\"lossReport\":{(runs.ReportText.Contains("out of time") ? "true" : "false")},\"endLine\":\"{CommBox.Instance?.LineId}\",\"bankedStill\":{runs.Store.Data.banked[0]}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();

            // 3. Corruption: in Critical overwrite a dome comes up ahead (seen from the street); then one on Repo Man takes
            // his Integrity to 0 and the run fails, decompiled.
            yield return game.Deploy(toronto); // missions start at the Dispatch terminal
            runs.Squad.Clear(); // the domes on their own: no Overwriters in this run (theirs is next)
            runs.Squad.enabled = false;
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
            while ((s.State != RepoCity.Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return new WaitForSecondsRealtime(1.6f); // his code recompiles once he's home
            RunLog("DECOMPILED", $"{{\"end\":\"{s.End}\",\"inRealCity\":{(game.InRealCity ? "true" : "false")},\"report\":\"{Esc(runs.LastReport.Split('\n')[0])}\"," +
                                 $"\"lossReport\":{(runs.ReportText.Contains("decompiled") ? "true" : "false")},\"domesLeft\":{field.Hazards.Count}," +
                                 $"\"skinHome\":{F(player.character.Body.sharedMaterial.GetFloat("_Integrity") * 100f)},\"bankedStill\":{runs.Store.Data.banked[0]}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
            yield return new WaitForSecondsRealtime(0.5f);
            runs.Squad.enabled = true;
            yield return OverwriterTest(game, toronto);
            yield return MissionTest(game);
            yield return RoamTest(game);
            yield return FilmTest(game);
            yield return ArcadeTest(game);
            yield return HubTest(game);
            yield return ArchiveCounterTest(game);
            yield return CreditsTest(game);
            RunLog("DONE", "{}");
            benchRunning = false;
        }

        // 4. The Overwriters, as the smoke test runs them: one on its beat sees him, chases and touches him (Integrity,
        // the Patch Module knocked out and picked back up); the Revert pulse and the patch; an escape into a tower (it
        // waits at the door, then gives up); the loud push, reset by a touch; and a run lost to them. Checks that the
        // street graph (roy-t/AStar), the sight (SebLague/Field-of-View) and the states (UnityHFSM) work in the web build.
        IEnumerator OverwriterTest(RepoCityGame game, RealCityEntry toronto)
        {
            var runs = game.Runs;
            var s = runs.Session;
            var squad = runs.Squad;
            var player = game.Player;
            int touched = 0; // every touch as it lands (the squad's own count resets with the run)
            Action<Run.Overwriter> onTouch = _ => touched++;
            squad.HitRepoMan += onTouch;
            yield return game.Deploy(toronto);
            yield return new WaitForSecondsRealtime(1f);
            var arrival = player.transform.position;
            var first = squad.Agents.Count > 0 ? squad.Agents[0] : null;
            var graph = squad.Graph;
            RunLog("OW_ARRIVED", $"{{\"run\":{s.RunId},\"drill\":{B(s.Drill)},\"nodes\":{graph?.NodeCount ?? 0},\"reachable\":{(graph != null ? graph.Reachable(arrival) : 0)}," +
                                 $"\"deadEndsJoined\":{graph?.DeadEndsJoined ?? 0},\"crossingsJoined\":{graph?.CrossingsJoined ?? 0},\"pieces\":{graph?.Pieces ?? 0},\"dropped\":{graph?.Dropped ?? 0}," +
                                 $"\"buildMs\":{graph?.BuildMs ?? 0},\"cutMs\":{graph?.BlockedMs ?? 0},\"cut\":{graph?.Blocked ?? 0}," +
                                 $"\"agents\":{squad.Agents.Count},\"state\":\"{first?.Current}\",\"away\":{F(first != null ? Flat(first.transform.position - arrival) : 0f)}," +
                                 $"\"patches\":{s.Memory.CountOf(Run.ItemKind.PatchModule)},\"panel\":\"{Esc(game.RunHudText.Replace("\n", " / "))}\"}}");

            // One on its beat, walking his way.
            var him = player.transform.position;
            Run.OverwriterSquad.SightSpot(him, player.transform.forward, 15f, out var beat);
            var face = beat - him;
            face.y = 0f;
            player.Teleport(him + Vector3.up * 0.1f, Quaternion.LookRotation(face.normalized));
            yield return new WaitForSecondsRealtime(0.4f);
            var walker = squad.Spawn(beat, new List<Vector3> { beat, him });
            if (walker == null) { RunLog("OW_HIT", "{\"error\":\"no Overwriter spawned\"}"); yield break; }
            int hits0 = squad.Hits, integrity0 = s.Integrity;
            var states = new List<string>();
            bool seenLogged = false, spotted = false;
            float t0 = Time.realtimeSinceStartup;
            while (squad.Hits == hits0 && Time.realtimeSinceStartup - t0 < 10f)
            {
                string now = walker.Current.ToString();
                if (states.Count == 0 || states[states.Count - 1] != now) states.Add(now);
                spotted |= game.RunHudText.Contains("SPOTTED");
                if (!seenLogged && walker.Current == Run.Overwriter.State.Suspicious && walker.Detection > 0.3f)
                {
                    seenLogged = true;
                    RunLog("OW_SEEN", $"{{\"distance\":{F(Flat(walker.transform.position - him))},\"detection\":{F(walker.Detection)}}}");
                }
                yield return null;
            }
            RunLog("OW_HIT", $"{{\"states\":\"{string.Join(">", states)}\",\"hits\":{squad.Hits - hits0},\"integrity\":\"{integrity0}>{s.Integrity}\",\"spottedHud\":{B(spotted)}," +
                             $"\"dropped\":{runs.DroppedCount},\"patches\":{s.Memory.CountOf(Run.ItemKind.PatchModule)},\"line\":\"{Esc(runs.LastLine)}\",\"sound\":\"{GameSounds.Last}\"}}");

            // F, E by the dropped item, R.
            bool reverted = runs.Revert();
            yield return null;
            var stunned = walker.Current;
            bool again = runs.Revert();
            runs.DroppedSpot(0, out var dropAt);
            player.Teleport(dropAt + Vector3.up * 0.1f, player.transform.rotation);
            yield return new WaitForSecondsRealtime(0.4f);
            string pick = player.Current?.prompt ?? "";
            player.Current?.run?.Invoke();
            yield return null;
            int hurt = s.Integrity;
            bool patched = runs.UsePatch();
            RunLog("OW_TOOLS", $"{{\"reverted\":{B(reverted)},\"stunned\":\"{stunned}\",\"again\":{B(again)},\"cooldown\":{F(runs.RevertWait)},\"pickPrompt\":\"{Esc(pick)}\"," +
                               $"\"picked\":{B(runs.DroppedCount == 0)},\"patched\":{B(patched)},\"integrity\":\"{hurt}>{s.Integrity}\",\"patchesLeft\":{s.Memory.CountOf(Run.ItemKind.PatchModule)}}}");

            // The escape: chased into a tower, it waits at the door, then gives up.
            var doors = game.Real.Doors;
            int nearest = CityDoors.Nearest(doors, player.transform.position, 600f);
            if (nearest >= 0)
            {
                var door = doors[nearest];
                var atDoor = door.position + door.outward * 1.4f;
                player.Teleport(atDoor + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                yield return new WaitForSecondsRealtime(0.3f);
                Run.OverwriterSquad.SightSpot(atDoor, door.outward, 20f, out var from);
                walker.transform.position = new Vector3(from.x, squad.Ground, from.z);
                walker.Force(Run.Overwriter.State.Chase, atDoor);
                int hitsDoor = squad.Hits;
                yield return new WaitForSecondsRealtime(0.3f);
                var chasing = walker.Current;
                string enter = player.Current?.prompt ?? "";
                player.Current?.run?.Invoke();
                t0 = Time.realtimeSinceStartup;
                while ((!game.Inside || player.Frozen) && Time.realtimeSinceStartup - t0 < 10f) yield return null;
                yield return new WaitForSecondsRealtime(0.3f);
                bool headed = walker.AtDoor && walker.Current == Run.Overwriter.State.Search;
                Time.timeScale = 4f;
                bool waited = false;
                t0 = Time.realtimeSinceStartup;
                while (walker.Current == Run.Overwriter.State.Search && Time.realtimeSinceStartup - t0 < 12f) { waited |= runs.LastLine == "ow.door"; yield return null; }
                Time.timeScale = 1f;
                RunLog("OW_ESCAPE", $"{{\"chasing\":\"{chasing}\",\"from\":{F(Flat(from - atDoor))},\"enter\":\"{Esc(enter)}\",\"inside\":{B(game.Inside)},\"headedForDoor\":{B(headed)}," +
                                    $"\"waited\":{B(waited)},\"lost\":{B(runs.LastLine == "ow.lost")},\"state\":\"{walker.Current}\",\"hitsWhileHiding\":{squad.Hits - hitsDoor}}}");
                yield return game.LeaveBuilding();
                yield return new WaitForSecondsRealtime(0.5f);
            }

            // The push: loud; a touch resets it.
            var contract = s.Contracts.Count > 0 ? s.Contracts[0].Def : null;
            s.Bus.Raise(new Run.BugFixed { runId = s.RunId, repoId = contract?.repo ?? "web-test", issue = contract?.issue ?? "#0 web test" });
            yield return null;
            var ring = runs.ExtractionPoint;
            player.Teleport(ring + Vector3.up * 0.1f, Quaternion.identity);
            yield return new WaitForSecondsRealtime(0.4f);
            runs.TestHold = true;
            yield return new WaitForSecondsRealtime(0.3f);
            bool pushing = s.State == Run.RunState.Extracting;
            string pushLine = runs.LastLine;
            int coming = squad.Agents.FindAll(a => a.Current == Run.Overwriter.State.Alerted || a.Current == Run.Overwriter.State.Suspicious || a.Current == Run.Overwriter.State.Chase).Count;
            var side = ring + new Vector3(3f, 0f, 0f);
            Run.CorruptionField.OpenGround(ref side);
            walker.transform.position = new Vector3(side.x, squad.Ground, side.z);
            walker.Force(Run.Overwriter.State.Chase, ring);
            int hitsPush = squad.Hits;
            float held = s.Hold;
            t0 = Time.realtimeSinceStartup;
            while (squad.Hits == hitsPush && Time.realtimeSinceStartup - t0 < 5f) { held = s.Hold; yield return null; }
            yield return null;
            RunLog("OW_PUSH", $"{{\"pushing\":{B(pushing)},\"line\":\"{Esc(pushLine)}\",\"agents\":{squad.Agents.Count},\"coming\":{coming},\"reset\":{B(s.State == Run.RunState.Active && s.Hold == 0f)}," +
                              $"\"held\":{F(held)},\"prompt\":\"{Esc(runs.Prompt)}\",\"dropped\":{runs.DroppedCount}}}");

            // And a run lost to them.
            runs.TestHold = false;
            int touchedBefore = touched;
            Time.timeScale = 3f;
            t0 = Time.realtimeSinceStartup;
            while (s.State != Run.RunState.Failed && s.State != Run.RunState.Hub && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            Time.timeScale = 1f;
            while ((s.State != Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return new WaitForSecondsRealtime(1.6f);
            squad.HitRepoMan -= onTouch;
            RunLog("OW_LOST", $"{{\"end\":\"{s.End}\",\"touches\":{touched},\"afterPush\":{touched - touchedBefore},\"agentsLeft\":{squad.Agents.Count},\"droppedLeft\":{runs.DroppedCount},\"inRealCity\":{B(game.InRealCity)}," +
                              $"\"lossReport\":{B(runs.ReportText.Contains("decompiled") && runs.Said.Contains("end.decompiled"))},\"bankedStill\":{runs.Store.Data.banked[0]}," +
                              $"\"skinHome\":{F(player.character.Body.sharedMaterial.GetFloat("_Integrity") * 100f)}}}");
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
            yield return new WaitForSecondsRealtime(0.5f);

            // 5. The load: the Final window's 6 Overwriters, all chasing (their cones drawn, routes searched), with its
            // domes up, against the same street with none (3 s each), and against the 59-60 fps the city tour holds. The
            // garbage collector's runs count too: on the web each one stops the game. Then the clock runs out.
            yield return game.Deploy(toronto);
            squad.enabled = false; // the baseline first: no more Overwriters yet
            s.SetRemaining(s.Length * (2f / 18f) - 2f); // into the Final window
            yield return new WaitForSecondsRealtime(1.5f);
            var quiet = new FrameWindow();
            yield return quiet.Measure(3f);
            squad.enabled = true;
            t0 = Time.realtimeSinceStartup;
            while (squad.Agents.Count < Run.OverwriterSquad.PerStage[3] && Time.realtimeSinceStartup - t0 < 6f) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            var at = player.transform.position;
            foreach (var a in squad.Agents) a.Force(Run.Overwriter.State.Chase, at);
            int searches0 = squad.Graph?.Searches ?? 0;
            // Contribution Man talks all through it: his face on screen (the portrait camera), and the minimap up, as in play.
            var comm = CommBox.Instance;
            var mini = UnityEngine.Object.FindAnyObjectByType<MiniMap>();
            runs.Speak("m4.signal.2", 3f);
            runs.Speak("push.dome", 3f);
            yield return new WaitForSecondsRealtime(0.5f);
            bool faceOn = comm != null && comm.Portrait.Rendering, miniOn = mini != null && mini.Shown;
            var load = new FrameWindow();
            yield return load.Measure(3f);
            faceOn &= comm != null && comm.Portrait.Rendering;
            miniOn &= mini != null && mini.Shown;
            RunLog("OW_PERF", $"{{\"stage\":{s.Stage},\"agents\":{squad.Agents.Count},\"coneDrawing\":{squad.Agents.FindAll(a => a.Current != Run.Overwriter.State.Patrol && a.Current != Run.Overwriter.State.Return).Count}," +
                              $"\"domes\":{runs.Field.Hazards.Count},\"searches\":{(squad.Graph?.Searches ?? 0) - searches0},\"integrity\":{s.Integrity}," +
                              $"\"faceOn\":{B(faceOn)},\"minimapOn\":{B(miniOn)},\"without\":{quiet.Json()},\"with\":{load.Json()}}}");
            s.SetRemaining(1.5f);
            t0 = Time.realtimeSinceStartup;
            while ((s.State != Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            yield return new WaitForSecondsRealtime(0.8f);
            runs.DismissScreen();
        }

        // 6. The story missions' new screens in the browser: Dispatch's Story tab, the merge console (its board and
        // cursor), and mission 4 in New York City: the report pages, the uplinks with conditions, and losing signal stage
        // by stage (the compass jitters, the map goes dark, the compass goes, one edge marker flickers), then a 30 s push.
        IEnumerator MissionTest(RepoCityGame game)
        {
            var runs = game.Runs;
            var s = runs.Session;
            var d = runs.Store.Data;
            var player = game.Player;
            foreach (var id in new[] { "m1", "m2", "m3" }) Run.MissionBook.Complete(d, Run.MissionBook.Get(id));
            runs.Store.Save();
            runs.RefreshTerminals();
            player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
            yield return new WaitForSecondsRealtime(0.5f);
            player.Current?.run?.Invoke();
            yield return new WaitForSecondsRealtime(1.2f);
            runs.CounterPress("open"); // (Dispatch is a counter: its dossier up close)
            yield return new WaitForSecondsRealtime(1.2f);
            RunLog("M_DISPATCH", $"{{\"open\":{B(runs.DispatchOpen)},\"tab\":\"{runs.Tab}\",\"m4\":{B(runs.ScreenText.Contains("MISSION 4: NETWORK INCIDENT"))},\"upgradeTerminal\":{B(runs.UpgradeShown)}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            CommLog("C_STORY", runs);
            yield return new WaitForSecondsRealtime(1f);
            // Going back at the counter with the browser's own keys and mouse (Nov 29, the user's ask to confirm Backspace
            // and a right click): with the dossier up close, K_BACK_ASK has the tour press a real Backspace (it goes back on
            // the counter), K_AWAY_ASK another (he steps away); then E and the dossier again, and R_BACK_ASK and R_AWAY_ASK
            // the same with a real right click in the middle of the screen.
            yield return BackInBrowser(game, false);
            player.Teleport(runs.DispatchSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.DispatchKiosk.Facing));
            yield return new WaitForSecondsRealtime(0.5f);
            player.Current?.run?.Invoke();
            yield return new WaitForSecondsRealtime(1.2f);
            runs.CounterPress("open");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return BackInBrowser(game, true);
            if (runs.CounterOpen) runs.DispatchClose();
            yield return new WaitForSecondsRealtime(0.5f);

            // The console on its own, with the mouse: M_POINT says where light (1, 1) is on the screen, and the browser
            // tour moves the real mouse there (M_HOVER: the cursor and the outline follow it), clicks it (M_CLICK), and
            // right clicks to take it back (M_UNDO). Each waits 5 s for the tour, then does it with the test hooks and
            // says so ("real": false). Then a hint (M_HINT), and the hints followed to a clean merge.
            bool solved = false, closed = false;
            var board = new Run.LightsOutBoard(1);
            var console = runs.Console;
            var light = new Vector2Int(1, 1);
            StartCoroutine(console.Play(board, "MERGE CONFLICT   web test", null, r => { solved = r; closed = true; }));
            yield return new WaitForSecondsRealtime(0.5f);
            RunLog("M_CONSOLE", $"{{\"open\":{B(console.IsOpen)},\"lit\":{board.Lit},\"helper\":\"{console.HelperLine}\"}}");
            yield return new WaitForSecondsRealtime(1.5f);
            var at = console.ScreenPointOf(light.x, light.y);
            RunLog("M_POINT", $"{{\"x\":{at.x:0},\"y\":{at.y:0},\"w\":{Screen.width},\"h\":{Screen.height}}}");
            float t0 = Time.realtimeSinceStartup;
            while (!(console.PointerOnBoard && console.Cursor == light) && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            bool real = console.PointerOnBoard && console.Cursor == light;
            if (!real) { console.TestHover(light.x, light.y); yield return null; yield return null; }
            int outlined = 0;
            for (int y = 0; y < Run.LightsOutBoard.Size; y++)
                for (int x = 0; x < Run.LightsOutBoard.Size; x++)
                    if (console.OutlineShown(x, y, out _)) outlined++;
            RunLog("M_HOVER", $"{{\"real\":{B(real)},\"cursor\":\"{console.Cursor.x},{console.Cursor.y}\",\"outlined\":{outlined},\"pointerFree\":{B(UnityEngine.Cursor.lockState == CursorLockMode.None)}}}");
            t0 = Time.realtimeSinceStartup;
            while (board.Moves == 0 && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            real = board.Moves == 1;
            if (!real) { console.TestClick(light.x, light.y); yield return null; yield return null; }
            RunLog("M_CLICK", $"{{\"real\":{B(real)},\"moves\":{board.Moves},\"lit\":{board.Lit},\"pointerFree\":{B(UnityEngine.Cursor.lockState == CursorLockMode.None)}}}");
            t0 = Time.realtimeSinceStartup;
            while (board.Moves > 0 && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            real = board.Moves == 0;
            if (!real) { console.TestRightClick(); yield return null; yield return null; }
            RunLog("M_UNDO", $"{{\"real\":{B(real)},\"moves\":{board.Moves},\"lit\":{board.Lit},\"undos\":{console.Undos},\"noises\":{console.Noises}}}");
            yield return new WaitForSecondsRealtime(0.5f);
            int shortest = board.PressesLeft;
            console.TestHint();
            yield return new WaitForSecondsRealtime(0.3f);
            RunLog("M_HINT", $"{{\"hint\":\"{console.Hint?.x},{console.Hint?.y}\",\"shortest\":{shortest},\"status\":\"{Esc(console.Status)}\",\"helper\":\"{console.HelperLine}\"}}");
            yield return new WaitForSecondsRealtime(1.5f);
            for (int i = 0; i < 12 && !closed && console.Hint.HasValue; i++)
            {
                var h = console.Hint.Value;
                console.TestPress(h.x, h.y);
                yield return new WaitForSecondsRealtime(0.25f);
            }
            t0 = Time.realtimeSinceStartup;
            while (!closed && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            RunLog("M_SOLVED", $"{{\"solved\":{B(solved)},\"moves\":{board.Moves},\"shortest\":{shortest},\"open\":{B(console.IsOpen)}}}");
            player.Frozen = false;

            // The link console's hint (L_HINT: the tile it marks, the turns left, Contribution Man's line), and the marks
            // followed until it's linked (L_SOLVED).
            bool linked = false, linkClosed = false;
            var links = new Run.PipesBoard(1);
            var pipes = runs.Pipes;
            StartCoroutine(pipes.Play(links, "DEPENDENCY LINK   web test", null, r => { linked = r; linkClosed = true; }));
            yield return new WaitForSecondsRealtime(0.8f);
            int fewest = links.TurnsLeft;
            pipes.TestHint();
            yield return new WaitForSecondsRealtime(0.4f);
            RunLog("L_HINT", $"{{\"open\":{B(pipes.IsOpen)},\"hint\":\"{pipes.Hint?.x},{pipes.Hint?.y}\",\"shortest\":{fewest},\"status\":\"{Esc(pipes.Status)}\",\"helper\":\"{pipes.HelperLine}\"}}");
            yield return new WaitForSecondsRealtime(1.5f);
            for (int i = 0; i < 80 && !linkClosed && pipes.Hint.HasValue; i++)
            {
                var h = pipes.Hint.Value;
                int moves = links.Moves;
                pipes.TestPress(h.x, h.y);
                t0 = Time.realtimeSinceStartup;
                while (links.Moves == moves && !links.Solved && Time.realtimeSinceStartup - t0 < 1f) yield return null;
            }
            t0 = Time.realtimeSinceStartup;
            while (!linkClosed && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            RunLog("L_SOLVED", $"{{\"solved\":{B(linked)},\"turns\":{links.Moves},\"shortest\":{fewest},\"hints\":{pipes.Hints},\"open\":{B(pipes.IsOpen)}}}");
            player.Frozen = false;

            // Mission 4.
            var nyc = Array.Find(game.Real.Index.cities, c => c.slug == "new-york-city");
            if (nyc == null) { RunLog("M4_DONE", "{\"error\":\"no New York City\"}"); yield break; }
            yield return game.Deploy(nyc, Run.MissionBook.Get("m4"));
            runs.Squad.Clear();
            runs.Squad.enabled = false;
            runs.Field.enabled = false; // the pages, the uplinks and the signal on their own
            yield return new WaitForSecondsRealtime(1f);
            CommLog("C_START", runs); // his short brief on landing (the whole one is in the Logbook)
            // Mission 4 starts in its tower's lobby, the clock waiting till he's out on the street (the Nov 26 evening
            // playtest): out of the door.
            RunLog("M4_LOBBY", $"{{\"inside\":{B(game.Inside)},\"clockWaits\":{B(game.ClockWaitsForStreet)},\"running\":{B(s.ClockRunning)}}}");
            yield return game.LeaveBuilding();
            yield return new WaitForSecondsRealtime(0.5f);
            RunLog("M4_STREET", $"{{\"inside\":{B(game.Inside)},\"running\":{B(s.ClockRunning)},\"left\":\"{Run.RunDirector.Clock(s.Remaining)}\"}}");
            yield return CommInRun(game, runs);
            int placed = runs.PagesPlaced;
            for (int i = 0; i < placed; i++) runs.TakePage(i);
            yield return new WaitForSecondsRealtime(0.5f);
            var exits = runs.Exits;
            RunLog("M4_PAGES", $"{{\"mission\":\"{s.Mission?.id}\",\"pages\":{placed},\"found\":{s.PagesFound},\"open\":{B(s.ExtractionOpen)},\"exits\":{exits.Count}," +
                               $"\"farOpen\":{B(exits.Count > 0 && exits[0].open)},\"lastOpen\":{B(exits.Count > 1 && exits[1].open)},\"waypoint\":\"{Esc(game.ActiveWaypoint?.label)}\"," +
                               $"\"start\":{B(runs.Said.Contains("m4.start") && runs.Said.Contains("m4.start.2"))},\"notice\":\"{Esc(UnityEngine.Object.FindAnyObjectByType<GameHud>()?.NoticeText)}\"}}");
            yield return new WaitForSecondsRealtime(1.5f);
            s.SetRemaining(s.Length * (1f - 7f / 18f) - 1f);
            yield return new WaitForSecondsRealtime(0.8f);
            RunLog("M4_SIGNAL1", $"{{\"signal\":{runs.SignalLevel},\"jitter\":{F(game.compass != null ? game.compass.Jitter : -1f)},\"compass\":{B(game.compass != null && game.compass.Shown)}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            s.SetRemaining(s.Length * (1f - 12f / 18f) - 1f);
            yield return new WaitForSecondsRealtime(0.6f);
            game.OpenMap();
            yield return new WaitForSecondsRealtime(0.8f);
            RunLog("M4_SIGNAL2", $"{{\"signal\":{runs.SignalLevel},\"mapDark\":{B(game.Map != null && game.Map.Dark)},\"mapOpen\":{B(game.Map != null && game.Map.IsOpen)}," +
                                 $"\"repoMarks\":{(game.Map != null ? game.Map.RepoMarks : -1)},\"waypointShown\":{B(game.ShownWaypoint != null)},\"farOpen\":{B(exits.Count > 0 && exits[0].open)}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            game.CloseMap();
            s.SetRemaining(s.Length * (1f - 16f / 18f) - 1f);
            yield return new WaitForSecondsRealtime(0.6f);
            // Facing away from the last-chance uplink, so its marker sits on the screen's edge.
            if (exits.Count > 1)
            {
                var away = exits[1].at - player.transform.position;
                away.y = 0f;
                var stand = exits[1].at - away.normalized * 40f;
                player.Teleport(stand + Vector3.up * 0.1f, Quaternion.LookRotation(-away.normalized));
                if (player.cameraRig != null) player.cameraRig.SnapBehind();
            }
            yield return new WaitForSecondsRealtime(0.8f);
            RunLog("M4_FINAL", $"{{\"signal\":{runs.SignalLevel},\"compass\":{B(game.compass != null && game.compass.Shown)},\"lastOpen\":{B(exits.Count > 1 && exits[1].open)}," +
                               $"\"edgeShown\":{(runs.Edges != null ? runs.Edges.Shown : -1)},\"onEdge\":{(runs.Edges != null ? runs.Edges.OnEdge : -1)}}}");
            yield return new WaitForSecondsRealtime(1.5f);
            if (exits.Count > 1)
            {
                player.Teleport(exits[1].at + Vector3.up * 0.1f, Quaternion.identity);
                yield return new WaitForSecondsRealtime(0.5f);
                runs.TestHold = true;
                Time.timeScale = 4f;
                t0 = Time.realtimeSinceStartup;
                while (s.State != Run.RunState.Success && s.State != Run.RunState.Hub && Time.realtimeSinceStartup - t0 < 15f) yield return null;
                Time.timeScale = 1f;
                runs.TestHold = false;
                while ((s.State != Run.RunState.Hub || game.Busy || runs.ReportRun != s.RunId) && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            }
            runs.Squad.enabled = true;
            runs.Field.enabled = true;
            RunLog("M4_DONE", $"{{\"end\":\"{s.End}\",\"hold\":{F(s.HoldTarget)},\"done\":{B(runs.Store.Data.missionsDone.Contains("m4"))},\"report\":{B(runs.ReportText.Contains("MISSION 4 COMPLETE"))}," +
                               $"\"endLine\":\"{CommBox.Instance?.LineId}\",\"signal\":{runs.SignalLevel},\"mapDark\":{B(game.Map != null && game.Map.Dark)},\"waypointDown\":{B(game.WaypointDown)}}}");
            yield return new WaitForSecondsRealtime(1.2f);
            // The Logbook (Pause, Logbook): mission 4's whole report on the newest page.
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            if (menu != null)
            {
                game.SetPaused(true);
                yield return new WaitForSecondsRealtime(0.3f);
                menu.ShowLogbook(false);
                yield return new WaitForSecondsRealtime(0.6f);
                RunLog("LOGBOOK", $"{{\"open\":{B(menu.LogbookOpen)},\"pages\":{menu.LogbookCount},\"report\":{B(menu.LogbookText.Contains("MISSION 4 COMPLETE"))}," +
                                  $"\"brief\":{B(menu.LogbookText.Contains(Run.StoryLines.Get("m4.brief.2")))},\"his\":{B(menu.LogbookText.Contains("Contribution Man:"))}," +
                                  $"\"scrolls\":{B(menu.LogbookScrolls)}}}");
                yield return new WaitForSecondsRealtime(1.5f);
                menu.ScrollEntry(1f);
                yield return new WaitForSecondsRealtime(0.4f);
                RunLog("LOGBOOK_SCROLLED", $"{{\"scrolled\":{F(menu.LogbookScrolled)}}}");
                yield return new WaitForSecondsRealtime(0.8f);
                menu.Back();
                game.SetPaused(false);
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        // 7. Free roam's side content in the browser (block 3): Toronto's mast, reading spot, ghost and the rumor packets
        // riding its streets, with the frame rate while they're all up.
        IEnumerator RoamTest(RepoCityGame game)
        {
            var runs = game.Runs;
            var toronto = Array.Find(game.Real.Index.cities, c => c.slug == "toronto");
            if (toronto == null) { RunLog("ROAM", "{\"error\":\"no Toronto\"}"); yield break; }
            yield return game.Travel(toronto);
            float t0 = Time.realtimeSinceStartup;
            while ((runs.PacketCount == 0 || game.Player.Frozen) && Time.realtimeSinceStartup - t0 < 8f) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            var window = new FrameWindow();
            yield return window.Measure(3f);
            RunLog("ROAM", $"{{\"city\":\"{game.Real.Manifest?.slug}\",\"masts\":{runs.MastCount},\"readings\":{runs.ReadingCount},\"ghost\":\"{runs.GhostName}\"," +
                           $"\"packets\":{runs.PacketCount},\"panel\":\"{Esc(game.RunHudText.Replace("\n", " / "))}\",\"frames\":{window.Json()}}}");
            yield return new WaitForSecondsRealtime(1.2f);
        }

        // 8. The music free roam plays (Toronto's own theme on its calm arrangement; a browser holds sound until a click,
        // so "sounding" can be false in a headless tour), then the opening film from StreamingAssets in URL mode: it loads, plays a few seconds with its subtitles
        // while the music waits, and skips.
        IEnumerator FilmTest(RepoCityGame game)
        {
            var music = game.Music;
            RunLog("MUSIC", $"{{\"playing\":\"{music?.Playing}\",\"sounding\":{(music != null && music.Sounding ? "true" : "false")},\"city\":\"{music?.CitySlug}\"," +
                            $"\"citySounding\":{B(music != null && music.CitySounding)},\"weight\":{F(music != null ? music.FullWeight : 0f)}}}");
            StartCoroutine(OpeningFilm.Play());
            float t0 = Time.realtimeSinceStartup;
            while ((OpeningFilm.Current == null || !OpeningFilm.Current.Started) && OpeningFilm.Active && Time.realtimeSinceStartup - t0 < 12f) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            var film = OpeningFilm.Current;
            bool started = film != null && film.Started;
            float at = film != null ? (float)film.FilmTime : 0f;
            int cues = film != null ? film.SubtitleCount : 0;
            string sub = film != null ? film.SubtitleShown : "";
            bool quiet = music == null || music.Playing == "";
            if (film != null) film.Skip();
            while (OpeningFilm.Active && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            RunLog("FILM", $"{{\"started\":{(started ? "true" : "false")},\"time\":{F(at)},\"cues\":{cues},\"subtitle\":\"{Esc(sub.Replace("\n", " / "))}\"," +
                           $"\"musicQuiet\":{(quiet ? "true" : "false")},\"outcome\":\"{OpeningFilm.LastOutcome}\"}}");
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // ?filmtest: the film and the credits on a phone, by touch (see FilmTestRequested).
        IEnumerator PhoneFilmTest(RepoCityGame game)
        {
            for (float w = 0f; !TouchControls.Phone && w < 6f; w += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            RunLog("F_DEVICE", $"{{\"phone\":{B(TouchControls.Phone)},\"soundRunning\":{B(WebSound.Running)},\"screen\":\"{Screen.width}x{Screen.height}\"}}");
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.55f);

            // 1. Played to its end, a tap on the picture 2 s in (it mustn't skip it); its sound against its picture every 5 s.
            StartCoroutine(OpeningFilm.Play());
            float t0 = Time.realtimeSinceStartup;
            while ((OpeningFilm.Current == null || !OpeningFilm.Current.Started) && OpeningFilm.Active && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            var film = OpeningFilm.Current;
            bool started = film != null && film.Started, own = film != null && film.OwnSound, muted = film != null && film.VideoMuted;
            yield return new WaitForSecondsRealtime(2f);
            bool skipUp = film != null && film.SkipButton != null && film.SkipButton.Shown;
            string cue = film != null ? film.CueShown : "";
            bool heldBefore = !WebSound.Running;
            float beforeTap = film != null ? (float)film.FilmTime : 0f; // (a muted picture starts by itself: no tap yet)
            RunLog("F_TAP_ASK", Point(middle));
            yield return new WaitForSecondsRealtime(2f);
            bool kept = OpeningFilm.Active && OpeningFilm.Current == film && film != null && film.Outcome == "";
            bool runningAfter = WebSound.Running, playingAfter = film != null && film.SoundPlaying;
            string cueAfter = film != null ? film.CueShown : "";
            var offsets = new List<string>();
            double filmAt = 0;
            int fixes = 0;
            float drift = 0f, sampled = 0f;
            bool soundLate = false;
            while (OpeningFilm.Active && OpeningFilm.Current == film && film != null && Time.realtimeSinceStartup - t0 < 100f)
            {
                filmAt = film.FilmTime;
                fixes = film.SoundFixes;
                drift = film.SoundDriftMax;
                if (filmAt > 50.0 && filmAt < 54.0) soundLate |= film.SoundPlaying;
                if (Time.realtimeSinceStartup - sampled > 5f && film.SoundPlaying) { sampled = Time.realtimeSinceStartup; offsets.Add(Ms(film.SoundOffset)); }
                yield return null;
            }
            float waited = Time.realtimeSinceStartup - t0;
            while (OpeningFilm.Active && Time.realtimeSinceStartup - t0 < 105f) yield return null;
            RunLog("F_WATCHED", $"{{\"started\":{B(started)},\"ownSound\":{B(own)},\"videoMuted\":{B(muted)},\"skipShown\":{B(skipUp)},\"cue\":\"{Esc(cue)}\"," +
                                $"\"soundHeldBeforeTap\":{B(heldBefore)},\"filmBeforeTap\":{F(beforeTap)},\"soundRunningAfterTap\":{B(runningAfter)}," +
                                $"\"soundPlayingAfterTap\":{B(playingAfter)},\"cueAfterTap\":\"{Esc(cueAfter)}\"," +
                                $"\"tapKept\":{B(kept)},\"outcome\":\"{OpeningFilm.LastOutcome}\",\"filmReached\":{F((float)filmAt)},\"seconds\":{F(waited)}," +
                                $"\"soundAt50s\":{B(soundLate)},\"fixes\":{fixes},\"driftMaxMs\":{Ms(drift)},\"offsetsMs\":[{string.Join(",", offsets)}]}}");
            yield return new WaitForSecondsRealtime(1f);

            // 2. Again, skipped by its SKIP button 2 s in.
            StartCoroutine(OpeningFilm.Play());
            t0 = Time.realtimeSinceStartup;
            while ((OpeningFilm.Current == null || !OpeningFilm.Current.Started) && OpeningFilm.Active && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            film = OpeningFilm.Current;
            yield return new WaitForSecondsRealtime(2f);
            skipUp = film != null && film.SkipButton != null && film.SkipButton.Shown;
            RunLog("F_SKIP_ASK", Point(skipUp ? film.SkipButton.ScreenPoint : middle));
            float s0 = Time.realtimeSinceStartup;
            while (OpeningFilm.Active && Time.realtimeSinceStartup - s0 < 6f) yield return null;
            bool real = !OpeningFilm.Active;
            if (OpeningFilm.Active) { OpeningFilm.Current?.Skip(); while (OpeningFilm.Active) yield return null; }
            RunLog("F_SKIPPED", $"{{\"skipShown\":{B(skipUp)},\"real\":{B(real)},\"outcome\":\"{OpeningFilm.LastOutcome}\",\"seconds\":{F(Time.realtimeSinceStartup - s0)}}}");
            yield return new WaitForSecondsRealtime(1f);

            // 3. The end credits: a tap on them (it mustn't skip them), then their SKIP.
            StartCoroutine(CreditsRoll.Play(game));
            t0 = Time.realtimeSinceStartup;
            while (!CreditsRoll.Active && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            var credits = CreditsRoll.Current;
            bool cSkipUp = credits != null && credits.SkipButton != null && credits.SkipButton.Shown;
            RunLog("C_TAP_ASK", Point(middle));
            yield return new WaitForSecondsRealtime(2f);
            bool cKept = CreditsRoll.Active && CreditsRoll.Current == credits;
            RunLog("C_SKIP_ASK", Point(cSkipUp ? credits.SkipButton.ScreenPoint : middle));
            s0 = Time.realtimeSinceStartup;
            while (CreditsRoll.Active && Time.realtimeSinceStartup - s0 < 6f) yield return null;
            real = !CreditsRoll.Active;
            if (CreditsRoll.Active) { CreditsRoll.Current?.Skip(); while (CreditsRoll.Active) yield return null; }
            RunLog("C_SKIPPED", $"{{\"skipShown\":{B(cSkipUp)},\"tapKept\":{B(cKept)},\"real\":{B(real)},\"seconds\":{F(Time.realtimeSinceStartup - s0)}}}");
            yield return new WaitForSecondsRealtime(1f);
            RunLog("DONE", "{}");
        }

        // A point on the screen for the tour (Unity's pixels, from the bottom left).
        static string Point(Vector2 p) => $"{{\"x\":{p.x:0},\"y\":{p.y:0},\"w\":{Screen.width},\"h\":{Screen.height}}}";
        static string Ms(double seconds) => Mathf.RoundToInt((float)(seconds * 1000.0)).ToString(CultureInfo.InvariantCulture);

        // 9. STREAKFALL, the plaza's arcade machine, in the browser: it opens over everything, a few commits drop (the
        // city's real issues), its frame rate, and it closes.
        IEnumerator ArcadeTest(RepoCityGame game)
        {
            var machine = game.Arcade;
            if (machine == null) { RunLog("ARCADE", "{\"error\":\"no cabinet\"}"); yield break; }
            machine.Open();
            yield return new WaitForSecondsRealtime(0.6f);
            var play = machine.Game;
            for (int i = 0; i < 6 && play != null && !play.Over; i++) { play.HardDrop(); yield return new WaitForSecondsRealtime(0.4f); }
            string han = machine.TestShowHan(); // (the step's screenshot shows how a Chinese title draws in the browser)
            yield return new WaitForSecondsRealtime(0.3f);
            var window = new FrameWindow();
            yield return window.Measure(2f);
            machine.TestShowHan();
            yield return new WaitForSecondsRealtime(0.1f);
            RunLog("ARCADE", $"{{\"open\":{(global::RepoCity.Arcade.StreakfallMachine.IsOpen ? "true" : "false")},\"commits\":{play?.Commits ?? 0}," +
                             $"\"contributions\":{play?.Contributions ?? 0},\"falling\":\"{Esc(play?.Current?.message)}\",\"han\":{(han.Length > 0 ? "true" : "false")}," +
                             $"\"hanFont\":{(machine.NowFont == GameFonts.Han ? "true" : "false")},\"frames\":{window.Json()}}}");
            yield return new WaitForSecondsRealtime(1.0f); // (the tour's screenshot of the cabinet)
            machine.TestClose();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // 10. The kiosks in the middle of Repo City (Nov 24 second batch): from inside their circle, all four in view with
        // their keepers at work, the frame rate in the browser.
        IEnumerator HubTest(RepoCityGame game)
        {
            var runs = game.Runs;
            var player = game.Player;
            // Home first: free roam's step leaves him in Toronto.
            if (game.InRealCity)
            {
                int home = game.Real.Doors.Count > 0 ? game.Real.Doors[0].repoIndex : -1;
                yield return game.ShiftFromRepo(null, home);
                float t1 = Time.realtimeSinceStartup;
                while ((game.InRealCity || player.Frozen) && Time.realtimeSinceStartup - t1 < 20f) yield return null;
                yield return new WaitForSecondsRealtime(1f);
            }
            var kiosks = new[] { runs.DispatchKiosk, runs.ArchiveKiosk, runs.UpgradeKiosk, runs.ArcadeKiosk };
            int open = 0, keepers = 0;
            foreach (var k in kiosks)
            {
                if (k == null) continue;
                if (k.Open) open++;
                if (k.Keeper != null && k.Keeper.isActiveAndEnabled) keepers++;
            }
            // In the circle, a step south of its middle, facing north: Dispatch and the Upgrade kiosk ahead, the others
            // either side.
            player.Teleport(Run.RunDirector.RingCenter + new Vector3(0f, 0.1f, -4.5f), Quaternion.identity);
            if (player.cameraRig != null) player.cameraRig.SnapBehind();
            yield return new WaitForSecondsRealtime(1.5f);
            int visits = 0;
            foreach (var k in kiosks) if (k != null && k.Keeper != null) visits += k.Keeper.Visits;
            var window = new FrameWindow();
            yield return window.Measure(3f);
            int after = 0;
            foreach (var k in kiosks) if (k != null && k.Keeper != null) after += k.Keeper.Visits;
            RunLog("HUB", $"{{\"inRepoCity\":{B(!game.InRealCity)},\"kiosks\":{open},\"keepers\":{keepers},\"working\":{B(after >= visits)},\"frames\":{window.Json()}}}");
        }

        // 11. The Archive's counter (Nov 24 second batch, item 4), in the browser: the frame rate at the counter, and then
        // with the Assessment open up close and the focus blur on (what the blur costs on WebGL).
        IEnumerator ArchiveCounterTest(RepoCityGame game)
        {
            var runs = game.Runs;
            if (!runs.ArchiveShown) { RunLog("ARCHIVE", "{\"error\":\"the Archive isn't open\"}"); yield break; }
            var player = game.Player;
            player.Teleport(runs.ArchiveSpot + Vector3.up * 0.1f, Quaternion.LookRotation(-runs.ArchiveKiosk.Facing));
            yield return new WaitForSecondsRealtime(0.6f);
            player.Current?.run?.Invoke();
            yield return new WaitForSecondsRealtime(1.2f);
            var counter = new FrameWindow();
            yield return counter.Measure(2f);
            runs.ArchiveShow(1); // the Assessment, up close
            yield return new WaitForSecondsRealtime(1.5f);
            var blur = Camera.main != null ? Camera.main.GetComponent<FocusBlur>() : null;
            var close = new FrameWindow();
            yield return close.Measure(3f);
            var book = runs.ArchiveBookOpen;
            RunLog("ARCHIVE", $"{{\"counter\":{B(runs.CounterOpen)},\"focus\":\"{runs.CounterFocus}\",\"blur\":{F(blur != null ? blur.Amount * 100f : 0f)}," +
                              $"\"book\":{B(book != null && book.gameObject.activeInHierarchy)},\"said\":\"{Esc(runs.KeeperSaid)}\"," +
                              $"\"counterFrames\":{counter.Json()},\"blurFrames\":{close.Json()}}}");
            runs.ArchiveClose();
            yield return new WaitForSecondsRealtime(1.5f);
        }

        // 12. The end credits (Nov 26), in the browser: the frame rate while they roll over the blurred city (their own
        // camera at half size, the main view resting), measured once they're rolling; then Esc's way out (Skip).
        IEnumerator CreditsTest(RepoCityGame game)
        {
            game.StartCoroutine(CreditsRoll.Play(game));
            yield return new WaitForSecondsRealtime(5.5f); // past the fade in and the REPO CITY card's hold
            var roll = CreditsRoll.Current;
            var window = new FrameWindow();
            yield return window.Measure(6f);
            RunLog("CREDITS", $"{{\"rolling\":{B(roll != null)},\"blurred\":{B(roll != null && roll.Blurred)},\"resting\":{B(roll != null && roll.MainResting)}," +
                              $"\"lines\":{(roll != null ? roll.All.Count : 0)},\"names\":{(roll != null ? roll.Names.Count : 0)}," +
                              $"\"scroll\":{F(roll != null ? roll.Scroll : 0f)},\"of\":{F(roll != null ? roll.Length : 0f)},\"song\":\"{GameMusic.Override}\"," +
                              $"\"target\":\"{(roll != null && roll.CityCamera != null && roll.CityCamera.targetTexture != null ? roll.CityCamera.targetTexture.width + "x" + roll.CityCamera.targetTexture.height : "")}\"," +
                              $"\"frames\":{window.Json()}}}");
            roll?.Skip();
            float t0 = Time.realtimeSinceStartup;
            while (CreditsRoll.Active && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            var main = Camera.main;
            RunLog("CREDITS_DONE", $"{{\"over\":{B(!CreditsRoll.Active)},\"mainBack\":{B(main != null && main.cullingMask != 0)},\"song\":\"{GameMusic.Override}\"}}");
        }

        // Frame times over a few seconds: the average, the 95th percentile, the worst, and the garbage collector's runs.
        class FrameWindow
        {
            readonly List<float> frames = new List<float>();
            int collections;

            public IEnumerator Measure(float seconds)
            {
                int gc0 = GC.CollectionCount(0);
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < seconds) { yield return null; frames.Add(Time.unscaledDeltaTime); }
                collections = GC.CollectionCount(0) - gc0;
                frames.Sort();
            }

            public string Json()
            {
                float total = 0f;
                foreach (var f in frames) total += f;
                float p95 = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.95f))] : 0f;
                float worst = frames.Count > 0 ? frames[frames.Count - 1] : 0f;
                return $"{{\"frames\":{frames.Count},\"fps\":{F(frames.Count / Mathf.Max(total, 0.001f))},\"p95ms\":{F(p95 * 1000f)},\"worstMs\":{F(worst * 1000f)},\"gc\":{collections}}}";
            }
        }

        static string B(bool v) => v ? "true" : "false";

        // Back from the thing up close at a counter, then away from the counter, by the tour's real Backspace or right click
        // (5 s each; if it doesn't come, the test's own back press, and "real": false).
        IEnumerator BackInBrowser(RepoCityGame game, bool click)
        {
            var runs = game.Runs;
            var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            string kind = click ? "R" : "K";
            string opened = runs.CounterFocus, prompt = hud != null ? hud.PromptText : "";
            RunLog($"{kind}_BACK_ASK", click ? $"{{\"x\":{Screen.width * 0.5f:0},\"y\":{Screen.height * 0.5f:0},\"w\":{Screen.width},\"h\":{Screen.height}}}" : "{}");
            float t0 = Time.realtimeSinceStartup;
            while (runs.CounterFocus != "" && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            bool real = runs.CounterFocus == "" && runs.CounterOpen;
            if (runs.CounterFocus != "") { runs.CounterPress("back"); yield return new WaitForSecondsRealtime(0.6f); }
            yield return new WaitForSecondsRealtime(0.4f);
            string counterPrompt = hud != null ? hud.PromptText : "";
            RunLog($"{kind}_BACK", $"{{\"real\":{B(real)},\"opened\":\"{Esc(opened)}\",\"prompt\":\"{Esc(prompt)}\",\"counter\":{B(runs.CounterOpen)},\"counterPrompt\":\"{Esc(counterPrompt)}\"}}");
            yield return new WaitForSecondsRealtime(0.6f);
            RunLog($"{kind}_AWAY_ASK", "{}");
            t0 = Time.realtimeSinceStartup;
            while (runs.CounterOpen && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            real = !runs.CounterOpen;
            if (runs.CounterOpen) runs.CounterPress("back");
            t0 = Time.realtimeSinceStartup;
            while ((runs.CounterOpen || game.Player.Frozen) && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            RunLog($"{kind}_AWAY", $"{{\"real\":{B(real)},\"counter\":{B(runs.CounterOpen)},\"free\":{B(!game.Player.Frozen)}}}");
            yield return new WaitForSecondsRealtime(0.5f);
        }
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        static void RunLog(string kind, string json) => Debug.Log($"REPO_CITY_RUN {kind} {json}");

        // Contribution Man's comm box as it stands: his line, how much of it is in, and his face (the portrait camera).
        static void CommLog(string kind, Run.RunDirector runs)
        {
            var comm = CommBox.Instance;
            if (comm == null) { RunLog(kind, "{\"error\":\"no comm box\"}"); return; }
            var r = comm.ScreenRect;
            var mini = UnityEngine.Object.FindAnyObjectByType<MiniMap>();
            RunLog(kind, $"{{\"open\":{B(comm.IsOpen)},\"line\":\"{comm.LineId}\",\"mode\":\"{comm.CurrentMode}\",\"letters\":{comm.CharsShown},\"of\":{comm.CharsTotal}," +
                         $"\"minimap\":{B(mini != null && mini.Shown)},\"miniMarks\":{(mini != null ? mini.Marks : 0)},\"miniDraws\":{(mini != null ? mini.Draws : 0)}," +
                         $"\"face\":{B(comm.Portrait != null && comm.Portrait.Rendering)},\"head\":\"{comm.Portrait?.Head?.name}\",\"opens\":{comm.Opens}," +
                         $"\"voice\":\"{comm.VoiceKey}\",\"voicePlaying\":{B(comm.VoicePlaying)}," +
                         $"\"panelHasIt\":{B(comm.LineId != null && Run.StoryLines.Has(comm.LineId) && runs.ScreenText.Contains(Run.StoryLines.Get(comm.LineId)))}," +
                         $"\"box\":\"{r.x:0},{r.y:0},{r.width:0},{r.height:0}\",\"screen\":\"{Screen.width}x{Screen.height}\"}}");
        }

        // In a run: two of his lines take their turn (C_RUN, the shot: the minimap, the box and his face on screen together,
        // while the first types out). Then the frame time over two seconds with both small cameras drawing (the minimap's
        // and the portrait's) against two with the box gone and the minimap held off (C_FRAME); and whether his second line
        // came up by itself. The load with six Overwriters chasing, his face and the minimap is OW_PERF's.
        IEnumerator CommInRun(RepoCityGame game, Run.RunDirector runs)
        {
            var comm = CommBox.Instance;
            var mini = UnityEngine.Object.FindAnyObjectByType<MiniMap>();
            if (comm == null || mini == null) { RunLog("C_RUN", "{\"error\":\"no comm box or minimap\"}"); yield break; }
            comm.Silence();
            yield return new WaitForSecondsRealtime(0.6f);
            runs.Speak("arrive.new-york-city", 4f);
            runs.Speak("m4.signal.1", 4f);
            yield return new WaitForSecondsRealtime(1.2f);
            CommLog("C_RUN", runs);
            var on = new List<float>();
            float t0 = Time.realtimeSinceStartup;
            bool allOn = true;
            while (Time.realtimeSinceStartup - t0 < 2f)
            {
                yield return null;
                on.Add(Time.unscaledDeltaTime * 1000f);
                allOn &= comm.Portrait.Rendering && mini.Shown;
            }
            float moved = 0f;
            while (comm.IsOpen && moved < 12f) { yield return null; moved += Time.unscaledDeltaTime; }
            bool second = comm.HasShown("m4.signal.1");
            mini.TestHidden = true;
            yield return new WaitForSecondsRealtime(0.5f);
            var off = new List<float>();
            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 2f) { yield return null; off.Add(Time.unscaledDeltaTime * 1000f); }
            bool bothOff = !comm.Portrait.Rendering && !mini.Shown;
            mini.TestHidden = false;
            RunLog("C_FRAME", $"{{\"allOn\":{B(allOn)},\"withMs\":{F(Mean(on))},\"withP95\":{F(P95(on))},\"frames\":{on.Count}," +
                              $"\"withoutMs\":{F(Mean(off))},\"withoutP95\":{F(P95(off))},\"framesOff\":{off.Count},\"bothOff\":{B(bothOff)}," +
                              $"\"movedOn\":{B(second)},\"closedAfter\":{F(moved)},\"miniDraws\":{mini.Draws}}}");
        }

        static float Mean(List<float> v) { float s = 0f; foreach (var x in v) s += x; return v.Count > 0 ? s / v.Count : 0f; }
        static float P95(List<float> v)
        {
            if (v.Count == 0) return 0f;
            var sorted = new List<float>(v);
            sorted.Sort();
            return sorted[Mathf.Min(sorted.Count - 1, Mathf.FloorToInt(sorted.Count * 0.95f))];
        }

        // The board camera's rides, as the smoke test's camera checks ride them (Scripts/Player/CameraRide.cs).
        IEnumerator CameraTest(RepoCityGame game)
        {
            benchRunning = true;
            var player = game.Player;
            CamLog("HUB", "{}");
            yield return CamRide(player, "Repo City ring road, boost", CameraRide.HubRoute(game.city.Layout), true);
            var real = game.Real;
            for (float w = 0f; real.Index == null && w < 20f; w += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            foreach (var slug in new[] { "toronto", "new-york-city" })
            {
                var entry = real.Index?.cities == null ? null : Array.Find(real.Index.cities, c => c.slug == slug);
                int repo = -1;
                if (entry != null)
                    foreach (var id in entry.repoIds)
                    {
                        int ri = Array.FindIndex(game.city.City.repos, r => r.id == id);
                        if (ri >= 0 && game.city.Doors.Exists(d => d.repoIndex == ri)) { repo = ri; break; }
                    }
                if (repo < 0) { CamLog("CITY", $"{{\"slug\":\"{slug}\",\"error\":\"no repo to shift from\"}}"); continue; }
                yield return game.ShiftFromRepo(entry, repo);
                yield return new WaitForSecondsRealtime(1f);
                var route = CameraRide.CityRoute(real, player.transform.position, out var door);
                yield return new WaitForSecondsRealtime(1f); // the street graph's garbage collected before riding
                CamLog("CITY", $"{{\"slug\":\"{slug}\",\"points\":{route.Count},\"to\":\"{Esc(game.city.City.repos[door.repoIndex].id)}\"}}");
                if (route.Count > 5)
                {
                    yield return CamRide(player, $"{entry.name}, cruise", route, false);
                    route.Reverse();
                    yield return CamRide(player, $"{entry.name}, boost", route, true);
                }
                yield return game.ShiftFromRepo(null, repo);
                yield return new WaitForSecondsRealtime(0.5f);
            }
            CamLog("DONE", "{}");
            benchRunning = false;
        }

        IEnumerator CamRide(PlayerController player, string name, List<Vector3> route, bool boost)
        {
            var r = new CameraRide.Result { name = name };
            yield return CameraRide.Ride(player, route, boost, r);
            CamLog("RIDE", r.Json());
            yield return new WaitForSecondsRealtime(0.3f);
        }

        static void CamLog(string kind, string json) => Debug.Log($"REPO_CITY_CAM {kind} {json}");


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
            // A phone's settings (TouchControls): the quality level, its render scale and shadows, the blur, the controls.
            var urp = QualitySettings.renderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Tour("DEVICE", $"{{\"phone\":{B(TouchControls.Phone)},\"quality\":\"{QualitySettings.names[QualitySettings.GetQualityLevel()]}\"," +
                           $"\"renderScale\":{F(urp != null ? urp.renderScale : 1f)},\"shadows\":{F(urp != null ? urp.shadowDistance : -1f)}," +
                           $"\"blurOff\":{B(FocusBlur.Off)},\"touchControls\":{B(TouchControls.Shown)}}}");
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
