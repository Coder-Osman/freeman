Shader "Freeman/Calibration Shell"
{
    Properties { _Tint ("Shell tint", Color) = (0.15, 0.6, 1, 1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = TransformObjectToHClip(input.vertex.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv;
                float2 aa = max(fwidth(p) * .65, .0005);
                float edge = min(p.y, 1 - p.y);
                half rail = 1 - smoothstep(.012 - aa.y, .012 + aa.y, edge);
                half glow = 1 - smoothstep(0, .16, edge);
                float stripe = abs(frac(p.x * 4 + .5) - .5) * .25;
                half tick = (1 - smoothstep(.005 - aa.x, .005 + aa.x, stripe))
                    * saturate(.008 / aa.x) * (1 - smoothstep(.05, .12, edge));
                half alpha = .135 + .32 * glow + .54 * rail + .34 * tick;
                half3 tint = lerp(_Tint.rgb, 1, .28 * rail + .13 * tick);
                return half4(tint, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
