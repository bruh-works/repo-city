using System.Collections.Generic;
using net.pixeldepth.horizontal_compass;
using UnityEngine;
using UnityEngine.UIElements;

namespace RepoCity
{
    /// <summary>
    /// The compass strip across the top of the screen, as in extraction shooters: the heading in degrees above the
    /// needle, and waypoints with their distance. Built on CommanderFoo/Unity-Horizontal-Compass (MIT, vendored
    /// unchanged in ThirdParty/HorizontalCompass) and dressed in Repo City's greens by UI/RepoCityCompass.uss.
    /// Waypoints: in Repo City, a diamond in its district color on the doors of the nearest repos that have a real
    /// city to shift into, and a red dot on each building with a flagged bug; in a real city, a diamond on the nearest
    /// repo towers; and the waypoint set on the map, in gold.
    /// North is +Z in both worlds (in a real city, true north). Hidden in menus and inside buildings.
    /// </summary>
    public class RepoCompass : MonoBehaviour
    {
        public Compass_Controller controller;
        public PanelRenderer panel;
        [Tooltip("The compass measures distances from here; it rides along with Repo Man.")]
        public Transform anchor;
        [Tooltip("UI/RepoCityCompass.uss")]
        public StyleSheet style;

        public static readonly Color BugColor = new Color(1f, 0.25f, 0.28f);

        VisualElement root;
        int uiVersion = -1;
        Label heading;
        RepoCityGame game;
        bool shown;
        string signature = "";
        readonly List<Compass_Marker> markers = new List<Compass_Marker>();
        Texture2D diamond;

        /// <summary>Losing signal: 0 to 1, how hard the strip jitters (it lies about the heading).</summary>
        public float Jitter { get; set; }
        /// <summary>Losing signal's last stage: no compass at all.</summary>
        public bool Lost { get; set; }
        float jitterAt, jitterX, shownX;
        VisualElement wrapper;

        /// <summary>Whether the strip is on screen.</summary>
        public bool Shown => shown && root != null;
        /// <summary>The heading readout, e.g. "090°".</summary>
        public string HeadingText => heading != null ? heading.text : "";
        public int PortalMarkers { get; private set; }
        public int BugMarkers { get; private set; }
        public int WaypointMarkers { get; private set; }
        public int MarkerCount => markers.Count;
        /// <summary>The waypoint markers on the strip right now (the ones within its field of view).</summary>
        public int VisibleMarkers { get { int n = 0; foreach (var m in markers) if (m.is_visible) n++; return n; } }

        void OnEnable()
        {
            if (panel != null) panel.RegisterUIReloadCallback(OnReload);
        }

        void OnDisable()
        {
            if (panel != null) panel.UnregisterUIReloadCallback(OnReload);
        }

        /// <summary>Starts following Repo Man (the compass measures from him) and watching the game for waypoints.</summary>
        public void Begin(RepoCityGame owner, Transform player)
        {
            game = owner;
            if (anchor != null)
            {
                anchor.SetParent(player, false);
                anchor.localPosition = Vector3.zero;
            }
            SetShown(false);
        }

        public void SetShown(bool on)
        {
            on &= !Lost;
            if (on == shown) return;
            shown = on;
            if (root != null) root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The panel built (or rebuilt) its UI: dress it, add the heading readout, and put the waypoints back.
        void OnReload(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == uiVersion && rootElement == root) return; // the same UI as before: nothing to redo
            uiVersion = version;
            root = rootElement;
            if (root == null) return;
            if (style != null && !root.styleSheets.Contains(style)) root.styleSheets.Add(style);
            root.AddToClassList("repo-city");
            var wrapper = root.Q<VisualElement>("compass-wrapper");
            wrapper?.Q<Label>("repo-city-heading")?.RemoveFromHierarchy();
            heading = new Label("000°") { name = "repo-city-heading", pickingMode = PickingMode.Ignore };
            heading.AddToClassList("repo-city-heading");
            wrapper?.Add(heading);
            this.wrapper = wrapper;
            shownX = 0f;
            root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            markers.Clear(); // the old ones went with the old UI
            signature = "";
        }

        void LateUpdate()
        {
            if (controller == null || root == null || game == null) return;
            Sync();
            Declutter();
            // Losing signal: the strip jumps a little left and right, and the heading reads wrong by as much.
            if (Jitter > 0f && GameClock.UnscaledTime >= jitterAt)
            {
                jitterAt = GameClock.UnscaledTime + Random.Range(0.06f, 0.2f);
                jitterX = Random.value < 0.3f ? Random.Range(-60f, 60f) * Jitter : Random.Range(-10f, 10f) * Jitter;
            }
            else if (Jitter <= 0f) jitterX = 0f;
            if (wrapper != null && jitterX != shownX)
            {
                shownX = jitterX;
                wrapper.style.translate = new StyleTranslate(new Translate(new Length(jitterX), new Length(0f)));
            }
            var cam = Camera.main;
            if (cam != null && heading != null)
            {
                var f = cam.transform.forward;
                int deg = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - jitterX * 0.5f, 360f)) % 360;
                string text = deg.ToString("000") + "°";
                if (heading.text != text) heading.text = text;
            }
        }

        /// <summary>How many of the repos with a real city (or a real city's towers) the strip shows: the nearest ones.</summary>
        public const int NearestPortals = 6;
        readonly List<(Vector3 position, Color color)> portals = new List<(Vector3, Color)>();
        readonly List<int> nearest = new List<int>();
        string portalWorld;
        float nextNearest;

        // Every repo that shifts into a real city (in Repo City), or every repo tower (in a real city).
        void FindPortals(CityBuilder city, RealCity real)
        {
            portals.Clear();
            if (game.InRealCity)
            {
                foreach (var d in real.Doors) portals.Add((d.position, game.DistrictColor(city.City.repos[d.repoIndex])));
                return;
            }
            if (real.Index?.cities == null) return;
            var doorOf = new Dictionary<int, int>();
            for (int i = 0; i < city.Doors.Count; i++) doorOf[city.Doors[i].repoIndex] = i;
            var indexOf = new Dictionary<string, int>();
            for (int i = 0; i < city.City.repos.Length; i++) indexOf[city.City.repos[i].id] = i;
            foreach (var c in real.Index.cities)
                foreach (var id in c.repoIds)
                    if (indexOf.TryGetValue(id, out int ri) && doorOf.TryGetValue(ri, out int di))
                        portals.Add((city.Doors[di].position, game.DistrictColor(city.City.repos[ri])));
        }

        // Rebuild the waypoints whenever the world, the nearest repos or the flagged buildings change.
        void Sync()
        {
            var city = game.city;
            var real = game.Real;
            if (city == null || city.Bugs == null || city.Doors == null || real == null || game.Player == null) return;
            string world = $"{city.Doors.GetHashCode()}|{game.InRealCity}|{(real.Built ? real.Manifest.slug : "")}|{real.Doors.Count}|{real.Index != null}";
            if (world != portalWorld) { portalWorld = world; FindPortals(city, real); nextNearest = 0f; }
            if (GameClock.UnscaledTime >= nextNearest)
            {
                nextNearest = GameClock.UnscaledTime + 0.5f;
                var me = game.Player.transform.position;
                nearest.Clear();
                var order = new List<(float d, int i)>();
                for (int i = 0; i < portals.Count; i++) order.Add(((portals[i].position - me).sqrMagnitude, i));
                order.Sort((a, b) => a.d.CompareTo(b.d));
                for (int k = 0; k < order.Count && k < NearestPortals; k++) nearest.Add(order[k].i);
                nearest.Sort();
            }
            string now = $"{world}|{city.Bugs.GetHashCode()}|{city.Bugs.FlaggedCount}|{city.Bugs.HighlightCount}|{game.WaypointVersion}|{string.Join(",", nearest)}";
            if (now == signature) return;

            foreach (var m in markers) controller.remove_marker(m);
            markers.Clear();
            PortalMarkers = BugMarkers = WaypointMarkers = 0;
            bool ok = true;
            foreach (int i in nearest) ok &= Add(portals[i].position, portals[i].color, true);
            if (!game.InRealCity)
                foreach (var d in city.Doors)
                    if (city.Bugs.IsFlagged(d.repoIndex)) ok &= Add(d.position, BugColor, false);
            var wp = game.ShownWaypoint; // set on the map: gold, with a bright rim (gone while the signal's down)
            if (wp != null)
            {
                var marker = controller.add_marker(wp.position, null, CityMap.WaypointColor);
                if (marker != null)
                {
                    marker.icon_element.AddToClassList("repo-city-waypoint");
                    markers.Add(marker);
                    WaypointMarkers++;
                }
                else ok = false;
            }
            signature = ok ? now : ""; // the compass wasn't ready: try again next frame
        }

        // Waypoints bunched together on the strip: only the nearest one keeps its distance, so the numbers don't overlap.
        void Declutter()
        {
            crowd.Clear();
            foreach (var m in markers) if (m.is_visible && m.distance_label != null) crowd.Add(m);
            crowd.Sort((a, b) => a.cached_distance.CompareTo(b.cached_distance));
            labeledAt.Clear();
            foreach (var m in crowd)
            {
                float x = m.element.style.left.value.value;
                bool hidden = labeledAt.Exists(at => Mathf.Abs(at - x) < 46f);
                var visibility = hidden ? Visibility.Hidden : Visibility.Visible;
                if (m.distance_label.style.visibility != visibility) m.distance_label.style.visibility = visibility;
                if (!hidden) labeledAt.Add(x);
            }
        }

        readonly List<Compass_Marker> crowd = new List<Compass_Marker>();
        readonly List<float> labeledAt = new List<float>();

        bool Add(Vector3 position, Color color, bool portal)
        {
            if (portal && diamond == null) diamond = MakeDiamond();
            var marker = controller.add_marker(position, portal ? diamond : null, color);
            if (marker == null) return false;
            marker.icon_element.AddToClassList(portal ? "repo-city-portal" : "repo-city-bug");
            markers.Add(marker);
            if (portal) PortalMarkers++; else BugMarkers++;
            return true;
        }

        // A white diamond with soft edges; the compass tints it.
        static Texture2D MakeDiamond()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Compass diamond", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Abs(x + 0.5f - half) + Mathf.Abs(y + 0.5f - half);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(half - 1f - d + 0.5f)));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
