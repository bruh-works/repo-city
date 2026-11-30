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

        /// <summary>Every line's id (the (twist) ones only while they're on).</summary>
        public static IEnumerable<string> Ids => Lines.Keys;

        /// <summary>
        /// Whether a line is Contribution Man's to say (in his comm box, CommBox), not the game's own text (objectives,
        /// labels, prompts, tips, notices), another speaker's (the Relay's packets and their sources, the Feeds, Grounded
        /// Radio, the ghosts, the Weaver) or the report's. He speaks unless the id says otherwise.
        /// </summary>
        /// <summary>The kiosk keeper who says this line ("Folio" ...), or null: their lines' ids start with their names.</summary>
        public static string IsKeepers(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var k in new[] { "folio", "vela", "rivet", "combo" })
                if (id.StartsWith(k + ".", System.StringComparison.Ordinal)) return char.ToUpperInvariant(k[0]) + k.Substring(1);
            return null;
        }

        public static bool IsHis(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (id.StartsWith("doc.")) return id.EndsWith(".cm"); // the report's text; his aside on it is his
            if (id.StartsWith("archive.")) return id == "archive.intro"; // the Archive's labels
            if (id.StartsWith("ghost.")) return id == "ghost.first" || id == "ghost.end"; // the ghosts' words, objectives, records
            if (id.StartsWith("tut.") || id.StartsWith("shard.") || id.StartsWith("rumor.loose.") || id.StartsWith("lead.")) return false;
            if (IsKeepers(id) != null) return false; // a kiosk keeper's (KioskKeeper)
            if (id.Contains(".obj") || id.Contains(".commit.") || id.Contains(".cast")) return false;
            if (id.EndsWith(".new") || id.EndsWith(".hud") || id.EndsWith(".src") || id.EndsWith(".margin") || id.EndsWith(".sig")) return false;
            if (id.EndsWith(".relay") || id.EndsWith(".feeds") || id.EndsWith(".grounded")) return false; // the endings' packets
            if (id == "puzzle.nohint" || id == "exit.key.locked" || id == "pipes.intro") return false; // a notice, a prompt, the console's rule
            // A rumor's packets: r1.p1 and the like.
            if (id.Length >= 5 && id[0] == 'r' && char.IsDigit(id[1]) && id.Contains(".p")) return false;
            return true;
        }

        /// <summary>A line by its id, placeholders filled: Get("stage.1", ("left", "4:40")).</summary>
        public static string Get(string id, params (string key, string value)[] fill)
        {
            if (!Lines.TryGetValue(id, out var text)) return id;
            foreach (var (key, value) in fill) text = text.Replace("{" + key + "}", value);
            return text.IndexOf('{') >= 0 ? ButtonsIn(text) : text;
        }

        /// <summary>
        /// The buttons a text-only tip or HUD line names, for the hands in use: {E}, {Shift}, {H}, {M} and {AD} (the
        /// keyboard's own names, as the tokens are). Spoken lines name keys in plain words, to match their audio.
        /// </summary>
        static string ButtonsIn(string text) =>
            text.Replace("{E}", Buttons.Interact).Replace("{Shift}", Buttons.Shift).Replace("{H}", Buttons.Board).Replace("{M}", Buttons.Map)
                .Replace("{AD}", Buttons.Pick("A and D", "left and right", "left and right"));
    }
}
