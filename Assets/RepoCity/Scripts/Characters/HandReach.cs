using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A code character's hands reaching to points, over whatever its Animator plays (the user's Nov 26 amendments: Vela's
    /// hand held out over Dispatch's counter, and his brought to hers; the Nov 26 evening playtest: a hand of each resting
    /// on the counter while they're at it). The rig is Generic, so Unity's own IK (OnAnimatorIK) doesn't run on it: this is
    /// a two-bone solve of our own on each arm (upperarm, lowerarm and hand, _r and _l) after the Animator, in LateUpdate,
    /// eased in and out. Each hand turns to a given facing (where the fingers point, which way the palm faces) and its
    /// fingers take a pose from the rig's rest pose: a flat palm, a grip, a fist. The right arm's reach is HandReach's own
    /// members (Target, Goal ...); the left arm's is <see cref="Left"/>.
    /// </summary>
    public class HandReach : MonoBehaviour
    {
        /// <summary>The fingers' poses: the animation's own (Relaxed), a flat palm, a grip, a fist; and (the Nov 26 evening
        /// playtest's shifts) the index pointing, the little finger hooked out of a fist, the fingers hooked like a chain's link,
        /// a pinch (paper between the thumb and fingers), and a fist with the thumb out.</summary>
        public enum Pose { Relaxed, Flat, Grip, Fist, Point, Pinky, Hook, Pinch, Thumb }

        /// <summary>One arm's reach.</summary>
        public class Arm
        {
            /// <summary>Where the palm's middle goes (world), the way the fingers point there, and the way the palm faces.</summary>
            public Vector3 Target, FingerDir = Vector3.forward, PalmFacing = Vector3.down;
            /// <summary>The way the elbow bends (world): down and out, say.</summary>
            public Vector3 Elbow = Vector3.down;
            /// <summary>How much of the reach is on (0 the animation's arm, 1 all of it); it eases toward Goal, Rate a second.</summary>
            public float Weight { get; internal set; }
            public float Goal;
            public float Rate = 2.5f;
            public Pose HandPose = Pose.Relaxed;
            /// <summary>The arm's bones were found (the Mesh2Motion human's names).</summary>
            public bool Ready => hand != null;
            /// <summary>For tests: where the palm's middle is now (world), and the hand's bone.</summary>
            public Vector3 Palm => hand != null ? hand.position + hand.rotation * fingerLocal * palmReach : Vector3.zero;
            public Transform Hand => hand;
            /// <summary>The shoulder (the upper arm's root, world), and how far the palm's middle reaches from it.</summary>
            public Vector3 Shoulder => upper != null ? upper.position : Vector3.zero;
            public float Length => hand != null ? (lower.position - upper.position).magnitude + (hand.position - lower.position).magnitude + palmReach : 0.6f;
            /// <summary>For tests: the way the palm faces now, and the way the fingers point (world).</summary>
            public Vector3 PalmNow => hand != null ? hand.rotation * palmLocal : Vector3.zero;
            public Vector3 FingersNow => hand != null ? hand.rotation * fingerLocal : Vector3.zero;
            /// <summary>A finger's tip now (world; 0 index, 1 middle, 2 ring, 3 little finger, 4 thumb): past its last joint by
            /// that joint's own length.</summary>
            public Vector3 Tip(int finger)
            {
                var f = finger >= 0 && finger < 5 ? fingers[finger] : null;
                if (f == null || f[2] == null) return Palm;
                return f[2].position + (f[2].position - f[1].position);
            }
            /// <summary>How far the index's tip is from the palm's middle with the finger straight (metres): a pointing hand's
            /// reach past its palm.</summary>
            public float IndexReach { get; private set; } = 0.1f;
            /// <summary>Where the palm's middle goes for the straight index's tip to be at <paramref name="tip"/> with the hand
            /// turned so (a fingertip touch: the signal check).</summary>
            public Vector3 PalmForTip(Vector3 tip, Vector3 fingerDir, Vector3 palmFacing)
            {
                var handGoal = Quaternion.LookRotation(fingerDir, palmFacing) * Quaternion.Inverse(Quaternion.LookRotation(fingerLocal, palmLocal));
                return tip - handGoal * indexTipLocal;
            }
            Vector3 indexTipLocal = new Vector3(0f, 0f, 0.1f); // (the straight index's tip from the palm's middle, in the hand's frame)

            /// <summary>Off at once (the screen's black, or the scene's over).</summary>
            public void Release()
            {
                Goal = Weight = 0f;
                HandPose = Pose.Relaxed;
            }

            readonly string side;  // "r" or "l"
            readonly float mirror; // +1 the right hand, -1 the left: which side of the across-the-hand line the palm is on
            Transform upper, lower, hand;
            // index, middle, ring, pinky, thumb: three joints each, and each one's rotation in the rest pose (from its parent)
            readonly Transform[][] fingers = new Transform[5][];
            readonly Quaternion[][] restLocal = new Quaternion[5][];
            Vector3 fingerLocal = Vector3.forward, palmLocal = Vector3.down, thumbLocal = Vector3.right; // in the hand's own frame
            float palmReach = 0.05f;
            static readonly string[] FingerNames = { "index", "middle", "ring", "pinky", "thumb" };

            internal Arm(string side)
            {
                this.side = side;
                mirror = side == "r" ? 1f : -1f;
            }

            internal Transform UpperBone => upper;

            internal bool Init(Transform[] bones, Matrix4x4[] binds)
            {
                int Index(string name) { for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == name) return i; return -1; }
                int iu = Index($"upperarm_{side}"), il = Index($"lowerarm_{side}"), ih = Index($"hand_{side}");
                if (iu < 0 || il < 0 || ih < 0) return false;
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
                        int ij = Index($"{FingerNames[f]}_0{j + 1}_{side}");
                        if (ij < 0) { fingers[f] = null; break; }
                        fingers[f][j] = bones[ij];
                        restLocal[f][j] = rest ? Quaternion.Inverse(RestRot(parent)) * RestRot(ij) : bones[ij].localRotation;
                        parent = ij;
                    }
                }
                // The hand's own frame: the way its fingers point, across from the little finger to the index, and its
                // palm's facing (the right hand's palm = fingers x across; the left hand's the other way).
                int im = Index($"middle_01_{side}"), ii = Index($"index_01_{side}"), ip = Index($"pinky_01_{side}");
                int it1 = Index($"thumb_01_{side}"), it2 = Index($"thumb_02_{side}");
                if (rest && im >= 0 && ii >= 0 && ip >= 0)
                {
                    var inv = Quaternion.Inverse(RestRot(ih));
                    fingerLocal = (inv * (RestPos(im) - RestPos(ih))).normalized;
                    var across = (inv * (RestPos(ii) - RestPos(ip))).normalized;
                    palmLocal = (Vector3.Cross(fingerLocal, across) * mirror).normalized;
                    if (it1 >= 0 && it2 >= 0) thumbLocal = (inv * (RestPos(it2) - RestPos(it1))).normalized;
                }
                if (im >= 0) palmReach = (bones[im].position - hand.position).magnitude * 0.55f;
                int ii3 = Index($"index_03_{side}");
                if (rest && ii >= 0 && ii3 >= 0)
                {
                    // (rest pose: the hand's root to the index's last joint, and that joint's length again to its tip)
                    var root = RestPos(ih);
                    var tip = RestPos(ii3) + (RestPos(ii3) - RestPos(Index($"index_02_{side}") >= 0 ? Index($"index_02_{side}") : ii));
                    var mid = root + (RestPos(im) - root) * 0.55f;
                    IndexReach = (tip - mid).magnitude;
                    indexTipLocal = Quaternion.Inverse(RestRot(ih)) * (tip - mid);
                }
                return true;
            }

            internal float Eased => Mathf.SmoothStep(0f, 1f, Weight);

            internal void Ease(float dt)
            {
                if (!Mathf.Approximately(Weight, Goal)) Weight = Mathf.MoveTowards(Weight, Goal, Rate * dt);
            }

            // The arm to its target (after the lean has moved the shoulder), the hand turned, the fingers posed.
            internal void Apply()
            {
                float w = Eased;
                if (hand == null || w <= 0.0001f) return;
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

            // Each pose's bend, in degrees at each joint base to tip, for the index, middle, ring and little finger, then the
            // thumb's, and how far the thumb swings in across the palm (toward the little finger).
            static readonly float[] Straight = { 0f, 0f, 0f }, Curled = { 85f, 95f, 70f }, Gripping = { 42f, 48f, 32f }, Hooked = { 75f, 85f, 25f };
            static readonly float[] TuckedThumb = { 8f, 18f, 14f };
            static void Shape(Pose pose, out float[][] f, out float[] thumb, out float across)
            {
                across = 0f;
                switch (pose)
                {
                    case Pose.Fist: f = new[] { Curled, Curled, Curled, Curled }; thumb = TuckedThumb; across = -38f; break;
                    case Pose.Grip: f = new[] { Gripping, Gripping, Gripping, Gripping }; thumb = new[] { 8f, 12f, 8f }; break;
                    case Pose.Point: f = new[] { Straight, Curled, Curled, Curled }; thumb = TuckedThumb; across = -30f; break;
                    case Pose.Pinky: f = new[] { Curled, Curled, Curled, new[] { 35f, 70f, 55f } }; thumb = TuckedThumb; across = -38f; break;
                    case Pose.Hook: f = new[] { Hooked, Hooked, Hooked, Hooked }; thumb = new[] { 5f, 5f, 0f }; break;
                    case Pose.Pinch: f = new[] { new[] { 25f, 30f, 20f }, new[] { 38f, 48f, 32f }, new[] { 55f, 65f, 45f }, new[] { 60f, 72f, 50f } };
                                     thumb = new[] { 15f, 22f, 15f }; across = -32f; break;
                    case Pose.Thumb: f = new[] { Curled, Curled, Curled, Curled }; thumb = Straight; break;
                    default: f = new[] { Straight, Straight, Straight, Straight }; thumb = Straight; break; // Flat
                }
            }

            // The fingers: straight from the rest pose, then bent toward the palm in the pose's shape.
            void Fingers(float w)
            {
                if (HandPose == Pose.Relaxed) return;
                Shape(HandPose, out var curl, out var thumb, out float acrossDeg);
                float across = acrossDeg * mirror;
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
                    for (int j = 0; j < 3; j++) fingers[f][j].rotation = Quaternion.AngleAxis(curl[f][j] * w, axis) * fingers[f][j].rotation;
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

        readonly Arm right = new Arm("r"), left = new Arm("l");
        /// <summary>The right arm (also HandReach's own Target, Goal ...), and the left.</summary>
        public Arm Right => right;
        public Arm Left => left;

        // The right arm's reach, as HandReach's own (the shift's).
        public Vector3 Target { get => right.Target; set => right.Target = value; }
        public Vector3 FingerDir { get => right.FingerDir; set => right.FingerDir = value; }
        public Vector3 PalmFacing { get => right.PalmFacing; set => right.PalmFacing = value; }
        public Vector3 Elbow { get => right.Elbow; set => right.Elbow = value; }
        public float Weight => right.Weight;
        public float Goal { get => right.Goal; set => right.Goal = value; }
        public float Rate { get => right.Rate; set => right.Rate = value; }
        public Pose HandPose { get => right.HandPose; set => right.HandPose = value; }
        /// <summary>The right arm's bones were found.</summary>
        public bool Ready => right.Ready;
        /// <summary>For tests: where the right palm's middle is now (world), and the hand's bone.</summary>
        public Vector3 Palm => right.Ready ? right.Palm : transform.position;
        public Transform Hand => right.Hand;
        /// <summary>The right shoulder (world), and how far the right palm's middle reaches from it.</summary>
        public Vector3 Shoulder => right.Ready ? right.Shoulder : transform.position;
        public float Length => right.Length;
        public Vector3 PalmNow => right.PalmNow;
        public Vector3 FingersNow => right.FingersNow;

        /// <summary>A lean forward over what's between them (degrees, spread down the spine, the head kept up), about
        /// <see cref="LeanAxis"/> (world: the character's own right). It eases toward this at <see cref="LeanRate"/>.</summary>
        public float Lean;
        public Vector3 LeanAxis = Vector3.right;
        /// <summary>Degrees a second the lean eases at, and where it is now.</summary>
        public float LeanRate = 24f;
        public float LeanNow { get; private set; }
        /// <summary>How far forward a lean of this many degrees brings the shoulders (metres).</summary>
        public float LeanReach(float degrees) => Mathf.Sin(degrees * Mathf.Deg2Rad) * spineSpan;

        Transform neck;
        Transform[] spine;
        float spineSpan = 0.45f; // from the spine's root up to the shoulders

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

        /// <summary>Both arms and the lean off at once (the screen's black, or the scene's over).</summary>
        public void Release()
        {
            right.Release();
            left.Release();
            Lean = LeanNow = 0f;
        }

        void Init(SkinnedMeshRenderer body)
        {
            var bones = body.bones;
            var binds = body.sharedMesh != null ? body.sharedMesh.bindposes : null;
            if (!right.Init(bones, binds)) { Debug.LogWarning("Repo City: HandReach found no right arm (upperarm_r, lowerarm_r, hand_r)"); return; }
            left.Init(bones, binds); // (optional: a hand on the counter)
            int Index(string name) { for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == name) return i; return -1; }
            int s1 = Index("spine_01"), s2 = Index("spine_02"), s3 = Index("spine_03"), nk = Index("neck_01");
            if (s1 >= 0 && s2 >= 0 && s3 >= 0)
            {
                spine = new[] { bones[s1], bones[s2], bones[s3] };
                spineSpan = Mathf.Max(0.2f, right.Shoulder.y - bones[s1].position.y);
            }
            if (nk >= 0) neck = bones[nk];
        }

        void LateUpdate()
        {
            if (!right.Ready) return;
            float dt = Time.deltaTime;
            right.Ease(dt);
            left.Ease(dt);
            LeanNow = Mathf.MoveTowards(LeanNow, Lean, LeanRate * dt);
            // The lean first (it brings the shoulders forward), spread down the spine, the head tipped back up; then each arm
            // from where its shoulder is now.
            if (spine != null && Mathf.Abs(LeanNow) > 0.001f)
            {
                float each = LeanNow / spine.Length;
                foreach (var s in spine) s.rotation = Quaternion.AngleAxis(each, LeanAxis) * s.rotation;
                if (neck != null) neck.rotation = Quaternion.AngleAxis(-LeanNow * 0.6f, LeanAxis) * neck.rotation;
            }
            right.Apply();
            left.Apply();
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
