using System;
using System.Collections.Generic;
using RepoCity.Run;
using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// Contribution Man's panel beside a console (the merge and link consoles): his name, and what he's saying. Each line
    /// at most once a sitting, from lines.json (a console's own wording if it's missing there); a new line flashes the
    /// panel's top edge. It hangs off the console's right side, level with its top.
    /// </summary>
    public sealed class HelperPanel
    {
        // Tall enough for his longest line (about 220 characters, nine lines at 24 px) without spilling out the bottom.
        public const float Width = 380f, Height = 400f, Gap = 18f;
        /// <summary>His cyan: his name, the panel's edge, and the hint's frame on the board.</summary>
        public static readonly Color Cyan = new Color(0.5f, 0.89f, 1f);

        readonly Image edge;
        readonly Text words;
        readonly Func<string, string> fallback;
        readonly HashSet<string> said = new HashSet<string>();
        float flash;

        /// <summary>The line he's saying: its id in lines.json.</summary>
        public string Line { get; private set; }
        /// <summary>What his panel says.</summary>
        public string Saying => words.text;
        /// <summary>Whether he's said this line in this sitting.</summary>
        public bool HasSaid(string id) => said.Contains(id);

        public HelperPanel(RectTransform console, Font font, Func<string, string> fallback)
        {
            this.fallback = fallback;
            var size = console.sizeDelta;
            var panel = ConsoleUi.Box(console, "Contribution Man", new Vector2(size.x * 0.5f + Gap + Width * 0.5f, size.y * 0.5f - Height * 0.5f),
                                      new Vector2(Width, Height), new Color(0.01f, 0.03f, 0.02f, 0.96f));
            edge = ConsoleUi.Box(panel.transform, "Edge", new Vector2(0f, Height * 0.5f - 3f), new Vector2(Width, 6f), Cyan);
            var who = ConsoleUi.Words(panel.transform, font, 28, new Vector2(0f, Height * 0.5f - 42f), new Vector2(Width - 44f, 40f), Cyan, TextAnchor.MiddleLeft);
            who.text = "Contribution Man";
            who.fontStyle = FontStyle.Bold;
            words = ConsoleUi.Words(panel.transform, font, 24, new Vector2(0f, -32f), new Vector2(Width - 44f, Height - 120f), new Color(0.86f, 0.97f, 0.91f), TextAnchor.UpperLeft);
        }

        /// <summary>A new sitting: he can say everything again.</summary>
        public void Clear()
        {
            said.Clear();
            Line = null;
            words.text = "";
        }

        /// <summary>A line from him, in quotes. False if he's said it already this sitting.</summary>
        public bool Say(string id)
        {
            if (!said.Add(id)) return false;
            Line = id;
            GameFonts.Set(words, $"\"{(StoryLines.Has(id) ? StoryLines.Get(id) : fallback(id))}\"");
            flash = 1f;
            return true;
        }

        /// <summary>Each frame: a new line's flash fades from the panel's edge.</summary>
        public void Tick()
        {
            flash = Mathf.MoveTowards(flash, 0f, Time.unscaledDeltaTime * 1.5f);
            edge.color = Color.Lerp(Cyan, Color.white, flash);
        }
    }
}
