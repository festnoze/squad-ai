// Biome character portrait (PearlView): the sprite drawn as is, or recolored toward the player's color by a hue rotation
// that keeps the image's shading (preview validated on 2026-12-01; rules in CharacterRecolor.cs).
// Per renderer (MaterialPropertyBlock, set by PearlView from CharacterRecolor.ParamsFor):
//   _Recolor   0 = the original image, 1 = recolored
//   _Hues      x = source hue (the image's dominant hue), y = target hue (the player's color), z = half width of the
//              recolored hue window (only the character's own hues move: the electric halo stays blue), w = hue direction
//              (+1 = plain rotation, -1 = mirror: the hot side of the image goes to the brighter side of the target hue)
//   _Shade     x = hue spread (0.5 for a yellow target, so the hot side never turns green), y = share of the lost brightness
//              given back (0.3 for a red target, else it turns pink), z = 1 to darken toward the original brightness (0 for
//              a yellow target: a darkened yellow reads olive)
// The math runs in sRGB (as the preview), on top of the sprite's vertex color; whites and greys (highlights) never move.
Shader "PainterIO/CharacterRecolor"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Recolor ("Recolor", Float) = 0
        _Hues ("Source, target, window, direction", Vector) = (0.083, 0.5, 0.17, 1)
        _Shade ("Spread, lift, darken", Vector) = (1, 1, 1, 0)
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "CanUseSpriteAtlas" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float _Recolor;
            float4 _Hues;
            float4 _Shade;
            float _PIO_ShaderId;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            static const float3 Luma = float3(0.2126, 0.7152, 0.0722);

            float3 ToHsv(float3 c)
            {
                float4 k = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
                float4 p = c.g < c.b ? float4(c.bg, k.wz) : float4(c.gb, k.xy);
                float4 q = c.r < p.x ? float4(p.xyw, c.r) : float4(c.r, p.yzx);
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-6;
                return float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
            }

            float3 ToRgb(float3 c)
            {
                float3 p = abs(frac(c.xxx + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
                return c.z * lerp(float3(1.0, 1.0, 1.0), saturate(p - 1.0), c.y);
            }

            float3 Recolor(float3 rgb)
            {
                float3 hsv = ToHsv(rgb);
                float offset = frac(hsv.x - _Hues.x + 0.5) - 0.5;            // signed distance to the source hue
                float3 shifted = ToRgb(float3(frac(_Hues.y + _Hues.w * offset * _Shade.x), hsv.y, hsv.z));
                float y0 = dot(rgb, Luma), y1 = dot(shifted, Luma);
                if (y1 < y0)
                {
                    float lift = saturate((y0 - y1) / max(1.0 - y1, 1.0e-4)) * _Shade.y;
                    shifted += (1.0 - shifted) * lift;
                }
                else
                {
                    shifted *= lerp(1.0, saturate(y0 / max(y1, 1.0e-4)), _Shade.z);
                }
                float wSat = saturate((hsv.y - 0.12) / 0.2);
                float wHue = saturate((_Hues.z - abs(offset)) / (12.0 / 360.0));
                return lerp(rgb, saturate(shifted), wSat * wHue);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float3 rgb = texel.rgb;
                UNITY_BRANCH
                if (_Recolor > 0.5)
                {
                #if UNITY_COLORSPACE_GAMMA
                    rgb = Recolor(rgb);
                #else
                    rgb = SRGBToLinear(Recolor(LinearToSRGB(rgb)));
                #endif
                }
                return half4(rgb, texel.a) * input.color;
            }
            ENDHLSL
        }
    }
}
