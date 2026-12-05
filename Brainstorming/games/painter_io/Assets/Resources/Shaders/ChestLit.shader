// ChestLit - the 3D treasure chest of the treasure maze (docs/BONUS_LEVELS_V3.md section 5.2), drawn on TreasureChestMesh by
// TreasureChestView (world, sorting orders 27 and 28). No texture and no scene light: the albedo is the vertex colour (linear)
// and the shading comes from the composite's key light (PIO_LIGHT_DIR of LiquidCommon.hlsl, table space, z flipped to Unity
// world space), so each face of the box gets its own tone (the top bright, the front in half light, the side in shadow).
// Every lit material also gets: a soft hemisphere fill, the mesh's ambient occlusion (TEXCOORD1.z: creases along the bands,
// under the lid's rim, the base of the straps and rivets, the inner walls low down), and a subtle rim light on the edges
// turned away from the key (lower right on screen), so the shadowed right side still reads as a volume.
// Materials (TEXCOORD0.x, TreasureChestMesh.Kind*):
// - 0 wood: planks made here from TEXCOORD1.xy (u along the plank, v across: plank i spans [i, i+1)): a tone per plank,
//   soft wavy grain, a gentle gradient across each plank with a lit upper lip, dark seams between planks; diffuse, a faint
//   lacquer highlight that follows the grain, a warm Fresnel rim;
// - 1 gold: a metal like CoinLit's polished gold (a fake environment seen through the reflection vector, a tight
//   highlight) with a diagonal glint sweeping the chest once every _SheenPeriod seconds;
// - 2 outline: its vertex colour (dark brown), unlit (the reversed outline hulls);
// - 3 gold heap: the gold, plus a twinkle per vertex (the vertex alpha is its phase);
// - 4 gem: coloured, a hard white highlight and a Fresnel glow;
// - 5 dark: the keyhole and the hasp's slot, unlit.
// TEXCOORD0.y weighs the light from inside: the material's _InnerGlow (0 closed, up to about 1 once open) brightens the
// inner walls, the heap and the lid's underside, warm.
// _ChestCentre (xy world centre, z world size) places the sweeping glint across the whole chest (body and lid alike).
// Render state of the actor draws: ZWrite Off, ZTest Always, Cull Back, alpha blended (the meshes are written in painter's
// order, see TreasureChestMesh).
// Portability: float math only, no texture, no loop, no derivative; pow gets strictly positive arguments.
Shader "PainterIO/ChestLit"
{
    Properties
    {
        _Alpha ("Opacity", Range(0, 1)) = 1
        _InnerGlow ("Light from inside", Range(0, 2)) = 0
        _Sheen ("Strength of the sweeping glint", Range(0, 2)) = 0.7
        _SheenPeriod ("Seconds between two glints", Float) = 2.6
        _ChestCentre ("Centre (xy) and size (z) of the chest in the world", Vector) = (0, 0, 5, 0)
        _Rim ("Strength of the rim light", Range(0, 2)) = 1
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+2" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ChestLit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Back

            HLSLPROGRAM
            #pragma vertex PIO_ChestVert
            #pragma fragment PIO_ChestFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Resources/Shaders/LiquidCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Alpha;
                float _InnerGlow;
                float _Sheen;
                float _SheenPeriod;
                float4 _ChestCentre;
                float _Rim;
                float _PIO_ShaderId;
            CBUFFER_END

            struct PIO_ChestAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 surf : TEXCOORD1;
            };

            struct PIO_ChestVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float2 info : TEXCOORD3;   // x = material kind, y = weight of the light from inside
                float4 surf : TEXCOORD4;   // plank u, plank v, ambient occlusion, plank seed
            };

            PIO_ChestVaryings PIO_ChestVert(PIO_ChestAttributes input)
            {
                PIO_ChestVaryings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.info = input.uv;
                output.surf = input.surf;
                return output;
            }

            // Fake environment of the gold (CoinLit's): dark below, warm in the middle, pale gold above, a hot spot at the key.
            float3 PIO_ChestEnv(float3 R, float3 L)
            {
                float3 c = lerp(float3(0.09, 0.045, 0.02), float3(0.55, 0.36, 0.15), smoothstep(-0.9, 0.0, R.y));
                c = lerp(c, float3(1.0, 0.92, 0.72), smoothstep(0.1, 0.9, R.y));
                float rl = dot(R, L);
                c *= 0.75 + 0.45 * saturate(rl * 0.5 + 0.5);
                c += pow(max(rl, 0.0001), 24.0) * float3(1.0, 0.94, 0.8) * 1.2;
                return c;
            }

            float PIO_ChestHash(float n)
            {
                return frac(sin(n * 12.9898 + 4.1414) * 43758.5453);
            }

            // The wood's albedo at plank coordinates (u, v) with that seed; grain (0..1) out for the lacquer highlight.
            float3 PIO_ChestWood(float3 albedo, float4 surf, out float grain)
            {
                float plank = floor(surf.y);
                float f = surf.y - plank;
                float h = PIO_ChestHash(plank * 7.13 + surf.w * 3.71);
                float tone = 0.84 + 0.28 * h;
                // Soft wavy grain along the plank (about three lines across it), long streaks.
                float phase = f * 3.0 + sin(surf.x * 4.3 + h * 6.2831853) * 0.45 + sin(surf.x * 11.0 + h * 3.0) * 0.12;
                grain = sin(phase * 6.2831853) * 0.5 + 0.5;
                grain *= grain;
                float streak = 0.93 + 0.07 * sin(surf.x * 2.7 + h * 11.0 + f * 2.0);
                // Lighter toward the plank's upper edge, which catches the light just under the seam above.
                float gradient = 0.88 + 0.2 * f;
                float seam = smoothstep(0.0, 0.07, f) * smoothstep(0.0, 0.05, 1.0 - f);
                float lip = smoothstep(0.80, 0.92, f) * seam;
                float3 c = albedo * (tone * streak * gradient * (0.9 + 0.16 * grain));
                return c * lerp(0.3, 1.0, seam) + albedo * (0.2 * lip);
            }

            float4 PIO_ChestFrag(PIO_ChestVaryings input) : SV_Target
            {
                float alpha = saturate(_Alpha);
                float kind = input.info.x;
                float3 albedo = input.color.rgb;
                UNITY_BRANCH
                if (kind > 1.5 && kind < 2.5) return float4(albedo, alpha);
                float glow = input.info.y * max(_InnerGlow, 0.0);
                float3 warm = float3(1.0, 0.72, 0.32);
                UNITY_BRANCH
                if (kind > 4.5) return float4(albedo + warm * glow * 0.15, alpha);

                float3 N = normalize(input.normalWS);
                float3 V = normalize(GetWorldSpaceNormalizeViewDir(input.positionWS));
                float3 L = normalize(float3(PIO_LIGHT_DIR.x, PIO_LIGHT_DIR.y, -PIO_LIGHT_DIR.z));
                float3 H = normalize(L + V);
                float ndl = saturate(dot(N, L));
                float ndv = saturate(dot(N, V));
                float ndh = saturate(dot(N, H));
                float fresnel = pow(max(1.0 - ndv, 0.0001), 3.0);
                float3 R = reflect(-V, N);
                float ao = saturate(input.surf.z);
                float hemi = 0.55 + 0.45 * saturate(N.y * 0.5 + 0.5);
                // Rim light from the side away from the key (screen space), on the edges turned from the camera.
                float2 away = normalize(-L.xy + float2(0.0001, 0.0001));
                float rim = pow(max(1.0 - ndv, 0.0001), 2.0) * saturate(dot(N.xy, away)) * max(_Rim, 0.0);
                float3 rimColor = float3(1.0, 0.88, 0.7);

                float3 color;
                if (kind < 0.5)
                {
                    // Wood.
                    float grain;
                    float3 wood = PIO_ChestWood(albedo, input.surf, grain);
                    color = wood * (0.32 * hemi * ao + 0.76 * ndl * lerp(ao, 1.0, 0.4)) + wood * 0.1 * saturate(N.y * 0.5 + 0.5);
                    color += pow(max(ndh, 0.0001), 28.0) * 0.1 * (0.5 + 0.5 * grain) * ao;
                    color += fresnel * warm * 0.14 * ao + rim * rimColor * 0.18;
                }
                else if (kind < 3.5)
                {
                    // Gold (1) and the gold heap (3).
                    float3 env = PIO_ChestEnv(R, L);
                    float spec = pow(max(ndh, 0.0001), 70.0) + 0.25 * pow(max(ndh, 0.0001), 12.0);
                    float occl = lerp(0.35, 1.0, ao);
                    color = albedo * (0.12 * hemi + 0.26 * ndl) * occl + albedo * env * 0.72 * occl;
                    color += spec * 1.3 * lerp(albedo, float3(1.0, 1.0, 1.0), 0.35) * sqrt(ao);
                    color += fresnel * float3(1.0, 0.86, 0.55) * 0.3 * ao + rim * rimColor * 0.45;
                    // The glint sweeping the chest diagonally.
                    float2 p = (input.positionWS.xy - _ChestCentre.xy) / max(_ChestCentre.z, 0.01);
                    float sweep = frac(_Time.y / max(_SheenPeriod, 0.5));
                    float x = (dot(p, float2(0.70710678, 0.70710678)) - lerp(-1.6, 2.4, sweep)) * (1.0 / 0.12);
                    color += exp(-x * x) * _Sheen * float3(1.0, 0.93, 0.72) * occl;
                    if (kind > 2.5)
                    {
                        // The heap twinkles here and there.
                        float tw = sin(_Time.y * 3.1 + input.color.a * 6.2831853) * 0.5 + 0.5;
                        tw = tw * tw * tw * tw;
                        tw = tw * tw;
                        color += tw * float3(1.0, 0.95, 0.75) * 0.9;
                    }
                }
                else
                {
                    // Gem.
                    float spec = pow(max(ndh, 0.0001), 120.0);
                    color = albedo * (0.3 + 0.6 * ndl) + spec * 2.0 + fresnel * albedo * 0.8;
                }

                // The light from inside, once the lid opens.
                color += albedo * glow * 1.2 + warm * glow * 0.22;
                color = min(color, float3(4.0, 4.0, 4.0));
                return float4(color, alpha);
            }
            ENDHLSL
        }
    }
}
