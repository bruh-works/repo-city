using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The opening film's last shot, filmed in the game (Nov 26), so the film ends on the very picture play begins on.
    /// It's the shot the game itself draws under the film (World/OpeningArrival.cs), recorded for the film's file.
    /// The watcher command "trailer opening" starts a new game's city, puts it in its arrival pose
    /// (RepoCityGame.PoseArrival) and records, through FrameTap at 1920x1080 and 60 a second with no HUD:
    ///
    ///   arrival.mp4        the camera comes down out of the sky over Repo City and settles behind Repo Man's shoulders
    ///                      while he compiles from the head down; its last 0.9 s is the walking camera itself, so its
    ///                      last frame is the first frame of play. RepoCityGame.ArrivalStandSeconds is this shot's length:
    ///                      how long the two of them have been standing when the film ends.
    ///   arrival_hold.mp4   three more seconds of that first picture (spare frames for the edit).
    ///   arrival_last.png   the last frame, uncompressed, to check the game against.
    ///   contribution_man.mp4   Contribution Man's head and shoulders on black, for the film's monitor.
    ///
    /// They go to the planning folder's cinematic/opening/shots/engine, with arrival.json (the camera's last pose).
    /// Editor only. Results in Library/RepoCityCommands/trailer.txt.
    /// </summary>
    static partial class RepoCitySmokeTest
    {
        public const string OpeningDir = @"C:\Users\Blaze\Documents\Projects\Game Off 2026\cinematic\opening\shots\engine";
        static Action openingFrame;                     // each frame before it renders, while a shot of the film is being made

        static IEnumerator OpeningShot(RepoCityGame game, PlayerController player)
        {
            var tap = FrameTap.Instance;
            var runs = game.Runs;
            Directory.CreateDirectory(OpeningDir);
            runs.UseSaveScope("repo-city-opening", fresh: true); // a new player's city
            yield return 1.5f;
            hudOff = true;                                       // no HUD, no menu, from here on (EnforceHud)
            tap.BeforeRender = () => { EnforceHud(); openingFrame?.Invoke(); };
            tap.AfterFrame = null;
            tap.AsShown = true;                                  // the screen's own colors: the film must match play

            // Play begins: the camera behind him, where it will be on the first frame. That pose is the shot's last.
            game.PoseArrival();
            game.StartGame(instant: true);
            yield return 0.5f;
            var cam = Camera.main;
            var rig = player.cameraRig;
            Check(game.Started && cam != null && rig != null && rig.enabled, "a new game begins, the walking camera behind Repo Man");
            if (cam == null || rig == null) yield break;
            var endPos = cam.transform.position;
            var endRot = cam.transform.rotation;
            float fov = cam.fieldOfView, near = cam.nearClipPlane, far = cam.farClipPlane;
            float total = RepoCityGame.ArrivalStandSeconds, fly = OpeningArrival.Fly;

            // Contribution Man stays on his spot (his rounds wait four seconds from the start of play: keep it the start).
            var startedAt = typeof(RepoCityGame).GetField("startedAt", BindingFlags.NonPublic | BindingFlags.Instance);
            // The shot itself is OpeningArrival's, the one the game draws under the film: the camera's way down and his
            // compiling. Where it ends must be where the walking camera stood just now.
            var shot = new OpeningArrival(cam, rig, player.transform, player.character);
            Check(Vector3.Distance(shot.EndPosition, endPos) < 0.002f, $"the shot ends where the walking camera stands ({Vector3.Distance(shot.EndPosition, endPos) * 1000f:0.0} mm off)");
            int blocked = 0;
            float worst = 0f;
            for (int i = 0; i <= 300; i++)
            {
                float left = OpeningArrival.LeftAt(fly * i / 300f);
                if (left < 0.004f) break; // the last half meter: beside him, where the walking camera stands anyway
                if (Physics.CheckSphere(shot.PathAt(left), 1.2f, ~0, QueryTriggerInteraction.Ignore)) { blocked++; worst = Mathf.Max(worst, left); }
            }
            Check(blocked == 0, blocked == 0 ? "the camera's way down is clear of every tower" : $"the camera's way down passes through something at {blocked} of 300 points (the first with {worst:0.000} of the way left)");

            float compileFrom = OpeningArrival.CompileFrom, compileTo = OpeningArrival.CompileTo;
            rig.enabled = false;
            player.Frozen = true;
            game.PoseArrival();
            int frame0 = Time.frameCount + 1;
            openingFrame = () =>
            {
                float t = (Time.frameCount - frame0) / 60f;
                startedAt?.SetValue(game, Time.time);
                shot.Apply(t);
                // its last 0.9 s: the walking camera itself, as in play
                if (t >= fly && !rig.enabled) { shot.End(); rig.enabled = true; rig.SnapBehind(); }
            };
            tap.Begin(Path.Combine(OpeningDir, "arrival.mp4"), 1920, 1080);
            while (tap.Recording && tap.Frames < Mathf.RoundToInt(total * 60f) - 2) yield return 0f;
            ScreenCapture.CaptureScreenshot(Path.Combine(OpeningDir, "arrival_last.png")); // the end of the next frame
            while (tap.Recording && tap.Frames < Mathf.RoundToInt(total * 60f)) yield return 0f;
            int frames = tap.Frames;
            tap.End();
            float off = Vector3.Distance(cam.transform.position, endPos), turned = Quaternion.Angle(cam.transform.rotation, endRot);
            Check(frames == Mathf.RoundToInt(total * 60f) && tap.Error.Length == 0 && off < 0.001f && turned < 0.01f && rig.enabled,
                  $"arrival.mp4: {frames} frames ({frames / 60f:0.00} s), ending on the walking camera's own picture " +
                  $"({off * 1000f:0.0} mm and {turned:0.000} degrees from where play begins){(tap.Error.Length > 0 ? "; ffmpeg: " + tap.Error : "")}");

            // Three more seconds of the first picture.
            tap.Begin(Path.Combine(OpeningDir, "arrival_hold.mp4"), 1920, 1080);
            while (tap.Recording && tap.Frames < 180) yield return 0f;
            tap.End();
            Check(tap.Error.Length == 0, "arrival_hold.mp4: three more seconds of the first picture");
            openingFrame = null;

            File.WriteAllText(Path.Combine(OpeningDir, "arrival.json"),
                "{\n" +
                $"  \"frames\": {frames}, \"fps\": 60, \"standSeconds\": {F(total)}, \"holdSeconds\": {F(OpeningArrival.Hold)},\n" +
                $"  \"compileFrom\": {F(compileFrom)}, \"compileTo\": {F(compileTo)},\n" +
                $"  \"camera\": {{ \"position\": [{F(endPos.x)}, {F(endPos.y)}, {F(endPos.z)}], \"euler\": [{F(endRot.eulerAngles.x)}, {F(endRot.eulerAngles.y)}, {F(endRot.eulerAngles.z)}], " +
                $"\"fov\": {F(fov)}, \"near\": {F(near)}, \"distance\": {F(rig.CurrentDistance)} }},\n" +
                $"  \"repoMan\": [{F(player.transform.position.x)}, {F(player.transform.position.y)}, {F(player.transform.position.z)}],\n" +
                $"  \"contributionMan\": [{F(game.ContributionMan.position.x)}, {F(game.ContributionMan.position.y)}, {F(game.ContributionMan.position.z)}]\n" +
                "}\n");

            // Contribution Man's head and shoulders on black (the film's monitor shows him).
            var him = game.ContributionMan;
            if (him != null)
            {
                rig.enabled = false;
                var flags = cam.clearFlags;
                var back = cam.backgroundColor;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.farClipPlane = 3f;
                cam.fieldOfView = 30f;
                if (player.character != null) player.character.SetShown(false);
                var eye = him.position + Vector3.up * 1.6f + him.forward * 2.1f;
                openingFrame = () =>
                {
                    startedAt?.SetValue(game, Time.time);
                    cam.transform.position = eye;
                    cam.transform.LookAt(him.position + Vector3.up * 1.55f);
                };
                yield return 0.3f;
                tap.Begin(Path.Combine(OpeningDir, "contribution_man.mp4"), 1920, 1080);
                while (tap.Recording && tap.Frames < 360) yield return 0f;
                tap.End();
                Check(tap.Error.Length == 0, "contribution_man.mp4: six seconds of his head and shoulders on black");
                openingFrame = null;
                cam.clearFlags = flags;
                cam.backgroundColor = back;
                cam.farClipPlane = far;
                cam.fieldOfView = fov;
                if (player.character != null) player.character.SetShown(true);
                rig.enabled = true;
                rig.SnapBehind();
            }
            player.Frozen = false;
            hudOff = false;
            ShowHud();
            tap.BeforeRender = EnforceHud;
        }

        /// <summary>
        /// "trailer opening-check": New Game as the title's button starts it, the film watched to its end (its sound
        /// off: an editor in the background can hold a film with sound), and the film turning into play checked: the
        /// music's cue at the arrival, the game drawing the last shot from there (the video off the screen, the film's
        /// green thinning over the game's picture, the camera on its way down), play beginning on that same picture,
        /// the same loop still playing on the same source at the same level, PlayBegan, and the camera where the shot
        /// left it. The second before the film ends and the two after are recorded to check_handoff.mp4 (HUD and all,
        /// as the player sees it) with the frames where play began and the film was gone in check_handoff.json, to
        /// look at and to measure. Then Continue: back at the title with progress on the save, starting again goes
        /// straight to the plaza from black, with no film (the film is for a new game).
        ///
        /// An editor running in the background doesn't run a VideoPlayer's clock at all: the film sits on its first
        /// frame (the smoke test's film.png has always shown that frame). So if the film hasn't moved after a second
        /// and a half, this check moves it: it jumps to 40 s and steps it a frame at a time, thirty a second by the
        /// real clock, which is the film at its own speed as far as OpeningFilm can tell (it only reads the player's
        /// time). In a browser the film plays itself (PerfProbe's film test logs its time there).
        /// </summary>
        static IEnumerator OpeningCheck(RepoCityGame game, PlayerController player)
        {
            var tap = FrameTap.Instance;
            Directory.CreateDirectory(OpeningDir);
            Time.captureFramerate = 0; // real time: the film at its own speed
            tap.BeforeRender = null;
            tap.AfterFrame = null;
            tap.AsShown = true;
            hudOff = false;
            game.Runs.UseSaveScope("repo-city-opening", fresh: true);
            float Real() => Time.realtimeSinceStartup;
            float t0 = Real();
            while (Real() - t0 < 1.5f) yield return 0f;

            var sourcesField = typeof(GameMusic).GetField("sources", BindingFlags.NonPublic | BindingFlags.Instance);
            var currentField = typeof(GameMusic).GetField("current", BindingFlags.NonPublic | BindingFlags.Instance);
            AudioSource Source() => ((AudioSource[])sourcesField.GetValue(game.Music))[(int)currentField.GetValue(game.Music)];
            bool wasOn = GameMusic.On;
            GameMusic.On = true;
            int began = 0;
            Action onBegan = () => began++;
            game.PlayBegan += onBegan;
            OpeningFilm.Silent = true;
            game.StartGame();

            t0 = Real();
            while ((OpeningFilm.Current == null || !OpeningFilm.Current.Started) && Real() - t0 < 20f) yield return 0f;
            var film = OpeningFilm.Current;
            Check(film != null && film.Started && OpeningFilm.Active, $"New Game plays the film ({(film != null ? film.PlayerState : "no film")})");
            if (film == null || !film.Started) { game.PlayBegan -= onBegan; OpeningFilm.Silent = false; yield break; }

            // Does it play by itself here? If not (an editor in the background), step it by the real clock from 40 s.
            t0 = Real();
            while (Real() - t0 < 1.5f) yield return 0f;
            var vp = film.GetComponent<UnityEngine.Video.VideoPlayer>();
            bool stepped = film.FilmTime < 0.5;
            string before = film.PlayerState;
            float stepClock = Real(), owed = 0f;
            void Drive()
            {
                if (!stepped || vp == null || game.Started || !OpeningFilm.Active) return;
                owed += Real() - stepClock;
                stepClock = Real();
                for (int n = 0; owed >= 1f / 30f && n < 4; n++) { vp.StepForward(); owed -= 1f / 30f; }
                owed = Mathf.Min(owed, 0.2f);
            }
            if (stepped)
            {
                vp.Pause();
                vp.time = 40.0;
                t0 = Real();
                while (film.FilmTime < 39.5 && Real() - t0 < 10f) yield return 0f;
                stepClock = Real();
            }
            Check(true, $"INFO the film {(stepped ? $"doesn't play itself in this editor ({before}): stepped from {film.FilmTime:0.0} s by the real clock" : "plays by itself here")}");

            // Before the arrival: no music, the picture fitted in the window.
            t0 = Real();
            while (film.FilmTime < 42.0 && Real() - t0 < 60f) { Drive(); yield return 0f; }
            float arrival = (float)film.ArrivalAt;
            Check(game.Music.Playing == "" && !OpeningFilm.MusicOn && !film.Live && !game.ArrivingNow && Mathf.Abs(arrival - 48.7f) < 0.1f && film.SubtitleCount == 9,
                  $"at {film.FilmTime:0.0} s: no music (\"{game.Music.Playing}\"), the video on screen, {film.SubtitleCount} subtitle cues, the arrival due at {arrival:0.00} s");

            // The arrival: the hub loop from its start, up to the level of play in a third of a second.
            while (OpeningFilm.Active && film != null && film.FilmTime < arrival + 0.8 && Real() - t0 < 90f) { Drive(); yield return 0f; }
            var source = Source();
            float level = source.volume, played = source.time;
            var camNow = Camera.main;
            float high = camNow != null ? camNow.transform.position.y : 0f;
            Check(OpeningFilm.MusicOn && game.Music.Playing == "hub" && source.isPlaying &&
                  Mathf.Abs(level - GameMusic.Volume * GameMusic.Duck) < 0.02f && played > 0.3f && played < 2.5f && !game.Started,
                  $"0.8 s after the arrival ({film.FilmTime:0.00} s): the hub loop plays ({game.Music.Playing}, {played:0.00} s into it, level {level:0.00} of {GameMusic.Volume:0.00}), play not begun yet");
            Check(film.Live && game.ArrivingNow && Mathf.Abs(game.ArrivingSeconds - (float)(film.FilmTime - arrival)) < 0.1f && film.FlashShown < 0.05f &&
                  high > 60f && game.HudFade < 0.01f,
                  $"the game is drawing the last shot ({game.ArrivingSeconds:0.00} s into it by the film's clock): the video is off the screen, the film's green has thinned " +
                  $"to {film.FlashShown:0.00}, the camera is {high:0} m up on its way down, no black over it");

            // The last second of the film and the first two of play, recorded as the player sees them.
            while (OpeningFilm.Active && film.FilmTime < OpeningFilm.FilmSeconds - 1.0 && Real() - t0 < 90f) { Drive(); yield return 0f; }
            tap.Begin(Path.Combine(OpeningDir, "check_handoff.mp4"), 1920, 1080);
            int startedFrame = -1, goneFrame = -1;
            float startedAtReal = 0f, levelAtStart = 0f, playedAtStart = 0f;
            AudioSource sourceAtStart = null;
            while (Real() - t0 < 100f && (goneFrame < 0 || tap.Frames < goneFrame + 120))
            {
                if (startedFrame < 0 && game.Started)
                {
                    startedFrame = tap.Frames; startedAtReal = Real();
                    sourceAtStart = Source(); levelAtStart = sourceAtStart.volume; playedAtStart = sourceAtStart.time;
                }
                if (goneFrame < 0 && startedFrame >= 0 && !OpeningFilm.Active) goneFrame = tap.Frames;
                Drive();
                yield return 0f;
            }
            int frames = tap.Frames;
            tap.End();
            var cam = Camera.main;
            var after = Source();
            float gap = Real() - startedAtReal, advanced = after.time - playedAtStart;
            Check(OpeningFilm.LastOutcome == "watched" && game.Started && began == 1 && !player.Frozen && startedFrame > 0 && goneFrame >= startedFrame &&
                  goneFrame - startedFrame <= 3 && !game.ArrivingNow,
                  $"the film is watched to its end ({OpeningFilm.LastOutcome}) and play begins on the picture the game was drawing (frame {startedFrame} of the " +
                  $"recording; the film is gone {goneFrame - startedFrame} frame(s) later), PlayBegan raised {began} time(s), Repo Man free to move");
            Check(ReferenceEquals(after, source) && ReferenceEquals(sourceAtStart, source) && after.isPlaying && game.Music.Playing == "hub" &&
                  Mathf.Abs(levelAtStart - level) < 0.02f && advanced > gap * 0.8f - 0.1f && advanced < gap * 1.2f + 0.1f && playedAtStart > played,
                  $"the music carries on: the same source and loop, level {level:0.00} under the film, {levelAtStart:0.00} as play begins, {after.volume:0.00} now " +
                  $"(Duck {GameMusic.Duck:0.00}); {playedAtStart:0.00} s into the loop as play begins and {after.time:0.00} s {gap:0.0} s later, never restarted");
            Check(cam != null && Vector3.Distance(cam.transform.position, new Vector3(0f, 2.8235f, -36.8798f)) < 0.01f &&
                  Quaternion.Angle(cam.transform.rotation, Quaternion.Euler(12f, 0f, 0f)) < 0.05f,
                  $"the camera is where the film's last shot left it ({(cam != null ? cam.transform.position.ToString("0.000") : "none")}, {(cam != null ? cam.transform.eulerAngles.ToString("0.0") : "")})");
            Check(tap.Error.Length == 0, $"check_handoff.mp4: {frames} frames{(tap.Error.Length > 0 ? "; ffmpeg: " + tap.Error : "")}");
            File.WriteAllText(Path.Combine(OpeningDir, "check_handoff.json"),
                $"{{ \"frames\": {frames}, \"playBegins\": {startedFrame}, \"filmGone\": {goneFrame}, \"arrivalAt\": {F(arrival)}, " +
                $"\"musicLevelUnderFilm\": {F(level)}, \"musicLevelAsPlayBegins\": {F(levelAtStart)}, \"loopSecondsAsPlayBegins\": {F(playedAtStart)} }}\n");

            // Continue: the same save, now with a run on it, from the title. No film; the plaza comes up from black.
            var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            game.SetPaused(true);
            menu.onBackToTitle();
            t0 = Real();
            while (Real() - t0 < 0.8f) yield return 0f;
            game.Runs.Store.Data.nextRunId = 2;
            bool offered = !game.Started && game.HasProgress;
            began = 0;
            bool filmSeen = false;
            game.StartGame();
            t0 = Real();
            while (Real() - t0 < 6f && (!game.Started || player.Frozen || game.Busy || game.HudFade > 0.01f))
            {
                filmSeen |= OpeningFilm.Active || OpeningFilm.Current != null;
                yield return 0f;
            }
            float took = Real() - t0;
            t0 = Real();
            while (Real() - t0 < 0.3f) { filmSeen |= OpeningFilm.Active; yield return 0f; }
            Check(offered && !filmSeen && game.Started && !player.Frozen && !game.Busy && game.HudFade < 0.01f && began == 1 && took < 3f &&
                  OpeningFilm.LastOutcome == "watched",
                  $"Continue (a save with progress, from the title) goes straight to the plaza: no film, play in {took:0.0} s from black, PlayBegan raised {began} time(s)");
            game.Runs.Store.Data.nextRunId = 1;
            game.PlayBegan -= onBegan;
            OpeningFilm.Silent = false;
            GameMusic.On = wasOn;
        }

        static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
