using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The game's warning sounds: WAVs in Resources/Sounds, rendered offline by Tools/sounds/make-sounds.mjs with
    /// chr15m/jsfxr (Unlicense) from the synth settings in Tools/sounds/sounds.json (only the WAVs ship). Played flat
    /// (2D), one source each so a new one doesn't cut off another. A sound that isn't there is silently skipped. On the
    /// web, the browser lets sound start only after the first click or key.
    /// </summary>
    public static class GameSounds
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource[] sources;
        static int next;

        /// <summary>The name of the last sound played (for tests).</summary>
        public static string Last { get; private set; } = "";
        static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        /// <summary>How many times a sound has been played this session (for tests).</summary>
        public static int Count(string name) => counts.TryGetValue(name, out int n) ? n : 0;
        /// <summary>How many sounds have been played this session, all told (for tests).</summary>
        public static int Total { get; private set; }

        public static void Play(string name, float volume = 0.8f)
        {
            Last = name;
            counts[name] = Count(name) + 1;
            Total++;
            if (!clips.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<AudioClip>($"Sounds/{name}");
                clips[name] = clip;
            }
            if (clip == null) return;
            // Made again if the last ones were destroyed (a new Play session in the editor keeps statics, not objects).
            if (sources == null || sources[0] == null)
            {
                var go = new GameObject("Game sounds");
                Object.DontDestroyOnLoad(go);
                sources = new AudioSource[4];
                for (int i = 0; i < sources.Length; i++)
                {
                    sources[i] = go.AddComponent<AudioSource>();
                    sources[i].playOnAwake = false;
                    sources[i].spatialBlend = 0f;
                }
            }
            var source = sources[next];
            next = (next + 1) % sources.Length;
            source.PlayOneShot(clip, volume);
        }
    }
}
