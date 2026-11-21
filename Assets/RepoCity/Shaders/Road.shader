// Repo City roads: dark asphalt, glowing edge lines and center dashes, and data packets
// flowing along two lanes in opposite directions. UV.x runs across the road, UV.y along it (meters / 10).
Shader "RepoCity/Road"
{
    Properties
    {
        _RoadColor ("Asphalt", Color) = (0.03, 0.035, 0.045, 1)
        _LineColor ("Lines", Color) = (0.149, 0.651, 0.255, 1)
        _LineGlow ("Line glow", Float) = 1.2
        _PacketColor ("Packets", Color) = (0.224, 0.827, 0.325, 1)
        _PacketGlow ("Packet glow", Float) = 3.0
        _PacketSpeed ("Packet speed", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Road"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RoadColor;
                half4 _LineColor;
                half4 _PacketColor;
                half _LineGlow;
                half _PacketGlow;
                half _PacketSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fogFactor : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash11(float n) { return frac(sin(n * 12.9898) * 43758.5453); }

            half4 frag(Varyings i) : SV_Target
            {
                float u = i.uv.x;
                float v = i.uv.y;
                half3 col = _RoadColor.rgb;

                half edge = step(u, 0.03) + step(0.97, u);
                half dash = step(abs(u - 0.5), 0.012) * step(frac(v * 0.5), 0.5);
                col += _LineColor.rgb * (edge * 0.6 + dash * 0.8) * _LineGlow;

                // Packets: short bright segments, one cell per 50 m, about half the cells occupied.
                float t = _Time.y * _PacketSpeed * 0.1;
                float tA = v * 0.2 + t;
                float tB = v * 0.2 - t;
                half laneA = step(abs(u - 0.27), 0.05);
                half laneB = step(abs(u - 0.73), 0.05);
                half pa = laneA * step(frac(tA), 0.06) * step(0.55, Hash11(floor(tA)));
                half pb = laneB * step(frac(tB), 0.06) * step(0.55, Hash11(floor(tB) + 31.0));
                col += _PacketColor.rgb * (pa + pb) * _PacketGlow;

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
