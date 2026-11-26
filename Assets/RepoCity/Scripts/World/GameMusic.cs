using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The music: three loops of our own (Resources/Music, rendered by Tools/music with johnnesky/beepbox's synth, MIT).
    /// "hub" in Repo City and on the title screen (quieter there), "roam" in a real city with no clock, "run" while a
    /// mission's clock runs. Two sources crossfade over two seconds when the place changes. Quiet while the opening film
    /// plays. The pause menu turns it off and on (remembered on this device).
    /// </summary>
    public class GameMusic : MonoBehaviour
    {
        public const float Volume = 0.3f, TitleLevel = 0.6f, FadeSeconds = 2f;
        /// <summary>How far the music dips under Contribution Man's voice (1 = not at all; CommBox sets it).</summary>
        public static float Duck { get; set; } = 1f;
        /// <summary>A loop that plays instead of the place's own while it's set: the end credits' song (CreditsRoll).</summary>
        public static string Override { get; set; }
        const string PrefKey = "repo-city.music";

        RepoCityGame game;
        readonly AudioSource[] sources = new AudioSource[2];
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        int current;
        string playing = "";

        /// <summary>The loop playing now ("hub", "roam", "run"; "" when quiet).</summary>
        public string Playing => playing;
        /// <summary>Its source is playing and can be heard (a browser holds audio until the first click or key).</summary>
        public bool Sounding => sources[current] != null && sources[current].isPlaying && sources[current].clip != null;
        /// <summary>Music on (the pause menu's toggle).</summary>
        public static bool On
        {
            get => PlayerPrefs.GetInt(PrefKey, 1) == 1;
            set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static GameMusic Create(RepoCityGame owner)
        {
            var go = new GameObject("Music");
            var music = go.AddComponent<GameMusic>();
            music.game = owner;
            return music;
        }

        void Awake()
        {
            for (int i = 0; i < sources.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.loop = true;
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.volume = 0f;
                s.ignoreListenerPause = true;
                sources[i] = s;
            }
        }

        string Want()
        {
            if (game == null || OpeningFilm.Active || !On) return "";
            if (Override != null) return Override;
            if (!game.Started) return "hub";
            var session = game.Runs != null ? game.Runs.Session : null;
            if (session != null && session.ClockRunning) return "run";
            return game.InRealCity ? "roam" : "hub";
        }

        void Update()
        {
            string want = Want();
            if (want != playing)
            {
                playing = want;
                if (want.Length > 0)
                {
                    if (!clips.TryGetValue(want, out var clip)) clips[want] = clip = Resources.Load<AudioClip>("Music/" + want);
                    current = 1 - current;
                    var s = sources[current];
                    s.clip = clip;
                    if (clip != null) s.Play();
                }
            }
            float level = playing.Length == 0 ? 0f : Volume * (Override == null && game != null && !game.Started ? TitleLevel : 1f) * Duck;
            float step = GameClock.UnscaledDelta / FadeSeconds * Volume;
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                float target = i == current ? level : 0f;
                s.volume = Mathf.MoveTowards(s.volume, target, step);
                if (i != current && s.isPlaying && s.volume <= 0.001f) s.Stop();
            }
        }
    }
}
