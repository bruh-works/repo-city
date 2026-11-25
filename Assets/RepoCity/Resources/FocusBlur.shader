// Repo City: the close-up's focus (the Nov 24 second batch, item 4). When Repo Man looks at something on a kiosk's
// counter up close, what's around it blurs a little, outward from it (a zoom blur that grows toward the screen's edges),
// and darkens a touch; the thing itself stays sharp. Drawn by FocusBlurFeature only while a close-up's on (_FocusBlur
// above 0), so it costs nothing the rest of the time.
Shader "Hidden/RepoCity/FocusBlur"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "FocusBlur"

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag

            float _FocusBlur;    // 0 off .. 1 full
            float4 _FocusCenter; // xy: the screen point in focus (0..1); z: how far out it stays sharp (screen heights)

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 d = uv - _FocusCenter.xy;
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float r = length(float2(d.x * aspect, d.y));
                // 0 inside the sharp middle, rising to 1 toward the edges.
                float k = saturate((r - _FocusCenter.z) / 0.5) * _FocusBlur;
                // The sharp middle (most of the screen in a close-up) is one sample: only the edges pay for the blur.
                if (k <= 0.002) return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float spread = 0.05 * k;
                half4 c = 0;
                const int Taps = 6;
                [unroll]
                for (int i = 0; i < Taps; i++)
                {
                    float t = (i / (float)(Taps - 1)) * spread;
                    c += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - d * t);
                }
                c /= Taps;
                c.rgb *= lerp(1.0, 0.8, k); // a touch darker toward the edges
                return c;
            }
            ENDHLSL
        }
    }
}
