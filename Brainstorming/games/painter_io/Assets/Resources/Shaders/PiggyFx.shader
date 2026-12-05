// PiggyFx - the effects of the bonus level CASSE-TIRELIRES (rule v2.15, docs/BONUS_LEVELS_V3.md section 6): the gold trails
// of the piggy banks, their code-drawn bodies and the gold dust of a burst, drawn by PiggyMarkers.cs as dynamic meshes in
// the transparent queue (their order among the actors is their renderer's sorting order). Unlit: the texture (an atlas
// drawn in code, white where the vertex colour shows) times the vertex colour, alpha blended. One fetch, no light.
Shader "PainterIO/PiggyFx"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Atlas drawn by PiggyMarkers.cs", 2D) = "white" {}
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "PiggyFx"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex PIO_PFVert
            #pragma fragment PIO_PFFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PIO_ShaderId;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct PIO_PFAttributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct PIO_PFVaryings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            PIO_PFVaryings PIO_PFVert(PIO_PFAttributes input)
            {
                PIO_PFVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float4 PIO_PFFrag(PIO_PFVaryings input) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                return tex * input.color;
            }
            ENDHLSL
        }
    }
}
