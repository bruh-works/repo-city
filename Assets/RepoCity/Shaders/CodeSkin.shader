// Repo City code skin: renders a character as a body made of glowing hex digits.
// Digits are laid out in the mesh's rest pose (positions and normals stored in UV2 and UV3 by CodeCharacter),
// so every digit is the same real-world size and stays glued to the skin as the body moves.
// Digits flicker to new values, pulses of light run up the body, and the silhouette glows. Additive.
Shader "RepoCity/CodeSkin"
{
    Properties
    {
        _GlyphTex ("Glyph atlas (4 x 4)", 2D) = "black" {}
        [HDR] _Color ("Code color", Color) = (0.25, 1.6, 0.6, 1)
        _CellSize ("Digit size in meters (w, h)", Vector) = (0.02, 0.028, 0, 0)
        _Density ("Share of cells with a digit", Range(0, 1)) = 0.85
        _FlickerRate ("Digit change rate", Float) = 6
        _Fill ("Body fill", Float) = 0.015
        _RimPower ("Rim power", Float) = 2.5
        _RimStrength ("Rim strength", Float) = 0.6
        _PulseSpeed ("Pulse speed", Float) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "CodeSkin"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_GlyphTex);
            SAMPLER(sampler_GlyphTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _GlyphTex_ST;
                half4 _Color;
                float4 _CellSize;
                half _Density;
                float _FlickerRate;
                half _Fill;
                half _RimPower;
                half _RimStrength;
                float _PulseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 restPos : TEXCOORD2;
                float3 restNormal : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 restPos : TEXCOORD0;
                float3 restNormal : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 viewWS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.restPos = v.restPos;
                o.restNormal = v.restNormal;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(p.positionWS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            half4 frag(Varyings i) : SV_Target
            {
                // Pick the rest-pose plane the surface faces most; the mesh's up axis runs along each plane's v.
                float3 n = abs(normalize(i.restNormal));
                float2 plane; float planeId;
                if (n.x >= n.y && n.x >= n.z) { plane = i.restPos.yz; planeId = 0; }
                else if (n.y >= n.z)          { plane = i.restPos.xz; planeId = 1; }
                else                           { plane = i.restPos.xy; planeId = 2; }

                float2 g = plane / _CellSize.xy;
                float2 cell = floor(g) + planeId * 101.0;
                float2 local = frac(g);

                float seed = Hash21(cell);
                float tick = floor(_Time.y * _FlickerRate * (0.4 + seed));
                float glyphIndex = floor(Hash21(cell + tick * 0.37) * 16.0);
                float2 atlas = float2(fmod(glyphIndex, 4.0), floor(glyphIndex / 4.0));
                half glyph = SAMPLE_TEXTURE2D(_GlyphTex, sampler_GlyphTex, (atlas + local) / 4.0).a;

                half present = step(1.0 - _Density, Hash21(cell + 11.0));
                half bright = 0.35 + 0.65 * Hash21(cell + 23.0);
                half pulse = smoothstep(0.9, 1.0, frac(g.y * 0.02 - _Time.y * _PulseSpeed + seed * 0.1));

                float3 nw = normalize(i.normalWS);
                float3 vdir = normalize(i.viewWS);
                half rim = pow(1.0 - saturate(dot(nw, vdir)), _RimPower) * _RimStrength;

                half3 col = _Color.rgb * (glyph * present * (bright + pulse * 1.5) + rim + _Fill);
                col = MixFogColor(col, half3(0, 0, 0), i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
