// BiomeMixOverlay - "biome mix" option: draws the domain of the players of ONE other biome over the round's composite.
// BiomeMixRenderer renders that biome's own composite (its ground, its beds, its palette) into _MixTex, a picture of the
// main camera's view (_MixRect = the world rectangle it covers), with only that biome's players visible; this shader
// copies the picture where those players own the ground, and fades it out just past their contour so the rim effects of
// that biome (glow, flames, meniscus shadow) keep a little room. The round's composite draws everything else: the
// ground, the frame of the arena and the players of the round's biome (the other players are hidden from it through
// _PIO_PlayerFade), so nothing of a domain is ever drawn in two styles.
// Mesh: the DomainArea quad (uv1 = world position). Queue right after the composite (set by BiomeMixRenderer).
Shader "PainterIO/BiomeMixOverlay"
{
    Properties
    {
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
        _MixTex ("Picture of the other biome", 2D) = "black" {}
        _MixRect ("World rectangle of the picture (min x, min y, width, height)", Vector) = (0, 0, 1, 1)
        _MixMine ("Fade of the players of this biome, per channel", Vector) = (0, 0, 0, 0)
        _MixOthers ("Fade of the other players, per channel", Vector) = (0, 0, 0, 0)
        _MixEdge ("Coverage: field value where it starts, where it is full, rival sharpness", Vector) = (0.02, 0.2, 6, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry-99" "RenderType"="Transparent" }

        Pass
        {
            Name "BiomeMixOverlay"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex PIO_MixVert
            #pragma fragment PIO_MixFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Resources/Shaders/LiquidCommon.hlsl"
            #include "Assets/Resources/Shaders/CountryDistance.hlsl"

            TEXTURE2D(_MixTex);
            SAMPLER(sampler_MixTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MixTex_ST;
                float4 _MixRect;
                float4 _MixMine;
                float4 _MixOthers;
                float4 _MixEdge;
                float _PIO_ShaderId;
            CBUFFER_END

            struct PIO_MixAttributes
            {
                float4 positionOS : POSITION;
                float2 world : TEXCOORD1;
            };

            struct PIO_MixVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            PIO_MixVaryings PIO_MixVert(PIO_MixAttributes input)
            {
                PIO_MixVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.world = input.world;
                return output;
            }

            float PIO_MixMax4(float4 v)
            {
                return max(max(v.x, v.y), max(v.z, v.w));
            }

            float4 PIO_MixFrag(PIO_MixVaryings input) : SV_Target
            {
                float2 w = input.world;
                float pix = max(max(fwidth(w.x), fwidth(w.y)), 1e-5);
                float2 uvT = (w - _PIO_ArenaRect.xy) / _PIO_ArenaRect.zw;
                float4 t = SAMPLE_TEXTURE2D_LOD(_PIO_DomainField, sampler_PIO_DomainField, uvT, 0);
                float mine = PIO_MixMax4(t * _MixMine);
                float rival = PIO_MixMax4(t * _MixOthers);
                // Full inside the contour (field 0.5), fading out a little past it; never over a rival's side of a shared edge.
                float cover = smoothstep(_MixEdge.x, _MixEdge.y, mine) * saturate(1.0 - (rival - mine) * _MixEdge.z);
                // The frame of the arena (outside color, neon line) stays the round's.
                float sd = PIO_OptionalCountryDistance(w, -1.0);
                cover *= saturate(0.5 - sd / pix);
                clip(cover - 0.004);
                float2 uv = (w - _MixRect.xy) / _MixRect.zw;
                float3 color = SAMPLE_TEXTURE2D_LOD(_MixTex, sampler_MixTex, uv, 0).rgb;
                return float4(color, cover);
            }
            ENDHLSL
        }
    }
}
