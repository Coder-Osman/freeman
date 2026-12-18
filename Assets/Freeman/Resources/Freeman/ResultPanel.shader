Shader "Freeman/Result Panel"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
        _PanelSize ("Canvas dimensions", Vector) = (1000,720,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest [unity_GUIZTestMode]
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _PanelSize;
            CBUFFER_END
            struct Attributes
            {
                float3 vertex : POSITION;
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
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.vertex);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // One stationary backing pass. Antialias the inner hairline
                // in screen space so both eyes resolve it at headset distance.
                float2 uv = input.uv;
                float2 q = (abs(uv - .5) - .5) * _PanelSize.xy + 28.;
                float edge = length(max(q, 0.)) + min(max(q.x, q.y), 0.) - 28.;
                float aa = max(.5, fwidth(edge) * .6);
                float alpha = 1. - smoothstep(-aa, aa, edge);
                float rim = smoothstep(-1.8 - aa, -1.8 + aa, edge);
                float2 delta = (uv - float2(.27, .67)) * float2(1.4, 1.);
                float glow = saturate(1. - 5. * dot(delta, delta));
                float3 body = lerp(float3(.021,.043,.089), float3(.04,.083,.15), uv.y);
                body += float3(.01,.047,.072) * glow * glow;
                float3 foil = lerp(float3(.2,.33,.49), float3(.44,.93,.89), uv.y * (1. - uv.x));
                float3 color = lerp(body, foil, rim * .82);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color = SRGBToLinear(color);
                #endif
                return half4(color, alpha * .97);
            }
            ENDHLSL
        }
    }
}
