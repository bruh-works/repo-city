// Repo City: the end credits' city (CreditsRoll, Nov 26). The credits' own camera draws Repo City at half size into a
// texture with mip levels; this draws it across the screen out of focus: nine taps in a soft tent on one of its smaller
// levels (a few samples, whatever the screen's size). Darker down the middle, where the names roll, so they read light
// on dark while the city still shows as lights and silhouettes. On a RawImage in the credits' canvas; the canvas's
// fade comes in through the vertex color's alpha.
Shader "Hidden/RepoCity/CreditsBackdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("City", 2D) = "black" {}
        _Lod ("Blur (mip level)", Float) = 3.7
        _Dim ("Light overall", Float) = 0.92
        _Band ("Light behind the text", Float) = 0.42
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Lod, _Dim, _Band;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // A tent of nine taps a texel of that level apart (1 2 1 / 2 4 2 / 1 2 1): no blocks from the small level.
                float2 step = _MainTex_TexelSize.xy * exp2(_Lod);
                float3 c = 0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float w = (2 - abs(x)) * (2 - abs(y));
                        c += w * tex2Dlod(_MainTex, float4(i.uv + float2(x, y) * step, 0, _Lod)).rgb;
                    }
                }
                c /= 16.0;
                // Darker down the middle third, easing out toward the sides.
                float band = 1.0 - smoothstep(0.16, 0.4, abs(i.uv.x - 0.5));
                c *= _Dim * lerp(1.0, _Band, band);
                return fixed4(c * i.color.rgb, i.color.a);
            }
            ENDCG
        }
    }
}
