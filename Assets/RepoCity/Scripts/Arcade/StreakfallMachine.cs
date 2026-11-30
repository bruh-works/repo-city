using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity.Arcade
{
    /// <summary>
    /// The STREAKFALL cabinet on the plaza (concept-art piece 1: an upright cabinet with the 53-week graph on its marquee
    /// and a wide SHIFT key for the stash) and its screen (piece 2), drawn with uGUI over everything while he plays. The
    /// falling commits are the city's real open issues. Its best contributions and best streak go in the save. Built
    /// in code, our own; the Less/More Amusement Co. is made up.
    /// Keys: A/D or arrows move, W or Up turns, S or Down drops faster, Space drops, Shift stashes, Backspace leaves (Esc and
    /// a right click too).
    /// Gamepad: D-pad or stick, A turns, X drops, LB/RB stash, B or Start leaves.
    /// </summary>
    public class StreakfallMachine : MonoBehaviour
    {
        // The contribution graph's dark-theme greens: empty, then Less to More.
        public static readonly Color[] Greens =
        {
            new Color32(0x16, 0x1b, 0x22, 255), new Color32(0x0e, 0x44, 0x29, 255), new Color32(0x00, 0x6d, 0x32, 255),
            new Color32(0x26, 0xa6, 0x41, 255), new Color32(0x39, 0xd3, 0x53, 255),
        };
        static readonly Color Ink = new Color(0.78f, 1f, 0.82f), Dim = new Color(0.5f, 0.62f, 0.56f), Amber = new Color(1f, 0.78f, 0.36f);
        const int WellCell = 50, WellGap = 5, YearCell = 12, YearGap = 3, PreviewCell = 20;

        /// <summary>He's at the machine (the run director treats it as an open menu: Esc doesn't pause).</summary>
        public static bool IsOpen { get; private set; }
        /// <summary>For tests: the game being played (null when the machine's off).</summary>
        public Streakfall Game => play;
        public Vector3 Spot { get; private set; }
        /// <summary>The middle of the cabinet's front at the ground, and the way it faces (flat).</summary>
        public Vector3 Front { get; private set; }
        public Vector3 Facing { get; private set; }

        RepoCityGame game;
        Streakfall play;
        GameObject screen;
        Image[,] well;
        Image[,] year;
        Image[] nextCells, stashCells, legend;
        Text header, stats, nowText, nextText, stashText, news, overText;
        Sprite rounded;
        readonly List<(string hash, string message)> commits = new List<(string, string)>();
        float newsUntil, repeatAt;
        int heldDir;
        bool closeRequested;

        /// <summary>For tests: as if these were pressed this frame.</summary>
        public void TestMove(int dx) => play?.Move(dx);
        public void TestDrop() => play?.HardDrop();
        public void TestClose() => closeRequested = true;

        public static StreakfallMachine Create(RepoCityGame owner)
        {
            var go = new GameObject("STREAKFALL");
            var machine = go.AddComponent<StreakfallMachine>();
            machine.game = owner;
            machine.BuildCabinet();
            return machine;
        }

        // ---------- the cabinet ----------

        // Inside its kiosk on the ring (the Nov 24 second batch), at the back on the left, its screen toward the counter;
        // Repo Man plays it from the counter.
        void BuildCabinet()
        {
            var kiosk = game.Runs != null ? game.Runs.ArcadeKiosk : null;
            var kit = new MeshKit();
            var body = new Color(0.035f, 0.045f, 0.06f);
            var edge = Greens[4] * 1.6f;
            kit.Box(new Vector3(0f, 1.0f, 0f), new Vector3(1.1f, 2.0f, 0.9f), body);
            kit.Box(new Vector3(-0.56f, 1.15f, 0f), new Vector3(0.04f, 2.3f, 0.94f), Greens[2] * 1.4f); // side art: the heatmap's glow
            kit.Box(new Vector3(0.56f, 1.15f, 0f), new Vector3(0.04f, 2.3f, 0.94f), Greens[2] * 1.4f);
            kit.Box(new Vector3(0f, 2.2f, -0.05f), new Vector3(1.12f, 0.36f, 0.85f), body);
            // The marquee: a strip of the graph's squares in all five greens.
            for (int i = 0; i < 9; i++)
                for (int j = 0; j < 3; j++)
                    kit.Box(new Vector3(-0.44f + i * 0.11f, 2.1f + j * 0.1f, -0.48f), new Vector3(0.08f, 0.08f, 0.02f), Greens[1 + (i * 3 + j * 5) % 4] * 2.2f);
            kit.Box(new Vector3(0f, 1.48f, -0.43f), new Vector3(0.8f, 0.66f, 0.04f), Quaternion.Euler(-8f, 0f, 0f), Greens[1] * 1.6f); // the screen
            kit.Box(new Vector3(0f, 1.02f, -0.6f), new Vector3(1.0f, 0.1f, 0.4f), Quaternion.Euler(12f, 0f, 0f), body * 1.5f);   // the control panel
            kit.Box(new Vector3(-0.3f, 1.12f, -0.64f), new Vector3(0.05f, 0.14f, 0.05f), Greens[3] * 1.8f);                      // the joystick
            kit.Box(new Vector3(0.08f, 1.08f, -0.66f), new Vector3(0.08f, 0.03f, 0.08f), Greens[4] * 2f);                        // two buttons
            kit.Box(new Vector3(0.22f, 1.08f, -0.66f), new Vector3(0.08f, 0.03f, 0.08f), Amber * 1.6f);
            kit.Box(new Vector3(0f, 1.06f, -0.74f), new Vector3(0.6f, 0.03f, 0.08f), edge);                                       // the wide SHIFT key
            var cabinet = kit.Spawn("STREAKFALL cabinet", transform, game.glowMaterial);
            if (kiosk != null)
            {
                // (its screen is on its -Z side: turned to face out of the kiosk, over the counter)
                cabinet.transform.SetParent(kiosk.transform, false);
                cabinet.transform.localPosition = new Vector3(-0.95f, 0.08f, -0.62f);
                cabinet.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Spot = kiosk.Spot;
                Facing = kiosk.Facing;
                Front = kiosk.Front;
                return;
            }
            var spawn = game.PlazaSpawn;
            var at = new Vector3(spawn.x + 9.5f, 0f, spawn.z + 2.5f);
            var toSpawn = spawn - at;
            toSpawn.y = 0f;
            cabinet.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-toSpawn.normalized));
            cabinet.AddComponent<BoxCollider>();
            Spot = at + toSpawn.normalized * 1.4f;
            Facing = toSpawn.normalized;
            Front = at + Facing * 0.45f;
        }

        /// <summary>E at the STREAKFALL kiosk's counter (on the plaza, not in a run): Combo's counter.</summary>
        public Interaction Use(Vector3 position)
        {
            if (IsOpen || game.InRealCity || game.Inside || game.Runs.Session.InRun || game.Runs.MenuOpen) return null;
            var kiosk = game.Runs.ArcadeKiosk;
            if (kiosk != null ? !kiosk.AtCounter(position) : (position - Spot).sqrMagnitude > 2.2f * 2.2f) return null;
            int best = game.Runs.Store.Data.arcadeBest;
            // At the kiosk: Combo's counter (PLAY, BEST, HOW TO), and the game opens from there.
            return new Interaction { prompt = best > 0 ? $"{Buttons.Interact}  STREAKFALL   (best: {best:N0} contributions)" : $"{Buttons.Interact}  STREAKFALL",
                                     run = kiosk != null ? (System.Action)game.Runs.OpenArcadeCounter : Open };
        }

        // ---------- playing ----------

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            closeRequested = false;
            game.Player.Frozen = true;
            Gather();
            if (screen == null) BuildScreen();
            screen.SetActive(true);
            NewGame();
            GameSounds.Play("toggle");
        }

        void NewGame()
        {
            play = new Streakfall(System.Environment.TickCount, Pick);
            overText.text = "";
            news.text = "";
        }

        void Close()
        {
            Remember();
            IsOpen = false;
            screen.SetActive(false);
            play = null;
            game.Player.Frozen = false;
        }

        // The best game so far goes in the save.
        void Remember()
        {
            if (play == null) return;
            var d = game.Runs.Store.Data;
            bool better = play.Contributions > d.arcadeBest || play.BestStreak > d.arcadeBestStreak;
            d.arcadeBest = Mathf.Max(d.arcadeBest, play.Contributions);
            d.arcadeBestStreak = Mathf.Max(d.arcadeBestStreak, play.BestStreak);
            if (better) game.Runs.Store.Save();
        }

        // The commits: every open issue the city's repos carry ("#1234 Fix the typo"), with a short hash of its own.
        void Gather()
        {
            if (commits.Count > 0) return;
            foreach (var repo in game.city.City.repos)
            {
                if (repo.issues == null) continue;
                foreach (var issue in repo.issues)
                {
                    if (string.IsNullOrEmpty(issue) || !Drawable(issue)) continue;
                    uint h = 2166136261;
                    foreach (char ch in repo.id + issue) h = (h ^ ch) * 16777619;
                    commits.Add((h.ToString("x8").Substring(0, 7), $"{issue}   ({repo.id})"));
                }
            }
            if (commits.Count == 0)
                foreach (var m in new[] { "fix typo", "update README", "bump version", "add tests for the parser", "refactor everything" })
                    commits.Add(("0000000", m));
        }

        (string, string) Pick(System.Random random) => commits[random.Next(commits.Count)];

        // A title the game's fonts can draw in the browser (there's no borrowing the computer's): Latin, punctuation, and
        // Chinese, Japanese or Korean (Repo City Han is cut to the city's own titles). Emoji and other scripts would be blanks.
        static bool Drawable(string text)
        {
            foreach (char c in text)
                if (c > '\u024F' && !(c >= '\u2000' && c <= '\u206F') && !GameFonts.IsHan(c)) return false;
            return true;
        }

        /// <summary>For tests: the falling commit becomes the first one with a Chinese title; its title, or "" if none.</summary>
        public string TestShowHan()
        {
            var han = commits.Find(c => GameFonts.NeedsHan(c.message));
            if (play == null || play.Current == null || han.message == null) return "";
            play.Current.hash = han.hash;
            play.Current.message = han.message;
            return han.message;
        }

        /// <summary>For tests: the font the falling commit's panel draws with.</summary>
        public Font NowFont => nowText != null ? nowText.font : null;

        void Update()
        {
            if (!IsOpen || play == null) return;
            float dt = GameClock.UnscaledDelta;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            var mouse = Mouse.current;
            bool leave = closeRequested || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) ||
                         (mouse != null && mouse.rightButton.wasPressedThisFrame) || // (as at the kiosks' counters)
                         (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
            if (leave) { Close(); return; }
            if (play.Over)
            {
                if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                    (pad != null && pad.buttonSouth.wasPressedThisFrame))
                {
                    Remember();
                    NewGame();
                }
                Draw();
                return;
            }
            // Left and right repeat when held (after a moment), like any machine's joystick.
            int dir = 0;
            if (kb != null) dir += (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1 : 0) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1 : 0);
            if (pad != null) dir += (pad.dpad.right.isPressed || pad.leftStick.x.ReadValue() > 0.5f ? 1 : 0) - (pad.dpad.left.isPressed || pad.leftStick.x.ReadValue() < -0.5f ? 1 : 0);
            dir = Mathf.Clamp(dir, -1, 1);
            if (dir != 0 && dir != heldDir) { play.Move(dir); repeatAt = GameClock.UnscaledTime + 0.17f; }
            else if (dir != 0 && GameClock.UnscaledTime >= repeatAt) { play.Move(dir); repeatAt = GameClock.UnscaledTime + 0.05f; }
            heldDir = dir;
            if ((kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame)) play.Rotate();
            if ((kb != null && (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame)) ||
                (pad != null && (pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame)))
            {
                if (play.Stash()) GameSounds.Play("toggle");
            }
            bool wasClearing = play.Clearing.Count > 0;
            if ((kb != null && kb.spaceKey.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame)) play.HardDrop();
            bool soft = (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed)) || (pad != null && (pad.dpad.down.isPressed || pad.leftStick.y.ReadValue() < -0.5f));
            play.Tick(dt, soft);
            if (!wasClearing && play.Clearing.Count > 0) GameSounds.Play(play.Clearing.Count > 1 ? "merge" : "page");
            if (play.Over) { GameSounds.Play("alarm"); Remember(); }
            Draw();
        }

        // ---------- the screen ----------

        void Draw()
        {
            var d = game.Runs.Store.Data;
            // The well: settled cells, the flashing weeks, the falling commit and where it would land.
            for (int x = 0; x < Streakfall.Width; x++)
                for (int y = 0; y < Streakfall.Height; y++)
                {
                    byte g = play.Grid[x, y];
                    var c = Greens[g];
                    if (play.Clearing.Contains(y)) c = Mathf.Repeat(GameClock.UnscaledTime * 8f, 1f) < 0.5f ? Color.white : Greens[4];
                    well[x, y].color = c;
                }
            var cur = play.Current;
            if (cur != null && !play.Over && play.Clearing.Count == 0)
            {
                int land = play.Y;
                while (play.Fits(cur.cells, play.X, land - 1)) land--;
                foreach (var cell in cur.cells)
                {
                    int gx = play.X + cell.x, gy = land + cell.y;
                    if (gy < Streakfall.Height && play.Grid[gx, gy] == 0) well[gx, gy].color = Color.Lerp(Greens[0], Greens[2], 0.35f);
                }
                for (int i = 0; i < cur.cells.Length; i++)
                {
                    int gx = play.X + cur.cells[i].x, gy = play.Y + cur.cells[i].y;
                    if (gy < Streakfall.Height) well[gx, gy].color = Greens[cur.shades[i]];
                }
            }
            // The year graph: the shipped weeks at its right end, empty squares before them.
            int shipped = play.Year.Count;
            for (int w = 0; w < Streakfall.YearWeeks; w++)
            {
                int k = shipped - Streakfall.YearWeeks + w;
                for (int day = 0; day < 7; day++) year[w, day].color = k >= 0 ? Greens[play.Year[k][day]] : Greens[0];
            }
            header.text = $"{play.Contributions:N0} contributions in the last year";
            stats.text = $"Current streak  {play.Streak}\nBest streak  {Mathf.Max(play.BestStreak, d.arcadeBestStreak)}\n" +
                         $"Weeks shipped  {play.WeeksShipped} / {Streakfall.YearGoal}\nBest  {Mathf.Max(play.Contributions, d.arcadeBest):N0}\n\nLevel {play.Level}";
            for (int i = 0; i < legend.Length; i++) legend[i].color = i < play.Level ? Greens[1 + Mathf.Min(3, i)] : Greens[0];
            GameFonts.Set(nowText, cur != null ? $"git commit {cur.hash}\n{Wrap(cur.message, GameFonts.NeedsHan(cur.message) ? 17 : 30)}" : "");
            ShowPiece(nextCells, play.Next);
            GameFonts.Set(nextText, play.Next != null ? Wrap(play.Next.message, GameFonts.NeedsHan(play.Next.message) ? 17 : 30) : "");
            ShowPiece(stashCells, play.Stashed);
            GameFonts.Set(stashText, play.Stashed != null ? Wrap(play.Stashed.message, GameFonts.NeedsHan(play.Stashed.message) ? 17 : 30) : "(empty)");
            if (play.News.Length > 0) { news.text = play.News; play.News = ""; newsUntil = GameClock.UnscaledTime + 2f; }
            else if (GameClock.UnscaledTime > newsUntil) news.text = "";
            overText.text = play.Over ? $"QUARTER FULL\n{play.Contributions:N0} contributions, {play.WeeksShipped} weeks shipped\n\n{Buttons.Confirm}  Play again      {Buttons.KioskBack}  Leave" : "";
        }

        void ShowPiece(Image[] cells, Streakfall.Commit commit)
        {
            for (int i = 0; i < cells.Length; i++) cells[i].enabled = false;
            if (commit == null) return;
            for (int i = 0; i < commit.cells.Length && i < cells.Length; i++)
            {
                var img = cells[i];
                img.enabled = true;
                img.color = Greens[commit.shades[i]];
                ((RectTransform)img.transform).anchoredPosition = new Vector2(commit.cells[i].x * (PreviewCell + 3), commit.cells[i].y * (PreviewCell + 3));
            }
        }

        static string Wrap(string text, int width)
        {
            var sb = new System.Text.StringBuilder();
            int line = 0, lines = 1;
            foreach (var word in text.Split(' '))
            {
                if (word.Length == 0) continue;
                if (line > 0 && line + 1 + word.Length > width)
                {
                    if (++lines > 3) { sb.Append("..."); break; }
                    sb.Append('\n');
                    line = 0;
                }
                else if (line > 0) { sb.Append(' '); line++; }
                sb.Append(word);
                line += word.Length;
            }
            return sb.ToString();
        }

        void BuildScreen()
        {
            rounded = RoundedSquare();
            screen = new GameObject("STREAKFALL screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            screen.transform.SetParent(transform, false);
            var canvas = screen.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 700;
            var scaler = screen.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            // A solid screen: the plaza, the HUD and the cabinet's own sign stay behind it.
            var back = Box(screen.transform, "Backdrop", Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.055f, 1f));
            back.sprite = null;
            back.type = Image.Type.Simple;
            var rt = back.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;

            MakeText("STREAKFALL", 56, TextAnchor.UpperLeft, new Vector2(-900, 520), new Vector2(600, 80), Greens[4]);
            MakeText("Less/More Amusement Co.   INSERT COIN TO COMMIT", 18, TextAnchor.UpperLeft, new Vector2(-900, 452), new Vector2(700, 30), Dim);
            header = MakeText("", 26, TextAnchor.UpperCenter, new Vector2(0, 520), new Vector2(1000, 40), Ink);

            // The year graph: 53 weeks of 7 days, Sunday on top.
            float yw = Streakfall.YearWeeks * (YearCell + YearGap) - YearGap;
            year = new Image[Streakfall.YearWeeks, 7];
            for (int w = 0; w < Streakfall.YearWeeks; w++)
                for (int day = 0; day < 7; day++)
                    year[w, day] = Box(screen.transform, "Day", new Vector2(-yw / 2f + w * (YearCell + YearGap) + YearCell / 2f, 465 - day * (YearCell + YearGap)),
                                       new Vector2(YearCell, YearCell), Greens[0]);

            // The well: the graph on its side, 7 days across (Sun to Sat), 13 weeks up, this week at the bottom.
            float ww = Streakfall.Width * (WellCell + WellGap) - WellGap;
            float bottom = -470f;
            well = new Image[Streakfall.Width, Streakfall.Height];
            for (int x = 0; x < Streakfall.Width; x++)
            {
                MakeText("SMTWTFS"[x].ToString(), 20, TextAnchor.MiddleCenter, new Vector2(-ww / 2f + x * (WellCell + WellGap) + WellCell / 2f, bottom + Streakfall.Height * (WellCell + WellGap) + 8),
                         new Vector2(40, 26), Dim);
                for (int y = 0; y < Streakfall.Height; y++)
                    well[x, y] = Box(screen.transform, "Cell", new Vector2(-ww / 2f + x * (WellCell + WellGap) + WellCell / 2f, bottom + y * (WellCell + WellGap) + WellCell / 2f),
                                     new Vector2(WellCell, WellCell), Greens[0]);
            }

            // Left: the commit falling now, and the keys. Right: next, the stash, the stats.
            MakeText("NOW", 20, TextAnchor.UpperLeft, new Vector2(-760, 300), new Vector2(420, 30), Dim);
            nowText = MakeText("", 22, TextAnchor.UpperLeft, new Vector2(-760, 270), new Vector2(420, 130), Ink);
            ButtonText.Bind(MakeText("", 18, TextAnchor.UpperLeft, new Vector2(-760, -250), new Vector2(460, 140), Dim), () => Buttons.Pad
                ? $"D-pad or stick  move   {Buttons.Jump}  turn\nDown  faster   {Buttons.Interact}  drop\n{Buttons.Pick("", "LB/RB", "L1/R1")}  stash   {Buttons.KioskBack}  leave"
                : "A/D move   W turn   S faster   Space drop\nShift stash   Backspace leave\n\nGamepad: D-pad, A turn, X drop,\nLB/RB stash, B leave");
            MakeText("NEXT COMMIT", 20, TextAnchor.UpperLeft, new Vector2(330, 300), new Vector2(400, 30), Dim);
            nextCells = Piece(new Vector2(340, 190));
            nextText = MakeText("", 18, TextAnchor.UpperLeft, new Vector2(480, 270), new Vector2(380, 110), Ink);
            ButtonText.Bind(MakeText("", 20, TextAnchor.UpperLeft, new Vector2(330, 120), new Vector2(400, 30), Dim),
                            () => Buttons.Pad ? $"STASH  ({Buttons.Pick("", "LB/RB", "L1/R1")})" : "STASH  (SHIFT)");
            stashCells = Piece(new Vector2(340, 10));
            stashText = MakeText("", 18, TextAnchor.UpperLeft, new Vector2(480, 90), new Vector2(380, 110), Ink);
            stats = MakeText("", 24, TextAnchor.UpperLeft, new Vector2(330, -80), new Vector2(520, 260), Ink);
            // The level: the graph's "Less to More" legend.
            MakeText("Less", 20, TextAnchor.UpperLeft, new Vector2(330, -330), new Vector2(60, 30), Dim);
            legend = new Image[Streakfall.Levels];
            for (int i = 0; i < legend.Length; i++) legend[i] = Box(screen.transform, "Level", new Vector2(408 + i * 26, -342), new Vector2(20, 20), Greens[0]);
            MakeText("More", 20, TextAnchor.UpperLeft, new Vector2(536, -330), new Vector2(60, 30), Dim);
            news = MakeText("", 30, TextAnchor.MiddleCenter, new Vector2(0, -505), new Vector2(900, 44), Greens[4]);
            overText = MakeText("", 40, TextAnchor.MiddleCenter, new Vector2(0, 40), new Vector2(1000, 260), Amber);
            screen.SetActive(false);
        }

        Image[] Piece(Vector2 at)
        {
            var holder = new GameObject("Piece", typeof(RectTransform));
            holder.transform.SetParent(screen.transform, false);
            var rt = (RectTransform)holder.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            var cells = new Image[5];
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = Box(holder.transform, "Cell", Vector2.zero, new Vector2(PreviewCell, PreviewCell), Greens[2]);
                cells[i].rectTransform.pivot = Vector2.zero;
            }
            return cells;
        }

        Image Box(Transform parent, string name, Vector2 at, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        Text MakeText(string text, int size, TextAnchor anchor, Vector2 at, Vector2 box, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(screen.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            var pivot = anchor == TextAnchor.UpperLeft ? new Vector2(0f, 1f) : anchor == TextAnchor.UpperCenter ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
            rt.pivot = pivot;
            rt.anchoredPosition = at;
            rt.sizeDelta = box;
            var t = go.GetComponent<Text>();
            t.font = GameFonts.Latin;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = text;
            return t;
        }

        // The graph's square with rounded corners (a 9-sliced 16 px sprite made here).
        static Sprite RoundedSquare()
        {
            const int n = 16;
            const float r = 4f;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(r - (x + 0.5f), (x + 0.5f) - (n - r)));
                    float dy = Mathf.Max(0f, Mathf.Max(r - (y + 0.5f), (y + 0.5f) - (n - r)));
                    float a = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(5, 5, 5, 5));
        }

        void OnDestroy()
        {
            if (IsOpen) IsOpen = false;
        }
    }
}
