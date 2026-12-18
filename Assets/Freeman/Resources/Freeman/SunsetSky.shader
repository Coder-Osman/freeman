Shader "Freeman/Sunset Sky"
{
    Properties
    {
        [NoScaleOffset] _Tex ("Sunset", Cube) = "" {}
        _Opacity ("Virtual background", Range(0, 1)) = 1
        _Yaw ("Horizon heading", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "RenderPipeline"="UniversalPipeline" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURECUBE(_Tex);
            SAMPLER(sampler_Tex);
            CBUFFER_START(UnityPerMaterial)
                float _Yaw;
                half _Opacity;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float s, c;
                sincos(radians(_Yaw), s, c);
                float3 p = input.positionOS.xyz;
                output.direction = float3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 ray = normalize(input.direction);
                half3 sky = SAMPLE_TEXTURECUBE(_Tex, sampler_Tex, ray).rgb;
                // Fade the painted perspective grid before the world-space floor.
                half horizon = smoothstep(-.205, -.06, ray.y);
                half3 color = lerp(half3(.003, .002, .012), sky * .32, horizon);
                // The XR compositor adds passthrough behind premultiplied eye colour.
                return half4(color * _Opacity, _Opacity);
            }
            ENDHLSL
        }
    }
}
