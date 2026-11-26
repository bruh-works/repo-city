using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Repo Man's hoverboard (H): a glowing deck that floats under the character for fast travel.
    /// The rider stands side-on, the board banks into turns and leaves a stream of digits behind it.
    /// </summary>
    public class Hoverboard : MonoBehaviour
    {
        public bool Riding { get; private set; }

        // The board floats at BoardHeight; the deck's top is 0.19 above that (deck center 0.16 + half its 0.06
        // thickness), and the rider stands on it.
        const float BoardHeight = 0.12f, Lift = BoardHeight + 0.19f;

        Transform board, body;
        Vector3 bodyPos;
        // Where his feet are drawn against the player's position (the Nov 26 playtest: he hovered over floors). The
        // controller holds him its skin's width off every floor, so he's drawn that much lower (Sink); and outdoors back up
        // by Raise, the streets' surface over the ground they're drawn on (inside, on a lobby's floor, none). The board
        // goes with him.
        float sink;
        Quaternion bodyRot;
        float bob;

        /// <summary>How far up his feet are drawn over the ground he's held on (the streets' surface outdoors, 0 inside).</summary>
        public float Raise { get; set; }
        float Ground => Raise - sink;
        ParticleSystem trail;
        float bank, speed;

        public static Hoverboard Create(GameObject player, Transform body, Material glow, Material particles, Color color, float sink = 0f)
        {
            var hb = player.AddComponent<Hoverboard>();
            hb.body = body;
            hb.sink = sink;
            hb.bodyPos = body.localPosition;
            hb.bodyRot = body.localRotation;
            body.localPosition = hb.bodyPos + Vector3.up * hb.Ground;

            var kit = new MeshKit();
            var deck = new Color(0.086f, 0.106f, 0.133f).linear;
            var edge = color; edge.a = 1f;
            kit.Box(new Vector3(0f, 0.16f, 0f), new Vector3(0.62f, 0.06f, 1.8f), deck);
            kit.Box(new Vector3(-0.31f, 0.16f, 0f), new Vector3(0.04f, 0.075f, 1.8f), edge);
            kit.Box(new Vector3(0.31f, 0.16f, 0f), new Vector3(0.04f, 0.075f, 1.8f), edge);
            kit.Box(new Vector3(0f, 0.16f, 0.9f), new Vector3(0.66f, 0.075f, 0.05f), edge);
            kit.Box(new Vector3(0f, 0.16f, -0.9f), new Vector3(0.66f, 0.075f, 0.05f), edge);
            kit.Box(new Vector3(0f, 0.11f, 0f), new Vector3(0.48f, 0.01f, 1.55f), edge * 0.7f);
            var go = kit.Spawn("Hoverboard", player.transform, glow);
            hb.board = go.transform;
            hb.trail = CreateTrail(hb.board, particles, color);
            go.SetActive(false);
            return hb;
        }

        static ParticleSystem CreateTrail(Transform board, Material template, Color color)
        {
            var go = new GameObject("Board Trail");
            go.transform.SetParent(board, false);
            go.transform.localPosition = new Vector3(0f, 0.12f, -0.85f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var hue = color / Mathf.Max(color.maxColorComponent, 1f); hue.a = 1f;
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startColor = hue;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            var emission = ps.emission; emission.rateOverTime = 0f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(0.5f, 0.05f, 0.1f);
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true; sheet.numTilesX = 4; sheet.numTilesY = 4;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(template) { name = "Board Trail (instance)" };
            mat.SetTexture("_GlyphTex", GlyphAtlas.Texture);
            r.sharedMaterial = mat;
            ps.Play();
            return ps;
        }

        public void SetRiding(bool riding)
        {
            Riding = riding;
            board.gameObject.SetActive(riding);
            bob = 0f;
            board.localPosition = new Vector3(0f, BoardHeight + Ground, 0f);
            board.localRotation = Quaternion.identity;
            // Stand side-on, up on the deck.
            body.localPosition = bodyPos + Vector3.up * (Ground + (riding ? Lift : 0f));
            body.localRotation = riding ? Quaternion.Euler(0f, 80f, 0f) * bodyRot : bodyRot;
        }

        /// <summary>Called by the player each frame: speed in m/s and turn rate in degrees per second.</summary>
        public void Drive(float metersPerSecond, float turnRate)
        {
            speed = metersPerSecond;
            bank = Mathf.Lerp(bank, Mathf.Clamp(-turnRate * 0.12f, -22f, 22f), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        void LateUpdate()
        {
            if (!Riding) { body.localPosition = bodyPos + Vector3.up * Ground; return; }
            bob = Mathf.Sin(Time.time * 3.1f) * 0.035f;
            board.localPosition = new Vector3(0f, BoardHeight + Ground + bob, 0f);
            board.localRotation = Quaternion.Euler(0f, 0f, bank);
            body.localPosition = bodyPos + Vector3.up * (Ground + Lift + bob);
            if (trail != null)
            {
                var emission = trail.emission;
                emission.rateOverTime = 10f + speed * 9f;
            }
        }
    }
}
