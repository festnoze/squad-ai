// Europe map (EuropeMapView): extruded land (vertex colors x _Tint), flagpoles, and the flag cloths animated on the GPU
// (_Wave = 1: the vertices wave in the vertex shader, phase-shifted per flag by _Phase, so every flag shares one mesh and
// one material, its texture coming from a MaterialPropertyBlock). _Cutout = 1 discards texels with alpha < 0.5 (the
// conquered medal). Land meshes carry TEXCOORD1 = (lift weight, rim weight): _Lift raises the vertices of weight 1 (the
// top face, the top edge of the walls and the outline), so a selected country rises with its walls stretching up from
// the sea; _Rim (a = strength) tints the walls gold toward that raised edge and the outline fully.
Shader "PainterIO/EuropeMap"
{
    Properties
    {
        _MainTex ("Flag", 2D) = "white" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Wave ("Cloth wave", Float) = 0
        _Phase ("Cloth phase", Float) = 0
        _Cutout ("Alpha cutout", Float) = 0
        _Lift ("Selection lift", Float) = 0
        _Rim ("Selection rim (rgb, a = strength)", Color) = (1, 0.78, 0.3, 0)
        [HideInInspector] _PIO_ShaderId ("id", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _Wave;
            float _Phase;
            float _Cutout;
            float _Lift;
            float4 _Rim;
            float _PIO_ShaderId;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 lift : TEXCOORD1;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz;
                float phase = input.uv.x * 8.0 - _Time.y * 2.6 + input.uv.y * 0.7 + _Phase;
                float flutter = sin(phase * 1.8 + input.uv.y * 2.0) * 0.035;
                position.z += _Wave * input.uv.x * (0.17 * sin(phase) + flutter);
                position.y += _Wave * 0.045 * input.uv.x * cos(phase);
                position.y += _Lift * input.lift.x;
                output.positionCS = TransformObjectToHClip(position);
                output.uv = input.uv;
                output.color = lerp(input.color.rgb, (0.91 + 0.09 * cos(phase) + 0.025 * sin(phase * 1.8)).xxx, _Wave) * _Tint.rgb;
                // Selection: the walls (lift.y = 1) turn gold toward their raised top edge, the top outline fully.
                output.color = lerp(output.color, _Rim.rgb, saturate(_Rim.a * input.lift.y * input.lift.x));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                UNITY_BRANCH
                if (_Cutout > 0.5) clip(texel.a - 0.5);
                return half4(texel.rgb * input.color, 1);
            }
            ENDHLSL
        }
    }
}
