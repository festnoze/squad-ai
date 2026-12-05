// PiggyPaint - the paint of the bonus level CASSE-TIRELIRES (rule v2.15, docs/BONUS_LEVELS_V3.md section 6), drawn by
// PiggyPaint.cs on a quad over the arena, right after the animated bonus ground (queue BonusGround.RenderQueue + 1) and
// under every actor. The bonus ground covers the biome's composite in a bonus level, so this pass paints what the composite
// would have shown over it:
// - the human's domain, from the ownership mask (_MaskTex, one texel per grid cell, bilinear, built by PiggyPaint.cs): R is
//   a narrow blur of the human's cells (sigma about 0.25 u), whose 0.5 level is a smooth edge without grid steps, a
//   smoothstep over 0.08 of it gives a one or two pixel anti-aliased line; B is a wide blur (sigma about 0.43 u) that gives
//   the volume: a soft inner shade along the edge, a thin dark rim, the lit and shaded sides of the edges;
// - the human's thread and neck, from the actor field of ActorFieldCamera (_PIO_ActorField channel R = player 0, divided by
//   _PIO_ActorScale), whose 0.5 level is the visible edge (the iso level of the FieldBlob and FieldStroke contributors);
// - the nests of the piggy banks in gold, from the mask's G (narrow) and A (wide) channels, the same edge and volume, filled
//   with a pattern of little coins;
// - a soft drop shadow on the ground toward the lower right, from the wide blurs.
// Two mask fetches (here and one step toward the light, upper left) and one actor field fetch.
// Colours are linear (set by PiggyPaint.cs); the output is alpha blended. Float math only, no loop, no derivative.
Shader "PainterIO/PiggyPaint"
{
    Properties
    {
        [NoScaleOffset] _MaskTex ("Ownership mask: R / G narrow blur of the human / the nests, B / A wide blur (PiggyPaint.cs)", 2D) = "black" {}
        _MaskRect ("World rect of the mask (x, y, 1 / width, 1 / height)", Vector) = (-22, -22, 0.0227, 0.0227)
        _HumanColor ("Paint of the human (linear)", Color) = (0.9, 0.25, 0.18, 1)
        _GoldColor ("Gold of the nests (linear)", Color) = (1.0, 0.6, 0.03, 1)
        _Clock ("Seconds since the level started (PiggyPaint.cs)", Float) = 0
        _PaintAlpha ("Opacity of the paint", Range(0, 1)) = 0.95
        _ShadowAlpha ("Strength of the drop shadow", Range(0, 1)) = 0.3
        _ThreadOn ("1 to draw the human's thread from the actor field", Float) = 1
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-89" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "PiggyPaint"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex PIO_PPVert
            #pragma fragment PIO_PPFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskRect;
                float4 _HumanColor;
                float4 _GoldColor;
                float _Clock;
                float _PaintAlpha;
                float _ShadowAlpha;
                float _ThreadOn;
                float _PIO_ShaderId;
            CBUFFER_END

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            // Globals of ActorFieldCamera (an unset global reads as 0: no thread).
            TEXTURE2D(_PIO_ActorField);
            SAMPLER(sampler_PIO_ActorField);
            float4 _PIO_ActorRect;
            float _PIO_ActorScale;

            struct PIO_PPAttributes
            {
                float4 positionOS : POSITION;
            };

            struct PIO_PPVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            PIO_PPVaryings PIO_PPVert(PIO_PPAttributes input)
            {
                PIO_PPVaryings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.world = positionWS.xy;
                return output;
            }

            float4 PIO_PPSample(float2 w)
            {
                return SAMPLE_TEXTURE2D_LOD(_MaskTex, sampler_MaskTex, (w - _MaskRect.xy) * _MaskRect.zw, 0);
            }

            // The volume of one paint: edge = its narrow blur (0.5 on the edge), body = its wide blur (about 0.5 on the edge,
            // 1 well inside), slope = body minus the body one step toward the light (positive on the lit side of an edge).
            float3 PIO_PPShade(float3 baseColor, float3 hiColor, float edge, float body, float slope)
            {
                // A soft inner shade: darker in a band along the edge, the full colour in the middle.
                float depth = smoothstep(0.5, 0.92, body);
                float3 c = baseColor * lerp(0.72, 1.0, depth);
                // A thin dark rim right inside the edge.
                float rim = 1.0 - smoothstep(0.5, 0.64, edge);
                c *= 1.0 - 0.38 * rim;
                // Lit and shaded sides of the edges (light from the upper left), and a faint sheen in the body.
                float lit = smoothstep(0.03, 0.2, slope) * (1.0 - 0.6 * rim);
                float dark = smoothstep(0.03, 0.2, -slope);
                c = lerp(c, hiColor, 0.5 * lit);
                c *= 1.0 - 0.25 * dark;
                c += hiColor * (0.07 * depth);
                return c;
            }

            float PIO_PPThread(float2 w)
            {
                if (_ThreadOn < 0.5 || _PIO_ActorRect.z <= 0.0 || _PIO_ActorRect.w <= 0.0) return 0.0;
                float2 uv = (w - _PIO_ActorRect.xy) / _PIO_ActorRect.zw;
                if (uv.x < 0.0 || uv.y < 0.0 || uv.x > 1.0 || uv.y > 1.0) return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_PIO_ActorField, sampler_PIO_ActorField, uv, 0).r / max(_PIO_ActorScale, 1e-4);
            }

            // Little coins: one per cell of a 0.42 u lattice, jittered, a lighter face with a darker rim.
            float PIO_PPCoins(float2 w)
            {
                float2 p = w * 2.4;
                float2 cell = floor(p);
                float2 f = frac(p) - 0.5;
                // Hash without sine (stable for the cell indices on every GPU).
                float3 p3 = frac(float3(cell.x, cell.y, cell.x) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                float h = frac((p3.x + p3.y) * p3.z);
                f += (float2(h, frac(h * 7.13)) - 0.5) * 0.25;
                float r = length(f);
                float face = 1.0 - smoothstep(0.30, 0.36, r);
                float rim = smoothstep(0.22, 0.30, r) * face;
                return face * (1.0 - 0.55 * rim);
            }

            float4 PIO_PPFrag(PIO_PPVaryings input) : SV_Target
            {
                float2 w = input.world;
                // Two mask reads: here, and one step toward the light (the slope of the volume and the drop shadow).
                float4 m = PIO_PPSample(w);
                float4 l = PIO_PPSample(w + float2(-0.16, 0.2));
                float thread = PIO_PPThread(w);

                float human = max(smoothstep(0.46, 0.54, m.r), smoothstep(0.42, 0.58, thread));
                float gold = smoothstep(0.46, 0.54, m.g) * (1.0 - human);
                float paint = saturate(human + gold);

                float3 humanColor = PIO_PPShade(_HumanColor.rgb, float3(1.0, 1.0, 1.0), max(m.r, thread),
                                                max(m.b, saturate(thread)), m.b - l.b);

                float shimmer = 0.5 + 0.5 * sin((w.x + w.y) * 1.7 - _Clock * 2.6);
                float coins = PIO_PPCoins(w);
                float3 goldBase = _GoldColor.rgb * (0.66 + 0.34 * coins) * (0.92 + 0.22 * shimmer * shimmer);
                float3 goldColor = PIO_PPShade(goldBase, float3(1.0, 0.95, 0.75), m.g, m.a, m.a - l.a);

                float3 color = (humanColor * human + goldColor * gold) / max(human + gold, 1e-4);

                // Soft drop shadow on the ground toward the lower right: the wide blur one step toward the light.
                float shadow = smoothstep(0.2, 0.75, max(l.b, l.a)) * (1.0 - paint) * _ShadowAlpha;

                float alpha = paint * _PaintAlpha + shadow;
                float3 rgb = color * (paint * _PaintAlpha) / max(alpha, 1e-4);
                return float4(rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
