// Full screen backdrop of the country screen while the sky of the Europe globe is in view (EuropeMapView.AttachBackdrop
// gives this material to EuropeScreen's "Ocean" Image, and takes it away when no sky is in view: the Image is then the
// flat ocean color of the default UI material). A canvas Image shader: the vertices are in canvas space (as UI/Default
// and RectMask2D assume), _Picture maps them to the picture coordinates of the map viewport (-1..1 across it, beyond it
// outside), and the shared EuropeSkyColor (EuropeSkyCommon.hlsl) continues the map's sky over the whole screen: the
// ocean color where the ray meets the globe, the same limb glow and stars elsewhere, lined up with the map picture. The color of the
// vertices is not used (the Image keeps its ocean color for the flat case); only their alpha, which carries the fade of
// the screen's CanvasGroup.
Shader "PainterIO/EuropeSkyBackdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (unused)", 2D) = "white" {}
        _Ground ("Ground color (clear color)", Color) = (0.098, 0.275, 0.376, 1)
        _Origin ("Globe centre (world)", Vector) = (0, 1000, 0, 0)
        _CamPos ("Camera position (world)", Vector) = (0, 1100, 0, 0)
        _CamRight ("Camera right (world)", Vector) = (1, 0, 0, 0)
        _CamUp ("Camera up (world)", Vector) = (0, 0, 1, 0)
        _Forward ("Camera forward (world)", Vector) = (0, -1, 0, 0)
        _View ("tan(half fov) x aspect, tan(half fov), screen pixels in the half height, unused", Vector) = (0.27, 0.27, 500, 0)
        _Picture ("Viewport in canvas space: centre xy, half size zw", Vector) = (0, 0, 1, 1)
        _Radius ("Globe radius", Float) = 63.71
        _Overscan ("Quad size / view size (sky quad only)", Float) = 1
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest [unity_GUIZTestMode]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Resources/Shaders/EuropeSkyCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 picture : TEXCOORD0;
                float alpha : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.picture = (input.positionOS.xy - _Picture.xy) / max(abs(_Picture.zw), 1e-4);
                output.alpha = input.color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(EuropeSkyColor(input.picture), input.alpha);
            }
            ENDHLSL
        }
    }
}
