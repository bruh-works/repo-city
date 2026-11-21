// Repo City ground: near-black with a faint world-space grid, and rings in the central plaza.
Shader "RepoCity/Ground"
{
    Properties
    {
        _GroundColor ("Ground", Color) = (0.016, 0.02, 0.027, 1)
        _GridColor ("Grid", Color) = (0.055, 0.267, 0.161, 1)
        _GridSize ("Grid size (m)", Float) = 8
        _GridStrength ("Grid strength", Float) = 0.35
        _PlazaRadius ("Plaza radius (m)", Float) = 70
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Ground"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GroundColor;
                half4 _GridColor;
                float _GridSize;
                half _GridStrength;
                float _PlazaRadius;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float fogFactor : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz;
                float2 g = abs(frac(xz / _GridSize) - 0.5);
                // Fade the lines out where a grid cell shrinks to a few pixels (far off, or on the map from high up),
                // so they don't shimmer into moire.
                float2 w = fwidth(xz);
                float px = max(max(w.x, w.y), 1e-4);
                half gridLine = step(0.47, max(g.x, g.y)) * saturate(_GridSize / px / 3.0 - 1.0);

                float r = length(xz);
                half inPlaza = step(r, _PlazaRadius);
                half plazaRing = inPlaza * step(0.9, frac(r / 6.0)) * saturate(6.0 / px / 3.0 - 1.0);

                half3 col = _GroundColor.rgb + _GridColor.rgb * (gridLine * _GridStrength * (1.0 - inPlaza) + plazaRing * 0.8);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
