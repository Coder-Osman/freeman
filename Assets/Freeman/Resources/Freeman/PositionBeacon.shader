Shader "Freeman/Position Beacon"
{
    Properties
    {
        _BaseColor("Color", Color) = (0.46, 0.95, 0.81, 0.14)
        _Flow("Flow", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Flow;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float verticalFade = smoothstep(0, 0.045, input.uv.y) * (1 - smoothstep(0.78, 1, input.uv.y));
                float pulsePosition = frac(input.uv.y * 1.8 - _Flow);
                float pulse = 1 - smoothstep(0.06, 0.2, abs(pulsePosition - 0.5));
                half alpha = _BaseColor.a * verticalFade * (0.42 + 0.58 * pulse);
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
