// Repo City, real cities: real OpenStreetMap buildings dressed in code.
// Windows are laid out in real meters (UV0: meters along the wall / 3.2, meters up / 3.4), lit in the contribution
// greens by a hash per building, with code rain falling down the dark ones. Every roofline wears a thin green trim.
// The towers of repos placed in the city (vertex alpha = 1) light more windows and glow in their district color
// at the base and the top.
// UV1 = (building seed 0..1, building height in meters; negative marks a roof).
Shader "RepoCity/RealFacade"
{
    Properties
    {
        _WallColor ("Wall", Color) = (0.045, 0.055, 0.07, 1)
        _GlassColor ("Dark window", Color) = (0.012, 0.018, 0.025, 1)
        _Level1 ("Level 1 (#0e4429)", Color) = (0.055, 0.267, 0.161, 1)
        _Level2 ("Level 2 (#006d32)", Color) = (0.0, 0.427, 0.196, 1)
        _Level3 ("Level 3 (#26a641)", Color) = (0.149, 0.651, 0.255, 1)
        _Level4 ("Level 4 (#39d353)", Color) = (0.224, 0.827, 0.325, 1)
        _WindowGlow ("Window glow", Float) = 2.0
        _RainColor ("Code rain", Color) = (0.2, 0.9, 0.4, 1)
        _RainStrength ("Code rain strength", Float) = 0.45
        _LitShare ("Share of lit windows", Range(0, 1)) = 0.24
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "RealFacade"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _WallColor;
                half4 _GlassColor;
                half4 _Level1;
                half4 _Level2;
                half4 _Level3;
                half4 _Level4;
                half4 _RainColor;
                half _WindowGlow;
                half _RainStrength;
                half _LitShare;
            CBUFFER_END

            // 1 while the map (M) is open: roofs light up so the city reads from straight above.
            float _RepoMapMode;
            // The map's search filter (MapFilter): one texel per repo, red 1 where it matches. A repo's tower carries its
            // repo index in ids.x (RealCityBuilder); other buildings carry a random seed below 1 there.
            TEXTURE2D(_RepoFilterTex);
            SAMPLER(sampler_RepoFilterTex);
            float _BuildingCount;
            float _RepoFilterOn;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 ids : TEXCOORD1;
                half4 color : COLOR;      // rgb = tint (a repo's district color), a = 1 for a repo's tower
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 ids : TEXCOORD1;
                half4 color : COLOR;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = v.uv;
                o.ids = v.ids;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float Hash11(float n) { return frac(sin(n * 12.9898) * 43758.5453); }
            float Hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            // Falling code: x in meters along the wall, y from 0 at the ground to 1 at the top.
            half Rain(float x, float y, float seed)
            {
                float id = floor(x / 0.75) + seed * 131.0;
                float speed = 0.05 + Hash11(id) * 0.12;
                float head = frac(Hash11(id + 1.7) - _Time.y * speed);
                float above = frac(y - head);
                float tail = saturate(1.0 - above / 0.35);
                float glyph = floor(y * 70.0);
                float flicker = step(0.45, Hash11(glyph * 3.1 + id * 7.7 + floor(_Time.y * 5.0 + Hash11(id) * 4.0)));
                float cx = frac(x / 0.75);
                float inColumn = step(0.32, cx) * step(cx, 0.68);
                float headGlow = step(above, 0.02) * 1.5;
                return (half)((tail * tail * flicker + headGlow) * inColumn);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float seed = i.ids.x;
                float height = i.ids.y;
                half repo = i.color.a;
                half3 tint = i.color.rgb;
                half3 col;

                if (height < 0.0)
                {
                    // Roof: dark with a faint grid; a repo's roof glows in its district color.
                    float2 g = frac(i.uv);
                    half grid = saturate(step(g.x, 0.03) + step(g.y, 0.03));
                    col = _WallColor.rgb * 0.6 + _RainColor.rgb * grid * 0.05 + tint * repo * 0.45;
                    // On the map, with the search filter on, a tower that doesn't match loses its glow and the plain
                    // buildings dim, so the matching towers stand out.
                    half filtering = _RepoFilterOn * _RepoMapMode;
                    half keep = filtering > 0.5 && repo > 0.5
                        ? SAMPLE_TEXTURE2D_LOD(_RepoFilterTex, sampler_RepoFilterTex, float2((floor(i.ids.x) + 0.5) / max(_BuildingCount, 1.0), 0.5), 0).r
                        : 1.0;
                    half3 mapRoof = (_Level2.rgb * 0.75 + tint * repo * 1.2 * keep) * lerp(1.0, 0.45, filtering * (1.0 - repo * keep));
                    col = lerp(col, mapRoof, _RepoMapMode);
                }
                else
                {
                    float2 cell = floor(i.uv);
                    float2 local = frac(i.uv);
                    float meters = i.uv.y * 3.4;
                    half window = step(0.18, local.x) * step(local.x, 0.82) * step(0.22, local.y) * step(local.y, 0.78);
                    window *= step((cell.y + 0.78) * 3.4, height - 0.7); // no window the roofline (or the top band) cuts through
                    half isLit = step(Hash21(cell + seed * 97.0), lerp(_LitShare, 0.62, repo));
                    float level = floor(Hash21(cell * 1.7 + seed * 13.0) * 4.0);
                    half3 lit = level < 0.5 ? _Level1.rgb : (level < 1.5 ? _Level2.rgb : (level < 2.5 ? _Level3.rgb : _Level4.rgb));

                    float up = saturate(i.uv.y * 3.4 / max(height, 1.0));
                    half rain = Rain(i.uv.x * 3.2, up, seed) * _RainStrength;
                    half3 glass = _GlassColor.rgb + _RainColor.rgb * rain * 0.6;
                    half3 windowColor = lerp(glass, lit * _WindowGlow * (1.0 + repo * 0.5), isLit);
                    half3 wall = _WallColor.rgb + _RainColor.rgb * rain * 0.25;
                    // Every roofline wears a thin green trim, at least a pixel and a half wide so it holds steady from
                    // far off (the real city reads as outlines from above). A repo's tower glows in its district color
                    // instead, in a band at its foot and its top.
                    float px = max(fwidth(meters), 1e-4);
                    half trim = step(height - max(0.3, px * 1.5), meters);
                    half band = saturate(step(meters, max(0.6, px * 2.0)) + step(height - max(0.6, px * 2.0), meters));
                    wall += _Level3.rgb * trim * (1.0 - repo) * 0.9;
                    wall += tint * repo * band * 2.2;
                    col = lerp(wall, windowColor, window);
                }

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
