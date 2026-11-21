// Repo City glyph particles: the stream of digits that trails off a code character.
// Additive; picks a random digit per particle from the 4 x 4 glyph atlas (texture sheet UVs).
Shader "RepoCity/GlyphParticle"
{
    Properties
    {
        _GlyphTex ("Glyph atlas (4 x 4)", 2D) = "black" {}
        _Intensity ("Intensity", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GlyphParticle"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_GlyphTex);
            SAMPLER(sampler_GlyphTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _GlyphTex_ST;
                half _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float fogFactor : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.color = v.color;
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half glyph = SAMPLE_TEXTURE2D(_GlyphTex, sampler_GlyphTex, i.uv).a;
                half3 col = i.color.rgb * i.color.a * glyph * _Intensity;
                col = MixFogColor(col, half3(0, 0, 0), i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
