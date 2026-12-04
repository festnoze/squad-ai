// Sky behind the Europe map (EuropeMapView.BuildSky): a quad, child of the orthographic map camera, that fills its view
// behind everything (queue Background, no depth write), in the map's render texture. Each fragment evaluates the shared
// EuropeSkyColor (EuropeSkyCommon.hlsl) at its picture coordinates: the clear color under the horizon, so the map looks
// as before wherever the sea, the land or nothing at all is drawn, and the atmosphere and the stars above it. The full
// screen backdrop of the country screen (EuropeSkyBackdrop.shader) continues the same sky around the map viewport.
Shader "PainterIO/EuropeSky"
{
    Properties
    {
        _Ground ("Ground color (clear color)", Color) = (0.098, 0.275, 0.376, 1)
        _Origin ("Sea origin (world)", Vector) = (0, 1000, 0, 0)
        _CamPos ("Camera position (world)", Vector) = (0, 1100, 0, 0)
        _CamRight ("Camera right (world)", Vector) = (1, 0, 0, 0)
        _CamUp ("Camera up (world)", Vector) = (0, 0, 1, 0)
        _Forward ("Camera forward (world)", Vector) = (0, -1, 0, 0)
        _View ("Half width, half height (map units), screen pixels in the half height, tilt", Vector) = (10, 10, 500, 40)
        _Picture ("Viewport in canvas space (backdrop only)", Vector) = (0, 0, 1, 1)
        _Radius ("Curvature radius", Float) = 110
        _Overscan ("Quad size / view size", Float) = 1.04
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Opaque" }
        Pass
        {
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Resources/Shaders/EuropeSkyCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 picture : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.picture = (input.uv * 2.0 - 1.0) * _Overscan;   // -1..1 across the view (beyond on the overscan)
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(EuropeSkyColor(input.picture), 1);
            }
            ENDHLSL
        }
    }
}
