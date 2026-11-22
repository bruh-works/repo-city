// Repo City: an Overwriter's sight on the street. The view mesh SebLague/Field-of-View builds (a fan around its eyes, cut
// short by buildings) drawn as a faint red glow that fades out toward the end of its sight, with rings sweeping outward
// from it, so the player can read where it's looking without the street turning red. Added on top, no depth writes.
Shader "RepoCity/SightCone"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1.6, 0.1, 0.07, 1)
        _Strength ("Strength", Range(0, 1)) = 0.06
        _Range ("Sight range (m)", Float) = 28
        _RingSpacing ("Ring spacing (m)", Float) = 3.5
        _RingSpeed ("Ring speed (m/s)", Float) = 5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "SightCone"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Strength;
                float _Range, _RingSpacing, _RingSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 local : TEXCOORD0; float fogFactor : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.local = v.positionOS.xz; // the mesh is built around its eyes: this is the way out from them
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = length(i.local);
                half fade = saturate(1.0 - d / _Range);
                // Rings sweeping outward from its eyes: it's looking.
                float phase = frac((d - _Time.y * _RingSpeed) / _RingSpacing);
                half ring = smoothstep(0.8, 0.92, phase) * (1.0 - smoothstep(0.92, 1.0, phase));
                half alpha = _Strength * fade * (0.5 + 1.5 * ring);
                // Added light: fog fades it to nothing rather than to the fog's color.
                half3 col = MixFogColor(_Color.rgb, half3(0, 0, 0), i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
