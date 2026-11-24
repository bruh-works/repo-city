using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Contribution Man's spoken lines: Resources/Voice holds a clip for each line of his in lines.json, AI-generated with
    /// ElevenLabs' Eleven v4 on Higgsfield in the preset voice Knox, directed to an Australian accent; voice.json indexes
    /// them by line id. A line whose words change with a value the game knows ahead (a city's name, a page number) has a
    /// clip for each value, picked by the words on screen; a line with a value that can't be known ahead (the time left,
    /// a repo picked at run time) has one clip that leaves that part out. A line with no clip is silent.
    /// </summary>
    public static class VoiceLines
    {
        [Serializable] class Clip { public string id, key, text; }
        [Serializable] class Index { public string voice; public Clip[] clips; }

        static Dictionary<string, List<Clip>> byId;
        static readonly Dictionary<string, AudioClip> loaded = new Dictionary<string, AudioClip>();

        static Dictionary<string, List<Clip>> ById
        {
            get
            {
                if (byId != null) return byId;
                byId = new Dictionary<string, List<Clip>>();
                var asset = Resources.Load<TextAsset>("Voice/voice");
                var index = asset != null ? JsonUtility.FromJson<Index>(asset.text) : null;
                if (index?.clips == null) { Debug.LogWarning("Repo City: Resources/Voice/voice.json is missing"); return byId; }
                foreach (var c in index.clips)
                {
                    if (!byId.TryGetValue(c.id, out var list)) byId[c.id] = list = new List<Clip>();
                    list.Add(c);
                }
                return byId;
            }
        }

        /// <summary>Whether a line has any recording.</summary>
        public static bool Has(string id) => id != null && ById.ContainsKey(id);

        /// <summary>Every recording's key (its file in Resources/Voice), for tests.</summary>
        public static IEnumerable<string> Keys
        {
            get
            {
                foreach (var list in ById.Values)
                    foreach (var c in list) yield return c.key;
            }
        }

        /// <summary>The recording for one of his lines as it reads on screen: the one made for these exact words, else
        /// the line's one recording that leaves its changing part out; null if there's neither.</summary>
        public static string KeyFor(string id, string text)
        {
            if (id == null || !ById.TryGetValue(id, out var list)) return null;
            Clip general = null;
            foreach (var c in list)
            {
                if (string.IsNullOrEmpty(c.text)) general = c;
                else if (c.text == text) return c.key;
            }
            return general?.key;
        }

        /// <summary>A recording by its key (loaded once).</summary>
        public static AudioClip Load(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!loaded.TryGetValue(key, out var clip) || clip == null) loaded[key] = clip = Resources.Load<AudioClip>("Voice/" + key);
            return clip;
        }
    }
}
