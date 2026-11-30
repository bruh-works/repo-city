using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The end credits (Nov 26, the user's ask): film-style end credits over Repo City at night, out of focus. Every line
    /// is centered and the whole roll moves slowly up at one steady pace, so each credit has its moment (a line takes
    /// <see cref="CrossSeconds"/> to cross the screen). Role titles are in mixed case and the credits' blue-grey; names are
    /// in capitals, a fifth larger, in the Relay's cyan, except the makers, who are written as they write themselves
    /// ("Blaze & BongyJr", Nov 29); section heads are in the game's green; and a REPO CITY card opens
    /// and closes it, held in the middle. Set in Archivo Condensed (SIL OFL 1.1, github.com/Omnibus-Type/Archivo),
    /// Regular and SemiBold.
    /// Its words are all of CREDITS.md, read from the game's copy of it (Resources/Credits.txt, which the build and the
    /// editor keep equal to it), so the roll and the file can't drift: tables become credits (what it does, then who,
    /// then the license), lists and paragraphs come as they are, and "A game by **...**" is the main credit.
    /// Behind it: the credits' own camera turns slowly over the plaza and draws the city at half size into a texture
    /// with mip levels, which Resources/CreditsBackdrop.shader draws across the screen through a soft blur, darker down
    /// the middle. The main camera rests meanwhile (it draws nothing, as under the map), Repo Man is hidden, the
    /// walking camera waits, and the music plays its own song (<see cref="Song"/>). Esc (or the pad's B) skips it; on a
    /// phone its SKIP button does, and a bare tap doesn't (Nov 30, as for the opening film: <see cref="TouchSkip"/>).
    /// After the ending (RunDirector.Ending) and from the title's Credits.
    /// </summary>
    public sealed class CreditsRoll : MonoBehaviour
    {
        // ---------- the look ----------

        /// <summary>The game's green (section heads, the REPO CITY card), the credits' blue-grey (role titles, licenses,
        /// paragraphs) and the Relay's cyan (names).</summary>
        public static readonly Color Green = new Color32(0x39, 0xD3, 0x53, 0xFF), TitleColor = new Color32(0x8F, 0xB0, 0xC8, 0xFF),
                                     NameColor = new Color32(0x7F, 0xD8, 0xFF, 0xFF);
        static readonly Color DetailColor = new Color32(0x7F, 0xD8, 0xFF, 0xD0);
        /// <summary>Text sizes, in a 1920 x 1080 frame: names a fifth larger than role titles.</summary>
        public const int TitleSize = 34, NameSize = 41, SmallSize = 29, SectionSize = 46, MakerSize = 62, CardSize = 150;
        const float Column = 1100f;
        /// <summary>How long a line takes to cross the screen, bottom to top (seconds).</summary>
        public const float CrossSeconds = 9f;
        const float FadeIn = 1.2f, OpenHold = 3.5f, CloseHold = 4f, FadeOut = 1.4f, SkipFade = 0.6f, EdgeFade = 110f;
        /// <summary>The song under it: the main theme from its top (GameMusic's "theme"; it carries on if the roll's longer).</summary>
        public const string Song = "theme";
        /// <summary>The blur: which of the city texture's mip levels it's drawn from (half-size texture, so about 1/20).</summary>
        public const float BlurLevel = 3.7f;
        const float DriftDegrees = 1.6f, DriftHeight = 36f, DriftRise = 0.06f, DriftBack = 24f, DriftPitch = 3f;
        static readonly int LodId = Shader.PropertyToID("_Lod");

        // ---------- what's in it ----------

        public enum Kind { Maker, Section, Paragraph, Credit }

        /// <summary>One credit as CREDITS.md has it: a section head, a paragraph, the main credit, or a credit (a table
        /// row or a list item: what it does, who, the detail in the file's own words, the license).</summary>
        public sealed class Item
        {
            public Kind kind;
            public string text = "", role = "", name = "", detail = "", license = "";
        }

        static readonly Regex Link = new Regex(@"\[([^\]]+)\]\(([^)]+)\)");
        static readonly Regex Separator = new Regex(@"^\|(\s*:?-{3,}:?\s*\|)+$");
        static readonly Regex MakerLine = new Regex(@"^A game by \*\*(.+?)\*\*\.?$");

        /// <summary>The credits' words: CREDITS.md as the game carries it (Resources/Credits.txt).</summary>
        public static string Source()
        {
            var asset = Resources.Load<TextAsset>("Credits");
            return asset != null ? asset.text : "# Credits\n\nThe credits are in CREDITS.txt, next to the game.\n";
        }

        /// <summary>CREDITS.md as credits, in its order.</summary>
        public static List<Item> Parse(string markdown)
        {
            var items = new List<Item>();
            var lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');
            var paragraph = new StringBuilder();
            void Flush()
            {
                if (paragraph.Length == 0) return;
                string p = paragraph.ToString();
                paragraph.Clear();
                var maker = MakerLine.Match(p);
                if (maker.Success) items.Add(new Item { kind = Kind.Maker, role = "A game by", name = Clean(maker.Groups[1].Value) });
                else items.Add(new Item { kind = Kind.Paragraph, text = Clean(p) });
            }
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("# ")) { Flush(); continue; } // the file's own title: the REPO CITY card stands for it
                if (line.StartsWith("## ")) { Flush(); items.Add(new Item { kind = Kind.Section, text = Clean(line.Substring(3)) }); continue; }
                if (line.StartsWith("|"))
                {
                    Flush();
                    bool header = i + 1 < lines.Length && Separator.IsMatch(lines[i + 1].Trim());
                    var cells = Cells(line);
                    if (header || Separator.IsMatch(line) || cells.Count < 2) continue;
                    items.Add(Credit(cells[0], cells[1], cells.Count > 2 ? cells[2] : ""));
                    continue;
                }
                if (line.StartsWith("- ")) { Flush(); items.Add(Credit("", line.Substring(2), "")); continue; }
                if (line.Length == 0) { Flush(); continue; }
                if (paragraph.Length > 0) paragraph.Append(' ');
                paragraph.Append(line);
            }
            Flush();
            return items;
        }

        static List<string> Cells(string row)
        {
            string t = row.Trim();
            if (t.StartsWith("|")) t = t.Substring(1);
            if (t.EndsWith("|")) t = t.Substring(0, t.Length - 1);
            var cells = new List<string>();
            foreach (var c in t.Split('|')) cells.Add(c.Trim());
            return cells;
        }

        /// <summary>Markdown to plain words: links keep their text; code marks and bold go.</summary>
        public static string Clean(string s) => Link.Replace(s ?? "", "$1").Replace("`", "").Replace("**", "").Trim();

        // A credit from a row (or a list item): the name is the first thing linked (a repo, a project), or else the words
        // up to the first comma or bracket; the detail is the rest in the file's own words.
        static Item Credit(string what, string from, string license)
        {
            var first = Link.Match(from);
            string plain = Clean(from);
            string name = first.Success ? first.Groups[1].Value.Replace("`", "").Trim() : Lead(plain);
            string detail = plain;
            if (plain.StartsWith(name, StringComparison.Ordinal)) detail = plain.Substring(name.Length).TrimStart(',', ';', ':', ' ');
            return new Item { kind = Kind.Credit, role = Clean(what), name = name.ToUpperInvariant(), detail = detail, license = Clean(license) };
        }

        static string Lead(string s)
        {
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(')
                {
                    if (depth == 0 && i > 0 && s[i - 1] == ' ') return s.Substring(0, i - 1);
                    depth++;
                }
                else if (c == ')') depth = Mathf.Max(0, depth - 1);
                else if (depth == 0 && (c == ',' || c == ';') && i + 1 < s.Length && s[i + 1] == ' ') return s.Substring(0, i);
            }
            return s;
        }

        // ---------- playing it ----------

        /// <summary>The roll on screen now (null when none).</summary>
        public static CreditsRoll Current { get; private set; }
        public static bool Active => Current != null;

        /// <summary>For tests: every line in it, and by part.</summary>
        public readonly List<Text> All = new List<Text>(), Roles = new List<Text>(), Names = new List<Text>(), Details = new List<Text>(),
                                   Licenses = new List<Text>(), Heads = new List<Text>(), Paragraphs = new List<Text>();
        public Text OpeningCard { get; private set; }
        public Text ClosingCard { get; private set; }
        public Text MakerTitle { get; private set; }
        public Text Maker { get; private set; }
        /// <summary>How far it has rolled, and how far it goes (canvas units).</summary>
        public float Scroll => scroll;
        public float Length => length;
        public bool Done { get; private set; }
        public float Alpha => group != null ? group.alpha : 0f;
        public Camera CityCamera => cityCam;
        /// <summary>The city behind it is drawn by its own camera and blurred (not the main view).</summary>
        public bool Blurred => cityCam != null && cityCam.enabled && cityCam.targetTexture != null && cityCam.targetTexture.useMipMap &&
                               backdropMat != null && backdrop.material == backdropMat && backdropMat.GetFloat(LodId) >= 2f;
        /// <summary>The main camera rests (draws nothing) while the credits cover the screen.</summary>
        public bool MainResting => mainResting;

        /// <summary>Skips to the end (as Esc and B do).</summary>
        public void Skip() => skipRequested = true;
        /// <summary>For tests: a phone's SKIP button (null elsewhere).</summary>
        public TouchSkip SkipButton => skipButton;

        enum Phase { In, Hold, Roll, End, Out }

        struct Row
        {
            public Text text;
            public Color color;
            public float center, half;
        }

        RepoCityGame game;
        Func<bool> skipWhen;
        CanvasGroup group;
        RectTransform rootRect, rollRect;
        RawImage backdrop;
        TouchSkip skipButton;
        Material backdropMat;
        RenderTexture target;
        Camera cityCam, main;
        GameObject camHolder;
        readonly List<Row> rows = new List<Row>();
        Phase phase;
        float phaseTime, elapsed, scroll, length, outSeconds, outFrom, yaw0;
        bool skipRequested, mainResting, restored, hidCharacter, rigWas, hadRig, cursorWas;
        int mainMask;

        /// <summary>Plays the roll to its end (or until Esc, B or <paramref name="skip"/> says so), then puts everything back.</summary>
        public static IEnumerator Play(RepoCityGame game, Func<bool> skip = null)
        {
            if (Current != null) yield break;
            var go = new GameObject("Credits", typeof(RectTransform));
            var roll = go.AddComponent<CreditsRoll>();
            roll.Begin(game, skip);
            while (roll != null && !roll.Done) yield return null;
            if (roll != null) Destroy(roll.gameObject);
        }

        void Begin(RepoCityGame owner, Func<bool> skip)
        {
            Current = this;
            game = owner;
            skipWhen = skip;
            BuildCanvas();
            BuildRoll(Parse(Source()));
            StartCity();
            GameMusic.Override = Song;
            cursorWas = Cursor.visible;
            Cursor.visible = false;
            var player = game != null ? game.Player : null;
            if (player != null)
            {
                if (player.cameraRig != null) { hadRig = true; rigWas = player.cameraRig.enabled; player.cameraRig.enabled = false; }
                if (player.character != null) { hidCharacter = true; player.character.SetShown(false); }
            }
            phase = Phase.In;
            phaseTime = 0f;
            group.alpha = 0f;
            Place();
        }

        void BuildCanvas()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 850; // over the HUD, his comm box, the menus and the arcade; under the opening film
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>(); // (the credits take the clicks: nothing under them reacts)
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            rootRect = (RectTransform)transform;

            // The city, out of focus.
            var city = new GameObject("City", typeof(RectTransform));
            city.transform.SetParent(transform, false);
            var cityRect = (RectTransform)city.transform;
            cityRect.anchorMin = Vector2.zero;
            cityRect.anchorMax = Vector2.one;
            cityRect.offsetMin = cityRect.offsetMax = Vector2.zero;
            backdrop = city.AddComponent<RawImage>();
            backdrop.color = Color.white;
            var shader = Resources.Load<Shader>("CreditsBackdrop");
            if (shader != null && shader.isSupported)
            {
                backdropMat = new Material(shader) { hideFlags = HideFlags.DontSave, name = "Credits city" };
                backdropMat.SetFloat(LodId, BlurLevel);
                backdrop.material = backdropMat;
            }
            else backdrop.color = new Color(0.3f, 0.3f, 0.32f, 1f); // (no blur here: the city sharp, and darker)

            // The roll, on a canvas of its own inside this one: moving it each frame rebuilds only its lines.
            var roll = new GameObject("Roll", typeof(RectTransform));
            roll.transform.SetParent(transform, false);
            roll.AddComponent<Canvas>();
            rollRect = (RectTransform)roll.transform;
            rollRect.anchorMin = rollRect.anchorMax = rollRect.pivot = new Vector2(0.5f, 0.5f);
            rollRect.sizeDelta = new Vector2(Column, 10f);

            // A phone's SKIP button, over the roll, fading in and out with it.
            if (TouchControls.Phone) { skipButton = TouchSkip.Make(transform, Skip); skipButton.Show(true); }
        }

        void BuildRoll(List<Item> items)
        {
            var regular = Resources.Load<Font>("Fonts/ArchivoCondensed-Regular");
            if (regular == null) regular = GameFonts.Latin;
            var bold = Resources.Load<Font>("Fonts/ArchivoCondensed-SemiBold");
            if (bold == null) bold = regular;

            // REPO CITY, its middle on the screen's: held there before the roll begins.
            float y = 0f;
            OpeningCard = Line("REPO CITY", bold, CardSize, Green, ref y, null);
            Recenter(OpeningCard);
            y = -Half(OpeningCard) - 260f;
            bool firstSection = true;
            foreach (var item in items)
            {
                switch (item.kind)
                {
                    case Kind.Maker:
                        MakerTitle = Line(item.role, regular, TitleSize, TitleColor, ref y, Roles);
                        y -= 10f;
                        Maker = Line(item.name, bold, MakerSize, NameColor, ref y, Names);
                        y -= 240f;
                        break;
                    case Kind.Section:
                        if (!firstSection) y -= 110f;
                        firstSection = false;
                        Line(item.text.ToUpperInvariant(), bold, SectionSize, Green, ref y, Heads);
                        y -= 56f;
                        break;
                    case Kind.Paragraph:
                        Line(item.text, regular, TitleSize, TitleColor, ref y, Paragraphs);
                        y -= 70f;
                        break;
                    default:
                        if (item.role.Length > 0) { Line(item.role, regular, TitleSize, TitleColor, ref y, Roles); y -= 8f; }
                        Line(item.name, bold, NameSize, NameColor, ref y, Names);
                        if (item.detail.Length > 0) { y -= 6f; Line(item.detail, regular, SmallSize, DetailColor, ref y, Details); }
                        if (item.license.Length > 0) { y -= 6f; Line(item.license, regular, SmallSize, TitleColor, ref y, Licenses); }
                        y -= 64f;
                        break;
                }
            }
            // And REPO CITY again: the roll stops with it in the middle.
            y -= 300f;
            ClosingCard = Line("REPO CITY", bold, CardSize, Green, ref y, null);
            length = -(y + Half(ClosingCard));
        }

        Text Line(string words, Font font, int size, Color color, ref float y, List<Text> into)
        {
            var go = new GameObject("Line", typeof(RectTransform));
            go.transform.SetParent(rollRect, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.UpperCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.lineSpacing = 1.05f;
            t.text = words;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(Column, 10f);
            float h = Mathf.Ceil(Mathf.Max(t.preferredHeight, size * 1.1f));
            rt.sizeDelta = new Vector2(Column, h);
            rt.anchoredPosition = new Vector2(0f, y);
            rows.Add(new Row { text = t, color = color, center = y - h * 0.5f, half = h * 0.5f });
            y -= h;
            All.Add(t);
            into?.Add(t);
            return t;
        }

        static float Half(Text t) => t.rectTransform.sizeDelta.y * 0.5f;

        // Moves a line so its middle is the roll's start (the screen's middle before it rolls).
        void Recenter(Text t)
        {
            float half = Half(t);
            t.rectTransform.anchoredPosition = new Vector2(0f, half);
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].text == t) { var r = rows[i]; r.center = 0f; rows[i] = r; }
        }

        void StartCity()
        {
            main = Camera.main;
            camHolder = new GameObject("Credits Camera");
            cityCam = camHolder.AddComponent<Camera>();
            if (main != null)
            {
                cityCam.CopyFrom(main);
                yaw0 = main.transform.eulerAngles.y;
            }
            cityCam.targetTexture = null;
            cityCam.depth = (main != null ? main.depth : 0f) - 1f; // drawn before the main view, which rests under the credits
            cityCam.fieldOfView = 55f;
            var data = cityCam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; // the city's glow
            data.antialiasing = AntialiasingMode.None;
            KeepTargetSize();
            Drift();
        }

        // Half the screen's size, with mip levels for the blur; made again when the screen's size changes (full screen).
        void KeepTargetSize()
        {
            if (cityCam == null) return;
            int w = Mathf.Max(64, Screen.width / 2), h = Mathf.Max(36, Screen.height / 2);
            if (target != null && target.width == w && target.height == h) return;
            if (target != null)
            {
                cityCam.targetTexture = null;
                target.Release();
                Destroy(target);
            }
            target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                name = "Credits city",
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            cityCam.targetTexture = target;
            backdrop.texture = target;
        }

        // A slow turn over the plaza, looking out at the towers, rising a little.
        void Drift()
        {
            if (cityCam == null) return;
            float yaw = yaw0 + DriftDegrees * elapsed;
            var back = Quaternion.Euler(0f, yaw, 0f) * Vector3.back * DriftBack;
            cityCam.transform.SetPositionAndRotation(Vector3.up * (DriftHeight + DriftRise * elapsed) + back, Quaternion.Euler(DriftPitch, yaw, 0f));
        }

        void Update()
        {
            float dt = GameClock.UnscaledDelta;
            elapsed += dt;
            phaseTime += dt;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool skip = skipRequested || (skipWhen != null && skipWhen()) ||
                        (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (skip && phase != Phase.Out) Out(SkipFade);
            switch (phase)
            {
                case Phase.In:
                    group.alpha = Mathf.Clamp01(phaseTime / FadeIn);
                    if (phaseTime >= FadeIn) { Rest(); Next(Phase.Hold); }
                    break;
                case Phase.Hold:
                    if (phaseTime >= OpenHold) Next(Phase.Roll);
                    break;
                case Phase.Roll:
                    scroll = Mathf.Min(length, scroll + Speed * dt);
                    if (scroll >= length) Next(Phase.End);
                    break;
                case Phase.End:
                    if (phaseTime >= CloseHold) Out(FadeOut);
                    break;
                case Phase.Out:
                    group.alpha = outSeconds > 0f ? outFrom * (1f - Mathf.Clamp01(phaseTime / outSeconds)) : 0f;
                    if (phaseTime >= outSeconds) { Restore(); Done = true; }
                    break;
            }
            if (restored) return;
            Place();
            Drift();
            KeepTargetSize();
        }

        /// <summary>Canvas units a second: one screen's height in <see cref="CrossSeconds"/>.</summary>
        float Speed => Mathf.Max(200f, rootRect.rect.height) / CrossSeconds;

        void Next(Phase p)
        {
            phase = p;
            phaseTime = 0f;
        }

        // The fade out: the main view wakes under it, so the game comes back as the credits go.
        void Out(float seconds)
        {
            Wake();
            outFrom = group.alpha;
            outSeconds = seconds * outFrom;
            Next(Phase.Out);
        }

        // Only the lines on screen are drawn; they fade in at the bottom and out at the top.
        void Place()
        {
            rollRect.anchoredPosition = new Vector2(0f, scroll);
            float half = rootRect.rect.height * 0.5f;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float c = r.center + scroll;
                bool on = c - r.half < half && c + r.half > -half;
                if (r.text.enabled != on) r.text.enabled = on;
                if (!on) continue;
                var color = r.color;
                color.a *= Mathf.Clamp01((half - Mathf.Abs(c)) / EdgeFade);
                if (r.text.color != color) r.text.color = color;
            }
        }

        void Rest()
        {
            if (main == null || mainResting) return;
            mainMask = main.cullingMask;
            main.cullingMask = 0;
            mainResting = true;
        }

        void Wake()
        {
            if (main == null || !mainResting) return;
            main.cullingMask = mainMask;
            mainResting = false;
        }

        // Everything as it was: the main view, the walking camera, Repo Man, the cursor, the music.
        void Restore()
        {
            if (restored) return;
            restored = true;
            Wake();
            if (cityCam != null) cityCam.targetTexture = null;
            if (camHolder != null) Destroy(camHolder);
            if (target != null) { target.Release(); Destroy(target); target = null; }
            if (backdropMat != null) Destroy(backdropMat);
            if (GameMusic.Override == Song) GameMusic.Override = null;
            Cursor.visible = cursorWas && !Buttons.Pad; // (hidden while a pad's in use)
            var player = game != null ? game.Player : null;
            if (player != null)
            {
                if (hadRig && player.cameraRig != null) player.cameraRig.enabled = rigWas;
                if (hidCharacter && player.character != null) player.character.SetShown(true);
            }
            if (Current == this) Current = null;
        }

        void OnDestroy() => Restore();
    }
}
