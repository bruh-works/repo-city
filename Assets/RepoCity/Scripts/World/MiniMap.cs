using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// The minimap, in the bottom-left corner whenever Repo Man is out on foot or on the board: Repo City's plaza and
    /// rings, the real cities, runs and free roam. It hides under the full-screen panels (Dispatch, the Archive, the
    /// terminals, the commit and ending screens), the consoles, the full map, the menus and the film, and inside a tower,
    /// where there are no streets.
    /// The streets are the full map's own picture: a camera straight above him like CityMap's (orthographic, the roofs
    /// in their map colors through _RepoMapMode and no fog, for this camera alone) draws a small texture north up, a few
    /// times a second. On screen the picture turns with the main camera (what's ahead of the camera is up) and slides with
    /// him between draws, in a round frame with N, E, S and W on its rim. On it are the full map's marks, without their
    /// labels: Repo Man's arrow in the middle, the waypoint (pinned to the rim when it's farther), the repos' towers and the
    /// flagged bugs, Contribution Man, a real city's landmarks, and on a run its red beacon, open uplinks, pages, the
    /// shard and live masts. No Overwriters: the full map doesn't mark them. With the signal lost (the map's Dark), only
    /// the streets, as on the dark map.
    /// </summary>
    public sealed class MiniMap : MonoBehaviour
    {
        /// <summary>On screen, in the HUD's 1920 x 1080 reference pixels: the map's size, and its gap from the left and
        /// bottom edges.</summary>
        public const float Size = 236f, Side = 24f, Margin = 20f;

        /// <summary>A phone's layout (TouchControls): the top right, under the touch controls' MAP and PAUSE (the bottom left is
        /// the left thumb's).</summary>
        public void PhoneLayout()
        {
            if (root == null) return;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 1f);
            root.anchoredPosition = new Vector2(-Side, -GameHud.PhoneMinimapTop);
        }
        /// <summary>From Repo Man to the rim, in meters.</summary>
        public static float Reach = 90f;
        /// <summary>How many times a second the streets are drawn again (a full redraw each time).</summary>
        public static float DrawsPerSecond = 15f;
        const int TextureSize = 256;
        // The texture covers this much more than the round map, so it can turn and slide under the frame between draws.
        const float Cover = 1.3f;
        const float CameraHeight = 1500f;
        static readonly int MapModeId = Shader.PropertyToID("_RepoMapMode");
        static readonly Color Night = new Color32(0x0d, 0x11, 0x17, 0xff); // the full map's
        static readonly Color Panel = new Color(0.01f, 0.03f, 0.02f, 0.94f);  // the consoles' and Dispatch's dark green
        static readonly Color Edge = new Color(0.2f, 1f, 0.6f, 0.8f);         // their glowing edge
        static readonly Color Ink = new Color(0.75f, 1f, 0.8f);
        static readonly Color Dim = new Color(0.55f, 0.7f, 0.65f);
        static readonly Color ArrowColor = new Color(0.6f, 1f, 0.7f); // the full map's Repo Man
        static readonly Color CmColor = new Color(0.35f, 0.9f, 1f);
        static readonly Color LandmarkColor = new Color(1f, 0.86f, 0.5f);

        /// <summary>Whether it's on screen.</summary>
        public bool Shown => root != null && root.gameObject.activeSelf;
        /// <summary>Marks on it last frame (Repo Man's arrow included), and whether his arrow was one.</summary>
        public int Marks { get; private set; }
        public bool ArrowShown { get; private set; }
        /// <summary>The waypoint it marks (null: none), and where on the map, from its middle (reference pixels).</summary>
        public Vector3? WaypointAt { get; private set; }
        public Vector2 WaypointOnMap { get; private set; }
        /// <summary>How many times the streets have been drawn.</summary>
        public int Draws { get; private set; }
        /// <summary>For tests: held off (the frame-time check's baseline).</summary>
        public bool TestHidden { get; set; }
        /// <summary>Whether its camera is drawing this frame.</summary>
        public bool Drawing => cam != null && cam.enabled;
        /// <summary>The map's rectangle on the screen, in pixels from the bottom left (x, y, w, h).</summary>
        public Rect ScreenRect
        {
            get
            {
                var c = new Vector3[4];
                root.GetWorldCorners(c);
                return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
            }
        }

        RepoCityGame game;
        GameHud hud;
        RectTransform root, picture, marksLayer;
        RawImage map;
        Text[] compass;
        Camera cam;
        RenderTexture tex;
        Vector3 drawnAt;
        float nextDraw;
        bool fogWas;
        readonly List<Image> pool = new List<Image>();
        Sprite circle, ring, diamond, arrow;
        float radius; // the round map's radius, in reference pixels

        public static MiniMap Create(GameHud hud, RepoCityGame game)
        {
            var mini = hud.gameObject.AddComponent<MiniMap>();
            mini.game = game;
            mini.hud = hud;
            mini.Build(hud.transform);
            return mini;
        }

        void Build(Transform canvas)
        {
            circle = CityMap.MakeSprite(CityMap.Shape.Circle);
            ring = CityMap.MakeSprite(CityMap.Shape.Ring);
            diamond = CityMap.MakeSprite(CityMap.Shape.Diamond);
            arrow = CityMap.MakeSprite(CityMap.Shape.Arrow);
            root = (RectTransform)new GameObject("Minimap", typeof(RectTransform)).transform;
            root.SetParent(canvas, false);
            // Under the HUD's fade, like the consoles, so going in and out of buildings covers it too.
            var fade = canvas.Find("Fade");
            if (fade != null) root.SetSiblingIndex(fade.GetSiblingIndex());
            root.anchorMin = root.anchorMax = root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(Side, Margin);
            root.sizeDelta = new Vector2(Size, Size);
            radius = Size * 0.5f - 8f;

            // The round back, the picture inside a round mask, the marks, then the rim and its letters on top.
            Disc(root, "Back", Size, Panel, circle);
            var maskImage = Disc(root, "Mask", radius * 2f, Color.white, circle);
            var mask = maskImage.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            picture = (RectTransform)new GameObject("Streets", typeof(RectTransform)).transform;
            picture.SetParent(maskImage.transform, false);
            picture.sizeDelta = Vector2.one * radius * 2f * Cover;
            map = picture.gameObject.AddComponent<RawImage>();
            map.raycastTarget = false;
            tex = new RenderTexture(TextureSize, TextureSize, 16, RenderTextureFormat.ARGB32) { name = "Minimap", antiAliasing = 1 };
            tex.Create();
            map.texture = tex;
            marksLayer = (RectTransform)new GameObject("Marks", typeof(RectTransform)).transform;
            marksLayer.SetParent(root, false);
            marksLayer.anchorMin = marksLayer.anchorMax = new Vector2(0.5f, 0.5f);
            var rim = Disc(root, "Rim", Size - 4f, Edge, ThinRing());
            rim.raycastTarget = false;
            compass = new Text[4];
            string[] letters = { "N", "E", "S", "W" };
            for (int i = 0; i < 4; i++)
            {
                var t = new GameObject(letters[i], typeof(RectTransform)).AddComponent<Text>();
                t.transform.SetParent(root, false);
                t.font = GameFonts.Latin;
                t.text = letters[i];
                t.fontSize = i == 0 ? 22 : 17;
                t.fontStyle = i == 0 ? FontStyle.Bold : FontStyle.Normal;
                t.color = i == 0 ? Ink : Dim;
                t.alignment = TextAnchor.MiddleCenter;
                t.raycastTarget = false;
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                t.rectTransform.sizeDelta = new Vector2(28f, 28f);
                var outline = t.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                compass[i] = t;
            }

            // The camera: straight down, north up, like the full map's; it draws only on the frames it's switched on. Not
            // under the HUD's canvas, whose scale would scale its view.
            var camGo = new GameObject("Minimap Camera");
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = Reach * Cover;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 4000f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            int repoMan = LayerMask.NameToLayer("Repo Man");
            int hidden = (1 << CommPortrait.Layer) | (1 << 5); // his portrait's stage, the UI
            if (repoMan >= 0) hidden |= 1 << repoMan;            // Repo Man is the arrow
            cam.cullingMask = ~hidden;
            cam.targetTexture = tex;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresColorTexture = false;
            data.requiresDepthTexture = false;
            data.SetRenderer(CommPortrait.PlainRenderer);
            cam.enabled = false;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            if (cam != null) Destroy(cam.gameObject);
            if (tex != null) { tex.Release(); Destroy(tex); }
        }

        // For this camera alone: the full map's roof colors, and no fog (it looks down from far above).
        void Begin(ScriptableRenderContext context, Camera c)
        {
            if (c != cam) return;
            fogWas = RenderSettings.fog;
            RenderSettings.fog = false;
            Shader.SetGlobalFloat(MapModeId, 1f);
        }

        void End(ScriptableRenderContext context, Camera c)
        {
            if (c != cam) return;
            RenderSettings.fog = fogWas;
            Shader.SetGlobalFloat(MapModeId, game != null && game.Map != null && game.Map.IsOpen ? 1f : 0f);
        }

        static Image Disc(RectTransform parent, string name, float size, Color color, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            return image;
        }

        // A thin ring for the rim (the map's own ring is a thick marker).
        static Sprite ThinRing()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Minimap rim", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            const float e = 2f / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((0.985f - r) / e + 0.5f) * Mathf.Clamp01((r - 0.955f) / e + 0.5f);
                    float glow = Mathf.Clamp01(1f - Mathf.Abs(r - 0.97f) / 0.05f) * 0.35f; // a soft glow either side
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Max(a, glow)));
                }
            t.SetPixels32(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---------- each frame ----------

        bool ShouldShow()
        {
            if (TestHidden || game == null || game.Player == null || !game.Started || game.Paused || !hud.InfoShown) return false;
            if (game.Inside || game.Busy) return false; // no streets inside; shifting and fading
            if (game.Runs != null && game.Runs.CounterOpen) return false; // at a kiosk's counter
            if (game.Map != null && game.Map.IsOpen) return false;
            if (!string.IsNullOrEmpty(hud.ScreenText)) return false; // Dispatch, the Archive, a terminal, a commit or ending screen
            var runs = game.Runs;
            if (runs != null && ((runs.Console != null && runs.Console.IsOpen) || (runs.Pipes != null && runs.Pipes.IsOpen))) return false;
            return true;
        }

        void LateUpdate()
        {
            bool show = ShouldShow();
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            cam.enabled = false;
            if (!show) { Marks = 0; ArrowShown = false; WaypointAt = null; return; }
            var me = game.Player.transform.position;
            // The streets again, a few times a second: the texture centered where he is now.
            if (GameClock.UnscaledTime >= nextDraw || Draws == 0)
            {
                nextDraw = GameClock.UnscaledTime + 1f / Mathf.Max(1f, DrawsPerSecond);
                drawnAt = new Vector3(me.x, 0f, me.z);
                cam.orthographicSize = Reach * Cover;
                cam.transform.position = new Vector3(me.x, CameraHeight, me.z);
                cam.enabled = true; // this frame only
                Draws++;
            }
            // What's ahead of the camera is up: the picture turns by the camera's yaw, and slides by how far he's gone
            // since it was drawn.
            var view = Camera.main != null ? Camera.main.transform : game.Player.transform;
            float yaw = view.eulerAngles.y;
            var turn = Quaternion.Euler(0f, 0f, yaw);
            float perMeter = radius / Reach;
            var moved = new Vector2(me.x - drawnAt.x, me.z - drawnAt.z) * perMeter;
            picture.localRotation = turn;
            picture.anchoredPosition = -(Vector2)(turn * moved);
            for (int i = 0; i < 4; i++)
            {
                var dir = (Vector2)(turn * (Quaternion.Euler(0f, 0f, -90f * i) * Vector2.up));
                compass[i].rectTransform.anchoredPosition = dir * (radius - 13f);
            }
            DrawMarks(me, turn, perMeter, yaw);
        }

        // The full map's marks, by the full map's rules, without labels.
        void DrawMarks(Vector3 me, Quaternion turn, float perMeter, float yaw)
        {
            int used = 0;
            WaypointAt = null;
            ArrowShown = false;
            bool dark = game.Map != null && game.Map.Dark;
            var city = game.city;
            if (!dark)
            {
                float near = Reach * 1.05f;
                if (!game.InRealCity)
                {
                    foreach (var d in city.Doors)
                        if (city.Bugs.IsFlagged(d.repoIndex)) used = Mark(used, d.position, me, turn, perMeter, circle, RepoCompass.BugColor, 12f, false);
                    var cm = game.ContributionMan;
                    if (cm != null) used = Mark(used, cm.position, me, turn, perMeter, circle, CmColor, 10f, false);
                }
                else
                {
                    foreach (var d in game.Real.Doors)
                        if (Flat(d.position - me) < near)
                            used = Mark(used, d.position, me, turn, perMeter, diamond, game.DistrictColor(city.City.repos[d.repoIndex]), 10f, false);
                    var landmarks = game.Real.Landmarks;
                    if (landmarks != null)
                        foreach (var l in landmarks.Landmarks)
                            if (Flat(l.position - me) < near) used = Mark(used, l.position, me, turn, perMeter, circle, LandmarkColor, 7f, false);
                }
                // The run's places.
                if (game.Runs != null)
                {
                    runMarks.Clear();
                    game.Runs.MapMarks(runMarks);
                    foreach (var (at, color, isRing) in runMarks) used = Mark(used, at, me, turn, perMeter, isRing ? ring : circle, color, isRing ? 14f : 11f, false);
                }
                var wp = game.ShownWaypoint;
                if (wp != null)
                {
                    used = Mark(used, wp.position, me, turn, perMeter, ring, CityMap.WaypointColor, 20f, true);
                    WaypointAt = wp.position;
                    WaypointOnMap = pool[used - 1].rectTransform.anchoredPosition;
                }
            }
            // Repo Man, last (on top): his facing, against the camera's. The dark map hides him in a real city, as the
            // full map does.
            if (!dark || !game.InRealCity)
            {
                var f = game.Player.transform.forward;
                float facing = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                var a = Take(used++);
                a.sprite = arrow;
                a.color = ArrowColor;
                a.rectTransform.anchoredPosition = Vector2.zero;
                a.rectTransform.sizeDelta = new Vector2(22f, 22f);
                a.rectTransform.localEulerAngles = new Vector3(0f, 0f, yaw - facing);
                ArrowShown = true;
            }
            for (int i = used; i < pool.Count; i++) if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            Marks = used;
        }

        readonly List<(Vector3, Color, bool)> runMarks = new List<(Vector3, Color, bool)>();

        // One mark at a place in the world; off the map it's left out, unless it's pinned to the rim.
        int Mark(int used, Vector3 world, Vector3 me, Quaternion turn, float perMeter, Sprite sprite, Color color, float size, bool pinned)
        {
            var at = (Vector2)(turn * (new Vector2(world.x - me.x, world.z - me.z) * perMeter));
            float edge = radius - size * 0.5f - 2f;
            if (at.magnitude > edge)
            {
                if (!pinned) return used;
                at = at.normalized * edge;
            }
            var m = Take(used);
            m.sprite = sprite;
            m.color = color;
            m.rectTransform.anchoredPosition = at;
            m.rectTransform.sizeDelta = new Vector2(size, size);
            m.rectTransform.localEulerAngles = Vector3.zero;
            return used + 1;
        }

        Image Take(int i)
        {
            while (pool.Count <= i)
            {
                var image = new GameObject("Mark", typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(marksLayer, false);
                image.raycastTarget = false;
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                pool.Add(image);
            }
            var m = pool[i];
            if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
            return m;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
