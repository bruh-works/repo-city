using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The music, our own songs (rendered by Tools/music with johnnesky/beepbox's synth, MIT). "hub", the main theme, in
    /// Repo City and on the title screen (quieter there); in a real city, that city's own theme (its calm arrangement on
    /// Travel and leads, its full one through a run, cross-fading in time), or "roam" and "run" (Resources/Music) until
    /// it's loaded or where it can't be. Two sources crossfade over two seconds when the place changes. The stings (the
    /// shift, the SHIFT bar, coming home) play over it. The pause menu turns it all off and on (remembered on this device).
    ///
    /// The opening film: quiet while it plays, until its last shot arrives in Repo City (OpeningFilm.MusicOn). The hub
    /// loop starts there, from its beginning and at the level of play, coming up in a third of a second under the film's
    /// own sound (which has no music there). When the film turns into play it's that same loop on that same source,
    /// already at its level: nothing is restarted, faded out or faded in.
    /// </summary>
    public class GameMusic : MonoBehaviour
    {
        public const float Volume = 0.3f, TitleLevel = 0.6f, FadeSeconds = 2f, FilmFadeSeconds = 0.35f;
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

        // A city's own theme (the user's Nov 26 amendments): the calm and full arrangements of one song, the same length,
        // playing together on their own two sources, the full one up while a run's under way (Deploy to home), the calm
        // one on Travel and leads. Imported clips in Resources/Music/Cities (AAC in the web build, which every browser
        // decodes: a web build can't decode an Ogg file it downloads itself), loaded as he leaves for the city and let go
        // when the next city's are in; till they're in, "roam" and "run" play as before.
        readonly AudioSource[] city = new AudioSource[2]; // calm, full
        AudioSource stingSource;
        string citySlug = "", cityLoading = "", cityFailed = "";
        float cityLevel, fullWeight;
        /// <summary>How long the cross-fade between a city's calm and full arrangements takes (seconds), and how loud the
        /// stings play (of full).</summary>
        public const float CityCrossSeconds = 1.5f, StingLevel = 0.55f;
        /// <summary>For tests: the city whose theme is loaded ("" none), its clips, how far it's on its full arrangement
        /// (0 calm .. 1 full), and whether it's playing and heard.</summary>
        public string CitySlug => citySlug;
        public AudioClip CityCalm => city[0] != null ? city[0].clip : null;
        public AudioClip CityFull => city[1] != null ? city[1].clip : null;
        public float FullWeight => fullWeight;
        public bool CitySounding => city[0] != null && city[0].isPlaying && cityLevel > 0.001f;
        /// <summary>For tests: the clip on the loop playing now (none for a city's own theme, which is on its own sources).</summary>
        public AudioClip PlayingClip => sources[current] != null ? sources[current].clip : null;
        /// <summary>For tests: the last sting asked for, and how many have been.</summary>
        public static string LastSting { get; private set; } = "";
        public static int StingCount { get; private set; }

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
            for (int i = 0; i < city.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.loop = true;
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.volume = 0f;
                s.ignoreListenerPause = true;
                city[i] = s;
            }
            stingSource = gameObject.AddComponent<AudioSource>();
            stingSource.playOnAwake = false;
            stingSource.spatialBlend = 0f;
            stingSource.ignoreListenerPause = true;
        }

        /// <summary>A sting (Resources/Music/Stings): "shift.&lt;city&gt;" (Vela's last word, into that city's key),
        /// "full.&lt;city&gt;" (the SHIFT bar full there) or "home" (an extraction). Not with the music off.</summary>
        public void Sting(string name)
        {
            LastSting = name ?? "";
            StingCount++;
            if (!On || stingSource == null || string.IsNullOrEmpty(name)) return;
            if (!clips.TryGetValue("sting:" + name, out var clip)) clips["sting:" + name] = clip = Resources.Load<AudioClip>("Music/Stings/" + name);
            if (clip != null) stingSource.PlayOneShot(clip, StingLevel);
        }

        /// <summary>Starts loading a city's own theme, if it isn't already (Vela's shift asks as she counts down; arriving
        /// there, it's asked anyway).</summary>
        public void Prefetch(string slug)
        {
            if (string.IsNullOrEmpty(slug) || slug == citySlug || slug == cityLoading || slug == cityFailed) return;
            StartCoroutine(LoadCity(slug));
        }

        // The city he's in has its theme in.
        bool CityReady => citySlug.Length > 0 && city[0].clip != null && city[1].clip != null && game != null && game.InRealCity &&
                          game.Real != null && game.Real.Manifest != null && game.Real.Manifest.slug == citySlug;

        IEnumerator LoadCity(string slug)
        {
            cityLoading = slug;
            var got = new AudioClip[2];
            for (int k = 0; k < 2; k++)
            {
                string path = $"Music/Cities/{slug}.{(k == 0 ? "calm" : "full")}";
                var req = Resources.LoadAsync<AudioClip>(path);
                yield return req;
                got[k] = req.asset as AudioClip;
                if (got[k] != null && got[k].loadState == AudioDataLoadState.Unloaded) got[k].LoadAudioData();
                for (float t = 0f; got[k] != null && got[k].loadState == AudioDataLoadState.Loading && t < 20f; t += GameClock.UnscaledDelta) yield return null;
                if (got[k] == null || got[k].loadState != AudioDataLoadState.Loaded)
                {
                    Debug.LogWarning($"Repo City: no music for {slug} (Resources/{path}: {(got[k] != null ? got[k].loadState.ToString() : "missing")}); roam and run play there");
                    got[k] = null;
                    break;
                }
            }
            if (cityLoading != slug) { Release(got); yield break; } // (another city's since)
            cityLoading = "";
            if (got[0] == null || got[1] == null) { cityFailed = slug; Release(got); yield break; }
            for (int k = 0; k < 2; k++)
            {
                city[k].Stop();
                if (city[k].clip != null && city[k].clip != got[k]) city[k].clip.UnloadAudioData(); // (the last city's)
                city[k].clip = got[k];
            }
            citySlug = slug;
            cityLevel = 0f;
        }

        // Lets go of clips' decoded audio (they're assets: unloaded, never destroyed), but not the ones playing now.
        void Release(AudioClip[] clips)
        {
            foreach (var c in clips)
                if (c != null && c != city[0].clip && c != city[1].clip) c.UnloadAudioData();
        }

        // A city's theme on its two sources, in step, from the top, on the arrangement the moment wants.
        void StartCity(float full)
        {
            fullWeight = full;
            city[0].Play();
            city[1].Play();
            city[1].timeSamples = city[0].timeSamples;
        }

        // Each frame: the city he's in loads; its two arrangements come in and out with the rest, and cross-fade in time.
        void UpdateCity()
        {
            string slug = game != null && game.InRealCity && game.Real != null && game.Real.Manifest != null ? game.Real.Manifest.slug : "";
            if (slug.Length > 0) Prefetch(slug);
            bool on = playing == "city";
            var session = game != null && game.Runs != null ? game.Runs.Session : null;
            float wantFull = session != null && session.InRun ? 1f : 0f;
            if (on && city[0].clip != null && !city[0].isPlaying) StartCity(wantFull);
            cityLevel = Mathf.MoveTowards(cityLevel, on ? Volume * Duck : 0f, GameClock.UnscaledDelta / FadeSeconds * Volume);
            fullWeight = Mathf.MoveTowards(fullWeight, wantFull, GameClock.UnscaledDelta / CityCrossSeconds);
            city[0].volume = cityLevel * (1f - fullWeight);
            city[1].volume = cityLevel * fullWeight;
            if (!on && cityLevel <= 0.001f && city[0].isPlaying) { city[0].Stop(); city[1].Stop(); }
        }

        string Want()
        {
            if (game == null || (OpeningFilm.Active && !OpeningFilm.MusicOn) || !On) return "";
            if (Override != null) return Override;
            if (!game.Started) return "hub";
            if (CityReady) return "city"; // (on its own two sources: UpdateCity)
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
                    // ("theme": the main theme from its top, for the credits; "city": none here, the city's own sources play)
                    if (!clips.TryGetValue(want, out var clip)) clips[want] = clip = want == "city" ? null : Resources.Load<AudioClip>("Music/" + (want == "theme" ? "hub" : want));
                    current = 1 - current;
                    var s = sources[current];
                    s.clip = clip;
                    if (clip != null) s.Play();
                }
            }
            // Quieter on the title screen; under the film's last shot it's already the level of play.
            bool title = Override == null && game != null && !game.Started && !OpeningFilm.MusicOn;
            float level = playing.Length == 0 ? 0f : Volume * (title ? TitleLevel : 1f) * Duck;
            float step = GameClock.UnscaledDelta / (OpeningFilm.MusicOn ? FilmFadeSeconds : FadeSeconds) * Volume;
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                float target = i == current ? level : 0f;
                s.volume = Mathf.MoveTowards(s.volume, target, step);
                if (i != current && s.isPlaying && s.volume <= 0.001f) s.Stop();
            }
            UpdateCity();
        }
    }
}
