using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A kiosk on the ring in the middle of Repo City (the Nov 24 second batch), in place of a plaza terminal: a small
    /// booth in that terminal's colours, open above its counter and hollow inside, its name lit on the canopy. Its keeper
    /// (KioskKeeper) works in there and comes to the counter when Repo Man walks up. A kiosk the story hasn't opened yet
    /// has its shutter down and nobody in it. Built in code (MeshKit), like the terminals it replaces.
    /// Local frame: the floor's middle at the origin, the counter toward +Z (out of the kiosk).
    /// </summary>
    public class Kiosk : MonoBehaviour
    {
        /// <summary>The booth's size (metres): across, front to back, up to the canopy; and the counter's top.</summary>
        public const float Width = 3.4f, Depth = 2.6f, Height = 3.0f, CounterHeight = 1.08f;
        /// <summary>How near Repo Man brings the keeper to the counter (metres from where he'd stand at it).</summary>
        public const float AttendRange = 5.5f;
        /// <summary>How far in front of the counter he stands to use it.</summary>
        public const float SpotOut = 0.9f;

        public string Title { get; private set; }
        /// <summary>STREAKFALL's: its cabinet stands inside at the back on the left, where the shelves would be.</summary>
        public bool Arcade { get; private set; }
        public Color Ink { get; private set; }
        public Color Edge { get; private set; }
        /// <summary>Its keeper (null until the kiosk's open).</summary>
        public KioskKeeper Keeper { get; private set; }
        /// <summary>The story has opened it: shutter up, keeper in.</summary>
        public bool Open { get; private set; }

        /// <summary>Where Repo Man stands at the counter (his E prompt is here), the counter's front at the ground, and
        /// the way out of the kiosk (flat).</summary>
        public Vector3 Spot => transform.TransformPoint(new Vector3(0f, 0f, Depth * 0.5f + SpotOut));
        public Vector3 Front => transform.TransformPoint(new Vector3(0f, 0f, Depth * 0.5f));
        public Vector3 Facing => transform.forward;
        /// <summary>The counter's top, in the middle (item 4's objects stand on it).</summary>
        public Vector3 CounterTop => transform.TransformPoint(new Vector3(0f, CounterHeight + 0.03f, Depth * 0.5f - 0.25f));

        GameObject shutter;
        TextMesh sign, backSign;

        /// <summary>
        /// Builds a kiosk at <paramref name="at"/>, its counter facing <paramref name="facing"/>, in its colours: body,
        /// glowing edge, screen and ink (the sign). The keeper comes in when it opens (<see cref="SetOpen"/>).
        /// </summary>
        public static Kiosk Build(string name, string title, Vector3 at, Vector3 facing, Color body, Color edge, Color screen, Color ink,
                                  Material material, bool arcade = false)
        {
            facing.y = 0f;
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.normalized));
            var kiosk = go.AddComponent<Kiosk>();
            kiosk.Title = title;
            kiosk.Ink = ink;
            kiosk.Edge = edge;
            kiosk.Arcade = arcade;
            kiosk.BuildBooth(body, edge, screen, ink, material);
            kiosk.SetOpen(false);
            return kiosk;
        }

        void BuildBooth(Color body, Color edge, Color screen, Color ink, Material material)
        {
            const float w = Width, d = Depth, h = Height, wall = 0.12f;
            float back = -d * 0.5f, front = d * 0.5f;
            var kit = new MeshKit();
            // The glow material lights everything evenly, so the solid parts are shaded by hand, face by face
            // (ShadedBox), and kept darker than the lit edges and screens; inside darker still, for depth.
            var walls = body * 0.6f;
            var inside = body * 0.4f;
            ShadedBox(kit, new Vector3(0f, 0.04f, 0f), new Vector3(w, 0.08f, d), Quaternion.identity, body * 0.9f);
            // The back and the sides, solid to the canopy.
            ShadedBox(kit, new Vector3(0f, h * 0.5f, back + wall * 0.5f), new Vector3(w, h, wall), Quaternion.identity, inside);
            ShadedBox(kit, new Vector3(-w * 0.5f + wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d), Quaternion.identity, walls);
            ShadedBox(kit, new Vector3(w * 0.5f - wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d), Quaternion.identity, walls);
            // Lit edges round the back and along the tops of the sides, so it isn't a blank slab from behind.
            kit.Box(new Vector3(-w * 0.5f + 0.02f, h * 0.5f, back - 0.01f), new Vector3(0.05f, h, 0.05f), edge * 0.6f);
            kit.Box(new Vector3(w * 0.5f - 0.02f, h * 0.5f, back - 0.01f), new Vector3(0.05f, h, 0.05f), edge * 0.6f);
            kit.Box(new Vector3(0f, 0.06f, back - 0.01f), new Vector3(w, 0.04f, 0.05f), edge * 0.45f);
            kit.Box(new Vector3(-w * 0.5f - 0.01f, h - 0.03f, 0f), new Vector3(0.04f, 0.04f, d), edge * 0.6f);
            kit.Box(new Vector3(w * 0.5f + 0.01f, h - 0.03f, 0f), new Vector3(0.04f, 0.04f, d), edge * 0.6f);
            // The counter: its front wall, then the top with a glowing lip.
            ShadedBox(kit, new Vector3(0f, CounterHeight * 0.5f, front - 0.25f), new Vector3(w - 2f * wall, CounterHeight, 0.5f), Quaternion.identity, walls * 1.15f);
            ShadedBox(kit, new Vector3(0f, CounterHeight + 0.03f, front - 0.22f), new Vector3(w + 0.08f, 0.06f, 0.66f), Quaternion.identity, body * 1.6f);
            kit.Box(new Vector3(0f, CounterHeight + 0.03f, front + 0.11f), new Vector3(w + 0.1f, 0.07f, 0.03f), edge);
            kit.Box(new Vector3(0f, 0.08f, front + 0.01f), new Vector3(w, 0.05f, 0.03f), edge * 0.7f); // a kick strip of light
            // The canopy, over the front a little, with its edge lit, and the posts up the front corners.
            ShadedBox(kit, new Vector3(0f, h + 0.07f, 0.2f), new Vector3(w + 0.4f, 0.14f, d + 0.5f), Quaternion.identity, walls);
            kit.Box(new Vector3(0f, h, front + 0.45f), new Vector3(w + 0.42f, 0.05f, 0.04f), edge);
            kit.Box(new Vector3(-w * 0.5f + 0.05f, (CounterHeight + h) * 0.5f, front - 0.04f), new Vector3(0.07f, h - CounterHeight, 0.07f), edge);
            kit.Box(new Vector3(w * 0.5f - 0.05f, (CounterHeight + h) * 0.5f, front - 0.04f), new Vector3(0.07f, h - CounterHeight, 0.07f), edge);
            // The sign board on the canopy's front.
            ShadedBox(kit, new Vector3(0f, h + 0.42f, front + 0.38f), new Vector3(w * 0.8f, 0.56f, 0.08f), Quaternion.identity, body * 0.9f);
            kit.Box(new Vector3(0f, h + 0.14f, front + 0.43f), new Vector3(w * 0.8f, 0.03f, 0.02f), edge);
            // Inside: a lit screen on the back wall, shelves to the left, a desk to the right.
            kit.Box(new Vector3(0.35f, 1.85f, back + wall + 0.02f), new Vector3(1.3f, 0.75f, 0.03f), screen);
            if (!Arcade)
            {
                ShadedBox(kit, new Vector3(-1.0f, 1.25f, back + 0.32f), new Vector3(1.0f, 0.05f, 0.4f), Quaternion.identity, body * 1.4f);
                ShadedBox(kit, new Vector3(-1.0f, 1.75f, back + 0.32f), new Vector3(1.0f, 0.05f, 0.4f), Quaternion.identity, body * 1.4f);
                for (int i = 0; i < 4; i++)
                {
                    kit.Box(new Vector3(-1.32f + i * 0.2f, 1.36f, back + 0.3f), new Vector3(0.12f, 0.17f, 0.2f), i % 2 == 0 ? screen * 0.6f : edge * 0.5f);
                    kit.Box(new Vector3(-1.25f + i * 0.17f, 1.85f, back + 0.3f), new Vector3(0.09f, 0.15f, 0.2f), i % 2 == 0 ? edge * 0.45f : screen * 0.5f);
                }
            }
            ShadedBox(kit, new Vector3(1.15f, 0.45f, -0.25f), new Vector3(0.6f, 0.9f, 0.9f), Quaternion.identity, body * 1.2f);
            kit.Box(new Vector3(1.15f, 0.92f, -0.25f), new Vector3(0.64f, 0.04f, 0.94f), edge * 0.6f);
            kit.Box(new Vector3(1.22f, 1.12f, -0.25f), new Vector3(0.04f, 0.32f, 0.5f), Quaternion.Euler(0f, 0f, 12f), screen * 0.8f);
            var booth = kit.Spawn("Booth", transform, material);
            booth.transform.localPosition = Vector3.zero;
            booth.transform.localRotation = Quaternion.identity;

            // Solid where it's built: the back, the sides and the counter. Inside is the keeper's.
            Solid(new Vector3(0f, h * 0.5f, back + wall * 0.5f), new Vector3(w, h, wall));
            Solid(new Vector3(-w * 0.5f + wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d));
            Solid(new Vector3(w * 0.5f - wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d));
            Solid(new Vector3(0f, CounterHeight * 0.5f, front - 0.22f), new Vector3(w, CounterHeight + 0.06f, 0.66f));

            sign = InteriorBuilder.Label(transform, Title, new Vector3(0f, h + 0.42f, front + 0.43f), Quaternion.Euler(0f, 180f, 0f), 0.36f, ink, TextAnchor.MiddleCenter);
            // Its name on the back as well, for the ones seen from behind on the way in.
            backSign = InteriorBuilder.Label(transform, Title, new Vector3(0f, h * 0.66f, back - 0.04f), Quaternion.identity, 0.55f, ink, TextAnchor.MiddleCenter);

            // The shutter, down while the story hasn't opened it: over the opening, from the counter to the canopy.
            var shut = new MeshKit();
            shut.Box(new Vector3(0f, (CounterHeight + h) * 0.5f, front - 0.08f), new Vector3(w - 0.14f, h - CounterHeight, 0.05f), body * 0.8f);
            for (int i = 1; i < 7; i++)
                shut.Box(new Vector3(0f, CounterHeight + i * (h - CounterHeight) / 7f, front - 0.05f), new Vector3(w - 0.2f, 0.025f, 0.02f), edge * 0.25f);
            shutter = shut.Spawn("Shutter", transform, material);
            shutter.transform.localPosition = Vector3.zero;
            shutter.transform.localRotation = Quaternion.identity;
            var sc = shutter.AddComponent<BoxCollider>();
            sc.center = new Vector3(0f, (CounterHeight + h) * 0.5f, front - 0.08f);
            sc.size = new Vector3(w, h - CounterHeight, 0.12f);
        }

        /// <summary>
        /// A box whose faces are shaded by which way they face (top brightest, then the front, the sides, the back, the
        /// bottom darkest), for the glow material, which lights every face alike.
        /// </summary>
        public static void ShadedBox(MeshKit kit, Vector3 center, Vector3 size, Quaternion rotation, Color color)
        {
            var e = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * e.x, y * e.y, z * e.z);
            Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, fwd = rotation * Vector3.forward;
            kit.Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), right, color * 0.72f);
            kit.Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), -right, color * 0.72f);
            kit.Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), up, color);
            kit.Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -up, color * 0.4f);
            kit.Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), fwd, color * 0.86f);
            kit.Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), -fwd, color * 0.6f);
        }

        void Solid(Vector3 center, Vector3 size)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(transform, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        /// <summary>Its keeper: a code character in their own colour, at work inside.</summary>
        public void SetKeeper(KioskKeeper keeper)
        {
            Keeper = keeper;
            if (keeper != null) keeper.gameObject.SetActive(Open);
        }

        /// <summary>Opened by the story (shutter up, sign lit, keeper in) or not yet.</summary>
        public void SetOpen(bool open)
        {
            Open = open;
            if (shutter != null) shutter.SetActive(!open);
            if (sign != null) sign.color = open ? Ink : Ink * 0.35f;
            if (backSign != null) backSign.color = open ? Ink : Ink * 0.35f;
            if (Keeper != null) Keeper.gameObject.SetActive(open);
        }

        /// <summary>Repo Man (at <paramref name="position"/>) is at the counter: near where he'd stand, in front of it.</summary>
        public bool AtCounter(Vector3 position, float reach = 2.2f)
        {
            var d = position - Spot;
            d.y = 0f;
            return d.sqrMagnitude <= reach * reach && Vector3.Dot(position - Front, Facing) > 0f;
        }
    }
}
