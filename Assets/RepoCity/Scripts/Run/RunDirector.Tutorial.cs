using UnityEngine;

namespace RepoCity.Run
{
    // The tutorial: first-time hints from the plaza to Dispatch and through mission 1, one at a time in yellow at the
    // bottom of the HUD's panel, each until its step is done (the tut.* lines in Resources/Story/lines.json). Once
    // mission 1 is done they stop, after one last hint about Dispatch's other tabs (shown once, saved).
    public partial class RunDirector
    {
        bool rodeThisRun;
        float nextHintAt;

        /// <summary>The tutorial's step showing now, by line id ("" none), for tests.</summary>
        public string TutorialStep { get; private set; } = "";

        // The panel's hint line ("" none).
        string TutorialHint()
        {
            TutorialStep = Step();
            // Two lines at most, so it stays clear of the city's name at the top of the screen.
            return TutorialStep.Length > 0 && StoryLines.Has(TutorialStep)
                ? $"<color=#ffd27a>TIP  {Wrap(StoryLines.Get(TutorialStep), 44).Replace("\n", "\n         ")}</color>" : "";
        }

        string Step()
        {
            var d = Store.Data;
            if (d == null || !game.Started || game.Paused) return "";
            var s = Session;
            if (d.missionsDone.Contains("m1"))
            {
                // One last hint, back on the plaza after mission 1: Dispatch has more tabs now. Shown for a while, once.
                if (s.InRun || game.InRealCity || ScreenOpen || d.seen.Contains("tut.next")) return "";
                if (nextHintAt <= 0f) nextHintAt = Time.time + 14f;
                if (Time.time < nextHintAt && !DispatchOpen) return "tut.next";
                d.seen.Add("tut.next");
                Store.Save();
                nextHintAt = 0f;
                return "";
            }
            if (!s.InRun) return game.InRealCity ? "" : DispatchOpen ? "tut.deploy" : "tut.dispatch";
            if (s.Mission == null || s.Mission.id != "m1" || !s.ClockRunning) return "";
            if (game.Player.Riding) rodeThisRun = true;
            if (s.ExtractionOpen) return game.Inside ? "tut.leave" : "tut.ring";
            if (game.Inside) return "tut.fix";
            var me = game.Player.transform.position;
            foreach (var door in contractDoors.Values)
                if (Flat(door - me) < 30f) return "tut.enter";
            // A while in, still on foot: the board.
            if (!rodeThisRun && s.Elapsed > 12f && s.Elapsed < 40f) return "tut.board";
            return "tut.beacon";
        }

        // A new run: the board hint can come again.
        void ResetTutorialRun() => rodeThisRun = false;
    }
}
