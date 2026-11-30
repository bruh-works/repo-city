using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The map (M or Tab): the world Repo Man is in, Repo City or a real city, seen live from straight above, north up.
    /// While it's open a top-down camera draws the world and the main view rests. Marked on it: Repo Man and the way he
    /// faces, the repos whose table shifts into a real city (in a real city, its repo towers), flagged bugs,
    /// Contribution Man, the waypoint and Repo City's districts, each with its distance and compass bearing from Repo
    /// Man. Hover a building to see its repo; click it (or any spot) to set a waypoint, which the compass shows too;
    /// right-click clears it. Wheel or + - zooms, drag or WASD pans, C finds Repo Man, M, Tab or Esc closes.
    /// Gamepad: View opens and closes, left stick pans, triggers zoom, A marks the middle, Y finds Repo Man, B closes.
    /// </summary>
    public class CityMap : MonoBehaviour
    {
        public static readonly Color WaypointColor = new Color(1f, 0.83f, 0.32f);
        static readonly Color Night = new Color32(0x0d, 0x11, 0x17, 0xff);
        static readonly Color Ink = new Color(0.75f, 1f, 0.8f);
        static readonly int MapModeId = Shader.PropertyToID("_RepoMapMode");
        const float CameraHeight = 1500f;

        public bool IsOpen { get; private set; }
        /// <summary>
        /// Losing signal (a story mission's Critical overwrite): only the streets and the names, no markers at all, not the
        /// towers, the waypoint or Repo Man himself. Street names and landmark names still read.
        /// </summary>
        public bool Dark { get; set; }
        /// <summary>Half the map's height on screen, in meters.</summary>
        public float Zoom => zoom;
        public Vector3 Center => center;
        /// <summary>Marks drawn on screen last frame, and how many of them kept their label.</summary>
        public int ShownMarkers { get; private set; }
        public int ShownLabels { get; private set; }
        /// <summary>The repo of the building under the cursor (-1: none), and what the tooltip says about it.</summary>
        public int HoverRepo => hoverRepo;
        public string HoverText => tooltipBack != null && tooltipBack.gameObject.activeSelf ? tooltip.text : "";
        public Camera MapCamera => mapCam;
        /// <summary>The search filter: which repos the map shows (MapFilter), and its panel.</summary>
        public MapFilter Filter { get; } = new MapFilter();
        public MapFilterPanel Panel => panel;
        /// <summary>The map's search box has the keyboard: M, Tab and Esc are typing, not closing the map.</summary>
        public bool TakesKeys => IsOpen && panel != null && panel.TakesKeys;
        /// <summary>Marks drawn for repos that match the filter (besides the usual ones), last frame.</summary>
        public int FilterMarks { get; private set; }
        /// <summary>Repos marked last frame as shifting into a real city (in a real city, its towers) that the filter kept.</summary>
        public int RepoMarks { get; private set; }
        /// <summary>A real city's landmarks marked on the map last frame.</summary>
        public int LandmarkMarks { get; private set; }
        static readonly Color LandmarkColor = new Color(1f, 0.86f, 0.5f);

        MapFilterPanel panel;
        int filterBuiltFor = -1;
        readonly List<int> visible = new List<int>();
        readonly List<int> matchesOnScreen = new List<int>();
        readonly HashSet<int> portalRepos = new HashSet<int>();

        RepoCityGame game;
        Camera main, mapCam;
        int mainMask;
        bool fogWas;
        float zoom, minZoom, maxZoom;
        Vector3 center;
        readonly Dictionary<string, Vector3> views = new Dictionary<string, Vector3>(); // per world: center x, center z, zoom

        Canvas canvas;
        RectTransform layer;
        Font font;
        Text header, subheader, help, readout, credit, scaleText, tooltip, reticle;
        Image tooltipBack, scaleBar;
        Sprite circle, ring, diamond, arrow;

        int hoverRepo = -1;
        Vector3 hoverAt, hoverDoor;
        float hoverSize;
        Vector3 cursorWorld;
        bool cursorOnMap;
        Vector3? testCursor;
        bool dragging;
        Vector2 dragFrom;
        Vector3 dragCenter;
        float dragMoved;
        readonly List<(int door, string city)> portals = new List<(int, string)>(); // Repo City doors of the repos with a real city
        const int LabeledPortals = 12; // the nearest ones get their names written; the rest are just diamonds
        readonly List<(float d, int i)> portalOrder = new List<(float, int)>();
        readonly HashSet<int> labeled = new HashSet<int>();

        class Mark { public Image icon; public Text label; }
        readonly List<Mark> marks = new List<Mark>();
        struct Spec
        {
            public Vector3 world;
            public Sprite sprite;
            public Color color;
            public float size, rotation;
            public string label;
            public int priority;     // higher draws on top and gets its label placed first
            public bool keepOnScreen; // pinned to the edge when off the map (Repo Man, the waypoint)
            public bool centered;     // a label with no icon, centered on its spot (district names)
        }
        readonly List<Spec> specs = new List<Spec>();
        readonly List<Rect> taken = new List<Rect>();

        public static CityMap Create(RepoCityGame game)
        {
            var go = new GameObject("Map");
            var map = go.AddComponent<CityMap>();
            map.game = game;
            map.main = Camera.main;

            var camGo = new GameObject("Map Camera");
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // straight down: up on screen is north (+Z)
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.allowHDR = true;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 4000f;
            cam.depth = (map.main != null ? map.main.depth : 0f) + 5f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cam.enabled = false;
            map.mapCam = cam;

            map.BuildUI(go.transform);
            map.Filter.RepoPicked += map.FlyTo;
            return map;
        }

        /// <summary>For tests and screenshots: center the map on a spot at this zoom (half the map's height, in meters).</summary>
        public void CenterOn(Vector3 world, float halfHeight)
        {
            center = Flat(world);
            zoom = Mathf.Clamp(halfHeight, minZoom, maxZoom);
            ClampCenter();
        }

        /// <summary>Centers the map on a repo's building (in a real city, its tower) and zooms in if far out.</summary>
        public void FlyTo(int repo)
        {
            if (repo < 0) return;
            Vector3? at = null;
            if (game.InRealCity) { if (game.Real.TryDoor(repo, out var door)) at = door.position; }
            else
                foreach (var lot in game.city.Layout.lots)
                    if (lot.repoIndex == repo) { at = lot.position; break; }
            if (!at.HasValue) return;
            center = Flat(at.Value);
            zoom = Mathf.Clamp(Mathf.Min(zoom, 260f), minZoom, maxZoom);
            ClampCenter();
        }

        // ---------- open and close ----------

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            bool real = game.InRealCity && game.Real.Built;
            float radius = game.city.Layout.outerRadius;
            minZoom = real ? 50f : 35f;
            maxZoom = real ? Mathf.Max(game.Real.Area.width, game.Real.Area.height) * 0.55f : radius * 1.15f;
            if (views.TryGetValue(game.WorldKey, out var view)) { center = new Vector3(view.x, 0f, view.y); zoom = view.z; }
            else if (real) { center = Flat(game.Player.transform.position); zoom = 900f; }
            else { center = Vector3.zero; zoom = radius * 1.08f; } // the first look: the whole city
            zoom = Mathf.Clamp(zoom, minZoom, maxZoom);
            ClampCenter();
            FindPortals();
            // The filter reads the city's repos once, and again once the real cities' index has loaded (web builds load it).
            int cities = game.Real.Index?.cities?.Length ?? 0;
            if (!Filter.Built || filterBuiltFor != cities)
            {
                Filter.Build(game.city.City, game.city.Layout.wedges, game.Real.Index);
                filterBuiltFor = cities;
            }

            if (main != null) { mainMask = main.cullingMask; main.cullingMask = 0; } // the main view rests (and stays Camera.main)
            fogWas = RenderSettings.fog;
            RenderSettings.fog = false;
            Shader.SetGlobalFloat(MapModeId, 1f);
            ApplyCamera();
            mapCam.enabled = true;
            dragging = false;

            if (real)
            {
                header.text = $"{game.Real.Manifest.name.ToUpperInvariant()}  ·  MAP";
                subheader.text = Dark ? "SIGNAL LOST: no markers, not even you. The street names and landmarks still read."
                                      : $"Real streets from OpenStreetMap, rebuilt in code  ·  {game.Real.Doors.Count} repos live here  ·  north is up";
                credit.text = $"Map data {game.Real.Manifest.attribution}";
            }
            else
            {
                header.text = "REPO CITY  ·  MAP";
                subheader.text = $"{game.city.City.repos.Length:N0} live repos from GitHub  ·  rings are years, oldest in the middle  ·  north is up";
                credit.text = "";
            }
            canvas.gameObject.SetActive(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            panel.Blur();
            views[game.WorldKey] = new Vector3(center.x, center.z, zoom);
            mapCam.enabled = false;
            canvas.gameObject.SetActive(false);
            if (main != null) main.cullingMask = mainMask;
            RenderSettings.fog = fogWas;
            Shader.SetGlobalFloat(MapModeId, 0f);
            testCursor = null;
            hoverRepo = -1;
        }

        /// <summary>For tests: point the map's cursor at a spot in the world (null hands it back to the mouse).</summary>
        public void PointAt(Vector3? world)
        {
            testCursor = world;
            cursorOnMap = world.HasValue;
        }

        /// <summary>For tests: click the map at a spot in the world, as the mouse would.</summary>
        public void ClickAt(Vector3 world)
        {
            PointAt(world);
            UpdateHover();
            Click();
        }

        void FindPortals()
        {
            portals.Clear();
            if (game.InRealCity || game.Real.Index?.cities == null) return;
            var city = game.city;
            var doorOf = new Dictionary<int, int>();
            for (int i = 0; i < city.Doors.Count; i++) doorOf[city.Doors[i].repoIndex] = i;
            var indexOf = new Dictionary<string, int>();
            for (int i = 0; i < city.City.repos.Length; i++) indexOf[city.City.repos[i].id] = i;
            foreach (var c in game.Real.Index.cities)
                foreach (var id in c.repoIds)
                    if (indexOf.TryGetValue(id, out int ri) && doorOf.TryGetValue(ri, out int di)) portals.Add((di, c.name));
        }

        // The marks nearest Repo Man (of these positions) that get a label.
        void NearestLabeled(List<Vector3> positions)
        {
            var me = game.Player.transform.position;
            portalOrder.Clear();
            for (int i = 0; i < positions.Count; i++) portalOrder.Add(((positions[i] - me).sqrMagnitude, i));
            portalOrder.Sort((a, b) => a.d.CompareTo(b.d));
            labeled.Clear();
            for (int k = 0; k < portalOrder.Count && k < LabeledPortals; k++) labeled.Add(portalOrder[k].i);
        }
        readonly List<Vector3> positions = new List<Vector3>();

        // ---------- every frame while open ----------

        void LateUpdate()
        {
            if (!IsOpen || game.Player == null) return;
            panel.Tick();
            HandleInput();
            ApplyCamera();
            UpdateHover();
            DrawMarks();
            DrawStreetNames();
            UpdateTexts();
        }

        /// <summary>Street names written on the map last frame (in a real city).</summary>
        public int ShownStreetNames { get; private set; }
        readonly List<Text> streetTexts = new List<Text>();
        readonly Dictionary<string, Vector2> nameSizes = new Dictionary<string, Vector2>();
        Text measure;

        // A real city's street names, along their streets: the big roads always, smaller ones as you zoom in, each kept
        // clear of the marks' labels and of each other, and only where the street is long enough on screen to hold it.
        void DrawStreetNames()
        {
            int used = 0;
            var names = game.InRealCity && game.Real.Built ? game.Real.Names : null;
            if (names != null)
            {
                float mpp = MetersPerPixel, scale = Mathf.Max(canvas.scaleFactor, 0.01f);
                int maxRank = mpp < 1.1f ? 5 : mpp < 2.4f ? 4 : mpp < 5f ? 3 : 2;
                var half = new Vector2(Screen.width, Screen.height) * 0.5f;
                var view = new Rect(-half / scale + new Vector2(0f, 96f), half * 2f / scale - new Vector2(0f, 224f));
                foreach (var label in names.MapLabels)
                {
                    if (label.rank > maxRank) break; // sorted by rank, then length
                    if (used >= 90) break;
                    var at = (ScreenOf(RealCity.Origin + new Vector3(label.at.x, 0f, label.at.y)) - half) / scale;
                    if (!view.Contains(at)) continue;
                    var size = NameSize(label.name);
                    if (label.length / (mpp * scale) < size.x * 1.15f) continue;
                    float angle = Mathf.Atan2(label.dir.y, label.dir.x) * Mathf.Rad2Deg;
                    if (angle > 90f) angle -= 180f; else if (angle < -90f) angle += 180f; // never upside down
                    float c = Mathf.Abs(Mathf.Cos(angle * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(angle * Mathf.Deg2Rad));
                    float w = size.x * c + size.y * s, h = size.x * s + size.y * c;
                    var box = new Rect(at.x - w * 0.5f, at.y - h * 0.5f, w, h);
                    if (!Free(box)) continue;
                    taken.Add(box);
                    var t = StreetText(used++);
                    GameFonts.Set(t, label.name);
                    var rt = t.rectTransform;
                    rt.anchoredPosition = at;
                    rt.sizeDelta = size + new Vector2(4f, 0f);
                    rt.localEulerAngles = new Vector3(0f, 0f, angle);
                    t.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < streetTexts.Count; i++) streetTexts[i].gameObject.SetActive(false);
            ShownStreetNames = used;
        }

        Vector2 NameSize(string name)
        {
            if (nameSizes.TryGetValue(name, out var size)) return size;
            if (measure == null) { measure = NewText(layer, 15, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, Ink); measure.gameObject.SetActive(false); }
            GameFonts.Set(measure, name);
            size = new Vector2(measure.preferredWidth, measure.preferredHeight);
            if (size.x <= 0f) size = new Vector2(name.Length * 8.2f, 18f); // a guess, if the font couldn't measure it
            nameSizes[name] = size;
            return size;
        }

        Text StreetText(int i)
        {
            while (streetTexts.Count <= i)
            {
                var t = NewText(layer, 15, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Color(0.86f, 0.96f, 0.89f));
                t.transform.SetAsFirstSibling(); // under the marks and their labels
                streetTexts.Add(t);
            }
            return streetTexts[i];
        }

        float MetersPerPixel => zoom * 2f / Mathf.Max(1, Screen.height);

        Vector2 ScreenOf(Vector3 world)
        {
            float mpp = MetersPerPixel;
            return new Vector2(Screen.width * 0.5f + (world.x - center.x) / mpp, Screen.height * 0.5f + (world.z - center.z) / mpp);
        }

        Vector3 WorldOf(Vector2 screen)
        {
            float mpp = MetersPerPixel;
            return new Vector3(center.x + (screen.x - Screen.width * 0.5f) * mpp, 0f, center.z + (screen.y - Screen.height * 0.5f) * mpp);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void ApplyCamera()
        {
            mapCam.orthographicSize = zoom;
            mapCam.transform.position = new Vector3(center.x, CameraHeight, center.z);
        }

        void ClampCenter()
        {
            Vector2 min, max;
            if (game.InRealCity && game.Real.Built) { min = game.Real.Area.min; max = game.Real.Area.max; }
            else { float r = game.city.Layout.outerRadius; min = new Vector2(-r, -r); max = new Vector2(r, r); }
            center = new Vector3(Mathf.Clamp(center.x, min.x, max.x), 0f, Mathf.Clamp(center.z, min.y, max.y));
        }

        void ZoomAt(Vector2 screen, float factor)
        {
            var before = WorldOf(screen);
            zoom = Mathf.Clamp(zoom * factor, minZoom, maxZoom);
            center += before - WorldOf(screen); // keep the spot under the cursor where it was
        }

        // Two fingers down on a touch screen: where between them, and how much nearer they've come since the last frame
        // (the zoom's factor: over 1 out, under 1 in).
        float pinchWas = -1f;
        bool Pinch(out Vector2 at, out float factor)
        {
            at = Vector2.zero;
            factor = 1f;
            var ts = Touchscreen.current;
            UnityEngine.InputSystem.Controls.TouchControl a = null, b = null;
            if (ts != null)
                foreach (var t in ts.touches)
                    if (t.press.isPressed) { if (a == null) a = t; else { b = t; break; } }
            if (a == null || b == null) { pinchWas = -1f; return false; }
            var pa = a.position.ReadValue();
            var pb = b.position.ReadValue();
            float d = (pa - pb).magnitude;
            at = (pa + pb) * 0.5f;
            if (pinchWas > 1f && d > 1f) factor = pinchWas / d;
            pinchWas = d;
            return true;
        }

        Vector2 CursorPosition()
        {
            if (testCursor.HasValue) return ScreenOf(testCursor.Value);
            var pointer = Pointer.current; // (the mouse, or a finger)
            if (TouchControls.Phone && pointer != null) return pointer.position.ReadValue(); // (a phone: where the finger is or was)
            if (Buttons.Pad || pointer == null) return new Vector2(Screen.width, Screen.height) * 0.5f; // (a pad's is the middle)
            return pointer.position.ReadValue();
        }

        void HandleInput()
        {
            var mouse = Mouse.current;
            var pointer = Pointer.current; // (the mouse, or a finger)
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            float dt = GameClock.UnscaledDelta;
            var middle = new Vector2(Screen.width, Screen.height) * 0.5f;
            bool padCursor = Buttons.Pad && !TouchControls.Phone; // (a phone's touch controls work a pad: its finger's the cursor)
            var cursor = CursorPosition();
            // The filter panel takes the clicks and the wheel over it, and the keys while its search box is in use.
            bool overPanel = !testCursor.HasValue && panel.Covers(cursor);
            if (panel.TakesKeys) kb = null;
            cursorOnMap = testCursor.HasValue || padCursor ||
                          (pointer != null && !overPanel && cursor.x >= 0f && cursor.y >= 0f && cursor.x <= Screen.width && cursor.y <= Screen.height);
            if (reticle != null && reticle.gameObject.activeSelf != (padCursor && !testCursor.HasValue)) reticle.gameObject.SetActive(padCursor && !testCursor.HasValue);
            // Two fingers pinch: zoom about their middle (and no one-finger drag meanwhile).
            bool pinching = Pinch(out var pinchAt, out float pinchBy);
            if (pinching) { dragging = false; if (pinchBy != 1f) ZoomAt(pinchAt, pinchBy); }

            // Zoom: the wheel and + - keep the spot under the cursor in place; the triggers zoom on the middle.
            float steps = 0f;
            if (mouse != null && !overPanel)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) steps += Mathf.Sign(scroll);
            }
            if (kb != null)
            {
                if (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed) steps += 4f * dt;
                if (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed) steps -= 4f * dt;
            }
            if (steps != 0f) ZoomAt(cursorOnMap ? cursor : middle, Mathf.Pow(0.82f, steps));
            if (pad != null)
            {
                float padSteps = (pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue()) * 4f * dt;
                if (padSteps != 0f) ZoomAt(middle, Mathf.Pow(0.82f, padSteps));
            }

            // Pan: keys and the left stick move about a screen's height a second; dragging moves with the cursor.
            var pan = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) pan.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) pan.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) pan.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) pan.x -= 1f;
            }
            if (pad != null) pan += pad.leftStick.ReadValue();
            center += new Vector3(pan.x, 0f, pan.y) * (zoom * 1.1f * dt);

            if (pointer != null && !testCursor.HasValue && !pinching)
            {
                if (pointer.press.wasPressedThisFrame && !overPanel) { dragging = true; dragFrom = cursor; dragCenter = center; dragMoved = 0f; }
                if (dragging)
                {
                    dragMoved = Mathf.Max(dragMoved, (cursor - dragFrom).magnitude);
                    float mpp = MetersPerPixel;
                    if (dragMoved > 5f) center = dragCenter - new Vector3((cursor.x - dragFrom.x) * mpp, 0f, (cursor.y - dragFrom.y) * mpp);
                    if (!pointer.press.isPressed)
                    {
                        dragging = false;
                        if (dragMoved <= 5f) { UpdateHover(); Click(); }
                    }
                }
                if (mouse != null && mouse.rightButton.wasPressedThisFrame && !overPanel) game.ClearWaypoint();
            }
            if ((kb != null && kb.cKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame))
                center = Flat(game.Player.transform.position);
            if (pad != null && pad.buttonSouth.wasPressedThisFrame)
            {
                PointAt(WorldOf(middle));
                UpdateHover();
                Click();
                PointAt(null);
            }
            ClampCenter();
        }

        // The building under the cursor: in Repo City any repo's building, in a real city a repo's tower.
        void UpdateHover()
        {
            hoverRepo = -1;
            cursorWorld = WorldOf(CursorPosition());
            if (!cursorOnMap || (dragging && dragMoved > 5f)) return;
            float mpp = MetersPerPixel;
            if (game.InRealCity)
            {
                float best = Mathf.Max(30f, 16f * mpp);
                foreach (var d in game.Real.Doors)
                {
                    float dist = Flat(d.position - cursorWorld).magnitude;
                    if (dist < best) { best = dist; hoverRepo = d.repoIndex; hoverAt = hoverDoor = d.position; hoverSize = 40f / mpp; }
                }
                return;
            }
            var lots = game.city.Layout.lots;
            float nearest = float.MaxValue;
            int lot = -1;
            for (int i = 0; i < lots.Count; i++)
            {
                float dist = Flat(lots[i].position - cursorWorld).magnitude;
                if (dist < lots[i].footprint * 0.75f + 6f * mpp && dist < nearest) { nearest = dist; lot = i; }
            }
            if (lot < 0) return;
            hoverRepo = lots[lot].repoIndex;
            hoverAt = lots[lot].position;
            hoverSize = lots[lot].footprint * 1.5f / mpp;
            int di = game.city.Doors.FindIndex(d => d.repoIndex == hoverRepo);
            hoverDoor = di >= 0 ? game.city.Doors[di].position : hoverAt;
        }

        // Click: the building under the cursor becomes the waypoint (click it again to clear it), or the spot itself.
        void Click()
        {
            if (hoverRepo >= 0)
            {
                var current = game.ActiveWaypoint;
                if (current != null && current.repoIndex == hoverRepo) game.ClearWaypoint();
                else game.SetWaypoint(hoverDoor, game.city.City.repos[hoverRepo].id, hoverRepo);
            }
            else if (cursorOnMap) game.SetWaypoint(cursorWorld, "Marked spot", -1);
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        static Color Light(Color c) => Color.Lerp(c, Color.white, 0.45f);

        static string Distance(Vector3 from, Vector3 to)
        {
            float d = Flat(to - from).magnitude;
            return d >= 1000f ? $"{d / 1000f:0.0} km" : $"{d:0} m";
        }

        static int Bearing(Vector3 from, Vector3 to)
        {
            var d = to - from;
            return Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f)) % 360;
        }

        string FromRepoMan(Vector3 to)
        {
            var me = game.Player.transform.position;
            return $"{Distance(me, to)} · {Bearing(me, to):000}°";
        }

        void DrawMarks()
        {
            specs.Clear();
            var city = game.city;
            var me = game.Player.transform.position;
            if (!game.InRealCity)
            {
                float rim = city.Layout.outerRadius + 36f;
                foreach (var w in city.Layout.wedges)
                {
                    float m = (w.startRad + w.endRad) * 0.5f;
                    specs.Add(new Spec { world = new Vector3(Mathf.Cos(m), 0f, Mathf.Sin(m)) * rim, centered = true, priority = 1,
                                         label = $"<color=#{Hex(Light(w.color))}>{w.name.ToUpperInvariant()}</color>" });
                }
                // The repos whose table shifts into a real city (those the filter keeps).
                panel.SetLocal(null);
                visible.Clear();
                portalRepos.Clear();
                for (int i = 0; i < portals.Count; i++)
                {
                    int ri = city.Doors[portals[i].door].repoIndex;
                    portalRepos.Add(ri);
                    if (Filter.Matches(ri)) visible.Add(i);
                }
                positions.Clear();
                foreach (int i in visible) positions.Add(city.Doors[portals[i].door].position);
                NearestLabeled(positions);
                for (int k = 0; k < visible.Count; k++)
                {
                    int i = visible[k];
                    var d = city.Doors[portals[i].door];
                    var repo = city.City.repos[d.repoIndex];
                    var c = game.DistrictColor(repo);
                    bool named = labeled.Contains(k);
                    specs.Add(new Spec { world = d.position, sprite = diamond, color = c, size = named ? 18f : 11f, priority = named ? 5 : 3,
                                         label = named ? $"<color=#{Hex(Light(c))}>{repo.id}</color>  <size=14>to {portals[i].city}</size>\n<size=15>{FromRepoMan(d.position)}</size>" : null });
                }
                AddFilterMarks();
                foreach (var d in city.Doors)
                    if (city.Bugs.IsFlagged(d.repoIndex))
                        specs.Add(new Spec { world = d.position, sprite = circle, color = RepoCompass.BugColor, size = 16f, priority = 6,
                                             label = $"<color=#ff8f8f>Bug: {city.City.repos[d.repoIndex].id}</color>\n<size=15>{FromRepoMan(d.position)}</size>" });
                var cm = game.ContributionMan;
                if (cm != null)
                    specs.Add(new Spec { world = cm.position, sprite = circle, color = new Color(0.35f, 0.9f, 1f), size = 12f, priority = 2,
                                         label = "<color=#80e2ff>Contribution Man</color>" });
            }
            else
            {
                // The towers of the repos placed in this city (those the filter keeps).
                visible.Clear();
                for (int i = 0; i < game.Real.Doors.Count; i++) if (Filter.Matches(game.Real.Doors[i].repoIndex)) visible.Add(i);
                panel.SetLocal(Filter.Active ? $"{visible.Count} of the {game.Real.Doors.Count} towers in {game.Real.Manifest.name}" : null);
                positions.Clear();
                foreach (int i in visible) positions.Add(game.Real.Doors[i].position);
                NearestLabeled(positions);
                FilterMarks = 0;
                for (int k = 0; k < visible.Count && !Dark; k++)
                {
                    var d = game.Real.Doors[visible[k]];
                    var repo = city.City.repos[d.repoIndex];
                    var c = game.DistrictColor(repo);
                    bool named = labeled.Contains(k);
                    specs.Add(new Spec { world = d.position, sprite = diamond, color = c, size = named ? 18f : 12f, priority = named ? 5 : 3,
                                         label = named ? $"<color=#{Hex(Light(c))}>{repo.id}</color>\n<size=15>{FromRepoMan(d.position)}</size>" : null });
                }
                // The city's landmarks (OpenStreetMap points of interest): a small gold dot and the name.
                LandmarkMarks = 0;
                var landmarks = game.Real.Landmarks;
                if (landmarks != null)
                    foreach (var l in landmarks.Landmarks)
                    {
                        specs.Add(new Spec { world = l.position, sprite = Dark ? null : circle, color = LandmarkColor, size = 9f, priority = 4, centered = Dark,
                                             label = $"<color=#ffe6a8>{l.name}</color>" });
                        LandmarkMarks++;
                    }
            }
            RepoMarks = Dark ? 0 : visible.Count;
            var wp = game.ShownWaypoint;
            if (wp != null && !Dark)
                specs.Add(new Spec { world = wp.position, sprite = ring, color = WaypointColor, size = 30f, priority = 9, keepOnScreen = true,
                                     label = $"<color=#ffd65c>{wp.label}</color>\n<size=15>{FromRepoMan(wp.position)}</size>" });
            if (hoverRepo >= 0)
                specs.Add(new Spec { world = hoverAt, sprite = ring, color = Color.white, size = Mathf.Clamp(hoverSize, 22f, 90f), priority = 8 });
            var f = game.Player.transform.forward;
            if (!Dark || !game.InRealCity)
                specs.Add(new Spec { world = me, sprite = arrow, color = new Color(0.6f, 1f, 0.7f), size = 30f, priority = 10, keepOnScreen = true,
                                 rotation = -Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, label = "<color=#a6ffb8>Repo Man</color>" });

            // Place labels by priority, each on the free side of its mark (or not at all), then draw low to high.
            float scale = Mathf.Max(canvas.scaleFactor, 0.01f);
            var half = new Vector2(Screen.width, Screen.height) * 0.5f;
            var bounds = new Rect(-half / scale, half * 2f / scale);
            specs.Sort((a, b) => b.priority.CompareTo(a.priority));
            taken.Clear();
            int used = 0, labels = 0;
            foreach (var s in specs)
            {
                var at = (ScreenOf(s.world) - half) / scale;
                if (!bounds.Contains(at))
                {
                    if (!s.keepOnScreen) continue;
                    at = new Vector2(Mathf.Clamp(at.x, bounds.xMin + 24f, bounds.xMax - 24f), Mathf.Clamp(at.y, bounds.yMin + 100f, bounds.yMax - 130f));
                }
                var mark = GetMark(used++);
                mark.icon.gameObject.SetActive(s.sprite != null);
                if (s.sprite != null)
                {
                    var rt = mark.icon.rectTransform;
                    mark.icon.sprite = s.sprite;
                    mark.icon.color = s.color;
                    rt.anchoredPosition = at;
                    rt.sizeDelta = new Vector2(s.size, s.size);
                    rt.localEulerAngles = new Vector3(0f, 0f, s.rotation);
                }
                bool shown = false;
                if (!string.IsNullOrEmpty(s.label))
                {
                    var t = mark.label;
                    t.gameObject.SetActive(true);
                    GameFonts.Set(t, s.label); // a Chinese landmark's name needs Repo City Han
                    var size = new Vector2(t.preferredWidth + 4f, t.preferredHeight);
                    float gap = s.sprite != null ? s.size * 0.5f + 6f : 0f;
                    var right = new Rect(at.x + gap, at.y - size.y * 0.5f, size.x, size.y);
                    var left = new Rect(at.x - gap - size.x, at.y - size.y * 0.5f, size.x, size.y);
                    var middle = new Rect(at.x - size.x * 0.5f, at.y - size.y * 0.5f, size.x, size.y);
                    Rect? spot = s.centered ? (Free(middle) ? middle : (Rect?)null)
                               : Free(right) ? right : Free(left) ? left : s.keepOnScreen ? right : (Rect?)null;
                    if (spot.HasValue)
                    {
                        taken.Add(spot.Value);
                        var lr = t.rectTransform;
                        lr.pivot = new Vector2(0f, 0.5f);
                        lr.anchoredPosition = new Vector2(spot.Value.xMin, spot.Value.center.y);
                        lr.sizeDelta = size;
                        t.alignment = s.centered ? TextAnchor.MiddleCenter : spot.Value.xMin < at.x ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                        shown = true;
                        labels++;
                    }
                    else t.gameObject.SetActive(false);
                }
                if (!shown) mark.label.gameObject.SetActive(false);
            }
            // Draw order: the highest priority last (on top).
            for (int i = used - 1; i >= 0; i--)
            {
                marks[i].icon.transform.SetAsLastSibling();
                marks[i].label.transform.SetAsLastSibling();
            }
            for (int i = used; i < marks.Count; i++)
            {
                marks[i].icon.gameObject.SetActive(false);
                marks[i].label.gameObject.SetActive(false);
            }
            ShownMarkers = used;
            ShownLabels = labels;
        }

        // With the filter on, besides the usual marks: a small diamond on each matching building on screen (when there
        // aren't too many to read) and the names of the biggest dozen.
        const int FilterDots = 300, FilterNames = 12;
        void AddFilterMarks()
        {
            FilterMarks = 0;
            if (!Filter.Active) return;
            var city = game.city;
            var lots = city.Layout.lots;
            matchesOnScreen.Clear();
            for (int i = 0; i < lots.Count; i++)
            {
                int ri = lots[i].repoIndex;
                if (portalRepos.Contains(ri) || !Filter.Matches(ri)) continue;
                var s = ScreenOf(lots[i].position);
                if (s.x < 0f || s.y < 0f || s.x > Screen.width || s.y > Screen.height) continue;
                matchesOnScreen.Add(i);
            }
            matchesOnScreen.Sort((a, b) => city.City.repos[lots[b].repoIndex].stars.CompareTo(city.City.repos[lots[a].repoIndex].stars));
            bool dots = matchesOnScreen.Count <= FilterDots;
            for (int k = 0; k < matchesOnScreen.Count; k++)
            {
                bool named = k < FilterNames;
                if (!dots && !named) break;
                var lot = lots[matchesOnScreen[k]];
                var repo = city.City.repos[lot.repoIndex];
                var c = game.DistrictColor(repo);
                specs.Add(new Spec { world = lot.position, sprite = diamond, color = c, size = named ? 13f : 8f, priority = named ? 4 : 2,
                                     label = named ? $"<color=#{Hex(Light(c))}>{repo.id}</color>" : null });
                FilterMarks++;
            }
        }

        bool Free(Rect r)
        {
            foreach (var t in taken) if (t.Overlaps(r)) return false;
            return true;
        }

        void UpdateTexts()
        {
            float scale = Mathf.Max(canvas.scaleFactor, 0.01f);
            var city = game.city;
            // The tooltip: the hovered building's repo.
            if (hoverRepo >= 0)
            {
                var repo = city.City.repos[hoverRepo];
                var wedge = city.Layout.wedges.Find(w => w.key == repo.group);
                string district = wedge != null ? wedge.name : repo.lang;
                int open = city.Bugs.Remaining(hoverRepo);
                string bugs = open > 0 ? $"   ·   {open} bug{(open == 1 ? "" : "s")} open{(city.Bugs.IsFlagged(hoverRepo) ? ", flagged" : "")}" : "";
                var realCity = game.Real.CityOf(repo.id);
                string shift = game.InRealCity ? $"\nIts tower in {game.Real.Manifest.name}" : realCity != null ? $"\nIts table shifts into {realCity.name}" : "";
                var current = game.ActiveWaypoint;
                string click = Buttons.Pad ? Buttons.Confirm : "Click";
                string action = current != null && current.repoIndex == hoverRepo ? $"{click}: clear the waypoint" : $"{click}: set a waypoint";
                tooltip.text = $"<b>{repo.id}</b>\n{repo.stars:N0} stars   ·   {district}   ·   since {repo.CreatedYear}\n" +
                               $"{(repo.HasPlace ? repo.ShortPlace : "The Cloud")}{bugs}{shift}\n" +
                               $"{FromRepoMan(hoverDoor)} from Repo Man\n<color=#ffd65c>{action}</color>";
                var size = new Vector2(tooltip.preferredWidth + 28f, tooltip.preferredHeight + 20f);
                var back = tooltipBack.rectTransform;
                back.sizeDelta = size;
                var at = (CursorPosition() - new Vector2(Screen.width, Screen.height) * 0.5f) / scale + new Vector2(22f, -22f);
                float maxX = Screen.width * 0.5f / scale - size.x - 12f, minY = -Screen.height * 0.5f / scale + size.y + 12f;
                back.anchoredPosition = new Vector2(Mathf.Min(at.x, maxX), Mathf.Max(at.y, minY));
                tooltipBack.gameObject.SetActive(true);
                tooltipBack.transform.SetAsLastSibling();
            }
            else tooltipBack.gameObject.SetActive(false);

            readout.text = cursorOnMap ? $"Cursor   {FromRepoMan(cursorWorld)} from Repo Man" : "";

            // Scale bar: a round distance between about 80 and 220 units long.
            float perMeter = 1f / (MetersPerPixel * scale);
            float meters = 10f;
            foreach (float n in new[] { 10f, 20f, 25f, 50f, 100f, 200f, 250f, 500f, 1000f, 2000f, 2500f, 5000f })
                if (n * perMeter <= 220f) meters = n;
            scaleBar.rectTransform.sizeDelta = new Vector2(meters * perMeter, 4f);
            scaleText.text = meters >= 1000f ? $"{meters / 1000f:0.#} km" : $"{meters:0} m";
        }

        // ---------- building the overlay ----------

        Mark GetMark(int i)
        {
            while (marks.Count <= i)
            {
                var m = new Mark { icon = NewImage(layer, "Mark", circle, Color.white, new Vector2(0.5f, 0.5f)) };
                m.label = NewText(layer, 17, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), Vector2.zero, Ink);
                marks.Add(m);
            }
            return marks[i];
        }

        void BuildUI(Transform parent)
        {
            var go = new GameObject("Map UI", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60; // under the HUD's fades and toasts, and under the menus
            go.AddComponent<GraphicRaycaster>(); // for the filter panel's search box and buttons
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)go.transform;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            circle = MakeSprite(Shape.Circle);
            ring = MakeSprite(Shape.Ring);
            diamond = MakeSprite(Shape.Diamond);
            arrow = MakeSprite(Shape.Arrow);

            layer = new GameObject("Marks", typeof(RectTransform)).GetComponent<RectTransform>();
            layer.SetParent(root, false);
            layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one; layer.offsetMin = layer.offsetMax = Vector2.zero;

            // Dark bands behind the header and the footer, a thin frame, the north arrow and the scale bar.
            Band(root, new Vector2(0f, 1f), 128f);
            Band(root, new Vector2(0f, 0f), 96f);
            header = NewText(root, 36, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(40f, -24f), Color.white);
            subheader = NewText(root, 19, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(42f, -72f), new Color(0.6f, 0.95f, 0.68f));
            help = NewText(root, 18, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(40f, 18f), new Color(0.58f, 0.74f, 0.64f));
            ButtonText.Bind(help, () => Buttons.Pad
                ? $"{Buttons.Map} / {Buttons.Back}  close      {Buttons.Pick("", "LT / RT", "L2 / R2")}  zoom      Left stick  pan      {Buttons.Board}  find Repo Man      " +
                  $"{Buttons.Confirm}  set a waypoint under the cross (again: clear it)      D-pad and {Buttons.Interact}  filters      {Buttons.Pick("", "RB", "R1")}  search"
                : "M / Tab / Esc  close      Wheel or + -  zoom      Drag or WASD  pan      C  find Repo Man      Click  set waypoint      Right-click  clear it      /  search");
            reticle = NewText(root, 44, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Color(1f, 0.84f, 0.36f, 0.9f));
            reticle.text = "+";
            reticle.gameObject.SetActive(false);
            readout = NewText(root, 20, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(40f, 52f), Ink);
            credit = NewText(root, 15, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-40f, 18f), new Color(0.55f, 0.65f, 0.7f));
            scaleText = NewText(root, 18, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-40f, 58f), Ink);
            scaleBar = NewImage(root, "Scale", null, Ink, new Vector2(1f, 0f));
            scaleBar.rectTransform.pivot = new Vector2(1f, 0f);
            scaleBar.rectTransform.anchoredPosition = new Vector2(-40f, 50f);
            var north = NewImage(root, "North", arrow, Color.white, new Vector2(1f, 1f));
            north.rectTransform.sizeDelta = new Vector2(30f, 36f);
            north.rectTransform.anchoredPosition = new Vector2(-64f, -76f);
            NewText(root, 24, TextAnchor.UpperCenter, new Vector2(1f, 1f), new Vector2(-64f, -26f), Color.white).text = "N";

            tooltipBack = NewImage(layer, "Tooltip", null, new Color(0.008f, 0.035f, 0.018f, 0.93f), new Vector2(0.5f, 0.5f));
            tooltipBack.rectTransform.pivot = new Vector2(0f, 1f);
            tooltip = NewText(tooltipBack.rectTransform, 18, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(14f, -10f), Ink);
            tooltip.lineSpacing = 1.1f;
            tooltipBack.gameObject.SetActive(false);
            panel = new MapFilterPanel(Filter, root, font, circle);
            go.SetActive(false);
        }

        void Band(RectTransform root, Vector2 edge, float height)
        {
            var band = NewImage(root, "Band", null, new Color(0f, 0.012f, 0.006f, 0.72f), edge);
            var rt = band.rectTransform;
            rt.anchorMin = new Vector2(0f, edge.y);
            rt.anchorMax = new Vector2(1f, edge.y);
            rt.pivot = new Vector2(0.5f, edge.y);
            rt.sizeDelta = new Vector2(0f, height);
            rt.anchoredPosition = Vector2.zero;
        }

        Image NewImage(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            return image;
        }

        Text NewText(Transform parent, int size, TextAnchor alignment, Vector2 anchor, Vector2 offset, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(alignment == TextAnchor.UpperRight || alignment == TextAnchor.LowerRight || alignment == TextAnchor.MiddleRight ? 1f
                                 : alignment == TextAnchor.UpperCenter || alignment == TextAnchor.MiddleCenter || alignment == TextAnchor.LowerCenter ? 0.5f : 0f,
                                   alignment == TextAnchor.UpperLeft || alignment == TextAnchor.UpperCenter || alignment == TextAnchor.UpperRight ? 1f
                                 : alignment == TextAnchor.LowerLeft || alignment == TextAnchor.LowerCenter || alignment == TextAnchor.LowerRight ? 0f : 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(1400f, 60f);
            return text;
        }

        public enum Shape { Circle, Ring, Diamond, Arrow }

        // Marks drawn in code: white, soft-edged, tinted by the Image color.
        public static Sprite MakeSprite(Shape shape)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = $"Map {shape}", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            const float e = 2f / n; // one texel, in the -1..1 units below
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a;
                    switch (shape)
                    {
                        case Shape.Circle: a = Mathf.Clamp01((0.92f - r) / e + 0.5f); break;
                        case Shape.Ring: a = Mathf.Clamp01((0.92f - r) / e + 0.5f) * Mathf.Clamp01((r - 0.66f) / e + 0.5f); break;
                        case Shape.Diamond: a = Mathf.Clamp01((0.94f - Mathf.Abs(u) - Mathf.Abs(v)) / e + 0.5f); break;
                        default:
                        {
                            // An arrowhead pointing up: tip (0, 0.95), wings (±0.75, -0.85), notch (0, -0.35).
                            float au = Mathf.Abs(u);
                            float outer = ((0.95f - v) * (0.75f / 1.8f) - au) * 0.92f;
                            float notch = (v - (-0.35f - au * 0.667f)) * 0.83f;
                            a = Mathf.Clamp01(Mathf.Min(outer, notch) / e + 0.5f);
                            break;
                        }
                    }
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * a));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
