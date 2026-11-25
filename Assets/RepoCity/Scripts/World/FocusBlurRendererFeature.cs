using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RepoCity
{
    /// <summary>The focus blur's pass in the URP renderer (see FocusBlur).</summary>
    public sealed class FocusBlurRendererFeature : ScriptableRendererFeature
    {
        [SerializeField] RenderPassEvent passEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        FocusBlurPass pass;

        public override void Create() => pass = new FocusBlurPass { renderPassEvent = passEvent };

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) => renderer.EnqueuePass(pass);
    }
}
