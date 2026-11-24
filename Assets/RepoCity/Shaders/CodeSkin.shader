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
        _Integrity ("Integrity (1 whole, 0 decompiled)", Range(0, 1)) = 1
        [HDR] _DamageColor ("Damage edge color", Color) = (3.2, 0.35, 0.25, 1)
        _UpAxis ("Rest-pose up axis (mesh space)", Vector) = (0, 0, -1, 0)
        _FarAverage ("Far off, blend glyphs to their average (0 off)", Range(0, 1)) = 0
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
                half _Integrity;
                half4 _DamageColor;
                float4 _UpAxis;
                half _FarAverage;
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

            // Value noise in 3D (a cheap stand-in for Shader Graph's Simple Noise).
            float Hash31(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
            float ValueNoise(float3 p)
            {
                float3 c = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash31(c), n100 = Hash31(c + float3(1, 0, 0)), n010 = Hash31(c + float3(0, 1, 0)), n110 = Hash31(c + float3(1, 1, 0));
                float n001 = Hash31(c + float3(0, 0, 1)), n101 = Hash31(c + float3(1, 0, 1)), n011 = Hash31(c + float3(0, 1, 1)), n111 = Hash31(c + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y), lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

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
                // Far off (a glyph under a few pixels), its average lit share instead of a flickering pixel or two.
                float cellsPerPixel = max(fwidth(g.x), fwidth(g.y));
                glyph = lerp(glyph, 0.32, saturate((cellsPerPixel - 0.12) / 0.2) * _FarAverage);

                half present = step(1.0 - _Density, Hash21(cell + 11.0));
                half bright = 0.35 + 0.65 * Hash21(cell + 23.0);
                half pulse = smoothstep(0.9, 1.0, frac(g.y * 0.02 - _Time.y * _PulseSpeed + seed * 0.1));

                float3 nw = normalize(i.normalWS);
                float3 vdir = normalize(i.viewWS);
                half rim = pow(1.0 - saturate(dot(nw, vdir)), _RimPower) * _RimStrength;

                // Integrity: decompiling from the feet up, after daniel-ilett/dissolve-urp (MIT): the body is cut away
                // below a noisy height that rises as Integrity falls, with a glowing edge at the cut. The code also
                // reddens and flickers as Integrity runs low. Height is measured along the rest pose's up axis (the
                // Mesh2Motion body is Z-up in mesh space, feet at 0 and head at -1.83), so the cut ignores animation.
                half damage = 1.0 - _Integrity;
                float cut = lerp(-0.2, 1.05, damage * damage);
                float height = dot(i.restPos, _UpAxis.xyz) + (ValueNoise(i.restPos * 14.0) - 0.5) * 0.22;
                clip(height - cut);
                half edge = damage > 0.001 ? 1.0 - step(cut + 0.05, height) : 0.0;
                half3 tint = lerp(_DamageColor.rgb * 0.45, _Color.rgb, smoothstep(0.15, 0.7, _Integrity));
                half flicker = 1.0 - damage * 0.6 * step(0.72, Hash21(float2(floor(_Time.y * 14.0), 3.0)));

                half3 col = tint * (glyph * present * (bright + pulse * 1.5) + rim + _Fill) * flicker + _DamageColor.rgb * edge;
                col = MixFogColor(col, half3(0, 0, 0), i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
