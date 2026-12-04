// BonusGround - the animated ground of the bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md 9). Drawn by BonusGround.cs on a
// quad that follows the main camera and covers its whole view, right after the domain composite (queue DomainArea.RenderQueue
// + 10, opaque, ZTest Always) and under every actor, so the domain fill, the arena frame and any country outline are never
// seen during a bonus level. Everything is in WORLD space: the pattern stays put on the field and scrolls under the pawn as
// the camera follows it, which reads as travelling over an endless field.
// Layers (world units u, sRGB-like values, converted to linear at the end):
// - candy bands across the diagonal, _BandWidth wide, warped into big rounded waves by a slow plasma and drifting slowly
//   along their normal; each band steps the hue by _HueStep and the whole wheel turns once every _HueCycleSeconds; a lighter
//   ribbon runs inside each band; neighbouring bands blend over _BandSoftness of a band;
// - big soft bubbles on a jittered lattice of _BubbleCell: a disc tinted toward another hue, with a lighter rim, breathing
//   very slowly;
// - sparse four-point sparkles (one every other _SparkleCell cell) that blink softly, each once every 3 to 5 s.
// Comfort: pastel saturation (_Saturation), high value (_Value), every channel capped at _MaxValue; the gold coins and the pawns
// stand out (the coins also carry a dark halo); the gold hues are left out of the wheel (_GoldSkip). Nothing moves faster
// than about 0.3 Hz and there is no full-screen brightness change: the mean value stays the same while the hues turn.
// _Clock is the only per-frame input (seconds since the level started, unscaled, set by BonusGround.cs).
// Portability: float math only, no loop, no derivative, one optional texture (the wall map of rule v2.11, LOD 0 fetch); the hashes avoid sin of large arguments (GLES3, Vulkan
// and D3D11). Cost per pixel: about 18 transcendental operations, no fetch; the composite is not drawn meanwhile.
Shader "PainterIO/BonusGround"
{
    Properties
    {
        _Clock ("Seconds since the level started (BonusGround.cs)", Float) = 0
        _Saturation ("Saturation of the bands", Range(0, 1)) = 0.58
        _Value ("Value of the bands (sRGB)", Range(0, 1)) = 0.93
        _MaxValue ("Brightest channel allowed (sRGB)", Range(0, 1)) = 0.97
        _BandWidth ("Width of a candy band (u)", Float) = 7
        _BandSpeed ("Drift of the bands along their normal (u per s)", Float) = 0.25
        _BandSoftness ("Share of a band blending into the next", Range(0.02, 0.6)) = 0.28
        _BandWarp ("Plasma warp of the bands (in bands)", Float) = 0.45
        _HueStep ("Hue step from a band to the next (turns)", Float) = 0.15
        _HueCycleSeconds ("Seconds for the hues to turn once around the wheel", Float) = 90
        _PlasmaScale ("Plasma wavelength (u)", Float) = 18
        _PlasmaHue ("Hue swing of the plasma (turns)", Float) = 0.06
        _StripeAmount ("Lighter ribbon inside each band", Range(0, 0.3)) = 0.09
        _BubbleCell ("Lattice of the bubbles (u)", Float) = 11
        _BubbleAmount ("Tint of the bubble discs", Range(0, 1)) = 0.42
        _RingAmount ("Lighter rim of the bubbles", Range(0, 0.3)) = 0.1
        _SparkleCell ("Lattice of the sparkles (u)", Float) = 3.4
        _SparkleAmount ("Sparkle strength", Range(0, 1)) = 0.32
        _GoldSkip ("Share of the hue wheel left out around gold (turns)", Range(0, 0.4)) = 0.22
        _GoldDim ("Darkening next to the gold gap", Range(0, 0.5)) = 0.06
        [NoScaleOffset] _WallTex ("Wall map: signed distance to the arena outline (BonusGround.cs)", 2D) = "black" {}
        _WallRect ("World rect of the wall map (x, y, 1 / width, 1 / height)", Vector) = (0, 0, 1, 1)
        _WallRange ("Distance (u) the wall map spans on each side of the outline", Float) = 2
        _WallOn ("1 while the level has walls", Float) = 0
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-90" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Pass
        {
            Name "BonusGround"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend Off
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex PIO_BGVert
            #pragma fragment PIO_BGFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Clock;
                float _Saturation;
                float _Value;
                float _MaxValue;
                float _BandWidth;
                float _BandSpeed;
                float _BandSoftness;
                float _BandWarp;
                float _HueStep;
                float _HueCycleSeconds;
                float _PlasmaScale;
                float _PlasmaHue;
                float _StripeAmount;
                float _BubbleCell;
                float _BubbleAmount;
                float _RingAmount;
                float _SparkleCell;
                float _SparkleAmount;
                float _GoldSkip;
                float _GoldDim;
                float4 _WallRect;
                float _WallRange;
                float _WallOn;
                float _PIO_ShaderId;
            CBUFFER_END

            TEXTURE2D(_WallTex);
            SAMPLER(sampler_WallTex);

            #define PIO_BG_TAU 6.2831853
            #define PIO_BG_GOLD_HUE 0.12

            struct PIO_BGAttributes
            {
                float4 positionOS : POSITION;
            };

            struct PIO_BGVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            PIO_BGVaryings PIO_BGVert(PIO_BGAttributes input)
            {
                PIO_BGVaryings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.world = positionWS.xy;
                return output;
            }

            // Hash without sine (stable for the cell indices of a large field).
            float PIO_BGHash12(float2 p)
            {
                float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float2 PIO_BGHash22(float2 p)
            {
                float3 p3 = frac(float3(p.x, p.y, p.x) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            // A hue (turns) as a bright candy colour: the HSV wheel (red at 0, green at 1/3, blue at 2/3) at a pastel
            // saturation and a high value. The wheel leaves out a gap of _GoldSkip turns centred on gold (orange to yellow),
            // so no band ever has the colour of the coins: the hues run from lime through green, cyan, blue, violet and pink to
            // red, then jump back to lime. The two ends of the gap are slightly darkened (_GoldDim) to soften that jump.
            float3 PIO_BGHue(float h)
            {
                float u = frac(h);
                float hue = PIO_BG_GOLD_HUE + 0.5 * _GoldSkip + u * (1.0 - _GoldSkip);
                float3 wheel = saturate(abs(frac(hue + float3(0.0, 0.66666667, 0.33333333)) * 6.0 - 3.0) - 1.0);
                float edge = 1.0 - saturate(min(u, 1.0 - u) * 12.0);
                float value = _Value * (1.0 - _GoldDim * edge);
                return lerp(float3(1.0, 1.0, 1.0), wheel, _Saturation) * value;
            }

            float4 PIO_BGFrag(PIO_BGVaryings input) : SV_Target
            {
                float2 w = input.world;
                float t = _Clock;

                // Slow plasma in [-1, 1]: four travelling sines around _PlasmaScale (each under 0.02 Hz: a lazy lava-lamp sway).
                float k = PIO_BG_TAU / max(_PlasmaScale, 1.0);
                float plasma = 0.25 * (sin(w.x * k + t * 0.11)
                                     + sin(w.y * (k * 0.83) - t * 0.09)
                                     + sin((w.x + w.y) * (k * 0.57) + t * 0.06)
                                     + sin((w.x - w.y) * (k * 0.43) - t * 0.08));

                // Candy bands across the diagonal, warped by the plasma into big rounded waves, drifting slowly.
                float d = (dot(w, float2(0.70710678, 0.70710678)) - t * _BandSpeed) / max(_BandWidth, 0.5) + plasma * _BandWarp;
                float band = floor(d);
                float f = d - band;
                float hue = t / max(_HueCycleSeconds, 1.0) + plasma * _PlasmaHue + band * _HueStep;
                float blend = smoothstep(1.0 - _BandSoftness, 1.0, f);
                float3 color = lerp(PIO_BGHue(hue), PIO_BGHue(hue + _HueStep), blend);
                // The hue the bubbles start from follows the same blend, so a band edge never cuts through a bubble.
                float hueHere = hue + _HueStep * blend;
                // A lighter ribbon inside each band.
                float ribbon = smoothstep(0.10, 0.18, f) * (1.0 - smoothstep(0.38, 0.46, f));
                color += ribbon * _StripeAmount;

                // Big soft bubbles: one per lattice cell, jittered, tinted toward another hue, with a lighter rim. The
                // jitter (0.18 cell) plus the largest radius (0.27 cell) stays inside the cell, so one cell is enough.
                float cellSize = max(_BubbleCell, 2.0);
                float2 cell = floor(w / cellSize);
                float2 rnd = PIO_BGHash22(cell);
                float2 centre = (cell + 0.5 + (rnd - 0.5) * 0.36) * cellSize;
                float radius = cellSize * (0.17 + 0.09 * rnd.y) * (1.0 + 0.05 * sin(t * 0.55 + rnd.x * PIO_BG_TAU));
                float r = length(w - centre);
                float disc = 1.0 - smoothstep(radius - 0.35, radius, r);
                float rim = 1.0 - smoothstep(0.10, 0.30, abs(r - radius + 0.20));
                // A lighter pastel of a neighbouring hue: a far hue mixed in at this strength turns grey.
                float3 bubble = lerp(PIO_BGHue(hueHere + 0.10 + 0.12 * rnd.x), float3(1.0, 1.0, 1.0), 0.35);
                color = lerp(color, bubble, disc * _BubbleAmount);
                color += rim * _RingAmount;

                color = clamp(color, 0.0, _MaxValue);

                // Sparse sparkles: half the cells hold one, which blinks softly once every 3 to 5 s.
                float sparkleCell = max(_SparkleCell, 1.0);
                float2 sc = floor(w / sparkleCell);
                float2 sr = PIO_BGHash22(sc + 17.0);
                float sz = PIO_BGHash12(sc - 31.0);
                float2 sp = (sc + 0.2 + 0.6 * sr) * sparkleCell;
                float size = 0.14 + 0.16 * sz;
                float2 a = abs(w - sp) / size;
                float arms = saturate(1.0 - a.x - 8.0 * a.y) + saturate(1.0 - a.y - 8.0 * a.x);
                float core = saturate(1.0 - 2.5 * length(a));
                float blink = max(sin(PIO_BG_TAU * (t * (0.20 + 0.10 * sz) + sr.x)), 0.0);
                blink = blink * blink * blink * step(0.45, sz);
                color = lerp(color, float3(0.95, 0.95, 0.92), saturate(arms + core) * blink * _SparkleAmount);

                // Rule v2.11: the walls of a maze or of the runner track, from the wall map (0.5 on the outline, more inside
                // the walls). The floor darkens a little along a wall (a soft contact shadow), the walls are a deep violet
                // with a slow sheen, and a light line runs along their edge. No derivative is needed: one LOD 0 fetch.
                if (_WallOn > 0.5)
                {
                    float2 wallUv = (w - _WallRect.xy) * _WallRect.zw;
                    float wd = (SAMPLE_TEXTURE2D_LOD(_WallTex, sampler_WallTex, wallUv, 0).r - 0.5) * 2.0 * _WallRange;
                    float shadow = smoothstep(-1.1, 0.0, wd);
                    color *= 1.0 - 0.28 * shadow * shadow;
                    float sheen = 0.5 + 0.5 * sin((w.x - w.y) * 0.9 + t * 0.6);
                    float3 wall = lerp(float3(0.15, 0.10, 0.29), float3(0.23, 0.16, 0.41), 0.5 * sheen + 0.5 * saturate(wd * 0.6));
                    float edge = 1.0 - smoothstep(0.05, 0.13, abs(wd - 0.13));
                    wall = lerp(wall, float3(0.93, 0.95, 1.0), edge * 0.85);
                    color = lerp(color, wall, smoothstep(-0.04, 0.04, wd));
                }

                // sRGB to linear (the project renders in linear space).
                color = color * (color * (color * 0.305306011 + 0.682171111) + 0.012522878);
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
