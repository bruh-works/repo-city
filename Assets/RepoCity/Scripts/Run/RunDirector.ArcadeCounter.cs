using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity.Run
{
    // STREAKFALL's counter (the Nov 24 second batch, item 4): its menu is three things on the counter. PLAY (a token for
    // the cabinet: the game opens over everything as it always has, and when it's over you're back at the counter), BEST
    // (the board with your best game and streak) and HOW TO (a card with the keys). The game itself is unchanged. Combo,
    // the arcade keeper, says the rest, and notices a new best.
    public partial class RunDirector
    {
        /// <summary>For tests: STREAKFALL's things on the counter, and the card up close.</summary>
        public IReadOnlyList<CounterItem> ArcadeItems => arcadeItems;
        public KioskSheet ArcadeSheet => arcadeCard != null && arcadeCard.Shown ? arcadeCard : arcadeBoard;
        /// <summary>STREAKFALL's counter is open (its session; the game may be on over it).</summary>
        public bool ArcadeCounterOpen { get; private set; }

        List<CounterItem> arcadeItems;
        KioskSheet arcadeBoard, arcadeCard; // BEST's lit board, and HOW TO's card

        void BuildArcadeCounter(Kiosk k)
        {
            arcadeItems = new List<CounterItem>();
            var mat = game.glowMaterial;
            var edge = k.Edge;
            var body = new Color(0.1f, 0.02f, 0.09f);
            float[] across = { -0.6f, 0f, 0.6f };
            string[] keys = { "play", "best", "how" };
            string[] names = { "PLAY", "BEST", "HOW TO" };
            for (int i = 0; i < 3; i++)
            {
                var kit = new MeshKit();
                Vector3 size;
                if (i == 0)
                {
                    // A big arcade button on its housing, and a token beside it.
                    kit.Box(new Vector3(0f, 0.03f, 0f), new Vector3(0.18f, 0.06f, 0.18f), body * 2.4f);
                    kit.Box(new Vector3(0f, 0.075f, 0f), new Vector3(0.11f, 0.03f, 0.11f), Quaternion.Euler(0f, 45f, 0f), edge * 1.2f);
                    kit.Box(new Vector3(0.14f, 0.008f, 0.05f), new Vector3(0.05f, 0.012f, 0.05f), Quaternion.Euler(0f, 20f, 0f), new Color(1.6f, 1.2f, 0.35f));
                    size = new Vector3(0.26f, 0.1f, 0.2f);
                }
                else if (i == 1)
                {
                    // A little scoreboard, propped up, its rows lit.
                    kit.Box(new Vector3(0f, 0.11f, 0.03f), new Vector3(0.24f, 0.18f, 0.02f), Quaternion.Euler(-12f, 0f, 0f), body * 2f);
                    for (int r = 0; r < 4; r++)
                        kit.Box(new Vector3(0f, 0.17f - r * 0.035f, 0.015f), new Vector3(0.18f - r * 0.03f, 0.014f, 0.004f), Quaternion.Euler(-12f, 0f, 0f),
                                StreakfallMachineGreen(r) * 1.6f);
                    size = new Vector3(0.26f, 0.22f, 0.12f);
                }
                else
                {
                    // A card with the keys on it.
                    kit.Box(new Vector3(0f, 0.004f, 0f), new Vector3(0.16f, 0.008f, 0.22f), Quaternion.Euler(0f, -8f, 0f), new Color(0.92f, 0.9f, 0.95f));
                    kit.Box(new Vector3(0f, 0.009f, 0.06f), new Vector3(0.12f, 0.002f, 0.02f), Quaternion.Euler(0f, -8f, 0f), edge);
                    size = new Vector3(0.18f, 0.03f, 0.24f);
                }
                arcadeItems.Add(CounterItem.Create(k, keys[i], names[i], across[i], kit, mat, size));
            }
            arcadeBoard = KioskSheet.Create(k.transform, KioskSheet.Look.Screen, k.Ink);
            arcadeCard = KioskSheet.Create(k.transform, KioskSheet.Look.Paper, k.Ink);
        }

        // The contribution graph's greens, for the scoreboard's rows.
        static Color StreakfallMachineGreen(int r) => Arcade.StreakfallMachine.Greens[1 + r % 4];

        // BEST's tag: the best game so far, once there is one.
        void RefreshArcadeTags()
        {
            if (arcadeItems == null) return;
            var d = Store.Data;
            arcadeItems[1].SetTag(d.arcadeBest > 0 ? $"BEST\n{d.arcadeBest:N0}" : "BEST");
        }

        // The stage for Combo's greeting (early: never played; mid: a best on the board; late: after the story's end, and
        // a best to beat).
        string ArcadeStage => Store.Data.arcadeBest <= 0 ? "early" : StoryDone ? "late" : "mid";

        /// <summary>For tests: start STREAKFALL's counter (as E at it does).</summary>
        public void OpenArcadeCounter() { if (!ArcadeCounterOpen) StartCoroutine(ArcadeCounter()); }

        IEnumerator ArcadeCounter()
        {
            ArcadeCounterOpen = true;
            var k = ArcadeKiosk;
            var machine = game.Arcade;
            if (arcadeItems == null) BuildArcadeCounter(k);
            RefreshArcadeTags();
            yield return CounterBegin(k);
            int pick = 0;
            KeeperGreet("combo", ArcadeStage);
            var introduced = new HashSet<int>();
            yield return null;
            while (ArcadeCounterOpen)
            {
                for (int i = 0; i < arcadeItems.Count; i++) arcadeItems[i].SetSelected(i == pick);
                CounterPicked = arcadeItems[pick].Key;
                hud.SetPrompt($"{Buttons.Across} choose   {Buttons.Interact} " + (pick == 0 ? "play" : "look closer") + $"   {Buttons.KioskBack} leave");
                var keys = ReadCounter(arcadeItems);
                if (keys.hover >= 0 && (keys.moved || keys.click)) pick = keys.hover;
                if (keys.side != 0) pick = Mathf.Clamp(pick + keys.side, 0, arcadeItems.Count - 1);
                if (keys.back) break;
                if (keys.open || (keys.click && keys.hover >= 0))
                {
                    if (pick == 0)
                    {
                        // The game over everything, as before; then back at the counter, where Combo has a word on how it
                        // went: a whole year shipped, a new best, or (a game played out) another go.
                        var d = Store.Data;
                        int best = d.arcadeBest, bestStreak = d.arcadeBestStreak;
                        if (introduced.Add(pick)) KeeperSay("combo.play");
                        if (machine != null)
                        {
                            hud.SetPrompt("");
                            machine.Open();
                            bool over = false;
                            int weeks = 0;
                            while (Arcade.StreakfallMachine.IsOpen)
                            {
                                var g = machine.Game;
                                if (g != null) { over |= g.Over; weeks = Mathf.Max(weeks, g.WeeksShipped); }
                                yield return null;
                            }
                            game.Player.Frozen = true; // (still at the counter)
                            yield return null; // the Esc that ended the game doesn't also leave the counter
                            RefreshArcadeTags();
                            if (weeks >= Arcade.Streakfall.YearGoal) KeeperSay("combo.year");
                            else if (d.arcadeBest > best || d.arcadeBestStreak > bestStreak) KeeperSay("combo.newbest");
                            else if (over) KeeperSay("combo.again");
                        }
                    }
                    else
                    {
                        if (introduced.Add(pick)) KeeperSay(pick == 1 ? "combo.scores" : "combo.howto");
                        yield return ArcadeCloseUp(pick);
                    }
                }
                yield return null;
            }
            foreach (var item in arcadeItems) item.SetSelected(false);
            KeeperSay(KeeperBye("combo"));
            yield return CounterEnd();
            ArcadeCounterOpen = false;
            CounterText = "";
        }

        IEnumerator ArcadeCloseUp(int index)
        {
            var thing = arcadeItems[index];
            CounterFocus = thing.Key;
            var k = ArcadeKiosk;
            var toward = -thing.transform.forward;
            var held = HeldOver(thing, arcadeItems);
            var from = held + toward * (0.74f * CloseUpFit) + Vector3.up * 0.04f;
            var sheet = index == 1 ? arcadeBoard : arcadeCard;
            sheet.Place(held, from);
            BubbleBesideThing(sheet.Rect);
            yield return CameraTo(from, held, 0.4f);
            var d = Store.Data;
            string title = index == 1 ? "Best" : "How to play";
            string body = index == 1
                ? (d.arcadeBest > 0 ? $"Best game: {d.arcadeBest:N0} contributions\nBest streak: {d.arcadeBestStreak} week{(d.arcadeBestStreak == 1 ? "" : "s")}\n\n" +
                                       "Every commit that falls is one of the city's real open issues. A full row ships a week into the year." : "No games yet. Press PLAY.")
                : Buttons.Pad
                ? $"The d-pad or the left stick: move\n{Buttons.Jump}: turn\nDown: drop faster\n{Buttons.Interact}: drop\n" +
                  $"{Buttons.Pick("", "LB or RB", "L1 or R1")}: stash a commit (once a drop)\n{Buttons.KioskBack} or {Buttons.Pause}: leave the game"
                : "A / D or the arrows: move\nW or Up: turn\nS or Down: drop faster\nSpace: drop\nShift: stash a commit (once a drop)\nBackspace: leave the game\n\n" +
                  "Gamepad: d-pad or stick to move, A to turn, X to drop, LB / RB to stash, B or Start to leave.";
            sheet.ShowNote(title, body);
            CounterText = title + "\n" + body;
            while (ArcadeCounterOpen)
            {
                CloseUpFrame(held, sheet.Rect);
                var keys = ReadCounter(null);
                hud.SetPrompt($"{Buttons.KioskBack} put it back");
                if (keys.back) break;
                yield return null;
            }
            sheet.Hide();
            Focus(null);
            CounterFocus = "";
            CounterText = "";
            BubbleAt(BubbleSpot(k), BubbleScaleCounter);
            CounterView(k, out var back, out var look);
            yield return CameraTo(back, look, 0.35f);
        }
    }
}
