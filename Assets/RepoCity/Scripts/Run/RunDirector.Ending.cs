using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    // Mission 8's end (story/Mission script batch 2.md, "The commit screen" to "After either ending"): after its commit
    // log, the choice of what goes into Main, saved as ending: published or kept; the run's commit takes that message (the
    // Ledger shows it); the ending with its three packets; then the credits; then Dispatch is open again. The (twist)
    // lines join in only if lines.json switches them on (StoryLines.Twist).
    public partial class RunDirector
    {
        /// <summary>The commit screen's choice is up (for tests).</summary>
        public bool ChoosingEnding { get; private set; }
        /// <summary>For tests: pick on the commit screen as if E were pressed there (0 publish page 14, 1 keep the rumor).</summary>
        public int TestEndingChoice { get; set; } = -1;

        IEnumerator Ending(RunRecord r, MissionDef m)
        {
            var player = game.Player;
            ScreenOpen = true;
            ChoosingEnding = true;
            dismissRequested = false;
            player.Frozen = true;
            int selected = 0, choice = -1;
            // His debrief plays over the choice (the rest of the report is in the Logbook).
            var debrief = new System.Collections.Generic.List<(string, string)>();
            foreach (var id in m.debrief ?? new string[0]) His(debrief, id);
            if (debrief.Count > 0 && game.Comm != null)
            {
                game.Comm.SayOver(ScreenContext, debrief.ToArray());
                foreach (var (id, _) in debrief) { Said.Add(id); LastLine = id; }
            }
            yield return null;
            while (choice < 0)
            {
                hud.SetScreen(ChoiceText(m, selected));
                if (TestEndingChoice >= 0) { choice = Mathf.Clamp(TestEndingChoice, 0, 1); TestEndingChoice = -1; break; }
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if (kb != null)
                {
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame || kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) selected = 0;
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) selected = 1;
                }
                if (pad != null)
                {
                    if (pad.dpad.up.wasPressedThisFrame) selected = 0;
                    if (pad.dpad.down.wasPressedThisFrame) selected = 1;
                }
                if (Confirmed()) choice = selected;
                yield return null;
            }
            ChoosingEnding = false;
            hud.SetScreen("");
            ScreenOpen = false;
            yield return null; // the E that chose doesn't also close the next screen

            bool published = choice == 0;
            string chosen = published ? $"{m.id}.commit.a" : $"{m.id}.commit.b";
            Store.Data.ending = published ? "published" : "kept";
            if (r != null) r.message = StoryLines.Get(chosen);
            Store.Save();
            RecordFinish(); // the Logbook's Records: this story, finished
            Said.Add(chosen);
            LastLine = chosen;
            GameSounds.Play("merge");
            // His three lines about it play in his comm box below the screen; the Relay's packets stay on it.
            string k = published ? "a" : "b";
            var his = new System.Collections.Generic.List<(string, string)>();
            for (int i = 1; i <= 3; i++) His(his, $"end.{k}.{i}");
            His(his, $"end.twist.{k}");
            yield return ShowScreen(EndingText(r, published), his.ToArray());
            yield return ShowScreen(CreditsText());
            SayLine("end.after", "Dispatch is open.", 7f);
        }

        static string ChoiceText(MissionDef m, int selected)
        {
            var sb = new StringBuilder();
            sb.Append(StoryLines.Get($"{m.id}.commit.title").ToUpperInvariant()).Append("\n\n");
            for (int i = 0; i < 2; i++)
            {
                string k = i == 0 ? "a" : "b";
                bool on = i == selected;
                sb.Append(on ? "<color=#ffd27a>>  " : "    ").Append(StoryLines.Get($"{m.id}.commit.{k}")).Append(on ? "</color>\n" : "\n");
                sb.Append("        <color=#8fb0c8>").Append(StoryLines.Get($"{m.id}.commit.{k}.note")).Append("</color>\n\n");
            }
            sb.Append("W/S or 1/2  Choose      E  Commit it\n\n");
            sb.Append("<color=#8fb0c8>").Append(StoryLines.Get($"{m.id}.obj.3")).Append(". It can't be changed.</color>");
            return sb.ToString();
        }

        string EndingText(RunRecord r, bool published)
        {
            string k = published ? "a" : "b";
            var sb = new StringBuilder();
            sb.Append(published ? "PUBLISHED: PAGE 14 IS IN MAIN\n\n" : "KEPT: THE RUMOR KEEPS ITS DEADLINE\n\n");
            if (r != null) sb.Append($"commit {r.hash}  (HEAD -> main)\n      {r.message}\n\n");
            sb.Append("On the Relay this morning:\n");
            foreach (var packet in new[] { "relay", "feeds", "grounded" })
                sb.Append($"<color=#7fd8ff>      {StoryLines.Get($"end.{k}.{packet}")}</color>\n");
            sb.Append("\nE  Continue");
            return sb.ToString();
        }

        /// <summary>The credits after the ending: the title screen's list.</summary>
        public static string CreditsText()
        {
            var sb = new StringBuilder("REPO CITY\n\n");
            sb.Append("Every building is a real public repo, from the GitHub API. Its bugs are its real open issues.\n\n");
            var rows = MainMenu.CreditRows;
            for (int i = 0; i < rows.GetLength(0); i++) sb.Append($"<color=#8fb0c8>{rows[i, 0]}</color>   {rows[i, 1]}\n");
            sb.Append("\nMade with Unity 6 for GitHub Game Off 2026. Full license texts: THIRD_PARTY_NOTICES.txt, next to the game.\n\n");
            sb.Append("E  Back to Repo City");
            return sb.ToString();
        }
    }
}
