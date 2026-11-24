using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The title screen (New Game, Controls, Credits, Quit) over the live city, and the pause menu (Esc or Start):
    /// Resume, Controls, Back to Title. Built in code, like the HUD. Works with the mouse, the keyboard
    /// (arrows or WASD, Enter) and a gamepad (d-pad or stick, A to choose, B to go back).
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public Action onNewGame, onResume, onBackToTitle, onQuit;

        static readonly Color Ink = new Color(0.79f, 0.97f, 0.83f);
        static readonly Color Dim = new Color(0.55f, 0.65f, 0.7f);
        static readonly Color Green = new Color(0.224f, 0.827f, 0.325f);

        Font font;
        GameObject backdrop, title, controls, credits, pause;
        Selectable titleFirst, pauseFirst, controlsBack, creditsBack;
        bool controlsFromPause;

        public bool IsOpen => backdrop.activeSelf;
        public bool InSubPanel => controls.activeSelf || credits.activeSelf;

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
            var newGame = Button(title.transform, "New Game", new Vector2(156, 20), () => onNewGame?.Invoke());
            var showControls = Button(title.transform, "Controls", new Vector2(156, -70), () => ShowControls(false));
            var showCredits = Button(title.transform, "Credits", new Vector2(156, -160), ShowCredits);
            Selectable last = showCredits;
            if (Application.platform != RuntimePlatform.WebGLPlayer)
                last = Button(title.transform, "Quit", new Vector2(156, -250), () => onQuit?.Invoke());
            Label(title.transform, bakedLine, 20, Dim, new Vector2(156, -400));
            Label(title.transform, "GitHub Game Off 2026  ·  theme: SHIFT", 20, Dim, new Vector2(156, -430));
            Chain(newGame, showControls, showCredits, last);
            titleFirst = newGame;

            // Controls.
            controls = Group(backdrop.transform, "Controls");
            Label(controls.transform, "CONTROLS", 64, Green, new Vector2(150, 360));
            string[,] rows =
            {
                { "", "Keyboard and mouse", "Gamepad" },
                { "Move", "W A S D", "Left stick" },
                { "Look", "Mouse (click to grab it)", "Right stick" },
                { "Sprint, board boost", "Shift", "Click the stick, or RT" },
                { "Walk slowly", "Ctrl", "" },
                { "Jump", "Space", "A" },
                { "Hoverboard", "H", "Y" },
                { "Enter, fix, pick up, listen", "E", "X" },
                { "Extract, silence a mast", "Hold E", "Hold X" },
                { "Revert pulse (missions)", "F", "RB" },
                { "Patch Module (missions)", "R", "LB" },
                { "Dispatch: tabs, loadout", "A / D, L", "LB / RB, Y" },
                { "Pick a floor", "W/S or 0-9, then E", "D-pad, then A" },
                { "Consoles: press, turn", "Click it, or move and E", "D-pad, then A" },
                { "Consoles: undo, hint", "Right click or Z, H", "LB, RB" },
                { "Map, set a waypoint", "M or Tab, then click", "View, then A" },
                { "Search the map", "/ on the map, then type", "View, then D-pad and X" },
                { "Pause", "Esc", "Start" },
                { "Frame rate", "F3", "" },
            };
            for (int r = 0; r < rows.GetLength(0); r++)
                for (int c = 0; c < 3; c++)
                    Label(controls.transform, rows[r, c], 24, r == 0 ? Dim : (c == 0 ? Ink : Green), new Vector2(156 + c * 300, 292 - r * 30));
            Label(controls.transform, "Dispatch, the green console on the plaza, sends you on missions. Fix or find what it asks,", 22, Dim, new Vector2(156, -296));
            Label(controls.transform, "then hold E in an uplink's ring to extract. Free roam (a map table) has no clock.", 22, Dim, new Vector2(156, -326));
            controlsBack = Button(controls.transform, "Back", new Vector2(156, -400), () => { if (controlsFromPause) ShowPause(); else ShowTitle(); });

            // Credits.
            credits = Group(backdrop.transform, "Credits");
            Label(credits.transform, "CREDITS", 64, Green, new Vector2(150, 360));
            Label(credits.transform, "Every building is a real public repo, from the GitHub API.", 26, Ink, new Vector2(156, 270));
            Label(credits.transform, "Its bugs are its real open \"good first issue\" issues.", 26, Ink, new Vector2(156, 228));
            var credit = CreditRows;
            for (int r = 0; r < credit.GetLength(0); r++)
            {
                Label(credits.transform, credit[r, 0], 22, Dim, new Vector2(156, 186 - r * 26));
                Label(credits.transform, credit[r, 1], 22, Ink, new Vector2(400, 186 - r * 26));
            }
            Label(credits.transform, "Made with Unity 6 for GitHub Game Off 2026. Full license texts: THIRD_PARTY_NOTICES.txt, next to the game.",
                  22, Dim, new Vector2(156, -356));
            creditsBack = Button(credits.transform, "Back", new Vector2(156, -400), ShowTitle);

            // Pause.
            pause = Group(backdrop.transform, "Pause");
            Label(pause.transform, "PAUSED", 72, Green, new Vector2(150, 200));
            var resume = Button(pause.transform, "Resume", new Vector2(156, 60), () => onResume?.Invoke());
            var pauseControls = Button(pause.transform, "Controls", new Vector2(156, -30), () => ShowControls(true));
            Selectable musicToggle = null;
            musicToggle = Button(pause.transform, MusicLabel, new Vector2(156, -120), () =>
            {
                GameMusic.On = !GameMusic.On;
                musicToggle.GetComponentInChildren<Text>().text = MusicLabel;
            });
            var toTitle = Button(pause.transform, "Back to Title", new Vector2(156, -210), () => onBackToTitle?.Invoke());
            Chain(resume, pauseControls, musicToggle, toTitle);
            pauseFirst = resume;
        }

        /// <summary>The credits, for the title screen's Credits page and the roll after the ending: what, and whose.</summary>
        public static readonly string[,] CreditRows =
            {
                { "Repo picks", "EvanLi/Github-Ranking (MIT)" },
                { "Language colors", "github-linguist/linguist (MIT)" },
                { "World outline", "Natural Earth (public domain)" },
                { "Places", "dr5hn/countries-states-cities-database (ODbL)" },
                { "Characters", "Mesh2Motion (CC0), unpacked with zeux/meshoptimizer (MIT)" },
                { "Saves", "Ambiguous-Interactive/unity-helpers BrowserStorage (MIT)" },
                { "Real cities", "OpenStreetMap contributors (ODbL), OpenMapTiles, OpenFreeMap" },
                { "Tiles, roofs", "mapbox/vector-tile-cs (BSD-3) with Clipper (Boost), oberbichler/Cutear (ISC)" },
                { "Compass", "CommanderFoo/Unity-Horizontal-Compass (MIT), Roboto font (SIL OFL)" },
                { "Chinese text", "Noto Sans SC, notofonts/noto-cjk (SIL OFL)" },
                { "Runs, effects", "Inspiaaa/UnityHFSM, PeturDarri/GenericEventBus, annulusgames/LitMotion (MIT), keijiro/KinoGlitchURP (Unlicense)" },
                { "Hazards", "daniel-ilett/shaders-stylised-shield, dissolve after daniel-ilett/dissolve-urp (MIT)" },
                { "Map search", "forrestthewoods/lib_fts fuzzy match (public domain), DanHarltey/Fastenshtein (MIT)" },
                { "Overwriters", "SebLague/Field-of-View, roy-t/AStar (MIT)" },
                { "Board camera", "Unity Cinemachine (Companion License), JLPM22/MotionMatching springs (MIT), after Daniel Holden" },
                { "Consoles", "Lights Out after Firnox/LightsOut (Unlicense), Net after Simon Tatham's Puzzles (MIT); our own code" },
                { "Sounds", "Our own, rendered with chr15m/jsfxr (Unlicense)" },
                { "Music", "Our own songs, rendered with johnnesky/beepbox's synth (MIT)" },
                { "Opening film", "AI-generated on Higgsfield, except the Hum and two graphics shots (ours)" },
                { "His voice", "Contribution Man's lines: AI-generated with ElevenLabs (Eleven v4) on Higgsfield" },
                { "Arcade", "STREAKFALL: our own game; its commits are the city's real open issues" },
            };

        static string MusicLabel => GameMusic.On ? "Music: On" : "Music: Off";

        public void ShowTitle() => Show(title, titleFirst);
        public void ShowPause() => Show(pause, pauseFirst);
        void ShowCredits() => Show(credits, creditsBack);

        void ShowControls(bool fromPause)
        {
            controlsFromPause = fromPause;
            Show(controls, controlsBack);
        }

        public void Hide()
        {
            backdrop.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        /// <summary>B or Esc inside Controls or Credits: back to the screen that opened it.</summary>
        public void Back()
        {
            if (controls.activeSelf) { if (controlsFromPause) ShowPause(); else ShowTitle(); }
            else if (credits.activeSelf) ShowTitle();
        }

        void Show(GameObject group, Selectable first)
        {
            backdrop.SetActive(true);
            foreach (var g in new[] { title, controls, credits, pause }) g.SetActive(g == group);
            EventSystem.current?.SetSelectedGameObject(first.gameObject);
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
