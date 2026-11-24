using System;
using System.Collections.Generic;
using RepoCity.Run;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Contribution Man's help at a console (the merge and link consoles), through his comm box (CommBox): each line at
    /// most once a sitting, from lines.json (a console's own wording if it's missing there). It stays in the box until
    /// his next line, and leaves with him when the console closes (<see cref="End"/>).
    /// </summary>
    public sealed class HelperPanel
    {
        /// <summary>His cyan: the hint's frame on the board.</summary>
        public static readonly Color Cyan = CommBox.Cyan;

        readonly string context;
        readonly Func<string, string> fallback;
        readonly HashSet<string> said = new HashSet<string>();

        /// <summary>The line he's saying: its id in lines.json.</summary>
        public string Line { get; private set; }
        /// <summary>What he's saying, all of it.</summary>
        public string Saying { get; private set; } = "";
        /// <summary>Whether he's said this line in this sitting.</summary>
        public bool HasSaid(string id) => said.Contains(id);

        /// <param name="context">The console, as the comm box knows it ("console.merge", "console.link").</param>
        public HelperPanel(string context, Func<string, string> fallback)
        {
            this.context = context;
            this.fallback = fallback;
        }

        /// <summary>A new sitting: he can say everything again.</summary>
        public void Clear()
        {
            said.Clear();
            Line = null;
            Saying = "";
        }

        /// <summary>A line from him, in the comm box. False if he's said it already this sitting.</summary>
        public bool Say(string id)
        {
            if (!said.Add(id)) return false;
            Line = id;
            Saying = StoryLines.Has(id) ? StoryLines.Get(id) : fallback(id);
            if (CommBox.Instance != null) CommBox.Instance.SayAtConsole(context, id, Saying);
            return true;
        }

        /// <summary>The console closed: he signs off.</summary>
        public void End()
        {
            if (CommBox.Instance != null) CommBox.Instance.End(context);
        }
    }
}
