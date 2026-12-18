Shader "Freeman/Note Edge Guide"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" "DisableBatching"="True" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Sides;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half intensity : TEXCOORD0;
                float3 arrow : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float enabled = input.position.x < 0 ? _Sides.x : _Sides.y;
                output.positionCS = float4(input.position.xy * enabled, .5, 1);
                output.intensity = input.position.z;
                // Measure inward from each tip in pixels so the two triangles
                // mirror each other and keep their shape across eye aspect ratios.
                float2 size = _ScaledScreenParams.xy;
                float inset = (1 - abs(input.position.x)) * .5 - .025;
                output.arrow = float3(inset * size.x, input.position.y * .5 * size.y,
                                      .022 * min(size.x, size.y));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half alpha = .38h * input.intensity * input.intensity;
                float d = min(input.arrow.x - abs(input.arrow.y), input.arrow.z - input.arrow.x);
                alpha = lerp(alpha, 1.0h, saturate(d + .5));
                return half4(alpha, alpha, alpha, alpha);
            }
            ENDHLSL
        }
    }
}
