// Repo City facade: each wall shows one quarter of a repo's last year as a 13 x 7 window grid
// (weeks across, days up). Lit windows use the contribution greens; dark ones show code rain.
// Reads the global _ActivityTex (one row per repo, one texel per day) set by CityBuilder, and the global
// _BugTex (one texel per repo, see CityBugs) for the bug and fix states:
//   bug found: one window flares red and flickers, and its floor slides half a window out of line;
//   fixed: the window turns bright green, the floor slides back, and a green pulse runs up to the roof;
//   all clear: the roof lights green.
Shader "RepoCity/Facade"
{
    Properties
    {
        _WallColor ("Wall", Color) = (0.045, 0.055, 0.07, 1)
        _GlassColor ("Dark window", Color) = (0.012, 0.018, 0.025, 1)
        _Level1 ("Level 1 (#0e4429)", Color) = (0.055, 0.267, 0.161, 1)
        _Level2 ("Level 2 (#006d32)", Color) = (0.0, 0.427, 0.196, 1)
        _Level3 ("Level 3 (#26a641)", Color) = (0.149, 0.651, 0.255, 1)
        _Level4 ("Level 4 (#39d353)", Color) = (0.224, 0.827, 0.325, 1)
        _WindowGlow ("Window glow", Float) = 2.2
        _RainColor ("Code rain", Color) = (0.2, 0.9, 0.4, 1)
        _RainStrength ("Code rain strength", Float) = 0.45
        _EdgeGlow ("District edge glow", Float) = 1.4
        _BugColor ("Bug (#f85149)", Color) = (0.973, 0.318, 0.286, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Facade"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Globals set by CityBuilder.
            TEXTURE2D(_ActivityTex);
            SAMPLER(sampler_ActivityTex);
            TEXTURE2D(_BugTex);
            SAMPLER(sampler_BugTex);
            // Set by MapFilter: one texel per repo, red 1 where the repo matches the map's search filter.
            TEXTURE2D(_RepoFilterTex);
            SAMPLER(sampler_RepoFilterTex);
            float _BuildingCount;
            float _RepoMapMode; // 1 while the map (M) is open
            float _RepoFilterOn; // 1 while the map's search filter has something in it

            CBUFFER_START(UnityPerMaterial)
                half4 _WallColor;
                half4 _GlassColor;
                half4 _Level1;
                half4 _Level2;
                half4 _Level3;
                half4 _Level4;
                half4 _RainColor;
                half4 _BugColor;
                half _WindowGlow;
                half _RainStrength;
                half _EdgeGlow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 ids : TEXCOORD1;   // x = repo index, y = face (0-3 walls, 4 roof)
                half4 color : COLOR;      // rgb = district color, a = 0 when archived
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 ids : TEXCOORD1;
                half4 color : COLOR;
                float fogFactor : TEXCOORD2;
                nointerpolation float4 bug : TEXCOORD3; // this building's _BugTex texel
                nointerpolation half keep : TEXCOORD4;  // 1 if it matches the map's filter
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
                o.bug = SAMPLE_TEXTURE2D_LOD(_BugTex, sampler_BugTex, float2((v.ids.x + 0.5) / max(_BuildingCount, 1.0), 0.5), 0);
                o.keep = _RepoFilterOn > 0.5 ? SAMPLE_TEXTURE2D_LOD(_RepoFilterTex, sampler_RepoFilterTex, float2((v.ids.x + 0.5) / max(_BuildingCount, 1.0), 0.5), 0).r : 1.0;
                return o;
            }

            float Hash11(float n) { return frac(sin(n * 12.9898) * 43758.5453); }

            // Thin columns of falling "code": a bright head, a fading tail, glyph cells that flicker.
            half CodeRain(float2 uv, float seed, float columns, float glyphRows)
            {
                float id = floor(uv.x * columns) + seed * 17.0;
                float speed = 0.05 + Hash11(id) * 0.12;
                float head = frac(Hash11(id + 1.7) - _Time.y * speed);
                float above = frac(uv.y - head);
                float tail = saturate(1.0 - above / 0.35);
                float glyph = floor(uv.y * glyphRows);
                float flicker = step(0.45, Hash11(glyph * 3.1 + id * 7.7 + floor(_Time.y * 5.0 + Hash11(id) * 4.0)));
                float x = frac(uv.x * columns);
                float inColumn = step(0.32, x) * step(x, 0.68);
                float headGlow = step(above, 0.02) * 1.5;
                return (half)((tail * tail * flicker + headGlow) * inColumn);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float repo = i.ids.x;
                float face = i.ids.y;
                half3 district = i.color.rgb;
                half archived = 1.0 - i.color.a;
                half3 col;

                // Bug state (see CityBugs): x = flagged window's day, y = 10 + state (0 normal, 1 bug found, 2 fixed),
                // z = when it changed, w = 11 when all clear. The +10 means an unset _BugTex (white or grey) reads as normal.
                float4 bug = i.bug;
                float since = _Time.y - bug.z;
                float bugRow = fmod(bug.x, 7.0);
                float st = bug.y - 10.0;
                half found = step(0.5, st) * step(st, 1.5);
                half fixd = step(1.5, st) * step(st, 2.5);
                half flagged = found + fixd;

                if (face > 3.5)
                {
                    // Roof: dark with a thin rim in the district color.
                    float2 e = min(i.uv, 1.0 - i.uv);
                    half rim = step(min(e.x, e.y), 0.04);
                    col = _WallColor.rgb * 0.7 + district * rim * 0.6 * _EdgeGlow;
                    // All clear: the roof lights green once the last fix's pulse has run up to it.
                    half clear = step(10.5, bug.w) * saturate((since - 1.1) / 0.6);
                    col = lerp(col, _Level4.rgb * (1.4 + 1.6 * rim) * _WindowGlow * 0.6, clear);
                    // On the map the roof fills with its district's color, so the districts read from straight above.
                    col = lerp(col, max(col, district * (0.26 + 0.5 * rim) * _EdgeGlow), _RepoMapMode);
                }
                else
                {
                    // The flagged window's floor slides half a window out of line, and back once it's fixed.
                    float2 uv = i.uv;
                    float rowHere = floor(uv.y * 7.0);
                    half onBugFloor = (flagged > 0.5 && abs(rowHere - bugRow) < 0.5) ? 1.0 : 0.0;
                    float slide = found * saturate(since / 0.25) * (0.5 + 0.06 * sin(_Time.y * 31.0))
                                + fixd * 0.5 * (1.0 - smoothstep(0.0, 0.6, since));
                    uv.x += onBugFloor * slide / 13.0;

                    float2 grid = float2(13.0, 7.0);
                    float2 cell = floor(uv * grid);
                    float2 local = frac(uv * grid);
                    float day = (face * 13.0 + cell.x) * 7.0 + cell.y;
                    float2 auv = float2((day + 0.5) / 364.0, (repo + 0.5) / max(_BuildingCount, 1.0));
                    float level = round(SAMPLE_TEXTURE2D(_ActivityTex, sampler_ActivityTex, auv).r * 4.0);

                    half window = step(0.14, local.x) * step(local.x, 0.86) * step(0.2, local.y) * step(local.y, 0.8);
                    half3 lit = level < 1.5 ? _Level1.rgb : (level < 2.5 ? _Level2.rgb : (level < 3.5 ? _Level3.rgb : _Level4.rgb));
                    half isLit = step(0.5, level) * (1.0 - archived);

                    half rain = CodeRain(i.uv, repo * 4.0 + face, 39.0, 70.0) * _RainStrength * (1.0 - archived * 0.8);
                    half3 glass = _GlassColor.rgb + _RainColor.rgb * rain * 0.6;
                    half3 windowColor = lerp(glass, lit * _WindowGlow, isLit);

                    // The flagged window: red and flickering while the bug is open, bright green once it's fixed.
                    if (flagged > 0.5 && abs(day - bug.x) < 0.5)
                    {
                        half flick = 0.45 + 0.55 * step(0.3, Hash11(floor(_Time.y * 13.0) + repo * 1.37));
                        // (Kept near 1x glow: brighter reds wash out to pink under tonemapping.)
                        windowColor = found > 0.5 ? _BugColor.rgb * _WindowGlow * 0.95 * flick : _Level4.rgb * _WindowGlow * 2.0;
                    }

                    half edge = step(min(i.uv.x, 1.0 - i.uv.x), 0.012);
                    half3 wall = _WallColor.rgb + _RainColor.rgb * rain * 0.25 + district * edge * 0.5 * _EdgeGlow;

                    col = lerp(wall, windowColor, window);

                    // Seams along the slid floor: red while the bug is open, green as it slides back.
                    float ly = frac(i.uv.y * 7.0);
                    half seam = onBugFloor * (step(ly, 0.03) + step(0.97, ly)) * saturate(slide * 4.0);
                    col += seam * (found > 0.5 ? _BugColor.rgb * 2.0 : _Level4.rgb * 2.0);

                    // The fix: a green pulse runs from the bug's floor up to the roof.
                    half pulseOn = fixd * (1.0 - saturate((since - 1.2) / 0.4));
                    float pulseAt = lerp((bugRow + 0.5) / 7.0, 1.05, saturate(since / 1.2));
                    col += _Level4.rgb * exp(-abs(i.uv.y - pulseAt) * 28.0) * 3.0 * pulseOn;
                }

                // The map's search filter: buildings that don't match fade to a dim outline, and the roofs of the ones
                // that do fill brighter, so a language, a city or a repo stands out from straight above.
                half filtering = _RepoFilterOn * _RepoMapMode;
                col = lerp(col, col * 0.1, filtering * (1.0 - i.keep));
                col = lerp(col, max(col, district * 0.7 * _EdgeGlow), filtering * i.keep * step(3.5, face));

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
