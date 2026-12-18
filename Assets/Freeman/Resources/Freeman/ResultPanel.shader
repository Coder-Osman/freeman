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
                float2 q = (abs(uv - .5) - .5) * _PanelSize.xy + 17.;
                float edge = length(max(q, 0.)) + min(max(q.x, q.y), 0.) - 17.;
                float aa = max(.5, fwidth(edge) * .6);
                float alpha = 1. - smoothstep(-aa, aa, edge);
                float rim = smoothstep(-1.3 - aa, -1.3 + aa, edge);
                float2 delta = (uv - float2(.27, .67)) * float2(1.4, 1.);
                float glow = saturate(1. - 5. * dot(delta, delta));
                float shade = saturate(uv.x*.91+(1.-uv.y)*.54);
                float3 body = lerp(float3(.041,.103,.19),float3(.02,.052,.104),shade);
                body += float3(.004,.035,.064)*glow*glow;
                float3 foil = float3(.19,.35,.475);
                float shine = smoothstep(.07,.37,uv.x)*(1.-smoothstep(.62,.93,uv.x))*step(.99,uv.y);
                foil = lerp(foil,lerp(float3(.45,.92,1.),float3(.37,1.,.81),uv.x),shine);
                float3 color = lerp(body, foil, rim);
                // Native retry hint, sized in the world canvas coordinate system.
                float2 panelXY = (uv-.5)*_PanelSize.xy;
                float2 button = abs(panelXY-float2(372.,-307.))-float2(68.,16.);
                float d = length(max(button,0.))+min(max(button.x,button.y),0.)-10.;
                float3 fill = lerp(float3(.65,.97,.985),float3(.35,.85,1.),saturate((panelXY.x-290.)/160.));
                color = lerp(color,fill,1.-smoothstep(-aa,aa,d));
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color = SRGBToLinear(color);
                #endif
                return half4(color, alpha * .97);
            }
            ENDHLSL
        }
    }
}
