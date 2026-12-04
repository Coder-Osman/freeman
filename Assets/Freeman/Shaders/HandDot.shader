Shader "Freeman/Hand Dot"
{
    Properties { _Tint ("Tint", Vector) = (1,1,1,1) _Radius ("720p radius", Float) = 14 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Radius;
            CBUFFER_END
            struct Attributes { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 disc : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(float3(0,0,0));
                output.disc = input.vertex.xy * 2;
                float inverseAspect = abs(UNITY_MATRIX_P._m00 / UNITY_MATRIX_P._m11);
                output.positionCS.xy += output.disc * (_Radius / 360) * float2(inverseAspect, 1) * output.positionCS.w;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float radius = length(input.disc);
                return half4(_Tint.rgb, _Tint.a * saturate((1 - radius) / max(fwidth(radius), .0001)));
            }
            ENDHLSL
        }
    }
}
