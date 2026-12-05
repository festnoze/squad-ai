// Golden glowing contour of the selected country on the Europe globe (EuropeMapView.BuildSelectionGlow). The ribbon mesh
// stores, per contour point, its center on the land top (POSITION, relative to the globe's centre), the mitered outward
// direction tangent to the globe (NORMAL) and a signed side in TEXCOORD0.x (-1 = inner halo edge, 0 = contour line, +1 =
// outer halo edge). The vertex shader lifts each vertex radially by _Lift (the selected country's lift) and pushes it by
// side x _Width x its distance to the camera along that direction, so the glow keeps a constant on-screen width under the
// perspective camera whatever the zoom, and
// the fragment shader draws a bright pale gold core on the contour inside a gold halo that ADDS its light to what is
// behind it (premultiplied blend), so the raised edge looks lit. _Intensity (0..1) fades it in with the lift of the
// country and carries the shimmer.
Shader "PainterIO/EuropeSelectionGlow"
{
    Properties
    {
        _Core ("Core color", Color) = (1, 0.93, 0.66, 1)
        _Halo ("Halo color", Color) = (1, 0.72, 0.18, 1)
        _Width ("Half width per unit of distance to the camera", Float) = 0.006
        _Lift ("Radial lift (map units)", Float) = 0
        _Intensity ("Intensity", Float) = 1
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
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
            float _Lift;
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
                float3 centre = input.positionOS.xyz;
                centre += centre * rsqrt(max(dot(centre, centre), 1e-8)) * _Lift;
                float width = _Width * distance(TransformObjectToWorld(centre), _WorldSpaceCameraPos);
                float3 position = centre + input.normalOS * (input.uv.x * width);
                output.positionCS = TransformObjectToHClip(position);
                output.side = input.uv.x;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float d = saturate(abs(input.side));
                float core = 1.0 - smoothstep(0.12, 0.30, d);
                float halo = (1.0 - d) * (1.0 - d);
                float k = saturate(_Intensity);
                // Premultiplied output: the core covers what is behind it, the halo only adds its light to it.
                float3 color = _Core.rgb * core + _Halo.rgb * (halo * 0.9);
                return half4(color * k, core * k);
            }
            ENDHLSL
        }
    }
}
