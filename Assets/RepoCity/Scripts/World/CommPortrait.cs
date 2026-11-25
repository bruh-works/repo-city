using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RepoCity
{
    /// <summary>
    /// Contribution Man's face for the comm box: his own code body (the cyan CodeCharacter, idle) on a stage far below the
    /// city, filmed head and shoulders by a small camera into a RenderTexture that the box shows in the bottom-right
    /// corner. The stage, its camera and its Animator run only while the portrait is on screen. He resolves into view
    /// with his code skin's Integrity cut (CodeSkin.shader), turned so it sweeps down his head and shoulders, and
    /// decompiles the same way when he signs off. While words come in, his head nods a little with each one.
    /// </summary>
    public sealed class CommPortrait : MonoBehaviour
    {
        /// <summary>The portrait's own layer: only its camera draws it, and the game's cameras leave it out.</summary>
        public const int Layer = 31;
        /// <summary>The RenderTexture's size in pixels (square).</summary>
        public const int Size = 256;
        /// <summary>The pipeline's plain renderer (Overlay_Renderer: no ambient occlusion, no glitch passes), for the small
        /// cameras that draw into the HUD (this one, the minimap's).</summary>
        public const int PlainRenderer = 1;
        // Far below the city, out of every other camera's reach.
        static readonly Vector3 StagePoint = new Vector3(0f, -4000f, 0f);
        // The skin's Integrity cut is measured up his rest pose (feet 0, head 1.83 m) and reaches 1.05 at most, so the
        // portrait's skin measures height at half scale: the cut then sweeps all of the frame, head first.
        const float UpScale = 0.5f;
        static readonly int IntegrityId = Shader.PropertyToID("_Integrity");
        static readonly int UpAxisId = Shader.PropertyToID("_UpAxis");
        static readonly int DamageColorId = Shader.PropertyToID("_DamageColor");

        public RenderTexture Texture { get; private set; }
        /// <summary>The bone the camera frames and the nods turn (null if the rig has no head by that name).</summary>
        public Transform Head { get; private set; }
        /// <summary>Whether the portrait's camera is drawing (every other frame, while it's on screen).</summary>
        public bool Rendering => stage != null && stage.activeSelf && cam != null;

        GameObject stage;
        Camera cam;
        CodeCharacter body;
        Material skin;
        Vector3 look;
        Quaternion lastBase = Quaternion.identity, lastSet = new Quaternion(0f, 0f, 0f, 0f);
        float talk, nod, resolve = 1f;

        public static CommPortrait Create(Transform parent, RepoCityGame game)
        {
            var portrait = new GameObject("Comm portrait").AddComponent<CommPortrait>();
            portrait.transform.SetParent(parent, false);
            portrait.Build(game);
            return portrait;
        }

        void Build(RepoCityGame game)
        {
            Texture = new RenderTexture(Size, Size, 16, RenderTextureFormat.ARGB32) { name = "Comm portrait", antiAliasing = 1 };
            Texture.Create();
            stage = new GameObject("Comm portrait stage");
            stage.transform.position = StagePoint;
            if (game != null && game.characterModel != null)
            {
                var who = new GameObject("Contribution Man (portrait)");
                who.transform.SetParent(stage.transform, false);
                body = CodeCharacter.Create(who.transform, game.characterModel, game.characterController, game.codeSkin, game.codeParticles,
                                            game.contributionManColor, game.modelYaw);
                body.SetMotion(0f, true);
                if (body.Body != null)
                {
                    skin = body.Body.sharedMaterial;
                    if (skin.HasProperty(UpAxisId)) skin.SetVector(UpAxisId, skin.GetVector(UpAxisId) * UpScale);
                    // The cut's glowing edge in his cyan, not the damage red.
                    if (skin.HasProperty(DamageColorId)) skin.SetColor(DamageColorId, new Color(1.1f, 2.6f, 3.2f, 1f));
                }
                Head = FindHead(who.transform);
            }
            var camGo = new GameObject("Comm portrait camera");
            camGo.transform.SetParent(stage.transform, false);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.012f, 0.035f, 0.045f, 1f);
            cam.cullingMask = 1 << Layer;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 12f;
            cam.fieldOfView = 28f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            cam.targetTexture = Texture;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresColorTexture = false;
            data.requiresDepthTexture = false;
            data.SetRenderer(PlainRenderer);
            SetLayer(stage.transform, Layer);
            look = HeadPoint();
            Frame(1f);
            // The game's own cameras never draw the portrait's layer.
            var main = Camera.main;
            if (main != null) main.cullingMask &= ~(1 << Layer);
            stage.SetActive(false);
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }

        // The rig's head bone: the shortest name with "head" in it that isn't an end or top marker; failing that, the
        // bone after the neck.
        static Transform FindHead(Transform root)
        {
            Transform best = null, neck = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("end") || n.Contains("top")) continue;
                if (n.Contains("head") && (best == null || t.name.Length < best.name.Length)) best = t;
                if (n.Contains("neck") && (neck == null || t.name.Length < neck.name.Length)) neck = t;
            }
            if (best == null && neck != null) best = neck.childCount > 0 ? neck.GetChild(0) : neck;
            return best;
        }

        Vector3 HeadPoint() => Head != null ? Head.position : StagePoint + new Vector3(0f, 1.62f, 0f);

        /// <summary>On screen or not: the stage, its camera and its Animator run only while it is.</summary>
        public bool Shown
        {
            get => stage != null && stage.activeSelf;
            set
            {
                if (stage == null || stage.activeSelf == value) return;
                stage.SetActive(value);
                if (value && body != null) body.SetMotion(0f, true);
            }
        }

        /// <summary>0 = decompiled (nothing on screen), 1 = whole: the cut sweeps down his head and shoulders first, then
        /// his code takes its full cyan.</summary>
        public float Resolve
        {
            get => resolve;
            set
            {
                resolve = Mathf.Clamp01(value);
                float integrity = resolve < 0.7f ? 0.3f * (resolve / 0.7f) : Mathf.Lerp(0.3f, 1f, (resolve - 0.7f) / 0.3f);
                if (skin != null) skin.SetFloat(IntegrityId, integrity);
            }
        }

        /// <summary>A word came in: a small nod.</summary>
        public void Word() => talk = 1f;

        void LateUpdate()
        {
            if (!Shown) return;
            cam.enabled = (Time.frameCount & 1) == 0; // 30 pictures a second is plenty for a face at rest
            float dt = GameClock.UnscaledDelta;
            talk = Mathf.MoveTowards(talk, 0f, dt * 5f);
            nod = Mathf.Lerp(nod, talk, 1f - Mathf.Exp(-dt * 18f));
            if (Head != null)
            {
                // After the Animator: a nod down with each word and a slow sway, on top of the idle. If the idle didn't
                // move the head this frame, it still has last frame's nod in it, so that comes off first.
                if (Head.localRotation == lastSet) Head.localRotation = lastBase;
                lastBase = Head.localRotation;
                float sway = Mathf.Sin(GameClock.UnscaledTime * 1.3f) * 2.5f;
                Head.localRotation = lastBase * Quaternion.Euler(nod * 7f, sway, nod * 2f);
                lastSet = Head.localRotation;
            }
            Frame(dt);
        }

        // The camera: in front of him and a little to his left, level with his eyes, easing after the head as he moves.
        // The head bone sits at the base of the head, so the frame's middle is a little above it: the whole head, and
        // his shoulders below.
        void Frame(float dt)
        {
            if (cam == null) return;
            look = Vector3.Lerp(look, HeadPoint(), 1f - Mathf.Exp(-dt * 6f));
            var root = body != null ? body.transform : stage.transform;
            var target = look + new Vector3(0f, 0.06f, 0f);
            var from = Quaternion.AngleAxis(20f, Vector3.up) * root.forward;
            cam.transform.position = target + from * 1.0f + Vector3.up * 0.04f;
            cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
        }

        void OnDestroy()
        {
            if (stage != null) Destroy(stage);
            if (Texture != null) { Texture.Release(); Destroy(Texture); }
        }
    }
}
