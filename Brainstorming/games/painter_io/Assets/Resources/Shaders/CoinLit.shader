// CoinLit - the 3D coin ("piece", the coin currency of rule v2.7, docs/BONUS_LEVEL_PLAN.md 9), drawn on CoinMesh by CoinView
// (world, queue 3002) and by CoinIcon (the UI spin atlas, baked once on layer 29). An ALL-GOLD coin, deliberately unlike the
// skill credit icon (orange field, cyan ring): a satin gold field, an embossed five-point star of polished gold, a beaded
// ring, a raised milled lip and a rounded rim, with a bright highlight sweeping across the face. No texture: the relief comes
// from a height function of the cap, whose finite differences tilt the normal (the emboss is shading only, the mesh stays
// convex). Gold is a metal: a little diffuse, a fake environment seen through the reflection vector (warm top, dark bottom),
// a tight Blinn-Phong highlight; the satin field reflects less and diffuses more, so the polished star reads on it at any
// size; a warm Fresnel rim lights the edges. The key light is the composite's (PIO_LIGHT_DIR of LiquidCommon.hlsl, table
// space, z flipped to Unity world space).
// - _Alpha fades the coin (per renderer through a MaterialPropertyBlock, only while a picked coin pops); the outermost rim
//   fades with N.V so the silhouette is a little softer without MSAA.
// - The sweeping highlight runs once every _SheenPeriod seconds (about 0.36 Hz); each coin has its own phase, taken from the
//   world z of its centre (CoinView puts the coins at z = their phase in [0, 1); the cameras are orthographic and every
//   actor draws with ZTest Always, so z changes nothing else). The UI bake sits at z = 0.
// - Halo (CoinMesh.GetField): vertices with TEXCOORD0.y = 1 are placed flat on the table around the coin's centre (world
//   position and uniform scale of the object, never its rotation) and shaded as a soft dark disc of _HaloOpacity, so the
//   gold reads on any ground. They come first in the index buffer: the coin of the same draw covers them.
// Render state of the actor draws: ZWrite Off, ZTest Always, Cull Back (the coin is convex), alpha blended.
// Portability: float math only, no derivatives, no texture, no loops; pow and atan2 get strictly positive or well-defined
// arguments (GLES3, Vulkan and D3D11).
Shader "PainterIO/CoinLit"
{
    Properties
    {
        _Alpha ("Opacity", Range(0, 1)) = 1
        _Gold ("Polished gold albedo (linear)", Color) = (1, 0.74, 0.27, 1)
        _GoldDeep ("Satin gold of the field (linear)", Color) = (0.95, 0.6, 0.14, 1)
        _HaloOpacity ("Opacity of the dark halo of a field coin", Range(0, 1)) = 0.55
        _Sheen ("Strength of the sweeping highlight", Range(0, 2)) = 0.6
        _SheenPeriod ("Seconds between two sweeps", Float) = 2.8
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+2" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "CoinLit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Back

            HLSLPROGRAM
            #pragma vertex PIO_CoinVert
            #pragma fragment PIO_CoinFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Resources/Shaders/LiquidCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Alpha;
                float4 _Gold;
                float4 _GoldDeep;
                float _HaloOpacity;
                float _Sheen;
                float _SheenPeriod;
                float _PIO_ShaderId;
            CBUFFER_END

            // Radii of the motif in object units (coin radius 1). PIO_COIN_FACE_R = CoinMesh.FaceRadius.
            #define PIO_COIN_FACE_R 0.93
            #define PIO_COIN_LIP_IN 0.775
            #define PIO_COIN_RING_R 0.72
            #define PIO_COIN_RING_W 0.028
            #define PIO_COIN_FIELD_R 0.695
            #define PIO_COIN_STAR_R 0.55
            #define PIO_COIN_STAR_INNER 0.46
            #define PIO_COIN_STAR_BEVEL 0.11
            #define PIO_COIN_NOTCHES 24.0
            #define PIO_COIN_EPS 0.006
            #define PIO_COIN_INV_TAU 0.15915494
            // Halo of a field coin (CoinMesh.HaloRadius, CoinMesh.HaloOffset).
            #define PIO_COIN_HALO_R 1.42
            #define PIO_COIN_HALO_OFFSET float2(0.07, -0.1)

            struct PIO_CoinAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct PIO_CoinVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float4 info : TEXCOORD3;   // x = 1 on the caps, y = 1 on the halo, z = phase of the sweeping highlight
            };

            PIO_CoinVaryings PIO_CoinVert(PIO_CoinAttributes input)
            {
                PIO_CoinVaryings output;
                float halo = step(0.5, input.uv.y);
                float3 centreWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float4x4 m = GetObjectToWorldMatrix();
                // Uniform scale: the length of the object's x axis in world space.
                float scale = length(float3(m[0].x, m[1].x, m[2].x));
                float3 haloWS = centreWS + float3(input.positionOS.xy * scale, 0.0);
                float3 coinWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionWS = lerp(coinWS, haloWS, halo);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.positionWS = positionWS;
                output.info = float4(input.uv.x, halo, frac(centreWS.z), 0.0);
                return output;
            }

            // Signed distance to a five-point star with a point up (negative inside), outer radius PIO_COIN_STAR_R, inner
            // radius PIO_COIN_STAR_INNER of it (Inigo Quilez's sdStar5: two folds, no loop).
            float PIO_CoinStarDistance(float2 p)
            {
                const float2 k1 = float2(0.809016994375, -0.587785252292);
                const float2 k2 = float2(-0.809016994375, -0.587785252292);
                p.x = abs(p.x);
                p -= 2.0 * max(dot(k1, p), 0.0) * k1;
                p -= 2.0 * max(dot(k2, p), 0.0) * k2;
                p.x = abs(p.x);
                p.y -= PIO_COIN_STAR_R;
                float2 ba = PIO_COIN_STAR_INNER * float2(-k1.y, k1.x) - float2(0.0, 1.0);
                float h = clamp(dot(p, ba) / dot(ba, ba), 0.0, PIO_COIN_STAR_R);
                return length(p - ba * h) * sign(p.y * ba.x - p.x * ba.y);
            }

            // Height of the cap relief (object units, toward the viewer of that cap).
            float PIO_CoinHeight(float2 p)
            {
                float r = length(p);
                // Field: a gentle dome inside the ring.
                float q = saturate(r * (1.0 / PIO_COIN_FIELD_R));
                float h = 0.03 * (1.0 - q * q);
                // Star: a bevel up to a flat top.
                h += 0.10 * saturate(-PIO_CoinStarDistance(p) * (1.0 / PIO_COIN_STAR_BEVEL));
                // Beaded ring.
                float t = saturate(abs(r - PIO_COIN_RING_R) * (1.0 / PIO_COIN_RING_W));
                float bead = 1.0 - t * t;
                h += 0.03 * bead * bead;
                // Raised lip from the ring outward, bevelled down toward the rounded rim, milled in segments. The angle is
                // taken on the mirrored half plane (x >= 1e-4), so atan2 never sees (0, 0); the notches are symmetric about
                // the y axis, so the pattern is unchanged.
                float lip = smoothstep(PIO_COIN_LIP_IN - 0.02, PIO_COIN_LIP_IN + 0.035, r);
                lip *= 1.0 - 0.45 * smoothstep(PIO_COIN_FACE_R - 0.06, PIO_COIN_FACE_R, r);
                float angle = atan2(p.y, abs(p.x) + 0.0001);
                float seg = frac(angle * (PIO_COIN_NOTCHES * PIO_COIN_INV_TAU) + 8.0);
                float notch = 1.0 - smoothstep(0.0, 0.08, min(seg, 1.0 - seg));
                h += lip * (0.08 - 0.02 * notch);
                return h;
            }

            // The cap normal tilted by the relief: n = normalize(nCap - (dh/dx, dh/dy, 0)) on both caps (nCap = -Z or +Z).
            float3 PIO_CoinFaceNormal(float2 p, float3 nCap)
            {
                float hx = PIO_CoinHeight(p + float2(PIO_COIN_EPS, 0.0)) - PIO_CoinHeight(p - float2(PIO_COIN_EPS, 0.0));
                float hy = PIO_CoinHeight(p + float2(0.0, PIO_COIN_EPS)) - PIO_CoinHeight(p - float2(0.0, PIO_COIN_EPS));
                float2 g = float2(hx, hy) * (0.5 / PIO_COIN_EPS);
                return normalize(nCap - float3(g.x, g.y, 0.0));
            }

            // Fake environment seen through the reflection vector: dark below, warm in the middle, pale gold above, brighter
            // toward the key light, with a broad hot spot around it.
            float3 PIO_CoinEnv(float3 R, float3 L)
            {
                float3 low = float3(0.09, 0.045, 0.02);
                float3 mid = float3(0.55, 0.36, 0.15);
                float3 high = float3(1.0, 0.92, 0.72);
                float3 c = lerp(low, mid, smoothstep(-0.9, 0.0, R.y));
                c = lerp(c, high, smoothstep(0.1, 0.9, R.y));
                float rl = dot(R, L);
                c *= 0.75 + 0.45 * saturate(rl * 0.5 + 0.5);
                c += pow(max(rl, 0.0001), 24.0) * float3(1.0, 0.94, 0.8) * 1.2;
                return c;
            }

            float4 PIO_CoinFrag(PIO_CoinVaryings input) : SV_Target
            {
                float alpha = saturate(_Alpha);
                UNITY_BRANCH
                if (input.info.y > 0.5)
                {
                    // The halo of a field coin: a soft dark disc on the table, darkest under the coin.
                    float d = length(input.positionOS.xy - PIO_COIN_HALO_OFFSET) * (1.0 / PIO_COIN_HALO_R);
                    float a = 1.0 - smoothstep(0.5, 1.0, d);
                    return float4(0.02, 0.014, 0.03, a * saturate(_HaloOpacity) * alpha);
                }

                float face = step(0.5, input.info.x);
                float3 nGeoOS = normalize(input.normalOS);
                float2 p = input.positionOS.xy;
                float r = length(p);

                // Cap fragments carry nGeoOS = (0, 0, -1) or (0, 0, 1); rim fragments keep the geometric normal. nCap keeps a
                // unit z, so the tilted normal is never a zero vector (no NaN can leak through the lerp on the rim).
                float3 nCap = float3(0.0, 0.0, nGeoOS.z >= 0.0 ? 1.0 : -1.0);
                float3 nOS = lerp(nGeoOS, PIO_CoinFaceNormal(p, nCap), face);
                float3 N = normalize(TransformObjectToWorldNormal(nOS));
                float3 nGeo = normalize(TransformObjectToWorldNormal(nGeoOS));
                float3 V = normalize(GetWorldSpaceNormalizeViewDir(input.positionWS));
                // Table space z points toward the viewer, Unity world z away from it.
                float3 L = normalize(float3(PIO_LIGHT_DIR.x, PIO_LIGHT_DIR.y, -PIO_LIGHT_DIR.z));
                float3 H = normalize(L + V);

                // Zones of the motif (0 on the rim): the star, and the satin field around it inside the ring.
                float sd = PIO_CoinStarDistance(p);
                float star = (1.0 - smoothstep(-0.01, 0.015, sd)) * face;
                float field = (1.0 - smoothstep(PIO_COIN_FIELD_R - 0.012, PIO_COIN_FIELD_R + 0.012, r)) * face * (1.0 - star);

                float ndl = saturate(dot(N, L));
                float ndv = saturate(dot(N, V));
                float ndh = saturate(dot(N, H));
                float3 R = reflect(-V, N);
                float3 env = PIO_CoinEnv(R, L);
                float spec = pow(max(ndh, 0.0001), 90.0);
                float fresnel = pow(max(1.0 - ndv, 0.0001), 3.0);

                // Polished gold (star, ring, lip, rim): the environment tinted by the albedo, a tinted highlight.
                float3 gold = _Gold.rgb;
                float3 polished = gold * (0.12 + 0.22 * ndl) + gold * env * 0.68 + spec * 1.4 * lerp(gold, float3(1.0, 1.0, 1.0), 0.35);
                // Satin gold of the field: more diffuse, less mirror, a softer highlight.
                float3 deep = _GoldDeep.rgb;
                float3 satin = deep * (0.35 + 0.6 * ndl) + deep * env * 0.25 + spec * 0.35 * gold;
                float3 color = lerp(polished, satin, field);
                // The star brightens toward its centre.
                float core = saturate(-sd * (1.0 / PIO_COIN_STAR_R));
                color += star * core * float3(1.0, 0.85, 0.45) * 0.35;

                // The sweeping highlight: a diagonal band crossing the face once every _SheenPeriod (on the face about a
                // third of the time), each coin on its own phase.
                float sweep = frac(_Time.y / max(_SheenPeriod, 0.5) + input.info.z);
                float x = (dot(p, float2(0.70710678, 0.70710678)) - lerp(-2.2, 3.4, sweep)) * (1.0 / 0.2);
                color += exp(-x * x) * _Sheen * face * float3(1.0, 0.93, 0.72);

                color += fresnel * float3(1.0, 0.86, 0.55) * 0.40;
                color = min(color, float3(4.0, 4.0, 4.0));

                // Soft silhouette: the rounded rim fades over its last few degrees before grazing.
                float edge = lerp(saturate(dot(nGeo, V) * 5.0), 1.0, face);
                return float4(color, alpha * edge);
            }
            ENDHLSL
        }
    }
}
