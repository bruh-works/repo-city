using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace RepoCity
{
    /// <summary>
    /// The close-up's focus (the Nov 24 second batch, item 4): while Repo Man looks at something on a kiosk's counter up
    /// close, the picture around it blurs a little outward from it and darkens a touch (Resources/FocusBlur.shader), and
    /// the thing itself stays sharp. On the main camera; the pass (FocusBlurRendererFeature, in the URP renderers, added
    /// by Repo City > Set Up City Scene or the "focusblur" command) draws only while <see cref="Amount"/> is above 0, so
    /// it costs nothing the rest of the time. Built like keijiro's KinoGlitchURP (Unlicense): a controller on the camera
    /// and a render-graph blit.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FocusBlur : MonoBehaviour
    {
        /// <summary>How strong it is now (0 off .. 1 full); it eases toward <see cref="Target"/>.</summary>
        public float Amount { get; private set; }
        /// <summary>Where it's headed: 1 while a close-up's on, else 0.</summary>
        public float Target { get; set; }
        /// <summary>The screen point in focus (0..1 across and up) and how far out from it stays sharp (screen heights).</summary>
        public Vector2 Center { get; set; } = new Vector2(0.5f, 0.5f);
        public float Sharp { get; set; } = 0.22f;
        /// <summary>How long it takes to come in or go (seconds).</summary>
        public const float EaseSeconds = 0.3f;

        static readonly int BlurId = Shader.PropertyToID("_FocusBlur"), CenterId = Shader.PropertyToID("_FocusCenter");
        Material material;

        /// <summary>The main camera's (made on first use).</summary>
        public static FocusBlur Of(Camera cam)
        {
            if (cam == null) return null;
            var blur = cam.GetComponent<FocusBlur>();
            return blur != null ? blur : cam.gameObject.AddComponent<FocusBlur>();
        }

        public bool IsActive => Amount > 0.001f && Material != null;
        /// <summary>Off on a phone (TouchControls: a full-screen pass the phone can do without).</summary>
        public static bool Off;

        public Material Material
        {
            get
            {
                if (Off) return null;
                if (material == null)
                {
                    var shader = Resources.Load<Shader>("FocusBlur");
                    if (shader != null && shader.isSupported) material = new Material(shader) { hideFlags = HideFlags.DontSave, name = "Focus blur" };
                }
                return material;
            }
        }

        void Update()
        {
            Amount = Mathf.MoveTowards(Amount, Mathf.Clamp01(Target), GameClock.UnscaledDelta / EaseSeconds);
        }

        /// <summary>The material set for this frame (for the pass).</summary>
        public Material UpdateMaterial()
        {
            var m = Material;
            if (m == null) return null;
            // A gentle curve in and out.
            float k = Amount * Amount * (3f - 2f * Amount);
            m.SetFloat(BlurId, k);
            m.SetVector(CenterId, new Vector4(Center.x, Center.y, Sharp, 0f));
            return m;
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }

    sealed class FocusBlurPass : ScriptableRenderPass
    {
        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var camera = frameData.Get<UniversalCameraData>().camera;
            var blur = camera != null ? camera.GetComponent<FocusBlur>() : null;
            if (blur == null || !blur.enabled || !blur.IsActive) return;

            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            var source = resources.activeColorTexture;
            if (!source.IsValid()) return;

            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "_RepoCityFocusBlur";
            desc.clearBuffer = false;
            desc.depthBufferBits = 0;
            var dest = renderGraph.CreateTexture(desc);
            var mat = blur.UpdateMaterial();
            if (mat == null) return;
            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, dest, mat, 0), passName: "Repo City focus blur");
            resources.cameraColor = dest;
        }
    }
}
