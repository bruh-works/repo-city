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
    /// The opening film on New Game (the planning folder's cinematic/opening; its build sheet's Delivery section): 45 s
    /// of 1080p H.264, played by a VideoPlayer in URL mode from StreamingAssets/Video (WebGL can only play a URL), its
    /// sound straight to the speakers, and its subtitles (the .srt next to it; they aren't burned in) drawn under the
    /// picture. Any key, click or button skips it; a hint in the corner says so after a moment. If the film can't load
    /// in a few seconds, the game just starts. The film is AI-generated on Higgsfield except the Hum and two motion-
    /// graphics shots, and the credits say so (the build sheet's AI disclosure).
    /// </summary>
    public class OpeningFilm : MonoBehaviour
    {
        public const string FilmPath = "Video/opening_shift_v1.mp4", SubtitlePath = "Video/opening_shift_v1.srt";
        const float PrepareSeconds = 8f, FadeSeconds = 0.6f;

        /// <summary>The film is up (the music stays quiet meanwhile).</summary>
        public static bool Active { get; private set; }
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

        struct Cue { public double from, to; public string text; }
        readonly List<Cue> cues = new List<Cue>();
        VideoPlayer player;
        RenderTexture texture;
        CanvasGroup group;
        Text subtitle, hint;
        RawImage picture;
        AspectRatioFitter fit;
        bool skipRequested, ended;

        /// <summary>Plays the film over everything, then removes itself. Yields until it's over.</summary>
        public static IEnumerator Play()
        {
            var go = new GameObject("Opening film");
            var film = go.AddComponent<OpeningFilm>();
            Current = film;
            Active = true;
            yield return film.Run();
            LastOutcome = film.Outcome;
            Active = false;
            Current = null;
            Destroy(go);
        }

        IEnumerator Run()
        {
            Build();
            yield return LoadSubtitles();
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.waitForFirstFrame = true;
            player.source = VideoSource.Url;
            player.url = StreamingUrl(FilmPath);
            player.audioOutputMode = Silent ? VideoAudioOutputMode.None : VideoAudioOutputMode.Direct;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime; // not the audio clock, which a hidden tab or editor can hold
            player.renderMode = VideoRenderMode.RenderTexture;
            texture = new RenderTexture(1920, 1080, 0) { name = "Opening film" };
            player.targetTexture = texture;
            picture.texture = texture;
            player.loopPointReached += _ => ended = true;
            player.errorReceived += (_, message) => { Debug.LogWarning($"Repo City: the opening film didn't play ({message})"); ended = true; Outcome = "failed"; };
            player.Prepare();
            float t0 = UnityEngine.Time.unscaledTime;
            while (!player.isPrepared && !ended && UnityEngine.Time.unscaledTime - t0 < PrepareSeconds) yield return null;
            if (!player.isPrepared)
            {
                if (Outcome == "") Outcome = "failed";
                Debug.LogWarning("Repo City: the opening film didn't load in time; starting the game.");
                yield return Close();
                yield break;
            }
            if (player.width > 0 && player.height > 0) fit.aspectRatio = player.width / (float)player.height;
            player.Play();
            Started = true;
            t0 = UnityEngine.Time.unscaledTime;
            while (!ended)
            {
                float since = UnityEngine.Time.unscaledTime - t0;
                if (since > 1f && !hint.enabled) hint.enabled = true;
                if (since > 0.5f && (skipRequested || SkipPressed())) { Outcome = "skipped"; break; }
                if (player.length > 0 && player.time >= player.length - 0.05) break;
                ShowSubtitle(player.time);
                yield return null;
            }
            if (Outcome == "") Outcome = "watched";
            yield return Close();
        }

        IEnumerator Close()
        {
            for (float t = 0f; t < FadeSeconds; t += UnityEngine.Time.unscaledDeltaTime)
            {
                group.alpha = 1f - t / FadeSeconds;
                if (player != null) player.SetDirectAudioVolume(0, 1f - t / FadeSeconds);
                yield return null;
            }
            if (player != null) player.Stop();
            if (texture != null) { texture.Release(); Destroy(texture); }
        }

        static bool SkipPressed()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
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

        // Black over everything; the picture letterboxed in it; the subtitles under it; the skip hint in the corner.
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
            black.GetComponent<Image>().color = Color.black;

            var pic = new GameObject("Picture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            pic.transform.SetParent(transform, false);
            Stretch(pic.GetComponent<RectTransform>());
            picture = pic.GetComponent<RawImage>();
            picture.color = Color.white;
            fit = pic.GetComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;

            subtitle = MakeText("Subtitle", 40, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1600f, 160f));
            hint = MakeText("Skip", 24, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-40f, 24f), new Vector2(600f, 40f));
            hint.text = "Any key  Skip";
            hint.color = new Color(1f, 1f, 1f, 0.55f);
            hint.enabled = false;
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
            if (Current == this) { Current = null; Active = false; }
        }
    }
}
