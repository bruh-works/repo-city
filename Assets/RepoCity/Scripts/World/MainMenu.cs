using System;
using System.Collections.Generic;
using System.Text;
using RepoCity.Run;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The title screen (New Game, Controls, Credits, Quit) over the live city, and the pause menu (Esc or Start):
    /// Resume, Return to Repo City (during a run: it asks first), Logbook, Controls, Music, Back to Title. Built in code,
    /// like the HUD. Works with the mouse, the keyboard
    /// (arrows or WASD, Enter) and a gamepad (d-pad or stick, A to choose, B to go back).
    /// The Logbook (also L during play): one entry per run or visit to a real city, newest first; each with its whole
    /// brief, what was seen on the way, every line Contribution Man said, the report and what it opened.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public Action onNewGame, onResume, onBackToTitle, onQuit;
        /// <summary>The title's Credits: the end credits roll (CreditsRoll); RepoCityGame plays it, then shows the title.</summary>
        public Action onCredits;
        /// <summary>New Game over a save with progress, once it's confirmed: the save is erased (the Records stay).</summary>
        public Action onStartOver;
        /// <summary>Whether there's a save to continue (a run played or a mission done); RepoCityGame sets it.</summary>
        public Func<bool> hasProgress;
        /// <summary>Return to Repo City, once it's confirmed (the run ends, nothing from it kept); and whether the pause
        /// menu offers it (a run under way). RepoCityGame sets both.</summary>
        public Action onReturnToCity;
        public Func<bool> canReturn;

        static readonly Color Ink = new Color(0.79f, 0.97f, 0.83f);
        static readonly Color Dim = new Color(0.55f, 0.65f, 0.7f);
        static readonly Color Green = new Color(0.224f, 0.827f, 0.325f);

        Font font;
        GameObject backdrop, title, controls, pause, confirm, returnConfirm, returnFree;
        Selectable titleFirst, pauseFirst, controlsBack, confirmCancel, returnButton, returnCancel, returnFreeCancel;
        Selectable[] pauseButtons;
        Selectable continueButton, newGameButton, controlsButton, creditsButton, quitButton;
        bool controlsFromPause;

        public bool IsOpen => backdrop.activeSelf;
        public bool InSubPanel => controls.activeSelf || logbook.activeSelf || confirm.activeSelf || returnConfirm.activeSelf || returnFree.activeSelf;
        /// <summary>For tests: the title offers Continue (there's a save), and New Game's question is up.</summary>
        public bool ContinueShown => title.activeSelf && continueButton.gameObject.activeSelf;
        public bool ConfirmOpen => confirm.activeSelf;
        /// <summary>For tests: the pause menu offers Return to Repo City; its question is up, and what the question says.</summary>
        public bool ReturnShown => pause.activeSelf && returnButton.gameObject.activeSelf;
        public bool ReturnConfirmOpen => returnConfirm.activeSelf || returnFree.activeSelf;
        /// <summary>For tests: the question up is free roam's (Head home?), not a run's.</summary>
        public bool ReturnFreeOpen => returnFree.activeSelf;
        /// <summary>Whether Return to Repo City is free roam's (its own question: nothing's at stake), not a run's.</summary>
        public Func<bool> returnFreeRoam;
        public string ReturnConfirmText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (var t in (returnFree.activeSelf ? returnFree : returnConfirm).GetComponentsInChildren<Text>(true)) sb.Append(t.text).Append('\n');
                return sb.ToString();
            }
        }

        public static MainMenu Create(string bakedLine)
        {
            var go = new GameObject("Menu");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            var menu = go.AddComponent<MainMenu>();
            menu.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            menu.Build(go.transform, bakedLine);
            return menu;
        }

        void Build(Transform root, string bakedLine)
        {
            // A dark band down the left, so the text reads over the city.
            backdrop = Panel(root, "Backdrop", new Color(0.004f, 0.016f, 0.03f, 0.8f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(1060f, 0f));
            backdrop.GetComponent<Image>().raycastTarget = false;
            // Fade its right edge out instead of stopping at a hard line.
            const int strips = 12;
            for (int i = 0; i < strips; i++)
            {
                var strip = Panel(backdrop.transform, "Fade", new Color(0.004f, 0.016f, 0.03f, 0.8f * (1f - (i + 1f) / (strips + 1f))),
                                  new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(24f, 0f));
                ((RectTransform)strip.transform).anchoredPosition = new Vector2(i * 24f, 0f);
                strip.GetComponent<Image>().raycastTarget = false;
            }

            // Title screen.
            title = Group(backdrop.transform, "Title");
            Label(title.transform, "REPO CITY", 124, Green, new Vector2(150, 250));
            Label(title.transform, "A night city of 1,000 live GitHub repos", 34, Ink, new Vector2(156, 170));
            Label(title.transform, "Contribution Man flags the bugs. You fix them.", 26, Dim, new Vector2(156, 122));
            continueButton = Button(title.transform, "Continue", new Vector2(156, 20), () => onNewGame?.Invoke());
            newGameButton = Button(title.transform, "New Game", new Vector2(156, 20), NewGamePressed);
            controlsButton = Button(title.transform, "Controls", new Vector2(156, -70), () => ShowControls(false));
            creditsButton = Button(title.transform, "Credits", new Vector2(156, -160), CreditsPressed);
            if (Application.platform != RuntimePlatform.WebGLPlayer)
                quitButton = Button(title.transform, "Quit", new Vector2(156, -250), () => onQuit?.Invoke());
            Label(title.transform, bakedLine, 20, Dim, new Vector2(156, -410));
            Label(title.transform, "GitHub Game Off 2026  ·  theme: SHIFT", 20, Dim, new Vector2(156, -440));
            LayoutTitle();

            // New Game over a save: it asks first.
            confirm = Group(backdrop.transform, "Start over");
            Label(confirm.transform, "START OVER?", 72, Green, new Vector2(150, 230));
            Label(confirm.transform, "New Game erases this save: the story so far, the score, upgrades and stash,", 28, Ink, new Vector2(156, 140));
            Label(confirm.transform, "the Archive and the Logbook's pages.", 28, Ink, new Vector2(156, 100));
            Label(confirm.transform, "Every story you've finished stays in the Logbook's Records.", 28, Dim, new Vector2(156, 46));
            var erase = Button(confirm.transform, "Erase and start", new Vector2(156, -60), () => onStartOver?.Invoke());
            confirmCancel = Button(confirm.transform, "Keep my save", new Vector2(156, -150), ShowTitle);
            Chain(erase, confirmCancel);

            // Controls.
            controls = Group(backdrop.transform, "Controls");
            Label(controls.transform, "CONTROLS", 64, Green, new Vector2(150, 360));
            // The keyboard's column, and the pad's: the family in the player's hands (or plugged in), both with none.
            string[,] rows =
            {
                // what, the keyboard and mouse, an Xbox pad, a PlayStation pad, both (no pad yet)
                { "", "Keyboard and mouse", "Xbox pad", "PlayStation pad", "Xbox / PlayStation pad" },
                { "Move", "W A S D", "Left stick", "Left stick", "Left stick" },
                { "Look", "Mouse (click to grab it)", "Right stick", "Right stick", "Right stick" },
                { "Sprint, board boost", "Shift", "Click the stick, or RT", "Click the stick, or R2", "Click the stick, or RT / R2" },
                { "Walk slowly", "Ctrl", "Tilt the stick part way", "Tilt the stick part way", "Tilt the stick part way" },
                { "Jump", "Space", "A", "Cross", "A / Cross" },
                { "Hoverboard", "H", "Y", "Triangle", "Y / Triangle" },
                { "Enter, fix, pick up, listen", "E", "X", "Square", "X / Square" },
                { "Extract (in the ring)", "Hold Shift", "Hold RT", "Hold R2", "Hold RT / R2" },
                { "Call an uplink home (free roam)", "Hold U", "Hold D-pad up", "Hold D-pad up", "Hold D-pad up" },
                { "Silence a mast", "Hold E", "Hold X", "Hold Square", "Hold X / Square" },
                { "Revert pulse (missions)", "F", "RB", "R1", "RB / R1" },
                { "Patch Module (missions)", "R", "LB", "L1", "LB / L1" },
                { "Tool circle (when one's of use)", "Q, or click its middle", "LT", "L2", "LT / L2" },
                { "Dispatch: tabs, loadout", "A / D, L", "D-pad, or LB / RB", "D-pad, or L1 / R1", "D-pad, or LB / RB" },
                { "Pick a floor", "W/S or 0-9, then E", "D-pad, then A", "D-pad, then Cross", "D-pad, then A / Cross" },
                { "Consoles: press, turn", "Click it, or move and E", "D-pad, then A", "D-pad, then Cross", "D-pad, then A / Cross" },
                { "Consoles: undo, hint", "Right click or Z, H", "LB, RB", "L1, R1", "LB, RB / L1, R1" },
                { "Map, set a waypoint", "M or Tab, then click", "View, then A", "Create, then Cross", "View / Create, then A / Cross" },
                { "Logbook: briefs, reports", "L, or pause", "Start, then Logbook", "Options, then Logbook", "Start / Options, then Logbook" },
                { "Search the map", "/ on the map, then type", "View, then RB", "Create, then R1", "View / Create, then RB / R1" },
                { "Pause", "Esc", "Start", "Options", "Start / Options" },
                { "Frame rate", "F3", "", "", "" },
            };
            for (int r = 0; r < rows.GetLength(0); r++)
            {
                int row = r;
                for (int c = 0; c < 2; c++)
                    Label(controls.transform, rows[r, c], 24, r == 0 ? Dim : (c == 0 ? Ink : Green), new Vector2(156 + c * 300, 292 - r * 26));
                ButtonText.Bind(Label(controls.transform, "", 24, r == 0 ? Dim : Green, new Vector2(156 + 2 * 300, 292 - r * 26)), () => PadCell(rows, row));
            }
            Label(controls.transform, "Dispatch, the green kiosk in the middle of the plaza, sends you on missions. Fix or find what it asks,", 22, Dim, new Vector2(156, -322));
            ButtonText.Bind(Label(controls.transform, "", 22, Dim, new Vector2(156, -352)),
                            () => $"then hold {Buttons.Shift} in an uplink's ring till its bar fills, and stay till the push ends. Free roam has no clock.");
            controlsBack = Button(controls.transform, "Back", new Vector2(156, -425), () => { if (controlsFromPause) ShowPause(); else ShowTitle(); });

            // Pause. Return to Repo City shows only during a run or in free roam (LayoutPause).
            pause = Group(backdrop.transform, "Pause");
            Label(pause.transform, "PAUSED", 72, Green, new Vector2(150, 200));
            var resume = Button(pause.transform, "Resume", new Vector2(156, 60), () => onResume?.Invoke());
            returnButton = Button(pause.transform, "Return to Repo City", new Vector2(156, -30), ReturnPressed);
            var openLog = Button(pause.transform, "Logbook", new Vector2(156, -30), () => ShowLogbook(false));
            var pauseControls = Button(pause.transform, "Controls", new Vector2(156, -120), () => ShowControls(true));
            Selectable musicToggle = null;
            musicToggle = Button(pause.transform, MusicLabel, new Vector2(156, -210), () =>
            {
                GameMusic.On = !GameMusic.On;
                musicToggle.GetComponentInChildren<Text>().text = MusicLabel;
            });
            var toTitle = Button(pause.transform, "Back to Title", new Vector2(156, -300), () => onBackToTitle?.Invoke());
            pauseButtons = new[] { resume, returnButton, openLog, pauseControls, musicToggle, toTitle };
            pauseFirst = resume;

            // Return to Repo City's question: going home mid-run keeps nothing from it. Keep going is chosen first.
            returnConfirm = Group(backdrop.transform, "Return to Repo City");
            Label(returnConfirm.transform, "RETURN TO REPO CITY?", 64, Green, new Vector2(150, 230));
            Label(returnConfirm.transform, "You'll be back on the plaza at once. Nothing from this mission is kept:", 28, Ink, new Vector2(156, 140));
            Label(returnConfirm.transform, "what you carry, its score and pages, and anything you did out there.", 28, Ink, new Vector2(156, 100));
            Label(returnConfirm.transform, "Your loadout goes back to the stash, and the mission stays open in Dispatch.", 28, Dim, new Vector2(156, 46));
            var goHome = Button(returnConfirm.transform, "Return to Repo City", new Vector2(156, -60), () => onReturnToCity?.Invoke());
            returnCancel = Button(returnConfirm.transform, "Keep going", new Vector2(156, -150), ShowPause);
            Chain(goHome, returnCancel);

            // In free roam (the Nov 26 evening playtest, item 4): going home keeps everything. Keep exploring is chosen first.
            returnFree = Group(backdrop.transform, "Head home");
            Label(returnFree.transform, "HEAD HOME?", 64, Green, new Vector2(150, 230));
            Label(returnFree.transform, "Free roam keeps what you found.", 28, Ink, new Vector2(156, 140));
            var freeHome = Button(returnFree.transform, "Return to Repo City", new Vector2(156, -60), () => onReturnToCity?.Invoke());
            returnFreeCancel = Button(returnFree.transform, "Keep exploring", new Vector2(156, -150), ShowPause);
            Chain(freeHome, returnFreeCancel);

            BuildLogbook(root);
        }

        static string MusicLabel => GameMusic.On ? "Music: On" : "Music: Off";

        /// <summary>For a phone's thumb (TouchControls): the menu buttons taller (70 to 86, as the space between them allows)
        /// and wider, their words bigger, the Logbook's rows and tabs a little taller. Nothing moves: a phone held sideways
        /// has no height to spare (the menus already fill it).</summary>
        public void ForThumbs()
        {
            if (thumbs) return;
            thumbs = true;
            foreach (var b in GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                var rt = (RectTransform)b.transform;
                float h = rt.sizeDelta.y;
                if (Mathf.Approximately(h, 70f)) rt.sizeDelta = new Vector2(rt.sizeDelta.x + 40f, 86f);
                else if (Mathf.Approximately(h, 68f)) rt.sizeDelta = new Vector2(rt.sizeDelta.x, 74f);
                else if (Mathf.Approximately(h, 56f)) rt.sizeDelta = new Vector2(rt.sizeDelta.x + 20f, 66f);
                else continue;
                foreach (var t in b.GetComponentsInChildren<Text>(true))
                    if (t.fontSize == 38) t.fontSize = 44;
                    else if (t.fontSize == 30) t.fontSize = 34;
            }
        }
        bool thumbs;
        /// <summary>For tests: the menu's buttons are a thumb's size.</summary>
        public bool ForThumbsOn => thumbs;

        // A cell of the Controls' pad column: the family in the player's hands, else the one plugged in, else both (and a
        // PlayStation 4 pad's Share where the 5's has Create).
        static string PadCell(string[,] rows, int row)
        {
            Hands? family = Buttons.Pad ? Buttons.Showing : Buttons.Plugged;
            if (family == Hands.Xbox) return rows[row, 2];
            if (family == Hands.PlayStation) return Buttons.Showing == Hands.PlayStation ? rows[row, 3].Replace("Create", Buttons.Map) : rows[row, 3];
            return rows[row, 4];
        }

        public void ShowTitle()
        {
            LayoutTitle();
            Show(title, titleFirst);
        }

        // The title's buttons, top down: Continue when there's a save to continue, New Game, Controls, Credits (and Quit).
        void LayoutTitle()
        {
            bool cont = hasProgress?.Invoke() ?? false;
            continueButton.gameObject.SetActive(cont);
            var list = new List<Selectable>();
            if (cont) list.Add(continueButton);
            list.Add(newGameButton);
            list.Add(controlsButton);
            list.Add(creditsButton);
            if (quitButton != null) list.Add(quitButton);
            for (int i = 0; i < list.Count; i++) ((RectTransform)list[i].transform).anchoredPosition = new Vector2(156, 20 - i * 90);
            Chain(list.ToArray());
            titleFirst = list[0];
        }

        /// <summary>The title's New Game: straight in on a new save; over one with progress, it asks first (it erases it).</summary>
        public void NewGamePressed()
        {
            if (hasProgress?.Invoke() ?? false) Show(confirm, confirmCancel);
            else onNewGame?.Invoke();
        }
        public void ShowPause()
        {
            LayoutPause();
            Show(pause, pauseFirst);
        }

        // The pause menu's buttons, top down; Return to Repo City only while a run is under way.
        void LayoutPause()
        {
            bool back = canReturn?.Invoke() ?? false;
            returnButton.gameObject.SetActive(back);
            var list = new List<Selectable>();
            foreach (var b in pauseButtons) if (b != returnButton || back) list.Add(b);
            for (int i = 0; i < list.Count; i++) ((RectTransform)list[i].transform).anchoredPosition = new Vector2(156, 60 - i * 90);
            Chain(list.ToArray());
        }

        /// <summary>The pause menu's Return to Repo City: it asks first.</summary>
        public void ReturnPressed()
        {
            if (returnFreeRoam?.Invoke() == true) Show(returnFree, returnFreeCancel);
            else Show(returnConfirm, returnCancel);
        }

        /// <summary>For tests: answer Return to Repo City's question (true: home, nothing kept; false: Keep going).</summary>
        public void AnswerReturn(bool go)
        {
            if (go) onReturnToCity?.Invoke();
            else ShowPause();
        }
        /// <summary>The title's Credits (and tests): the end credits roll.</summary>
        public void CreditsPressed() => onCredits?.Invoke();

        void ShowControls(bool fromPause)
        {
            controlsFromPause = fromPause;
            Show(controls, controlsBack);
        }

        public void Hide()
        {
            backdrop.SetActive(false);
            logbook.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        /// <summary>B or Esc inside Controls or the Logbook: back to the screen that opened it (the Logbook opened
        /// with L goes straight back to play).</summary>
        public void Back()
        {
            if (controls.activeSelf) { if (controlsFromPause) ShowPause(); else ShowTitle(); }
            else if (confirm.activeSelf) ShowTitle();
            else if (returnConfirm.activeSelf || returnFree.activeSelf) ShowPause();
            else if (logbook.activeSelf) { if (logbookFromKey) onResume?.Invoke(); else ShowPause(); }
        }

        void Show(GameObject group, Selectable first)
        {
            backdrop.SetActive(true);
            foreach (var g in new[] { title, controls, pause, logbook, confirm, returnConfirm, returnFree }) g.SetActive(g == group);
            EventSystem.current?.SetSelectedGameObject(first != null ? first.gameObject : null);
        }

        // ---------- the Logbook ----------

        /// <summary>Where the Logbook's entries come from, oldest first (RunDirector.Logbook), and its Records of finished
        /// stories (RunDirector.Records); RepoCityGame sets them.</summary>
        public Func<List<LogEntry>> logbookSource;
        public Func<List<FinishRecord>> recordsSource;

        const int LogRows = 9;
        // His name in the Logbook, in his comm box's cyan (CommBox.Cyan); the headings in the game's green.
        const string HisName = "<color=#80e3ff>Contribution Man:</color>";
        static readonly System.Text.RegularExpressions.Regex HisLine = new System.Text.RegularExpressions.Regex("(?m)^Contribution Man:");

        GameObject logbook;
        readonly List<Image> logRows = new List<Image>();
        readonly List<Text> logTitles = new List<Text>(), logSubs = new List<Text>();
        Text logText, logCount;
        RectTransform logList;
        ScrollRect logScroll;
        readonly List<LogEntry> logEntries = new List<LogEntry>(); // newest first
        readonly List<FinishRecord> logRecords = new List<FinishRecord>(); // newest first
        int logSel, logFirst, logMode; // logMode: 0 the pages, 1 the Records
        bool logbookFromKey;
        Image tabPages, tabRecords;

        public bool LogbookOpen => logbook != null && logbook.activeSelf;
        /// <summary>For tests: the entry showing, its index (0 the newest), and how many there are.</summary>
        public string LogbookText => logText != null ? logText.text : "";
        public int LogbookSelected => logSel;
        public int LogbookCount => logMode == 0 ? logEntries.Count : logRecords.Count;
        /// <summary>For tests: 0 the pages showing, 1 the Records.</summary>
        public int LogbookMode => logMode;
        /// <summary>For tests: how far down the entry is scrolled (0 the top, 1 the bottom), and whether it's longer than the page.</summary>
        public float LogbookScrolled => logScroll != null ? 1f - logScroll.verticalNormalizedPosition : 0f;
        public bool LogbookScrolls => logScroll != null && logScroll.content.rect.height > logScroll.viewport.rect.height + 1f;

        /// <summary>The Logbook, from the pause menu (or with L during play: then Back resumes).</summary>
        public void ShowLogbook(bool fromKey)
        {
            logbookFromKey = fromKey;
            logEntries.Clear();
            var all = logbookSource?.Invoke();
            if (all != null) for (int i = all.Count - 1; i >= 0; i--) logEntries.Add(all[i]);
            logRecords.Clear();
            var records = recordsSource?.Invoke();
            if (records != null) for (int i = records.Count - 1; i >= 0; i--) logRecords.Add(records[i]);
            Show(logbook, null);
            SetLogbookMode(0);
        }

        /// <summary>The Logbook's pages (0) or its Records of finished stories (1): A/D, LB/RB or a click on the tab.</summary>
        public void SetLogbookMode(int mode)
        {
            logMode = Mathf.Clamp(mode, 0, 1);
            logFirst = 0;
            if (tabPages != null) tabPages.color = logMode == 0 ? new Color(0.08f, 0.36f, 0.16f, 0.95f) : new Color(0.03f, 0.05f, 0.07f, 0.85f);
            if (tabRecords != null) tabRecords.color = logMode == 1 ? new Color(0.08f, 0.36f, 0.16f, 0.95f) : new Color(0.03f, 0.05f, 0.07f, 0.85f);
            SelectEntry(0);
        }

        /// <summary>For tests and the list's rows: show this entry (0 the newest).</summary>
        public void SelectEntry(int index)
        {
            int count = LogbookCount;
            logSel = Mathf.Clamp(index, 0, Mathf.Max(0, count - 1));
            if (logSel < logFirst) logFirst = logSel;
            if (logSel >= logFirst + LogRows) logFirst = logSel - LogRows + 1;
            if (TouchControls.Phone) // (no wheel on a finger: the rows at the list's edges scroll it a row)
            {
                if (logSel == logFirst + LogRows - 1 && logSel < count - 1) logFirst++;
                else if (logSel == logFirst && logFirst > 0) logFirst--;
            }
            for (int i = 0; i < LogRows; i++)
            {
                int n = logFirst + i;
                bool there = n < count;
                logRows[i].gameObject.SetActive(there);
                if (!there) continue;
                logRows[i].color = n == logSel ? new Color(0.08f, 0.36f, 0.16f, 0.95f) : new Color(0.03f, 0.05f, 0.07f, 0.85f);
                if (logMode == 0)
                {
                    var e = logEntries[n];
                    logTitles[i].text = e.title;
                    logSubs[i].text = $"{e.city}   ·   {e.when}{(e.report.Length == 0 ? "   ·   in progress" : "")}";
                }
                else
                {
                    var r = logRecords[n];
                    logTitles[i].text = $"Story {r.number}: {(r.ending == "published" ? "published page 14" : "kept the rumor")}";
                    logSubs[i].text = $"Finished {r.finished}   ·   {(r.playSeconds > 0f ? Played(r.playSeconds) : "time not counted")}";
                }
            }
            logCount.text = count == 0 ? "" : $"{logSel + 1} of {count}";
            if (logMode == 0)
                logText.text = count == 0
                    ? "Nothing here yet.\n\nEvery run, and every visit to a real city, gets a page: Contribution Man's whole brief, what you found on the way, everything he said, and the report when you get home."
                    : EntryText(logEntries[logSel]);
            else
                logText.text = count == 0
                    ? "No finished stories yet.\n\nFinish mission 8, and the story's record goes here: when you finished, the ending you chose, how long it took and what you did along the way. New Game keeps it."
                    : RecordText(logRecords[logSel]);
            Canvas.ForceUpdateCanvases();
            logScroll.verticalNormalizedPosition = 1f;
        }

        // One entry, the way the Logbook shows it: the title and where and when, then its brief, what was seen on the way,
        // what he said, the report (the commit log or the loss report as it was) and what it opened.
        static string EntryText(LogEntry e)
        {
            var sb = new StringBuilder();
            sb.Append($"<size=34><color=#39d353>{e.title}</color></size>\n");
            sb.Append($"<color=#8ca6b3>{e.city}   ·   {e.when}</color>\n");
            void Section(string name) => sb.Append($"\n<color=#39d353>{name}</color>\n");
            if (e.brief.Length > 0) { Section("BRIEF"); sb.Append(HisLine.Replace(e.brief.TrimEnd(), HisName)).Append('\n'); }
            if (e.notes.Count > 0)
            {
                Section("ON THE WAY");
                foreach (var n in e.notes) sb.Append(n).Append("\n\n");
            }
            if (e.said.Count > 0)
            {
                Section("WHAT HE SAID");
                foreach (var s in e.said) sb.Append($"{HisName} \"{s}\"\n");
            }
            Section("REPORT");
            sb.Append(e.report.Length > 0 ? HisLine.Replace(e.report, HisName) : "<color=#8ca6b3>Still out there: the report comes when you're home.</color>").Append('\n');
            if (e.unlocked.Length > 0 && !e.report.Contains("Unlocked:")) { Section("UNLOCKED"); sb.Append($"<color=#ffd27a>{e.unlocked}</color>\n"); }
            return sb.ToString().TrimEnd();
        }

        // A finished story, the way the Records show it: when, the ending chosen, how long it took, what was done on the way.
        static string RecordText(FinishRecord r)
        {
            var sb = new StringBuilder();
            sb.Append($"<size=34><color=#39d353>Story {r.number}</color></size>\n");
            sb.Append($"<color=#8ca6b3>{(r.started.Length > 0 ? $"Began {r.started}   ·   " : "")}Finished {r.finished}</color>\n");
            void Section(string name) => sb.Append($"\n<color=#39d353>{name}</color>\n");
            Section("THE ENDING");
            sb.Append(r.ending == "published"
                ? $"Published page 14: \"{StoryLines.Get("m8.commit.a")}\". Everyone can read the end of the sentence.\n"
                : $"Kept the rumor: \"{StoryLines.Get("m8.commit.b")}\". Page 14 stayed in the Archive.\n");
            Section("TIME");
            sb.Append(r.playSeconds > 0f ? $"{Played(r.playSeconds)} played\n" : "Not counted: this save began before the game kept time.\n");
            Section("ALONG THE WAY");
            sb.Append($"Missions: {r.missions} of {MissionBook.All.Count}, in {r.runs} run{(r.runs == 1 ? "" : "s")} ({r.extractions} extracted, {Mathf.Max(0, r.runs - r.extractions)} lost)\n");
            sb.Append($"Score: {r.score:N0}   ·   upgrades bought: {r.upgrades} of {r.upgradesAll}\n");
            sb.Append($"Side missions: {r.sides} of {r.sidesAll}\n");
            sb.Append($"Grounded masts silenced: {r.masts}\n");
            sb.Append($"Archive entries: {r.archive}\n");
            sb.Append($"Consoles solved without a hint: {r.noHint}\n");
            sb.Append($"STREAKFALL best: {r.arcadeBest:N0} contributions, a streak of {r.arcadeStreak}\n");
            return sb.ToString().TrimEnd();
        }

        // Hours and minutes ("1 h 12 min"), or minutes.
        static string Played(float seconds)
        {
            int minutes = Mathf.Max(1, Mathf.RoundToInt(seconds / 60f));
            return minutes >= 60 ? $"{minutes / 60} h {minutes % 60} min" : $"{minutes} min";
        }

        // A tab at the Logbook's top (Pages, Records).
        Image LogTab(string text, Vector2 at, Action onClick)
        {
            var go = new GameObject($"Tab: {text}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(logbook.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(200f, 56f);
            var b = go.GetComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
            Label(go.transform, text, 30, Ink, new Vector2(26f, 0f));
            return go.GetComponent<Image>();
        }

        void BuildLogbook(Transform root)
        {
            // Its own page over the whole screen (the backdrop is only the left band).
            logbook = Group(root, "Logbook");
            var page = Panel(logbook.transform, "Page", new Color(0.004f, 0.016f, 0.03f, 0.985f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero);
            page.GetComponent<Image>().raycastTarget = false;
            Label(logbook.transform, "LOGBOOK", 64, Green, new Vector2(150, 445));
            tabPages = LogTab("Pages", new Vector2(560f, 445f), () => SetLogbookMode(0));
            tabRecords = LogTab("Records", new Vector2(780f, 445f), () => SetLogbookMode(1));
            ButtonText.Bind(Label(logbook.transform, "", 21, Dim, new Vector2(156, 385)), () => Buttons.Pad
                ? $"D-pad or stick: pick      {Buttons.Pick("", "LB/RB", "L1/R1")}: Pages, Records      Right stick: read      {Buttons.Back}: back"
                : "W/S or d-pad: pick      A/D or LB/RB: Pages, Records      Wheel, PgUp/PgDn or right stick: read      Esc or B: back");

            // The list: the newest first, nine at a time.
            var list = new GameObject("List", typeof(RectTransform));
            list.transform.SetParent(logbook.transform, false);
            logList = (RectTransform)list.transform;
            logList.anchorMin = logList.anchorMax = new Vector2(0f, 0.5f);
            logList.pivot = new Vector2(0f, 1f);
            logList.anchoredPosition = new Vector2(150f, 336f);
            logList.sizeDelta = new Vector2(580f, LogRows * 76f);
            for (int i = 0; i < LogRows; i++)
            {
                int row = i;
                var go = new GameObject($"Page {i}", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(list.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(0f, -i * 76f);
                rt.sizeDelta = new Vector2(580f, 68f);
                var b = go.GetComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.onClick.AddListener(() => SelectEntry(logFirst + row));
                logRows.Add(go.GetComponent<Image>());
                var t = Label(go.transform, "", 26, Ink, new Vector2(20f, 13f));
                var s = Label(go.transform, "", 19, Dim, new Vector2(20f, -17f));
                foreach (var x in new[] { t, s })
                {
                    x.horizontalOverflow = HorizontalWrapMode.Wrap;
                    x.verticalOverflow = VerticalWrapMode.Truncate;
                    x.rectTransform.sizeDelta = new Vector2(545f, x.fontSize * 1.35f);
                }
                logTitles.Add(t);
                logSubs.Add(s);
            }
            logCount = Label(logbook.transform, "", 20, Dim, new Vector2(156, -372));
            var back = Button(logbook.transform, "Back", new Vector2(150, -448), Back);
            back.navigation = new Navigation { mode = Navigation.Mode.None };

            // The page: a scrolling text on the right (the wheel scrolls it; keys and the stick in Update).
            var frame = Panel(logbook.transform, "Entry", new Color(0.02f, 0.06f, 0.04f, 0.9f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero);
            var frt = (RectTransform)frame.transform;
            frt.offsetMin = new Vector2(780f, 92f);
            frt.offsetMax = new Vector2(-70f, -204f);
            frame.GetComponent<Image>().raycastTarget = false;
            frame.AddComponent<Outline>().effectColor = new Color(Green.r, Green.g, Green.b, 0.35f);
            var view = new GameObject("View", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            view.transform.SetParent(frame.transform, false);
            var vrt = (RectTransform)view.transform;
            vrt.anchorMin = Vector2.zero; vrt.anchorMax = Vector2.one;
            vrt.offsetMin = new Vector2(30f, 22f); vrt.offsetMax = new Vector2(-30f, -22f);
            view.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // catches the wheel
            var content = new GameObject("Text", typeof(RectTransform));
            content.transform.SetParent(view.transform, false);
            var crt = (RectTransform)content.transform;
            crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(0.5f, 1f);
            crt.sizeDelta = Vector2.zero;
            logText = content.AddComponent<Text>();
            logText.font = font;
            logText.fontSize = 23;
            logText.lineSpacing = 1.12f;
            logText.color = Ink;
            logText.supportRichText = true;
            logText.alignment = TextAnchor.UpperLeft;
            logText.horizontalOverflow = HorizontalWrapMode.Wrap;
            logText.verticalOverflow = VerticalWrapMode.Overflow;
            logText.raycastTarget = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            logScroll = view.GetComponent<ScrollRect>();
            logScroll.viewport = vrt;
            logScroll.content = crt;
            logScroll.horizontal = false;
            logScroll.movementType = ScrollRect.MovementType.Clamped;
            logScroll.scrollSensitivity = 36f;
            logScroll.inertia = false;
        }

        /// <summary>For tests: scroll the page as Page Down would (negative: up).</summary>
        public void ScrollEntry(float pages)
        {
            var content = logScroll.content;
            float view = logScroll.viewport.rect.height, extra = content.rect.height - view;
            if (extra <= 1f) return;
            logScroll.verticalNormalizedPosition = Mathf.Clamp01(logScroll.verticalNormalizedPosition - pages * view / extra);
        }

        void Update()
        {
            if (!LogbookOpen) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            int move = 0;
            if (kb != null)
            {
                if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) move--;
                if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) move++;
            }
            if (pad != null)
            {
                if (Buttons.NavUp) move--; // (the d-pad or the stick, repeating while held)
                if (Buttons.NavDown) move++;
            }
            // The wheel over the list moves through it (over the page, the page scrolls itself).
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f && RectTransformUtility.RectangleContainsScreenPoint(logList, mouse.position.ReadValue(), null)) move -= (int)Mathf.Sign(wheel);
            }
            if (move != 0 && LogbookCount > 0) SelectEntry(logSel + move);
            // Pages or Records: A/D, the arrows left and right, the shoulders or the d-pad's sides.
            bool switchTab = (kb != null && (kb.aKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)) ||
                             (pad != null && (pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame));
            if (switchTab) SetLogbookMode(1 - logMode);
            // Reading: Page Up / Page Down a page at a time, the right stick smoothly (paused: unscaled time).
            float pages = 0f;
            if (kb != null)
            {
                if (kb.pageUpKey.wasPressedThisFrame) pages -= 0.9f;
                if (kb.pageDownKey.wasPressedThisFrame) pages += 0.9f;
                if (kb.homeKey.wasPressedThisFrame) pages -= 1000f;
                if (kb.endKey.wasPressedThisFrame) pages += 1000f;
            }
            float stick = pad != null ? -pad.rightStick.ReadValue().y : 0f;
            if (Mathf.Abs(stick) > 0.2f) pages += stick * GameClock.UnscaledDelta * 1.6f;
            if (pages != 0f) ScrollEntry(pages);
        }

        // ---------- building blocks ----------

        static GameObject Group(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.SetActive(false);
            return go;
        }

        static GameObject Panel(Transform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            return go;
        }

        Text Label(Transform parent, string text, int size, Color color, Vector2 leftMiddle, float height = 0f)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.text = text;
            t.alignment = height > 0f ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = height > 0f ? new Vector2(0f, 1f) : new Vector2(0f, 0.5f);
            rt.anchoredPosition = leftMiddle;
            rt.sizeDelta = new Vector2(1000f, height > 0f ? height : size * 1.4f);
            return t;
        }

        Selectable Button(Transform parent, string text, Vector2 leftMiddle, Action onClick)
        {
            var go = new GameObject($"Button: {text}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = leftMiddle;
            rt.sizeDelta = new Vector2(420f, 70f);
            var image = go.GetComponent<Image>();
            image.color = Color.white;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(Green.r, Green.g, Green.b, 0.6f);
            outline.effectDistance = new Vector2(2f, -2f);

            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.03f, 0.05f, 0.07f, 0.85f);
            colors.highlightedColor = new Color(0.08f, 0.36f, 0.16f, 0.95f);
            colors.selectedColor = new Color(0.08f, 0.36f, 0.16f, 0.95f);
            colors.pressedColor = new Color(0.15f, 0.6f, 0.28f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick());

            var label = Label(go.transform, text, 38, Ink, new Vector2(28f, 0f));
            label.rectTransform.sizeDelta = new Vector2(380f, 60f);
            return button;
        }

        // Up and down move through the buttons in order (keyboard, d-pad, stick).
        static void Chain(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnUp = items[(i + items.Length - 1) % items.Length];
                nav.selectOnDown = items[(i + 1) % items.Length];
                items[i].navigation = nav;
            }
        }
    }
}
