using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// Everything Contribution Man says: a dialogue box along the bottom of the screen, between the minimap and his face,
    /// in the game's own colors (Dispatch's and the consoles' dark green panel, green text and glowing edge, his cyan for
    /// his name). The line types itself out letter by letter like an old terminal, with a blinking block cursor at its
    /// end and no sound for the letters, while he says it (VoiceLines: his recorded lines; the music dips under him). His
    /// face is in the bottom-right corner (CommPortrait: his own code body, filmed close up) in a
    /// frame with cut corners and cyan edges, his name on a tab across its bottom edge. Both come in with a glitch and the
    /// comm-open sound when he starts, and leave the same way with comm-close when he's done.
    /// How a line moves on depends on where he's saying it:
    /// <list type="bullet">
    /// <item>In play (a run, free roam, the plaza): by itself, after a pause long enough to read it, so the box never
    /// stops play. An event (something that just happened, the story) goes ahead of ambient lines (a word on what's near,
    /// a hint) and takes over from one on screen at once; ambient lines never take over, and one that can't come up within
    /// <see cref="AmbientWait"/> seconds is dropped instead of said late. A line's condition is checked right before it
    /// shows: if it no longer holds, the line is dropped. Enter (or a click on the box) finishes a line sooner; Space
    /// stays the jump.</item>
    /// <item>Over a screen (Dispatch's Story and Leads tabs, the Archive, the commit screen, the endings): when the player
    /// says so. Space, Enter or a click shows the rest of the line at once; pressing again goes to the next line, and
    /// after the last one closes the box. Those lines belong to the screen (its context) and stop when it closes, and
    /// the press is the box's (<see cref="TookInput"/>), so it doesn't also confirm on the screen.</item>
    /// <item>At a console (the merge and link consoles): his latest line stays until the next, and the keys stay the
    /// console's; a click on the box finishes the line.</item>
    /// </list>
    /// E is never his: it interacts and deploys.
    /// </summary>
    public sealed class CommBox : MonoBehaviour
    {
        /// <summary>How fast a line types itself out, in letters a second. Change it here.</summary>
        public static float CharsPerSecond = 30f;
        /// <summary>In play: how long a finished line stays before the next one (seconds, plus a little per letter).</summary>
        public const float ReadPause = 1.4f, PausePerChar = 0.008f;
        /// <summary>The transitions in and out, in seconds.</summary>
        public const float OpenSeconds = 0.45f, CloseSeconds = 0.35f;
        /// <summary>Layout, in the HUD's 1920 x 1080 reference pixels: the box's height and its gap from the bottom, his
        /// face's size, and the gap from the screen's sides.</summary>
        public const float BoxHeight = 164f, Margin = 20f, AvatarSize = 236f, Side = 24f;
        // His face sits a little higher than the box, so his name's tab can cross its bottom edge.
        const float FaceBottom = Margin + 14f, TabHeight = 30f, Cut = 14f;
        /// <summary>How far the HUD's bottom-right lines (street, map credit) move up while his face is there.</summary>
        public const float AvatarLift = FaceBottom + AvatarSize;
        /// <summary>His cyan: his name, his face's frame, the hint frames on the consoles.</summary>
        public static readonly Color Cyan = new Color(0.5f, 0.89f, 1f);
        // The game's console colors (Dispatch's panel and the consoles): the dark green panel, its glowing edge, the text.
        static readonly Color Panel = new Color(0.01f, 0.03f, 0.02f, 0.96f);
        static readonly Color Edge = new Color(0.2f, 1f, 0.6f, 0.8f);
        static readonly Color Ink = new Color(0.7f, 1f, 0.76f);
        static readonly Color Dim = new Color(0.55f, 0.7f, 0.65f);

        public enum Mode { Play, Screen, Console }

        /// <summary>
        /// How a line in play takes its turn. An event (something that just happened, the story) goes ahead of the ambient
        /// lines waiting and takes over from one on screen at once, with no transition. A brief (what to do, as he lands or
        /// comes home) waits its turn like an event, but gives way to one: when something happens during it, the rest of
        /// the brief is dropped (the Logbook keeps it). An ambient line (a word on what's near, a hint) never takes over,
        /// and one that can't come up within <see cref="AmbientWait"/> seconds of its moment is dropped rather than said late.
        /// </summary>
        public enum Kind { Event, Ambient, Brief }
        /// <summary>How long an ambient line can wait for its turn before it's out of date (seconds): a line more than
        /// about a second late is late (the Nov 24 timing audit).</summary>
        public const float AmbientWait = 1f;
        /// <summary>A finished line moves on this soon (once he's done saying it) when an event is waiting behind it.</summary>
        public const float HurryPause = 0.3f;

        /// <summary>For the timing audit: a line he was given, when (unscaled seconds), when its first letter showed, and
        /// whether it came up at all.</summary>
        public sealed class Timing
        {
            public string id, where = "", dropped = "", cutBy = "";
            public Kind kind;
            public Mode mode;
            /// <summary>When it was said (for a line said together with the one before it, when that one finished).</summary>
            public float said;
            /// <summary>When its first letter showed (-1: never), and when it was done with (moved on, cut or silenced).</summary>
            public float shown = -1f, ended = -1f;
            /// <summary>Said together with the line before it (a brief's second line): its wait was that line.</summary>
            public bool chained;
            /// <summary>It has a condition of its own, checked right before it shows (false drops it) and again once its
            /// letters are all out.</summary>
            public bool conditioned;
            /// <summary>Its condition held when it showed, and when its letters were all out.</summary>
            public bool held = true, heldToEnd = true;
            public float Delay => shown >= 0f ? shown - said : -1f;
        }
        /// <summary>Every line given to him this session (the last 4000), for the timing audit.</summary>
        public static readonly List<Timing> Timings = new List<Timing>();
        /// <summary>Where the game is when a line is given (a mission and its city, free roam, the plaza): the run director
        /// sets it, for the audit.</summary>
        public static System.Func<string> Where;

        sealed class Entry
        {
            public string id, text, context;
            public Mode mode;
            public Kind kind;
            public float seconds, staleAt;
            public System.Func<bool> still;
            public Timing timing;
            public bool chained, typed;
            public Entry head; // a line said together with one before it: the first of them
        }

        public static CommBox Instance { get; private set; }
        /// <summary>A line of his reached the screen (its id and words): the Logbook keeps them.</summary>
        public event System.Action<string, string> Spoke;

        readonly List<Entry> queue = new List<Entry>();
        readonly HashSet<string> said = new HashSet<string>(), shownIds = new HashSet<string>();
        Entry current, last, laidOut;
        int shown, drawn = -1;
        float charClock, heldFor, flash, open;
        bool up, testSkip;
        int tookFrame = -1;
        RepoCityGame game;
        GameHud hud;
        CommPortrait portrait;
        RectTransform box, avatar;
        CanvasGroup boxGroup, avatarGroup;
        Text words, hint;
        Image edge, cursor;
        RawImage face;
        readonly Image[] glitch = new Image[5];
        readonly TextGenerator layout = new TextGenerator();
        Vector2 laidOutSize;
        AudioSource voice;
        string voiceKey;
        bool voiceStarted, voicePaused;
        /// <summary>How loud his voice plays.</summary>
        public const float VoiceVolume = 1f;
        /// <summary>The music's level while he talks (GameMusic.Duck).</summary>
        public const float MusicUnderVoice = 0.45f;

        // ---------- for tests ----------
        /// <summary>Whether the box is up (a line showing, or on its way in or out).</summary>
        public bool IsOpen => up || open > 0f;
        /// <summary>The line on screen: its id in lines.json (or the words, for a line with no id).</summary>
        public string LineId => current?.id;
        /// <summary>The screen or console the line on screen belongs to (null in play).</summary>
        public string Context => current?.context;
        public Mode CurrentMode => current?.mode ?? Mode.Play;
        /// <summary>The whole line on screen, and how many of its letters have typed out.</summary>
        public string FullText => current?.text ?? "";
        public int CharsShown => current == null ? 0 : shown;
        public int CharsTotal => current?.text.Length ?? 0;
        public bool Typing => current != null && shown < current.text.Length;
        public int Queued => queue.Count;
        /// <summary>Every line sent to him this session, by id: the sweep's record that each one came through here.</summary>
        public bool HasSaid(string id) => said.Contains(id);
        public IEnumerable<string> SaidIds => said;
        /// <summary>Every line that reached the screen, by id.</summary>
        public bool HasShown(string id) => shownIds.Contains(id);
        /// <summary>How many times the box has opened and closed (each with its sound).</summary>
        public int Opens { get; private set; }
        public int Closes { get; private set; }
        /// <summary>This frame's Space, Enter or click was the box's: a screen under it shouldn't act on it too.</summary>
        public bool TookInput => tookFrame == Time.frameCount;
        /// <summary>The words on screen (the rest of the line is there but clear, so its lines don't reflow).</summary>
        public string ShownText => words != null ? words.text : "";
        public string HintText => hint != null ? hint.text : "";
        /// <summary>The block cursor: on screen (in its blink), and where, in the text's own units from its top left.</summary>
        public bool CursorShown => cursor != null && cursor.gameObject.activeInHierarchy && cursor.enabled;
        public Vector2 CursorAt => cursor != null ? cursor.rectTransform.anchoredPosition : Vector2.zero;
        public CommPortrait Portrait => portrait;
        /// <summary>The recording for the line on screen (its key in Resources/Voice; null: none), and whether he's saying
        /// it now.</summary>
        public string VoiceKey => current != null ? voiceKey : null;
        public bool VoicePlaying => voice != null && (GameTimeVoices ? voiceEnds > Time.time : voice.isPlaying || voicePaused);
        /// <summary>Editor capture (the trailer's footage): a recording counts as playing for its length on the game's clock,
        /// not the audio's, since frames are written slower than real time; a line stays up as long as its voice would.</summary>
        public static bool GameTimeVoices;
        float voiceEnds;
        /// <summary>For the trailer's shot log: the last recording of his that began, and the frame it began on.</summary>
        public static string LastVoiceKey = "", LastVoiceLine = "";
        public static int LastVoiceFrame = -1;
        /// <summary>He's talking, for a kiosk keeper (who waits for him): a line of his playing or about to, or more of
        /// his coming in play right after this one.</summary>
        public bool Talking => VoicePlaying || (current != null && voiceKey != null && !voiceStarted) ||
                               (current != null && current.mode == Mode.Play && (Typing || queue.Exists(q => q.mode == Mode.Play)));
        /// <summary>For tests: frames on which his voice and a keeper's played at once (none, ever).</summary>
        public static int OverlapFrames { get; private set; }
        bool waitingOnKeeper;
        /// <summary>0 = gone, 1 = all the way in.</summary>
        public float Openness => open;
        /// <summary>The box's and his face's rectangles on the screen, in pixels from the bottom left (x, y, w, h).</summary>
        public Rect ScreenRect => Corners(box);
        public Rect FaceRect => Corners(avatar);
        static Rect Corners(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
        }
        /// <summary>For tests: as if Space or Enter were pressed (on a screen) or Enter (in play).</summary>
        public void TestSkip() => testSkip = true;

        public static CommBox Create(GameHud hud, RepoCityGame game)
        {
            OverlapFrames = 0;
            var go = new GameObject("Comm");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150; // over the HUD and its consoles, under the menus and the film
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var comm = go.AddComponent<CommBox>();
            comm.game = game;
            comm.hud = hud;
            comm.Build();
            Instance = comm;
            return comm;
        }

        void Build()
        {
            var font = GameFonts.Latin;
            // The box: from just past the minimap to just short of his face, along the bottom.
            box = Rect("Box", transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            box.offsetMin = new Vector2(Side + MiniMap.Size + 14f, Margin);
            box.offsetMax = new Vector2(-(Side + AvatarSize + 14f), Margin + BoxHeight);
            boxGroup = box.gameObject.AddComponent<CanvasGroup>();
            boxGroup.blocksRaycasts = false;
            Fill(box, Panel);
            edge = Bar(box, "Edge", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -6f), Vector2.zero, Edge);
            var who = Label(box, font, 24, Cyan, TextAnchor.UpperLeft, new Vector2(28f, -16f), new Vector2(-56f, 32f));
            who.text = "CONTRIBUTION MAN";
            who.fontStyle = FontStyle.Bold;
            words = Label(box, font, 30, Ink, TextAnchor.UpperLeft, new Vector2(28f, -52f), new Vector2(-56f, BoxHeight - 66f));
            words.horizontalOverflow = HorizontalWrapMode.Wrap;
            words.verticalOverflow = VerticalWrapMode.Overflow;
            words.supportRichText = true;
            // The block cursor, at the end of what's typed.
            cursor = new GameObject("Cursor", typeof(RectTransform)).AddComponent<Image>();
            cursor.transform.SetParent(words.transform, false);
            cursor.color = Ink;
            cursor.raycastTarget = false;
            var crt = cursor.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 1f);
            crt.sizeDelta = new Vector2(words.fontSize * 0.55f, words.fontSize * 1.02f);
            hint = Label(box, font, 20, Dim, TextAnchor.LowerRight, new Vector2(-22f, 12f), new Vector2(-56f, 26f), true);

            // His face: the bottom-right corner, in a frame with cut corners, his name on a tab across its bottom edge.
            avatar = Rect("Avatar", transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f));
            avatar.sizeDelta = new Vector2(AvatarSize, AvatarSize);
            avatar.anchoredPosition = FacePlace();
            avatarGroup = avatar.gameObject.AddComponent<CanvasGroup>();
            avatarGroup.blocksRaycasts = false;
            var fillShape = CutSquare(false);
            Sliced(avatar, "Back", fillShape, Panel, 0f);
            var maskImage = Sliced(avatar, "Mask", fillShape, Color.white, 4f);
            maskImage.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            portrait = CommPortrait.Create(transform, game);
            var faceRect = Rect("Face", maskImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            faceRect.offsetMin = faceRect.offsetMax = Vector2.zero;
            face = faceRect.gameObject.AddComponent<RawImage>();
            face.texture = portrait.Texture;
            face.raycastTarget = false;
            for (int i = 0; i < glitch.Length; i++)
            {
                glitch[i] = ConsoleUi.Box(avatar, $"Glitch {i}", Vector2.zero, new Vector2(AvatarSize, 4f), Cyan);
                glitch[i].enabled = false;
            }
            // The frame's edge in his cyan, with a faint glow outside it.
            Sliced(avatar, "Glow", CutSquare(true, 7f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f), -6f);
            Sliced(avatar, "Frame", CutSquare(true, 2.5f), Cyan, 0f);
            // His name, on a tab across the frame's bottom edge, at its right.
            var tab = Rect("Name tab", avatar, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.5f));
            tab.anchoredPosition = new Vector2(-Cut, 0f);
            tab.sizeDelta = new Vector2(196f, TabHeight);
            Fill(tab, Panel);
            Bar(tab, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), Vector2.zero, Cyan);
            Bar(tab, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f), Cyan);
            Bar(tab, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f), Cyan);
            var name = Label(tab, font, 17, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(0f, TabHeight), false, true);
            name.text = "CONTRIBUTION MAN";
            name.fontStyle = FontStyle.Bold;
            box.gameObject.SetActive(false);
            avatar.gameObject.SetActive(false);
            // His voice: flat (2D), and first in line for a channel.
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.volume = VoiceVolume;
            voice.priority = 0;
        }

        Vector2 FacePlace() => phone ? new Vector2(Side + AvatarSize * 0.5f, FaceBottom + AvatarSize * 0.5f)
                                     : new Vector2(-Side - AvatarSize * 0.5f, FaceBottom + AvatarSize * 0.5f);
        bool phone;

        /// <summary>For tests: his box and his face on the screen.</summary>
        public UnityEngine.Rect BoxScreenRect => box.gameObject.activeInHierarchy ? GameHud.ScreenRect(box) : default; // (Rect here is CommBox's own)
        public UnityEngine.Rect FaceScreenRect => avatar.gameObject.activeInHierarchy ? GameHud.ScreenRect(avatar) : default;
        /// <summary>A phone's layout (TouchControls): his face in the bottom left corner (where the minimap was), his box from
        /// it to <paramref name="buttons"/> in from the right edge (the right thumb's buttons), in reference pixels.</summary>
        public void PhoneLayout(float buttons)
        {
            phone = true;
            avatar.anchorMin = avatar.anchorMax = Vector2.zero;
            avatar.anchoredPosition = FacePlace();
            box.offsetMin = new Vector2(Side + AvatarSize + 14f, box.offsetMin.y);
            box.offsetMax = new Vector2(-buttons, box.offsetMax.y);
        }

        static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pivot)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.pivot = pivot;
            return rt;
        }

        static void Fill(RectTransform rt, Color color)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        static Image Bar(RectTransform parent, string name, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var rt = Rect(name, parent, min, max, new Vector2(0.5f, 0.5f));
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // A sliced image filling its parent (inset by <paramref name="inset"/>; negative reaches outside it).
        static Image Sliced(RectTransform parent, string name, Sprite sprite, Color color, float inset)
        {
            var rt = Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // Text stretched across its parent, inset from its top left (or bottom right, or filling it).
        static Text Label(RectTransform parent, Font font, int size, Color color, TextAnchor anchor, Vector2 at, Vector2 widthAndHeight,
                          bool bottom = false, bool fill = false)
        {
            var rt = fill ? Rect("Text", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f))
                          : Rect("Text", parent, bottom ? new Vector2(0f, 0f) : new Vector2(0f, 1f), bottom ? new Vector2(1f, 0f) : new Vector2(1f, 1f),
                                 bottom ? new Vector2(1f, 0f) : new Vector2(0f, 1f));
            if (fill) { rt.offsetMin = rt.offsetMax = Vector2.zero; }
            else { rt.anchoredPosition = at; rt.sizeDelta = widthAndHeight; }
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.raycastTarget = false;
            return text;
        }

        // A square with its corners cut at 45 degrees, filled or as an edge of this width (with a soft fall-off outside
        // a wide one, for the glow), sliced so the corners keep their size however big it's drawn.
        static readonly Dictionary<string, Sprite> shapes = new Dictionary<string, Sprite>();
        static Sprite CutSquare(bool outline, float width = 0f)
        {
            string key = $"{outline}:{width}";
            if (shapes.TryGetValue(key, out var made) && made != null) return made;
            const int n = 64;
            float cut = Cut, pad = outline && width > 4f ? 8f : 0f; // a glow reaches past the edge
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = $"Comm frame {key}", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // Distance in from the cut square's edge (negative outside it), in texels.
                    float fx = x + 0.5f - pad, fy = y + 0.5f - pad, size = n - 2f * pad;
                    float d = Mathf.Min(Mathf.Min(fx, fy), Mathf.Min(size - fx, size - fy));
                    float c1 = (fx + fy - cut) * 0.7071f, c2 = (size - fx + fy - cut) * 0.7071f;
                    float c3 = (fx + size - fy - cut) * 0.7071f, c4 = (size - fx + size - fy - cut) * 0.7071f;
                    d = Mathf.Min(d, Mathf.Min(Mathf.Min(c1, c2), Mathf.Min(c3, c4)));
                    float a;
                    if (!outline) a = Mathf.Clamp01(d + 0.5f);
                    else if (width <= 4f) a = Mathf.Clamp01(d + 0.5f) * Mathf.Clamp01(width - d + 0.5f);
                    else a = Mathf.Clamp01(1f - Mathf.Abs(d) / width) * 0.6f;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * a));
                }
            t.SetPixels32(px);
            t.Apply();
            float border = cut + pad + Mathf.Max(width, 2f) + 2f;
            var sprite = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                                       new Vector4(border, border, border, border));
            shapes[key] = sprite;
            return sprite;
        }

        // ---------- what he says ----------

        /// <summary>
        /// A line in play: it waits its turn behind what he's saying and moves on by itself, staying at least
        /// <paramref name="seconds"/> in all. An event goes ahead of the ambient lines waiting and takes over from one on
        /// screen (<see cref="Kind"/>). A line with <paramref name="stale"/> seconds that hasn't come up by then is dropped
        /// (chatter that would be out of date); 0 keeps an event however long it waits, and an ambient line waits
        /// <see cref="AmbientWait"/> at most. <paramref name="still"/> is checked right before it shows: false drops it.
        /// The same line twice in the queue is said once. Lines said in the same moment are one thing said: each after the
        /// one before. Returns the line's timing (null: not added, it's already waiting or on screen).
        /// </summary>
        public Timing Say(string id, string text, float seconds = 0f, float stale = 0f, Kind kind = Kind.Event, System.Func<bool> still = null,
                          bool follows = false)
        {
            if (string.IsNullOrEmpty(text)) return null;
            said.Add(id);
            // At a console he answers at once, in the console's place (a bad merge): it stays until his next line there.
            if (current != null && current.mode == Mode.Console)
            {
                var here = Make(id, text, Mode.Console, current.context, seconds, 0f);
                Begin(here);
                return here.timing;
            }
            if ((current != null && current.id == id && current.mode == Mode.Play) || queue.Exists(e => e.id == id)) return null;
            if (kind == Kind.Ambient && (stale <= 0f || stale > AmbientWait)) stale = AmbientWait;
            var entry = Make(id, text, Mode.Play, null, seconds, stale > 0f ? GameClock.UnscaledTime + stale : 0f);
            entry.kind = entry.timing.kind = kind;
            entry.still = still;
            entry.timing.conditioned = still != null;
            // (or, with follows, a line that goes on from what he's still saying of the last few seconds: a console's lines,
            // then the uplink it opened)
            entry.chained = entry.timing.chained = (sayFrame == Time.frameCount || (follows && lastGiven?.timing != null &&
                                                    GameClock.UnscaledTime - lastGiven.timing.said < 6f)) &&
                                                   lastGiven != null && lastGiven.mode == Mode.Play && (lastGiven == current || queue.Contains(lastGiven));
            if (entry.chained) entry.head = lastGiven.head ?? lastGiven;
            sayFrame = Time.frameCount;
            Add(entry);
            lastGiven = entry;
            return entry.timing;
        }

        int sayFrame = -1;
        Entry lastGiven;

        /// <summary>
        /// Lines he says over a screen: they take over from whatever he was saying, and each waits for Space, Enter or a
        /// click. They stop when <see cref="End"/> closes the screen's context.
        /// </summary>
        public void SayOver(string context, params (string id, string text)[] lines)
        {
            DropAll("a screen opened");
            foreach (var (id, text) in lines)
            {
                if (string.IsNullOrEmpty(text)) continue;
                said.Add(id);
                queue.Add(Make(id, text, Mode.Screen, context, 0f, 0f));
            }
            Next();
        }

        /// <summary>A line at a console: it takes the place of his last one there and stays until the next.</summary>
        public void SayAtConsole(string context, string id, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            said.Add(id);
            Remove(e => e.context == context, "the console moved on");
            if (current != null && current.mode != Mode.Console) Remove(e => true, "a console opened"); // the console has him now
            Begin(Make(id, text, Mode.Console, context, 0f, 0f));
        }

        /// <summary>Lines in play still waiting their turn are dropped (the one on screen finishes): a run's own once it's
        /// over, so they don't play at home.</summary>
        public void DropWaiting() => Remove(e => e.mode == Mode.Play, "moved on");

        /// <summary>Somewhere new (a run's landing, a city or back home): what he was saying about the last place stops,
        /// the line on screen too, so what he says here comes at once (in the same frame: no close and open between).</summary>
        public void Interrupt()
        {
            Remove(e => e.mode == Mode.Play, "moved on");
            if (current != null && current.mode == Mode.Play)
            {
                if (current.timing != null) current.timing.cutBy = "a new place";
                Next();
            }
        }

        /// <summary>This line gives way, on screen or waiting (an introduction, once he's doing the thing); the line said
        /// last, if it's waiting, takes its place.</summary>
        public void CutIf(string id)
        {
            Remove(e => e.mode == Mode.Play && e.id == id, "its moment passed");
            if (current != null && current.mode == Mode.Play && current.id == id)
            {
                // (the whole of what was said last: its first line and the ones said with it, in order)
                var lead = lastGiven?.head ?? lastGiven;
                if (lead != null && lead != current)
                {
                    var moving = queue.FindAll(q => q == lead || (q.head != null && q.head == lead));
                    foreach (var q in moving) queue.Remove(q);
                    queue.InsertRange(0, moving);
                }
                if (current.timing != null) current.timing.cutBy = "its moment passed";
                Next();
            }
        }

        /// <summary>Whether this line is on screen or waiting its turn.</summary>
        public bool Has(string id) => (current != null && current.id == id) || queue.Exists(e => e.id == id);

        /// <summary>A line of this kind would have to wait its turn now (an event waits for an event on screen or waiting;
        /// an ambient line for anything).</summary>
        public bool BusyFor(Kind kind)
        {
            if (current != null && current.mode != Mode.Play) return true;
            if (kind == Kind.Ambient) return current != null || queue.Count > 0;
            return (current != null && current.kind != Kind.Ambient) || queue.Exists(q => q.kind != Kind.Ambient);
        }

        // Lines waiting that match are dropped (why, for the audit).
        void Remove(System.Predicate<Entry> which, string why)
        {
            foreach (var e in queue) if (which(e)) Dropped(e, why);
            queue.RemoveAll(which);
        }

        // Everything waiting is dropped, and the line on screen is done.
        void DropAll(string why)
        {
            Remove(e => true, why);
            Finish(current, why);
            current = null;
        }

        static void Dropped(Entry e, string why)
        {
            if (e?.timing != null && e.timing.shown < 0f && e.timing.dropped.Length == 0) e.timing.dropped = why;
        }

        // The line on screen is done with: moved on, cut or silenced (one that never showed is dropped, and why).
        static void Finish(Entry e, string why = "")
        {
            if (e?.timing == null) return;
            if (e.timing.ended < 0f) e.timing.ended = GameClock.UnscaledTime;
            if (why.Length > 0) Dropped(e, why);
        }

        // Its condition, now (one that fails to run counts as not holding).
        static bool Holds(Entry e)
        {
            if (e.still == null) return true;
            try { return e.still(); }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"Repo City: the condition on his line {e.id} failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>Whether he's saying (or about to say) something for this screen or console.</summary>
        public bool Saying(string context) => (current != null && current.context == context) || queue.Exists(e => e.context == context);

        /// <summary>The screen or console closed: its lines stop, and he signs off unless something else is waiting.</summary>
        public void End(string context)
        {
            if (context == null) return;
            Remove(e => e.context == context, "its screen closed");
            if (current != null && current.context == context) Next();
        }

        /// <summary>Everything stops at once.</summary>
        public void Silence()
        {
            DropAll("silenced");
            StopVoice();
        }

        void StopVoice()
        {
            if (voice != null && (voice.isPlaying || voicePaused)) voice.Stop();
            voicePaused = false;
            voiceEnds = 0f;
        }

        static Entry Make(string id, string text, Mode mode, string context, float seconds, float staleAt)
        {
            var e = new Entry { id = id ?? text, text = text, mode = mode, context = context, seconds = seconds, staleAt = staleAt };
            string where = "";
            try { where = Where?.Invoke() ?? ""; } catch (System.Exception) { }
            e.timing = new Timing { id = e.id, mode = mode, said = GameClock.UnscaledTime, where = where };
            if (Timings.Count >= 4000) Timings.RemoveAt(0);
            Timings.Add(e.timing);
            return e;
        }

        void Add(Entry e)
        {
            // In play he never stacks up: past eight waiting, one goes: an ambient line, else a line about a moment, else a
            // brief, else the one said longest ago (the story's lines last).
            if (queue.Count >= 8)
            {
                int drop = queue.FindIndex(q => q.kind == Kind.Ambient);
                if (drop < 0) drop = queue.FindIndex(q => q.staleAt > 0f);
                if (drop < 0) drop = queue.FindIndex(q => q.kind == Kind.Brief);
                if (drop < 0)
                {
                    drop = 0;
                    for (int i = 1; i < queue.Count; i++)
                        if (queue[i].timing != null && queue[drop].timing != null && queue[i].timing.said < queue[drop].timing.said) drop = i;
                }
                Dropped(queue[drop], "too many waiting");
                queue.RemoveAt(drop);
            }
            if (e.kind == Kind.Event)
            {
                // Something just happened. A brief waiting gives way to it. What's on screen gives way to it at once if it's
                // an ambient line, a brief, or a line about a moment (one that would be out of date waiting: a stage, an
                // Overwriter), and so do the lines said together with that one; then it goes first. Otherwise it waits its
                // turn behind the story's lines already waiting, ahead of the rest (a line said with it follows it).
                Remove(q => q.mode == Mode.Play && q.kind == Kind.Brief, $"gave way to {e.id}");
                bool takeOver = !e.chained && current != null && current.mode == Mode.Play &&
                                (current.kind == Kind.Ambient || current.kind == Kind.Brief || current.staleAt > 0f);
                int at;
                if (e.chained && lastGiven != null && queue.Contains(lastGiven)) at = queue.IndexOf(lastGiven) + 1;
                else if (e.chained || takeOver) at = 0;
                else
                {
                    at = queue.FindIndex(q => q.mode == Mode.Play && (q.kind != Kind.Event || q.staleAt > 0f));
                    if (at < 0) at = queue.Count;
                }
                queue.Insert(at, e);
                if (takeOver)
                {
                    var cut = current.head ?? current;
                    Remove(q => q.mode == Mode.Play && q.head != null && q.head == cut, $"gave way to {e.id}");
                    if (current.timing != null) current.timing.cutBy = e.id;
                    Next();
                    return;
                }
            }
            else if (e.kind == Kind.Brief)
            {
                int at = queue.FindIndex(q => q.mode == Mode.Play && q.kind == Kind.Ambient);
                if (at < 0) queue.Add(e); else queue.Insert(at, e);
                if (current != null && current.mode == Mode.Play && current.kind == Kind.Ambient)
                {
                    if (current.timing != null) current.timing.cutBy = e.id;
                    Next();
                    return;
                }
            }
            else queue.Add(e);
            if (current == null) Next();
        }

        void Next()
        {
            Finish(current);
            current = null;
            StopVoice();
            // A kiosk keeper speaking at a counter: his next line waits until they're done.
            waitingOnKeeper = queue.Count > 0 && KioskKeeper.AnySpeaking;
            if (waitingOnKeeper) return;
            while (queue.Count > 0)
            {
                var e = queue[0];
                queue.RemoveAt(0);
                // A line said together with the one before it waited for that one, not for its moment.
                if (e.chained && e.timing != null) e.timing.said = Mathf.Max(e.timing.said, GameClock.UnscaledTime);
                if (e.mode == Mode.Play && !e.chained && e.staleAt > 0f && GameClock.UnscaledTime > e.staleAt) { Dropped(e, "out of date"); continue; }
                if (!Holds(e)) { Dropped(e, "no longer true"); continue; }
                Begin(e);
                return;
            }
        }

        // An event waiting its turn (a finished line doesn't keep it waiting for a long read pause).
        bool EventWaiting => queue.Exists(q => q.mode == Mode.Play && q.kind != Kind.Ambient);

        // The audit's stamps: the first letter out (and its condition then), and all of them (its condition then).
        void Stamp(Entry e)
        {
            var t = e?.timing;
            if (t == null) return;
            if (shown > 0 && t.shown < 0f)
            {
                t.shown = GameClock.UnscaledTime;
                t.held = Holds(e);
            }
            if (!e.typed && shown >= e.text.Length)
            {
                e.typed = true;
                t.heldToEnd = Holds(e);
            }
        }

        void Begin(Entry e)
        {
            StopVoice();
            if (current != null && current != e) Finish(current);
            voiceKey = VoiceLines.KeyFor(e.id, e.text);
            voiceStarted = false;
            current = last = e;
            shown = 0;
            charClock = 1f; // the first letter comes at once
            heldFor = 0f;
            flash = 1f;
            drawn = -1;
            shownIds.Add(e.id);
            Spoke?.Invoke(e.id, e.text);
        }

        // How long a finished line stays in play before the next one.
        static float Hold(Entry e) =>
            Mathf.Max(ReadPause + PausePerChar * e.text.Length, e.seconds - e.text.Length / Mathf.Max(1f, CharsPerSecond));

        // ---------- each frame ----------

        void Update()
        {
            bool paused = (game != null && game.Paused) || Time.timeScale == 0f;
            float dt = paused ? 0f : Mathf.Min(GameClock.UnscaledDelta, 0.1f);
            if (waitingOnKeeper && current == null && !KioskKeeper.AnySpeaking) Next();
            if (current != null && !paused && Pressed())
            {
                tookFrame = Time.frameCount;
                if (Typing) { shown = current.text.Length; Stamp(current); }
                else if (current.mode != Mode.Console) Next();
            }
            // His voice: it starts with the letters, waits with the game while it's paused, and the music dips under it.
            if (current != null && !voiceStarted && open > 0.6f && !paused)
            {
                voiceStarted = true;
                var clip = VoiceLines.Load(voiceKey);
                if (clip != null)
                {
                    voice.clip = clip;
                    voice.Play();
                    voiceEnds = Time.time + clip.length;
                    LastVoiceKey = voiceKey;
                    LastVoiceLine = current.id;
                    LastVoiceFrame = Time.frameCount;
                }
            }
            if (paused && voice.isPlaying) { voice.Pause(); voicePaused = true; }
            else if (!paused && voicePaused) { voice.UnPause(); voicePaused = false; }
            GameMusic.Duck = VoicePlaying || KioskKeeper.AnySpeaking ? MusicUnderVoice : 1f;
            if (VoicePlaying && KioskKeeper.AnySpeaking) OverlapFrames++;
            if (current != null && dt > 0f)
            {
                if (Typing)
                {
                    // Letters start once the box is mostly in; a space after a word gives his face a small nod.
                    if (open > 0.6f) charClock += dt * CharsPerSecond;
                    while (charClock >= 1f && shown < current.text.Length)
                    {
                        shown++;
                        charClock -= 1f;
                        if (shown < current.text.Length && char.IsWhiteSpace(current.text[shown]) && !char.IsWhiteSpace(current.text[shown - 1])) portrait.Word();
                    }
                    Stamp(current);
                }
                else
                {
                    heldFor += dt;
                    // In play a line moves on once it's been up long enough to read and he's finished saying it (sooner
                    // when an event is waiting: it shouldn't wait out a read pause).
                    if (current.mode == Mode.Play && heldFor >= (EventWaiting ? HurryPause : Hold(current)) && !VoicePlaying) Next();
                }
            }

            // In and out, with their sounds (and none for the letters).
            bool want = current != null;
            if (want && !up) { up = true; Opens++; GameSounds.Play("comm-open", 0.7f); }
            else if (!want && up) { up = false; Closes++; GameSounds.Play("comm-close", 0.7f); }
            float before = open;
            open = Mathf.MoveTowards(open, up ? 1f : 0f, GameClock.UnscaledDelta / (up ? OpenSeconds : CloseSeconds));
            bool visible = open > 0f;
            if (box.gameObject.activeSelf != visible) { box.gameObject.SetActive(visible); avatar.gameObject.SetActive(visible); }
            portrait.Shown = visible;
            if (hud != null) hud.LiftForComm(open);
            if (!visible) return;
            Draw(before != open);
        }

        bool Pressed()
        {
            if (testSkip) { testSkip = false; return true; }
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            bool enter = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            bool space = kb != null && kb.spaceKey.wasPressedThisFrame;
            bool padA = pad != null && pad.buttonSouth.wasPressedThisFrame;
            var pointer = Pointer.current; // (the mouse, or a finger on a phone)
            bool click = pointer != null && pointer.press.wasPressedThisFrame && (!(pointer is Mouse) || Cursor.lockState != CursorLockMode.Locked);
            bool onBox = click && RectTransformUtility.RectangleContainsScreenPoint(box, pointer.position.ReadValue(), null);
            switch (current.mode)
            {
                case Mode.Screen: return enter || space || padA || click;
                case Mode.Play:
                    // Space is the jump and a click looks around: in play only Enter, or a click on the box itself.
                    bool walking = game != null && game.Player != null && !game.Player.Frozen;
                    return (enter && walking) || onBox;
                default: return onBox;
            }
        }

        void Draw(bool moving)
        {
            // The box slides up from under the screen's edge; his face resolves in its corner.
            float ease = 1f - Mathf.Pow(1f - open, 3f);
            box.anchoredPosition = new Vector2(box.anchoredPosition.x, Mathf.Lerp(-(BoxHeight + 12f), Margin, ease));
            boxGroup.alpha = Mathf.Clamp01(open * 1.6f);
            portrait.Resolve = Mathf.Clamp01((open - 0.15f) / 0.85f);
            bool glitching = open < 1f;
            if (glitching || (current != null && flash > 0.6f))
            {
                // The glitch: a squeezed, jittering frame, the picture's rows slipping sideways, and bright bars.
                avatar.localScale = new Vector3(1f, Mathf.Lerp(0.06f, 1f, Mathf.SmoothStep(0f, 1f, open)), 1f);
                float jitter = glitching && Random.value < 0.5f ? Random.Range(-10f, 10f) * (1f - open) : 0f;
                avatar.anchoredPosition = FacePlace() + new Vector2(jitter, 0f);
                face.uvRect = new Rect(glitching ? Random.Range(-0.04f, 0.04f) * (1f - open) : 0f, 0f, 1f, 1f);
                avatarGroup.alpha = Mathf.Clamp01(open * 2f) * (glitching && Random.value < 0.25f ? 0.45f : 1f);
                for (int i = 0; i < glitch.Length; i++)
                {
                    bool on = glitching && Random.value < 0.55f;
                    glitch[i].enabled = on;
                    if (!on) continue;
                    var rt = glitch[i].rectTransform;
                    rt.sizeDelta = new Vector2(AvatarSize * Random.Range(0.3f, 1f), Random.Range(2f, 7f));
                    rt.anchoredPosition = new Vector2(Random.Range(-40f, 40f), Random.Range(-AvatarSize * 0.5f, AvatarSize * 0.5f));
                    glitch[i].color = Random.value < 0.5f ? Cyan : new Color(1f, 1f, 1f, 0.8f);
                }
            }
            else if (moving || avatar.localScale.y < 1f || glitch[0].enabled)
            {
                avatar.localScale = Vector3.one;
                avatar.anchoredPosition = FacePlace();
                face.uvRect = new Rect(0f, 0f, 1f, 1f);
                avatarGroup.alpha = 1f;
                foreach (var g in glitch) g.enabled = false;
            }

            // A new line flashes the box's top edge.
            flash = Mathf.MoveTowards(flash, 0f, GameClock.UnscaledDelta * 1.6f);
            edge.color = Color.Lerp(Edge, Ink, flash);
            var e = current ?? last;
            if (e == null) return;
            int count = current == null ? e.text.Length : Mathf.Clamp(shown, 0, e.text.Length);
            if (count != drawn || current == null)
            {
                drawn = count;
                GameFonts.Set(words, Visible(e, count));
            }
            PlaceCursor(e, count);
            string want = "";
            if (current != null && current.mode == Mode.Screen && !Typing)
                want = $"{Buttons.Pick("Space / Enter", "A", "Cross")}  {(queue.Exists(q => q.context == current.context) ? "next" : "close")}";
            if (hint.text != want) hint.text = want;
        }

        // The block cursor after the last letter typed, blinking, until the line moves on. Where the letters fall comes
        // from laying the whole line out the way the box does (the rest of the line is already there, clear).
        void PlaceCursor(Entry e, int count)
        {
            bool on = current != null && Mathf.Repeat(GameClock.UnscaledTime, 1.06f) < 0.62f;
            if (cursor.enabled != on) cursor.enabled = on;
            var size = words.rectTransform.rect.size;
            if (laidOut != e || laidOutSize != size || words.font != layoutFont)
            {
                laidOut = e;
                laidOutSize = size;
                layoutFont = words.font;
                layout.Populate(e.text, words.GetGenerationSettings(size));
            }
            var chars = layout.characters;
            if (chars.Count == 0) return;
            float ppu = Mathf.Max(words.pixelsPerUnit, 0.01f);
            Vector2 at;
            if (count < chars.Count && count < e.text.Length) at = chars[count].cursorPos;
            else
            {
                var lastChar = chars[Mathf.Min(chars.Count, e.text.Length) - 1];
                at = new Vector2(lastChar.cursorPos.x + lastChar.charWidth, lastChar.cursorPos.y);
            }
            cursor.rectTransform.anchoredPosition = new Vector2(at.x / ppu + 2f, at.y / ppu - 2f);
        }

        Font layoutFont;

        // The letters so far, and the rest of the line there but clear, so its lines wrap where they will at the end.
        static string Visible(Entry e, int count)
        {
            if (count >= e.text.Length) return e.text;
            return e.text.Substring(0, count) + "<color=#00000000>" + e.text.Substring(count) + "</color>";
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
