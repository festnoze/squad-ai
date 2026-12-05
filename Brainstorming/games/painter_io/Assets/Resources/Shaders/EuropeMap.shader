// Europe globe (EuropeMapView): extruded land (vertex colors x _Tint), flagpoles, and the flag cloths animated on the GPU
// (_Wave = 1: the vertices wave in the vertex shader, phase-shifted per flag by _Phase, so every flag shares one mesh and
// one material, its texture coming from a MaterialPropertyBlock). _Cutout = 1 discards texels with alpha < 0.5 (the
// conquered medal). Land meshes carry TEXCOORD1 = (lift weight, rim weight): _Lift raises the vertices of weight 1 (the
// top face, the top edge of the walls and the outline) radially, away from the globe's centre (the object origin of the
// land meshes), so a selected country rises with its walls stretching up from the sea; _Rim (a = strength) tints the
// walls gold toward that raised edge, with a pale hot band right under it, and the outline fully (per pixel, so the band
// keeps its shape on a tall wall). _Triplanar > 0 (the ocean sphere only, centred on its object origin): the texture is
// projected on the three axes, _Triplanar tiles per map unit, and a pale haze tints the sea toward the globe's limb.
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
        _Triplanar ("Ocean triplanar tiling (tiles per unit, 0 = off)", Float) = 0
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
            float _Triplanar;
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
                float rim : TEXCOORD1;
                float3 objectPosition : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz;
                float phase = input.uv.x * 8.0 - _Time.y * 2.6 + input.uv.y * 0.7 + _Phase;
                float flutter = sin(phase * 1.8 + input.uv.y * 2.0) * 0.035;
                position.z += _Wave * input.uv.x * (0.17 * sin(phase) + flutter);
                position.y += _Wave * 0.045 * input.uv.x * cos(phase);
                // Radial lift (land): along the direction from the globe's centre; guarded for a vertex at the origin.
                position += position * rsqrt(max(dot(position, position), 1e-8)) * (_Lift * input.lift.x);
                output.positionCS = TransformObjectToHClip(position);
                output.uv = input.uv;
                output.color = lerp(input.color.rgb, (0.91 + 0.09 * cos(phase) + 0.025 * sin(phase * 1.8)).xxx, _Wave) * _Tint.rgb;
                // Selection: 0 at the foot of a wall (and on the top face), _Rim.a at its raised top edge and on the outline.
                output.rim = _Rim.a * input.lift.y * input.lift.x;
                output.objectPosition = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 texel;
                float haze = 0.0;
                UNITY_BRANCH
                if (_Triplanar > 0.0)
                {
                    // Ocean sphere: triplanar texture (explicit gradients, so the branch may skip it) and limb haze.
                    float3 p = input.objectPosition * _Triplanar;
                    float3 n = normalize(input.objectPosition);
                    float3 w = n * n;
                    w *= w;
                    w /= w.x + w.y + w.z;
                    float3 dx = ddx(p), dy = ddy(p);
                    texel = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, p.zy, dx.zy, dy.zy) * w.x
                          + SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, p.xz, dx.xz, dy.xz) * w.y
                          + SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, p.xy, dx.xy, dy.xy) * w.z;
                    float3 view = normalize(_WorldSpaceCameraPos - TransformObjectToWorld(input.objectPosition));
                    float facing = 1.0 - saturate(dot(n, view));
                    haze = facing * facing * facing * 0.65;
                }
                else
                {
                    texel = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                }
                UNITY_BRANCH
                if (_Cutout > 0.5) clip(texel.a - 0.5);
                half3 color = texel.rgb * input.color;
                color = lerp(color, half3(0.32, 0.58, 0.88), haze);
                // Selection: the walls turn gold from the sea up (eased, so most of the wall is lit) and end in a pale
                // hot band under the raised edge; the outline, at full weight, is that pale color.
                float w = saturate(input.rim);
                color = lerp(color, _Rim.rgb, w * (2.0 - w));
                color = lerp(color, half3(1.0, 0.97, 0.80), smoothstep(0.72, 1.0, w) * 0.9);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
