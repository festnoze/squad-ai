// Golden glowing contour of the selected country on the Europe map (EuropeMapView.BuildSelectionGlow). The ribbon mesh
// stores, per contour point, its center on the land top (POSITION), the mitered outward direction in the XZ plane (NORMAL)
// and a signed side in TEXCOORD0.x (-1 = inner halo edge, 0 = contour line, +1 = outer halo edge). The vertex shader pushes
// each vertex by side x _Width along that direction, so the glow keeps a constant on-screen width whatever the zoom, and
// the fragment shader draws a bright pale gold core on the contour inside a soft gold halo. _Intensity (0..1) fades it in
// with the lift of the country and carries the shimmer.
Shader "PainterIO/EuropeSelectionGlow"
{
    Properties
    {
        _Core ("Core color", Color) = (1, 0.93, 0.66, 1)
        _Halo ("Halo color", Color) = (1, 0.72, 0.18, 1)
        _Width ("Half width (map units)", Float) = 0.15
        _Intensity ("Intensity", Float) = 1
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Core;
            float4 _Halo;
            float _Width;
            float _Intensity;
            float _PIO_ShaderId;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float side : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz + input.normalOS * (input.uv.x * _Width);
                output.positionCS = TransformObjectToHClip(position);
                output.side = input.uv.x;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float d = saturate(abs(input.side));
                float core = 1.0 - smoothstep(0.10, 0.24, d);
                float halo = (1.0 - d) * (1.0 - d);
                float3 color = lerp(_Halo.rgb, _Core.rgb, core);
                float alpha = saturate(max(core, halo * 0.85)) * saturate(_Intensity);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
