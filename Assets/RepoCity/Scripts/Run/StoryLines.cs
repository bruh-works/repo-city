using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>
    /// The story's lines, by the stable ids of the mission script (story/Mission script.md, written in the planning
    /// session): Resources/Story/lines.json, a JsonUtility table (the plan's fallback to ink). Placeholders in braces
    /// ({city}, {repo}, {left}, {n}, {total}) are filled in by name. Contribution Man speaks unless a line says otherwise.
    /// </summary>
    public static class StoryLines
    {
        [Serializable] class Line { public string id, text; }
        [Serializable] class Table { public string source; public bool twist; public Line[] lines; }

        static Dictionary<string, string> lines;
        static bool twist;
        static bool? twistSet;

        /// <summary>
        /// The (twist) lines (ids with ".twist": that Contribution Man is the analyst who opened the report) are in
        /// lines.json but stay off, as if missing, until it says "twist": true. That's the user's call. Tests can set it.
        /// </summary>
        public static bool Twist
        {
            get { _ = Lines; return twist; }
            set { twistSet = value; lines = null; }
        }

        static Dictionary<string, string> Lines
        {
            get
            {
                if (lines != null) return lines;
                lines = new Dictionary<string, string>();
                var asset = Resources.Load<TextAsset>("Story/lines");
                if (asset == null) { Debug.LogWarning("Repo City: Resources/Story/lines.json is missing"); return lines; }
                var table = JsonUtility.FromJson<Table>(asset.text);
                twist = twistSet ?? (table != null && table.twist);
                if (table?.lines != null)
                    foreach (var l in table.lines)
                        if (twist || !l.id.Contains(".twist")) lines[l.id] = l.text;
                return lines;
            }
        }

        public static bool Has(string id) => Lines.ContainsKey(id);

        /// <summary>A line by its id, placeholders filled: Get("stage.1", ("left", "4:40")).</summary>
        public static string Get(string id, params (string key, string value)[] fill)
        {
            if (!Lines.TryGetValue(id, out var text)) return id;
            foreach (var (key, value) in fill) text = text.Replace("{" + key + "}", value);
            return text;
        }
    }
}
