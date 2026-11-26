using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A code character's right hand reaching to a point, over whatever its Animator plays (the user's Nov 26 amendments:
    /// Vela's hand held out over Dispatch's counter, and his brought to hers). The rig is Generic, so Unity's own IK
    /// (OnAnimatorIK) doesn't run on it: this is a two-bone solve of our own on the right arm (upperarm_r, lowerarm_r,
    /// hand_r) after the Animator, in LateUpdate, eased in and out. The hand turns to a given facing (where the fingers
    /// point, which way the palm faces) and its fingers take a pose from the rig's rest pose: a flat palm, a grip, a fist.
    /// </summary>
    public class HandReach : MonoBehaviour
    {
        public enum Pose { Relaxed, Flat, Grip, Fist }

        /// <summary>Where the palm's middle goes (world), the way the fingers point there, and the way the palm faces.</summary>
        public Vector3 Target, FingerDir = Vector3.forward, PalmFacing = Vector3.down;
        /// <summary>The way the elbow bends (world): down and out, say.</summary>
        public Vector3 Elbow = Vector3.down;
        /// <summary>How much of the reach is on (0 the animation's arm, 1 all of it); it eases toward Goal, Rate a second.</summary>
        public float Weight { get; private set; }
        public float Goal;
        public float Rate = 2.5f;
        public Pose HandPose = Pose.Relaxed;
        /// <summary>A lean forward over what's between them (degrees, spread down the spine, the head kept up), about
        /// <see cref="LeanAxis"/> (world: the character's own right), eased with the reach.</summary>
        public float Lean;
        public Vector3 LeanAxis = Vector3.right;
        /// <summary>How far forward a lean of this many degrees brings the shoulders (metres).</summary>
        public float LeanReach(float degrees) => Mathf.Sin(degrees * Mathf.Deg2Rad) * spineSpan;
        /// <summary>The bones were found (the Mesh2Motion human's names).</summary>
        public bool Ready => hand != null;
        /// <summary>For tests: where the palm's middle is now (world), and the hand's bone.</summary>
        public Vector3 Palm => hand != null ? hand.position + hand.rotation * fingerLocal * palmReach : transform.position;
        public Transform Hand => hand;
        /// <summary>The right shoulder (the upper arm's root, world), and how far the palm's middle reaches from it.</summary>
        public Vector3 Shoulder => upper != null ? upper.position : transform.position;
        public float Length => hand != null ? (lower.position - upper.position).magnitude + (hand.position - lower.position).magnitude + palmReach : 0.6f;
        /// <summary>For tests: the way the palm faces now, and the way the fingers point (world).</summary>
        public Vector3 PalmNow => hand != null ? hand.rotation * palmLocal : Vector3.zero;
        public Vector3 FingersNow => hand != null ? hand.rotation * fingerLocal : Vector3.zero;

        Transform upper, lower, hand, neck;
        Transform[] spine;
        float spineSpan = 0.45f; // from the spine's root up to the shoulders
        // index, middle, ring, pinky, thumb: three joints each, and each one's rotation in the rest pose (from its parent)
        readonly Transform[][] fingers = new Transform[5][];
        readonly Quaternion[][] restLocal = new Quaternion[5][];
        Vector3 fingerLocal = Vector3.forward, palmLocal = Vector3.down, thumbLocal = Vector3.right; // in the hand's own frame
        float palmReach = 0.05f;
        static readonly string[] FingerNames = { "index", "middle", "ring", "pinky", "thumb" };

        /// <summary>The reach on this character's body (made the first time).</summary>
        public static HandReach For(CodeCharacter character)
        {
            if (character == null || character.Animator == null || character.Body == null) return null;
            var go = character.Animator.gameObject;
            var reach = go.GetComponent<HandReach>();
            if (reach == null)
            {
                reach = go.AddComponent<HandReach>();
                reach.Init(character.Body);
            }
            return reach;
        }

        /// <summary>Off at once (the screen's black, or the scene's over).</summary>
        public void Release()
        {
            Goal = Weight = 0f;
            HandPose = Pose.Relaxed;
        }

        void Init(SkinnedMeshRenderer body)
        {
            var bones = body.bones;
            var binds = body.sharedMesh != null ? body.sharedMesh.bindposes : null;
            int Index(string name) { for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == name) return i; return -1; }
            int iu = Index("upperarm_r"), il = Index("lowerarm_r"), ih = Index("hand_r");
            if (iu < 0 || il < 0 || ih < 0) { Debug.LogWarning("Repo City: HandReach found no right arm (upperarm_r, lowerarm_r, hand_r)"); return; }
            upper = bones[iu];
            lower = bones[il];
            hand = bones[ih];
            bool rest = binds != null && binds.Length == bones.Length;
            // A bone's place and turn in the rest pose (the bind pose's inverse, in the mesh's space).
            Quaternion RestRot(int i) { var m = binds[i].inverse; return Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1)); }
            Vector3 RestPos(int i) => binds[i].inverse.GetColumn(3);
            for (int f = 0; f < 5; f++)
            {
                fingers[f] = new Transform[3];
                restLocal[f] = new Quaternion[3];
                int parent = ih;
                for (int j = 0; j < 3; j++)
                {
                    int ij = Index($"{FingerNames[f]}_0{j + 1}_r");
                    if (ij < 0) { fingers[f] = null; break; }
                    fingers[f][j] = bones[ij];
                    restLocal[f][j] = rest ? Quaternion.Inverse(RestRot(parent)) * RestRot(ij) : bones[ij].localRotation;
                    parent = ij;
                }
            }
            // The hand's own frame: the way its fingers point, across from the little finger to the index, and its palm's
            // facing (the right hand's: fingers out, index across, palm = fingers x across).
            int im = Index("middle_01_r"), ii = Index("index_01_r"), ip = Index("pinky_01_r"), it1 = Index("thumb_01_r"), it2 = Index("thumb_02_r");
            if (rest && im >= 0 && ii >= 0 && ip >= 0)
            {
                var inv = Quaternion.Inverse(RestRot(ih));
                fingerLocal = (inv * (RestPos(im) - RestPos(ih))).normalized;
                var across = (inv * (RestPos(ii) - RestPos(ip))).normalized;
                palmLocal = Vector3.Cross(fingerLocal, across).normalized;
                if (it1 >= 0 && it2 >= 0) thumbLocal = (inv * (RestPos(it2) - RestPos(it1))).normalized;
            }
            if (im >= 0) palmReach = (bones[im].position - hand.position).magnitude * 0.55f;
            int s1 = Index("spine_01"), s2 = Index("spine_02"), s3 = Index("spine_03"), nk = Index("neck_01");
            if (s1 >= 0 && s2 >= 0 && s3 >= 0)
            {
                spine = new[] { bones[s1], bones[s2], bones[s3] };
                spineSpan = Mathf.Max(0.2f, upper.position.y - bones[s1].position.y);
            }
            if (nk >= 0) neck = bones[nk];
        }

        void LateUpdate()
        {
            if (hand == null) return;
            if (!Mathf.Approximately(Weight, Goal)) Weight = Mathf.MoveTowards(Weight, Goal, Rate * Time.deltaTime);
            float w = Mathf.SmoothStep(0f, 1f, Weight);
            if (w <= 0.0001f) return;
            // The lean first (it brings the shoulder forward), spread down the spine, the head tipped back up.
            if (spine != null && Lean != 0f)
            {
                float each = Lean * w / spine.Length;
                foreach (var s in spine) s.rotation = Quaternion.AngleAxis(each, LeanAxis) * s.rotation;
                if (neck != null) neck.rotation = Quaternion.AngleAxis(-Lean * w * 0.6f, LeanAxis) * neck.rotation;
            }
            var animHand = hand.rotation;
            // The hand as it should be, and where its wrist goes for the palm's middle to be on the target.
            var handGoal = Quaternion.LookRotation(FingerDir, PalmFacing) * Quaternion.Inverse(Quaternion.LookRotation(fingerLocal, palmLocal));
            var wrist = Target - handGoal * fingerLocal * palmReach;
            Solve(Vector3.Lerp(hand.position, wrist, w));
            hand.rotation = Quaternion.Slerp(animHand, handGoal, w);
            Fingers(w);
        }

        // The arm, shoulder to wrist: the elbow out the Elbow way, the wrist on the target (or as near as the arm goes).
        void Solve(Vector3 target)
        {
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            float lab = (b - a).magnitude, lbc = (c - b).magnitude;
            var at = target - a;
            float d = Mathf.Clamp(at.magnitude, Mathf.Abs(lab - lbc) + 0.001f, lab + lbc - 0.001f);
            var dir = at.sqrMagnitude > 1e-8f ? at.normalized : (c - a).normalized;
            var pole = Elbow - dir * Vector3.Dot(Elbow, dir);
            if (pole.sqrMagnitude < 1e-6f) { pole = (b - a) - dir * Vector3.Dot(b - a, dir); }
            pole.Normalize();
            float cos = Mathf.Clamp((lab * lab + d * d - lbc * lbc) / (2f * lab * d), -1f, 1f);
            var elbow = a + dir * (cos * lab) + pole * (Mathf.Sqrt(1f - cos * cos) * lab);
            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            b = lower.position;
            c = hand.position;
            lower.rotation = Quaternion.FromToRotation(c - b, a + dir * d - b) * lower.rotation;
        }

        // The fingers: straight from the rest pose, then curled toward the palm for a grip or a fist.
        void Fingers(float w)
        {
            if (HandPose == Pose.Relaxed) return;
            // Degrees at each joint, base to tip, for the four fingers and the thumb.
            float[] curl = HandPose == Pose.Fist ? new[] { 85f, 95f, 70f } : HandPose == Pose.Grip ? new[] { 42f, 48f, 32f } : new[] { 0f, 0f, 0f };
            float[] thumb = HandPose == Pose.Fist ? new[] { 8f, 18f, 14f } : HandPose == Pose.Grip ? new[] { 8f, 12f, 8f } : new[] { 0f, 0f, 0f };
            // A fist's thumb swings in across the curled fingers (about the palm's facing, toward the little finger).
            float across = HandPose == Pose.Fist ? -38f : 0f;
            for (int f = 0; f < 5; f++)
            {
                if (fingers[f] == null) continue;
                for (int j = 0; j < 3; j++) fingers[f][j].localRotation = Quaternion.Slerp(fingers[f][j].localRotation, restLocal[f][j], w);
            }
            var fdir = hand.rotation * fingerLocal;
            var palm = hand.rotation * palmLocal;
            var axis = Vector3.Cross(fdir, palm).normalized;
            for (int f = 0; f < 4; f++)
            {
                if (fingers[f] == null) continue;
                for (int j = 0; j < 3; j++) fingers[f][j].rotation = Quaternion.AngleAxis(curl[j] * w, axis) * fingers[f][j].rotation;
            }
            if (fingers[4] != null)
            {
                if (across != 0f) fingers[4][0].rotation = Quaternion.AngleAxis(across * w, palm) * fingers[4][0].rotation;
                var tdir = (fingers[4][1].position - fingers[4][0].position).normalized; // (where it points now)
                if (tdir.sqrMagnitude < 0.5f) tdir = hand.rotation * thumbLocal;
                var taxis = Vector3.Cross(tdir, palm);
                if (taxis.sqrMagnitude > 1e-6f)
                {
                    taxis.Normalize();
                    for (int j = 0; j < 3; j++) fingers[4][j].rotation = Quaternion.AngleAxis(thumb[j] * w, taxis) * fingers[4][j].rotation;
                }
            }
        }
    }

    /// <summary>Green glyphs off a touch (the shift at Dispatch): a burst, or a stream while the hands are together.</summary>
    public static class CodeSparks
    {
        /// <summary>A burst of <paramref name="count"/> glyphs flying out from <paramref name="at"/>; or, with
        /// <paramref name="stream"/>, a steady flow rising from it until it's destroyed.</summary>
        public static ParticleSystem Make(Vector3 at, Color color, Material template, int count, bool stream = false)
        {
            var go = new GameObject(stream ? "Code flow" : "Code burst");
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var hue = color / Mathf.Max(color.maxColorComponent, 1f);
            hue.a = 1f;
            var main = ps.main;
            main.loop = stream;
            main.duration = stream ? 1f : 0.2f;
            main.startLifetime = stream ? new ParticleSystem.MinMaxCurve(0.5f, 1.0f) : new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSpeed = stream ? new ParticleSystem.MinMaxCurve(0.15f, 0.45f) : new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.startColor = hue;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = stream ? -0.05f : 0.08f;
            main.maxParticles = 400;
            main.stopAction = stream ? ParticleSystemStopAction.None : ParticleSystemStopAction.Destroy;
            var emission = ps.emission;
            emission.rateOverTime = stream ? count : 0f;
            if (!stream) emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = stream ? 0.06f : 0.03f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 4;
            sheet.numTilesY = 4;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            sheet.cycleCount = 1;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (template != null)
            {
                var mat = new Material(template) { name = "Code sparks (instance)" };
                mat.SetTexture("_GlyphTex", GlyphAtlas.Texture);
                renderer.sharedMaterial = mat;
            }
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }
    }
}
