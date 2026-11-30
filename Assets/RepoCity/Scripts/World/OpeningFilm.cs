using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

namespace RepoCity
{
    /// <summary>
    /// The opening film on New Game (the planning folder's cinematic/opening; its build sheet's Delivery section):
    /// 1080p H.264, played by a VideoPlayer in URL mode from StreamingAssets/Video (WebGL can only play a URL), its
    /// sound straight to the speakers, and its subtitles (the .srt next to it; they aren't burned in) drawn under the
    /// picture. Any key, click or button skips it; a hint in the corner says so after a moment. If the film can't load
    /// in a few seconds, the game just starts. The film is AI-generated on Higgsfield except the Hum, the motion-
    /// graphics shots and its last shot, and the credits say so (the build sheet's AI disclosure).
    ///
    /// The film turns into the game (v2, Nov 26). Its last shot, RepoCityGame.ArrivalStandSeconds long, is the game's
    /// own picture: down out of the sky over Repo City to the walking camera's own place behind Repo Man, so its last
    /// frame is the first picture of play (OpeningArrival; Editor/RepoCityOpeningShot.cs filmed it for the file).
    /// - Picture: that shot opens on a frame that is all green. From there the film stops showing its video and the
    ///   game draws the shot itself under the film's sound, on the film's clock (the arrival call, each frame), with
    ///   the film's green thinning away over it and COMPILING... drawn while he compiles. When the film ends, play
    ///   begins (the arrive call): the camera is already there, so only the HUD comes up. No black, no dissolve, the
    ///   whole window whatever its shape, and the game's own colors: a video frame can't match those (Unity's player
    ///   darkens a film's shadows, and a browser's turns anything under about 12 of 255 black; measured Nov 26).
    /// - Music: the film's own sound has no music over that shot. The game starts its hub loop there (MusicOn; see
    ///   GameMusic) at the level of play, and it's the same loop still playing when play begins: nothing fades out or in.
    /// Skipped before that shot, or if it can't load, the film fades to black and the game comes up from black, as
    /// before; skipped during it, play begins at once. Played with no arrival call (tests, the benchmark), the video
    /// shows its own last shot; with only the arrive call, it holds its last frame and dissolves into the game.
    ///
    /// On a phone (Nov 30, the user's phone test: the film was silent until a tap, and that tap skipped it). A browser
    /// starts a muted film by itself, but one with sound only on a tap of its own. So a phone's picture plays muted and
    /// the film's sound (the same soundtrack, as a clip: <see cref="SoundPath"/>) plays through the game's own audio,
    /// which the player's first tap has already let in, kept in step with the picture. A tap on the picture never skips
    /// (nor the click a browser makes of it); a SKIP button in the corner does (<see cref="TouchSkip"/>), instead of the
    /// hint. If the browser still holds the sound or the film, a line at the top says "Tap for sound" or "Tap to play".
    /// </summary>
    public class OpeningFilm : MonoBehaviour
    {
        public const string FilmPath = "Video/opening_shift_v2.mp4", SubtitlePath = "Video/opening_shift_v2.srt";
        /// <summary>The film's soundtrack as a clip in Resources (taken from the film, as long as it): a phone's sound.</summary>
        public const string SoundPath = "Film/opening_shift_v2_sound";
        const float PrepareSeconds = 8f, FadeSeconds = 0.6f, DissolveSeconds = 0.45f, FlashSeconds = 0.45f;
        static readonly Color Green = new Color32(0x39, 0xd3, 0x53, 0xff); // the film's own flash, and COMPILING...
        /// <summary>The film's length as cut (cinematic/opening/src/assemble_v2.py prints it): 20 shots, the last of
        /// them RepoCityGame.ArrivalStandSeconds long, so it arrives in Repo City at 48.7 s.</summary>
        public const double FilmSeconds = 55.2;

        /// <summary>The film is up (the music stays quiet until its last shot).</summary>
        public static bool Active { get; private set; }
        /// <summary>The film has reached Repo City: the hub loop plays under its last shot and on into play.</summary>
        public static bool MusicOn { get; private set; }
        /// <summary>For tests: the film's time when its last shot begins (the music's cue), once it's known.</summary>
        public double ArrivalAt { get; private set; } = double.MaxValue;
        /// <summary>For tests: the picture stands as tall as the window (the last shot, when the video shows it).</summary>
        public bool FillsHeight => fit != null && fit.aspectMode == AspectRatioFitter.AspectMode.HeightControlsWidth;
        /// <summary>For tests: the game is drawing the last shot itself (the video is off the screen).</summary>
        public bool Live { get; private set; }
        /// <summary>For tests: how far the film's green has thinned over the game's picture (1 all green, 0 gone).</summary>
        public float FlashShown => flash != null && flash.enabled ? flash.color.a : 0f;
        /// <summary>For tests: the film playing now, if any, and how the last one ended.</summary>
        public static OpeningFilm Current { get; private set; }
        public static string LastOutcome { get; private set; } = "";
        /// <summary>What happened: played to the end, skipped, or couldn't load.</summary>
        public string Outcome { get; private set; } = "";
        public double FilmTime => player != null ? player.time : 0;
        public bool Started { get; private set; }
        public string SubtitleShown => subtitle != null ? subtitle.text : "";
        /// <summary>For tests: the video player's own state (frame, playing).</summary>
        public string PlayerState => player == null ? "no player" : $"frame {player.frame} of {player.frameCount}, {(player.isPlaying ? "playing" : "not playing")}, prepared {player.isPrepared}";
        public int SubtitleCount => cues.Count;
        /// <summary>For tests in an editor in the background: no sound (it can hold the player back there).</summary>
        public static bool Silent;
        /// <summary>For tests: skip it, as any key would.</summary>
        public void Skip() => skipRequested = true;
        /// <summary>For tests: a phone's film, its picture muted and its sound through the game's own audio, and how that
        /// keeps in step: playing, its time less the picture's, the seeks that put it back, the widest drift in between.</summary>
        public bool OwnSound => sound != null;
        public bool VideoMuted => player != null && player.audioOutputMode == VideoAudioOutputMode.None;
        public bool SoundPlaying => sound != null && sound.isPlaying;
        public double SoundOffset => sound != null && player != null ? sound.time - player.time : 0;
        public int SoundFixes { get; private set; }
        public float SoundDriftMax { get; private set; }
        /// <summary>For tests: a phone's SKIP button, and the line at the top ("Tap for sound", "Tap to play").</summary>
        public TouchSkip SkipButton => skipButton;
        public string CueShown => cue != null && cue.enabled ? cue.text : "";

        struct Cue { public double from, to; public string text; }
        readonly List<Cue> cues = new List<Cue>();
        VideoPlayer player;
        RenderTexture texture;
        CanvasGroup group;
        Text subtitle, hint, compiling, cue;
        Image backdrop, flash;
        RawImage picture;
        AspectRatioFitter fit;
        bool skipRequested, ended;
        TouchSkip skipButton;
        AudioSource sound; // (a phone's film sound)
        AudioClip soundClip;
        double lastTime;
        float stillFor, quietFor, fixedAt = -10f;

        /// <summary>
        /// Plays the film over everything, then removes itself. Yields until it's over.
        /// <paramref name="arrival"/>: from the green flash that opens the last shot the film takes its video off the
        /// screen and calls this every frame with the seconds into that shot; the game draws the shot (OpeningArrival).
        /// <paramref name="arrive"/>: called when the film ends (or is skipped during that shot); the game begins play.
        /// Without arrival, a film watched to its end holds its last frame, calls arrive, and dissolves into the game;
        /// without either, it fades to black.
        /// </summary>
        public static IEnumerator Play(System.Action arrive = null, System.Action<float> arrival = null)
        {
            var go = new GameObject("Opening film");
            var film = go.AddComponent<OpeningFilm>();
            Current = film;
            Active = true;
            MusicOn = false;
            yield return film.Run(arrive, arrival);
            LastOutcome = film.Outcome;
            Active = false;
            MusicOn = false;
            Current = null;
            Destroy(go);
        }

        IEnumerator Run(System.Action arrive, System.Action<float> arrival)
        {
            Build();
            bool phone = TouchControls.Phone;
            if (phone) PrepareSound();
            yield return LoadSubtitles();
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.waitForFirstFrame = true;
            player.source = VideoSource.Url;
            player.url = StreamingUrl(FilmPath);
            player.audioOutputMode = Silent || sound != null ? VideoAudioOutputMode.None : VideoAudioOutputMode.Direct; // (a phone's: muted)
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime; // not the audio clock, which a hidden tab or editor can hold
            player.renderMode = VideoRenderMode.RenderTexture;
            texture = new RenderTexture(1920, 1080, 0) { name = "Opening film" };
            player.targetTexture = texture;
            picture.texture = texture;
            player.loopPointReached += _ => ended = true;
            player.errorReceived += (_, message) => { Debug.LogWarning($"Repo City: the opening film didn't play ({message})"); ended = true; Outcome = "failed"; };
            player.Prepare();
            float t0 = GameClock.UnscaledTime;
            while (!player.isPrepared && !ended && GameClock.UnscaledTime - t0 < PrepareSeconds) yield return null;
            if (!player.isPrepared)
            {
                if (Outcome == "") Outcome = "failed";
                Debug.LogWarning("Repo City: the opening film didn't load in time; starting the game.");
                yield return Close();
                yield break;
            }
            if (player.width > 0 && player.height > 0) fit.aspectRatio = player.width / (float)player.height;
            // A phone's sound is decoded while the film loads: a moment more if it isn't ready (without it the film plays
            // on, and the sound comes in in step once it's ready).
            float s0 = GameClock.UnscaledTime;
            while (soundClip != null && soundClip.loadState == AudioDataLoadState.Loading && GameClock.UnscaledTime - s0 < 3f) yield return null;
            player.Play();
            Started = true;
            t0 = GameClock.UnscaledTime;
            while (!ended)
            {
                float since = GameClock.UnscaledTime - t0;
                // A browser that won't start it (a phone's, a film with sound not started by a tap): after 4 s still on its
                // first frame, the game comes up from black, as when it can't load. A phone's browser that holds the film
                // for a tap ("Tap to play" says so) gets 15 s.
                bool held = phone && WebSound.FilmHeld;
                if (since > (held ? 15f : 4f) && player.time <= 0.01 && Outcome == "")
                {
                    Outcome = "stalled";
                    Debug.LogWarning("Repo City: the opening film didn't start playing; starting the game.");
                    yield return Close();
                    yield break;
                }
                if (since > 1f) ShowSkip();
                if (since > 0.5f && (skipRequested || SkipPressed())) { Outcome = "skipped"; break; }
                if (player.length > 0 && player.time >= player.length - 0.05) break;
                // Its last shot begins that shot's length before its end (a player that can't say how long its
                // film is, as a browser's sometimes can't at first, gets the length the film was cut to).
                if (ArrivalAt == double.MaxValue && (player.length > 0 || since > 1f))
                    ArrivalAt = (player.length > 0 ? player.length : FilmSeconds) - RepoCityGame.ArrivalStandSeconds;
                if (!MusicOn && player.time >= ArrivalAt) Arrived(arrival != null);
                if (Live) DrawnLive((float)(player.time - ArrivalAt), arrival);
                ShowSubtitle(player.time);
                KeepSoundInStep();
                if (phone) ShowCue(held);
                yield return null;
            }
            bool watched = Outcome == "";
            if (watched) Outcome = "watched";
            if (Live && arrive != null)
            {
                // The game has been drawing the last shot itself: play begins, and the film is simply gone.
                arrive();
                group.alpha = 0f;
                player.Stop();
                if (texture != null) { texture.Release(); Destroy(texture); }
            }
            else if (watched && arrive != null) yield return Dissolve(arrive);
            else yield return Close();
        }

        // The last shot begins, on a frame that is all green, and the hub loop starts under it (GameMusic).
        // Drawn by the game: the video and the black behind it come off the screen, and the film's own green stays up
        // to thin away over the game's picture. Shown by the video (no arrival call): the picture stands as tall as the
        // window from here (on a window narrower than the film its sides run off the edges), as the game's camera does.
        void Arrived(bool drawnByTheGame)
        {
            MusicOn = true;
            if (drawnByTheGame)
            {
                Live = true;
                backdrop.enabled = false;
                picture.enabled = false;
                flash.color = Green;
                flash.enabled = true;
                return;
            }
            Stretch(picture.rectTransform); // the window's full height again (a narrow window had it letterboxed)
            fit.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        }

        // A frame of the last shot, drawn by the game: the game is told how far in the film is, the green thins over
        // 0.45 s (as it does in the film's own frames), and COMPILING... shows while he compiles.
        void DrawnLive(float seconds, System.Action<float> arrival)
        {
            arrival(Mathf.Clamp(seconds, 0f, RepoCityGame.ArrivalStandSeconds));
            flash.color = new Color(Green.r, Green.g, Green.b, Mathf.Clamp01(1f - seconds / FlashSeconds));
            float shown = Mathf.Clamp01((seconds - OpeningArrival.CompileFrom - 0.1f) / 0.3f) *
                          Mathf.Clamp01((OpeningArrival.CompileTo - 0.1f - seconds) / 0.35f);
            compiling.color = new Color(Green.r, Green.g, Green.b, shown);
        }

        // Watched to its end: its last frame stays up while the game takes that frame's pose and begins play under
        // it, then the film (its black with it) thins away over the same picture.
        IEnumerator Dissolve(System.Action arrive)
        {
            if (!MusicOn) Arrived(false);
            player.Pause();
            subtitle.text = "";
            hint.enabled = false;
            arrive();
            yield return null; // the game has drawn its first picture under the film's last
            yield return null;
            for (float t = 0f; t < DissolveSeconds; t += GameClock.UnscaledDelta)
            {
                float k = t / DissolveSeconds;
                group.alpha = 1f - k * k * (3f - 2f * k);
                yield return null;
            }
            group.alpha = 0f;
            player.Stop();
            if (texture != null) { texture.Release(); Destroy(texture); }
        }

        IEnumerator Close()
        {
            for (float t = 0f; t < FadeSeconds; t += GameClock.UnscaledDelta)
            {
                group.alpha = 1f - t / FadeSeconds;
                if (player != null) player.SetDirectAudioVolume(0, 1f - t / FadeSeconds);
                if (sound != null) sound.volume = 1f - t / FadeSeconds;
                yield return null;
            }
            if (player != null) player.Stop();
            if (sound != null) sound.Stop();
            if (texture != null) { texture.Release(); Destroy(texture); }
        }

        // After a moment: the hint (a key, or the pad's button), or on a phone its SKIP button instead.
        void ShowSkip()
        {
            if (TouchControls.Phone) skipButton.Show(true);
            else if (!hint.enabled) hint.enabled = true;
        }

        // A phone's film sound: the soundtrack as a clip, decoded while the film loads, played by the game's own audio.
        // Without the clip the film keeps its own sound.
        void PrepareSound()
        {
            soundClip = Resources.Load<AudioClip>(SoundPath);
            if (soundClip == null) { Debug.LogWarning("Repo City: the opening film's sound clip is missing; the film plays its own."); return; }
            if (soundClip.loadState == AudioDataLoadState.Unloaded) soundClip.LoadAudioData();
            sound = gameObject.AddComponent<AudioSource>();
            sound.clip = soundClip;
            sound.playOnAwake = false;
            sound.loop = false;
            sound.spatialBlend = 0f;
            sound.priority = 0;
            sound.mute = Silent;
        }

        // The sound follows the picture: it starts when the picture moves, stops while the picture waits (the browser
        // still fetching the film) and starts again where the picture is, and when the two drift more than a tenth of a
        // second apart it's put back where the picture is (at most once a second). While the browser holds the sound
        // it isn't started (a browser's Unity queues every start till then): it starts, in step, once the sound runs.
        void KeepSoundInStep()
        {
            if (sound == null || soundClip.loadState != AudioDataLoadState.Loaded) return;
            double t = player.time;
            bool moving = t > lastTime + 0.0005;
            stillFor = moving ? 0f : stillFor + GameClock.UnscaledDelta;
            lastTime = t;
            float now = GameClock.UnscaledTime;
            if (t >= soundClip.length - 0.1) return; // (its last moment: the sound runs out by itself)
            if (!sound.isPlaying)
            {
                if (moving && WebSound.Running) { sound.Play(); sound.time = (float)t; fixedAt = now; }
                return;
            }
            if (stillFor > 0.25f) { sound.Stop(); return; }
            if (!WebSound.Running || now - fixedAt < 1f) return;
            float drift = Mathf.Abs(sound.time - (float)t);
            if (drift > 0.1f) { sound.time = (float)t; fixedAt = now; SoundFixes++; }
            else SoundDriftMax = Mathf.Max(SoundDriftMax, drift);
        }

        // A phone whose browser still holds the film or its sound (rare: after the first tap a muted film and the game's
        // sound both start by themselves) says at the top what a tap does. A tap there never skips.
        void ShowCue(bool held)
        {
            quietFor = sound != null && !WebSound.Running ? quietFor + GameClock.UnscaledDelta : 0f;
            string text = held ? "Tap to play" : quietFor > 0.4f ? "Tap for sound" : "";
            if (cue.text != text) cue.text = text;
            cue.enabled = text.Length > 0;
        }

        // Any key, a click, or the pad's A, B or Start. On a phone neither a tap nor the click a browser makes of one (a
        // tap may only be asking for sound): its SKIP button skips there.
        static bool SkipPressed()
        {
            var kb = Keyboard.current;
            var mouse = TouchControls.Phone ? null : Mouse.current;
            var pad = Gamepad.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame) ||
                   (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) ||
                   (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
        }

        // A file in StreamingAssets as a URL: on the web it already is one; elsewhere it's a path on disk.
        static string StreamingUrl(string file)
        {
            string path = Application.streamingAssetsPath + "/" + file;
            return path.Contains("://") ? path : "file://" + path;
        }

        IEnumerator LoadSubtitles()
        {
            using var request = UnityWebRequest.Get(StreamingUrl(SubtitlePath));
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) { Debug.LogWarning($"Repo City: no subtitles for the opening film ({request.error})"); yield break; }
            cues.AddRange(ParseSrt(request.downloadHandler.text));
        }

        /// <summary>SubRip: blocks of an index, "00:00:00,460 --> 00:00:05,550", and the text's lines.</summary>
        static List<Cue> ParseSrt(string srt)
        {
            var list = new List<Cue>();
            var blocks = srt.Replace("\r", "").Split(new[] { "\n\n" }, System.StringSplitOptions.RemoveEmptyEntries);
            foreach (var block in blocks)
            {
                var lines = block.Trim('\n').Split('\n');
                int arrow = System.Array.FindIndex(lines, l => l.Contains("-->"));
                if (arrow < 0) continue;
                var span = lines[arrow].Split(new[] { "-->" }, System.StringSplitOptions.None);
                if (span.Length != 2 || !Seconds(span[0], out double from) || !Seconds(span[1], out double to)) continue;
                list.Add(new Cue { from = from, to = to, text = string.Join("\n", lines, arrow + 1, lines.Length - arrow - 1).Trim() });
            }
            return list;
        }

        static bool Seconds(string stamp, out double seconds)
        {
            seconds = 0;
            var parts = stamp.Trim().Replace(',', '.').Split(':');
            if (parts.Length != 3) return false;
            if (!int.TryParse(parts[0], out int h) || !int.TryParse(parts[1], out int m)) return false;
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) return false;
            seconds = h * 3600 + m * 60 + s;
            return true;
        }

        void ShowSubtitle(double time)
        {
            string text = "";
            foreach (var c in cues) if (time >= c.from && time <= c.to) { text = c.text; break; }
            if (subtitle.text != text) subtitle.text = text;
        }

        // Black over everything; the picture letterboxed in it; the subtitles under it; the skip hint in the corner (a
        // phone's SKIP button there instead, and its line at the top).
        void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();

            var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(transform, false);
            Stretch(black.GetComponent<RectTransform>());
            backdrop = black.GetComponent<Image>();
            backdrop.color = Color.black;

            var pic = new GameObject("Picture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            pic.transform.SetParent(transform, false);
            Stretch(pic.GetComponent<RectTransform>());
            picture = pic.GetComponent<RawImage>();
            picture.color = Color.white;
            fit = pic.GetComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;

            // the film's own green over the game's picture, for the last shot drawn by the game
            var green = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            green.transform.SetParent(transform, false);
            Stretch(green.GetComponent<RectTransform>());
            flash = green.GetComponent<Image>();
            flash.color = Green;
            flash.raycastTarget = false;
            flash.enabled = false;

            subtitle = MakeText("Subtitle", 40, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1600f, 160f));
            compiling = MakeText("Compiling", 38, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(800f, 60f));
            compiling.text = "COMPILING...";
            compiling.color = new Color(Green.r, Green.g, Green.b, 0f);
            hint = MakeText("Skip", 24, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-40f, 24f), new Vector2(600f, 40f));
            ButtonText.Bind(hint, () => Buttons.Pad ? $"{Buttons.Jump}  Skip" : "Any key  Skip");
            hint.color = new Color(1f, 1f, 1f, 0.55f);
            hint.enabled = false;
            skipButton = TouchSkip.Make(transform, Skip);
            if (TouchControls.Phone) gameObject.AddComponent<GraphicRaycaster>(); // (its taps: the button's, and nothing under the film)
            cue = MakeText("Cue", 30, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(1000f, 48f));
            cue.color = new Color(1f, 1f, 1f, 0.8f);
            cue.enabled = false;
        }

        Text MakeText(string name, int size, TextAnchor anchor, Vector2 pivot, Vector2 at, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = pivot;
            rt.anchoredPosition = at;
            rt.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = GameFonts.Latin;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            return text;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        void OnDestroy()
        {
            if (Current == this) { Current = null; Active = false; MusicOn = false; }
            if (soundClip != null) soundClip.UnloadAudioData(); // (a phone's decoded sound, freed till the film plays again)
        }
    }
}
