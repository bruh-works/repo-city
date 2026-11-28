using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    // Vela's shifts, a different one for every mission (the Nov 26 evening playtest, item 3: "Vela only shakes hand and high
    // fives"). Story missions: 1 a handshake, 2 the mission note (both hold a paper note; its glyphs light, and it comes apart
    // into the glyphs that carry him), 3 the merge token (her half disc and his click into one), 4 a signal check (index
    // fingertips, a spark and a ping), 5 the link (hands hooked like a chain's links, pulled tight), 6 an arm clasp, 7 a pinky
    // promise, 8 a two-handed handshake (her left hand over both; the glyphs gold). Contract runs: a fist bump or a thumbprint
    // on the work order she slides over, never the one she gave last time; trips: a high five or a low five, the same way;
    // a lead: the lead card, held by both like the note. Most are held: Shift (RT) held a second while a small bar by their
    // hands fills (letting go early lowers his hand, and nothing's lost); the fist bump, the fives and the signal check are a
    // press. Palm to palm is the fallback where a shift's parts are missing. The props are our own shapes in the code skin.
    public partial class RunDirector
    {
        /// <summary>A shift taken by holding Shift (RT) <see cref="HoldSeconds"/> while a small bar by their hands fills, not a
        /// press; letting go early lowers his hand to the counter again, and nothing's lost.</summary>
        public static bool Holds(Gesture g) => !(g == Gesture.Palm || g == Gesture.FistBump || g == Gesture.HighFive || g == Gesture.LowFive || g == Gesture.Signal);
        public const float HoldSeconds = 1f;
        /// <summary>The props' sizes (metres): the mission note and the lead card (across, along), the token's radius, the work
        /// order (across, along).</summary>
        public const float NoteWide = 0.12f, NoteLong = 0.2f, CardWide = 0.066f, CardLong = 0.1f, TokenRadius = 0.05f, OrderWide = 0.15f, OrderLong = 0.21f;
        /// <summary>For tests: the shift's props as they stand (null where this shift has none): the note or card, her and his
        /// token halves, the work order, the print it's left.</summary>
        public GameObject PropNote => propNote;
        public GameObject PropHers => propHers;
        public GameObject PropHis => propHis;
        public GameObject PropOrder => propOrder;
        public GameObject PropPrint => propPrint;
        /// <summary>For tests: the hold bar's fill (0..1; 0 when it's not up).</summary>
        public float HoldFill { get; private set; }

        GameObject propNote, propHers, propHis, propOrder, propPrint, holdBar, holdFill;
        Material propSkin;
        float orderSlide, leftCover;
        HandRest herLeftRest;

        static HandReach.Pose HisPose(Gesture g) => g switch
        {
            Gesture.FistBump => HandReach.Pose.Fist,
            Gesture.Handshake or Gesture.TwoHand or Gesture.Clasp => HandReach.Pose.Grip,
            Gesture.Signal => HandReach.Pose.Point,
            Gesture.Pinky => HandReach.Pose.Pinky,
            Gesture.Link => HandReach.Pose.Hook,
            Gesture.Note or Gesture.Token or Gesture.LeadCard => HandReach.Pose.Pinch,
            Gesture.Thumbprint => HandReach.Pose.Thumb,
            _ => HandReach.Pose.Flat,
        };

        static HandReach.Pose HerPose(Gesture g) => g == Gesture.Thumbprint ? HandReach.Pose.Flat : HisPose(g);

        // How high over the counter's top the hands meet (the high five's is its own: Meet), and how far each leans in.
        static float MeetLift(Gesture g) => g switch
        {
            Gesture.FistBump => 0.11f,
            Gesture.LowFive => 0.02f,
            Gesture.Thumbprint => 0.002f, // (the work order, on the counter)
            Gesture.Note or Gesture.LeadCard or Gesture.Token => 0.14f,
            Gesture.Signal => 0.18f,
            _ => 0.09f,
        };

        static float LeanFor(Gesture g) => g == Gesture.HighFive ? 8f : g == Gesture.Thumbprint || g == Gesture.Clasp ? 22f : 15f;

        // Where a pinch holds (between the thumb and the index), ahead of the palm's middle.
        static float PinchAhead(HandReach.Arm arm) => arm.IndexReach * 0.55f;

        // The shift's props, made as her hand goes out: the note or the lead card in her pinch, the token's halves (hers in her
        // hand, his under his on the counter), the work order at her side of the counter.
        void MakeProps(Kiosk k)
        {
            ClearProps();
            if (propSkin == null && game.codeSkin != null)
            {
                propSkin = new Material(game.codeSkin) { name = "Shift props (instance)" };
                propSkin.SetFloat("_Integrity", 1f);
            }
            var mat = propSkin != null ? propSkin : game.glowMaterial;
            switch (ShiftGesture)
            {
                case Gesture.Note: propNote = Sheet("Mission note", NoteWide, NoteLong, new Color(0.45f, 1.3f, 0.7f), mat); break;
                case Gesture.LeadCard: propNote = Sheet("Lead card", CardWide, CardLong, new Color(0.8f, 0.45f, 1.5f), mat); break;
                case Gesture.Token:
                    propHers = HalfDisc("Merge token (hers)", new Color(0.4f, 1.4f, 0.8f), mat);
                    propHis = HalfDisc("Merge token (his)", new Color(0.4f, 1.4f, 0.8f), mat);
                    break;
                case Gesture.Thumbprint: propOrder = Sheet("Work order", OrderWide, OrderLong, new Color(0.4f, 1.1f, 0.65f), mat); orderSlide = 0f; break;
            }
        }

        void ClearProps()
        {
            foreach (var go in new[] { propNote, propHers, propHis, propOrder, propPrint }) if (go != null) Destroy(go);
            propNote = propHers = propHis = propOrder = propPrint = null;
            if (holdBar != null) holdBar.SetActive(false);
            HoldFill = 0f;
            leftCover = 0f;
        }

        // A sheet (the note, the card, the work order): a thin slab, <long> along its local forward.
        GameObject Sheet(string name, float wide, float along, Color color, Material mat)
        {
            var kit = new MeshKit();
            kit.Box(Vector3.zero, new Vector3(wide, 0.003f, along), color);
            var go = kit.Spawn(name, null, mat);
            SetTint(go, color);
            return go;
        }

        // Half the merge token: a disc's half, its flat edge along local x through the origin, its round side toward local +z.
        GameObject HalfDisc(string name, Color color, Material mat)
        {
            var kit = new MeshKit();
            const int segments = 12;
            const float h = 0.006f;
            var up = Vector3.up * h;
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI * i / segments, a1 = Mathf.PI * (i + 1) / segments;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * TokenRadius;
                var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * TokenRadius;
                kit.Quad(up, p0 + up, p1 + up, p1 + up, Vector3.up, color);
                kit.Quad(-up, p1 - up, p0 - up, p0 - up, Vector3.down, color);
                var n = (p0 + p1).normalized;
                kit.Quad(p0 - up, p1 - up, p1 + up, p0 + up, n, color);
            }
            kit.Quad(new Vector3(-TokenRadius, -h, 0f), new Vector3(TokenRadius, -h, 0f), new Vector3(TokenRadius, h, 0f), new Vector3(-TokenRadius, h, 0f), Vector3.back, color);
            var go = kit.Spawn(name, null, mat);
            SetTint(go, color);
            return go;
        }

        static void SetTint(GameObject go, Color color)
        {
            var r = go.GetComponent<MeshRenderer>();
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_Color")) return;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", color);
            r.SetPropertyBlock(block);
        }

        // The props where the hands have them this frame (from the hands' targets, which the reach meets exactly), and the
        // note's glyphs lighting as he holds it.
        void PlaceProps(Kiosk k, Vector3 meet, float his, float glow)
        {
            var toHim = k.Facing;
            var up = Vector3.up;
            var along = Quaternion.LookRotation(toHim, up);
            if (propNote != null)
            {
                propNote.transform.SetPositionAndRotation(meet, along);
                var c = ShiftGesture == Gesture.LeadCard ? new Color(0.8f, 0.45f, 1.5f) : new Color(0.45f, 1.3f, 0.7f);
                SetTint(propNote, c * (1f + 1.6f * glow));
            }
            if (propHers != null)
            {
                // Her half on her side of the meeting point, its round side toward her; his on his, coming with his hand.
                propHers.transform.SetPositionAndRotation(meet, Quaternion.LookRotation(-toHim, up));
                var hisPinch = HisHand.Right.Target - toHim * PinchAhead(HisHand.Right) - up * 0.025f;
                propHis.transform.SetPositionAndRotation(hisPinch - toHim * (TokenRadius - 0.01f), Quaternion.LookRotation(toHim, up));
            }
            if (propOrder != null)
            {
                var at = OrderAt(k, meet);
                propOrder.transform.SetPositionAndRotation(at, along);
            }
        }

        // The work order's middle: slid from her side of the counter to the meeting point (orderSlide 0..1).
        Vector3 OrderAt(Kiosk k, Vector3 meet) => Vector3.Lerp(meet - k.Facing * 0.17f, meet, Mathf.SmoothStep(0f, 1f, orderSlide));

        // The small bar by their hands while he holds Shift, filling over the second; gone at 0.
        void HoldBar(Vector3 meet, float fill)
        {
            HoldFill = fill;
            if (holdBar == null)
            {
                var kit = new MeshKit();
                kit.Box(Vector3.zero, new Vector3(0.18f, 0.026f, 0.004f), new Color(0.02f, 0.06f, 0.04f));
                holdBar = kit.Spawn("Hold bar", null, game.glowMaterial);
                var fk = new MeshKit();
                fk.Box(new Vector3(0.5f, 0f, 0f), Vector3.one, new Color(0.25f, 1.8f, 0.6f)); // (a unit bar from its left end)
                holdFill = fk.Spawn("Hold bar fill", holdBar.transform, game.glowMaterial);
                holdFill.transform.localPosition = new Vector3(-0.08f, 0f, -0.003f);
            }
            bool on = fill > 0.001f;
            if (holdBar.activeSelf != on) holdBar.SetActive(on);
            if (!on) return;
            var at = meet + Vector3.up * 0.17f;
            var cam = Camera.main;
            var face = cam != null ? at - cam.transform.position : Vector3.forward;
            holdBar.transform.SetPositionAndRotation(at, Quaternion.LookRotation(face, Vector3.up));
            holdFill.transform.localScale = new Vector3(0.16f * Mathf.Clamp01(fill), 0.016f, 0.004f);
        }

        // The touch's own: glyphs off it (gold for mission 8's), the note or card coming apart into the glyphs that carry him,
        // the token's click and flash, the signal's ping, the thumbprint's glow. Returns a flow that runs on while they hold
        // (palm to palm's, the note's), or null.
        ParticleSystem TouchEffects(Kiosk k, Vector3 meet)
        {
            var green = new Color(0.25f, 1.6f, 0.55f);
            var gold = new Color(1.8f, 1.3f, 0.35f);
            switch (ShiftGesture)
            {
                case Gesture.Note:
                case Gesture.LeadCard:
                    if (propNote != null) { Destroy(propNote); propNote = null; }
                    CodeSparks.Make(meet, ShiftGesture == Gesture.LeadCard ? new Color(0.9f, 0.5f, 1.6f) : green, game.codeParticles, 90);
                    GameSounds.Play("page", 0.5f);
                    return CodeSparks.Make(meet, green, game.codeParticles, 80, stream: true);
                case Gesture.Token:
                    CodeSparks.Make(meet, new Color(1.2f, 1.8f, 1.2f), game.codeParticles, 70);
                    GameSounds.Play("merge", 0.6f);
                    if (propHers != null) SetTint(propHers, new Color(1.2f, 2.4f, 1.4f));
                    if (propHis != null) SetTint(propHis, new Color(1.2f, 2.4f, 1.4f));
                    return null;
                case Gesture.Signal:
                    CodeSparks.Make(meet, green, game.codeParticles, 25);
                    GameSounds.Play("uplink", 0.45f);
                    return null;
                case Gesture.TwoHand:
                    CodeSparks.Make(meet, gold, game.codeParticles, 80);
                    GameSounds.Play("toggle", 0.5f);
                    return CodeSparks.Make(meet, gold, game.codeParticles, 60, stream: true);
                case Gesture.Thumbprint:
                {
                    var kit = new MeshKit();
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * Mathf.PI * 2f / 10f;
                        kit.Box(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.012f, new Vector3(0.008f, 0.002f, 0.008f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), green * 2f);
                    }
                    kit.Box(Vector3.zero, new Vector3(0.012f, 0.002f, 0.012f), green * 2.5f);
                    propPrint = kit.Spawn("Thumbprint", null, game.glowMaterial);
                    propPrint.transform.position = meet + k.Facing * 0.03f + Vector3.up * 0.002f;
                    CodeSparks.Make(propPrint.transform.position, green, game.codeParticles, 30);
                    GameSounds.Play("toggle", 0.5f);
                    return null;
                }
                case Gesture.Palm:
                    CodeSparks.Make(meet, green, game.codeParticles, 60);
                    GameSounds.Play("toggle", 0.5f);
                    return CodeSparks.Make(meet, green, game.codeParticles, 70, stream: true);
                default:
                    CodeSparks.Make(meet, green, game.codeParticles, ShiftGesture == Gesture.HighFive || ShiftGesture == Gesture.LowFive ? 90 : 60);
                    GameSounds.Play("toggle", 0.5f);
                    return null;
            }
        }
    }
}
