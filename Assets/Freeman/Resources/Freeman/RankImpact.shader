Shader "Freeman/Rank Impact"
{
    Properties
    {
        _Strike ("Age, power, shadow", Vector) = (1,0,0,0)
        _Tint ("Wave sRGB", Vector) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Strike, _Tint;
                float4x4 _RankToPanel;
                float _RankPanelZ;
            CBUFFER_END
            #include "RankProjection.hlsl"
            struct Attributes
            {
                float3 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 at : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 panel = mul(_RankToPanel, float4(input.vertex, 1)).xyz;
                o.positionCS = RankClipPosition(input.vertex, panel.z);
                o.at = input.vertex.xy * 2;
                return o;
            }

            float bell(float x) { return exp(-x*x); }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.at;
                float radius=length(p);
                float shade=.68*_Strike.z*bell(length(p*float2(1.88,1.63)));
                float t=clamp(_Strike.x,0.,1.);
                float spread=1.-pow(1.-t,4.5);
                float a=atan2(p.y,p.x+.00001);
                float rays=.48+.28*sin(7.*a+.65)+.17*sin(13.*a)+.07*cos(31.*a);
                float r=length(p*float2(.96,1.06));
                float d=r-(.39+.48*spread)+.038*(rays-.5);
                float aa=max(.009,fwidth(r)*.82);
                float lip=bell(d/aa)*(.38+.84*rays);
                float echo=bell((d+.018+.096*spread)/(aa*1.45))*.36*(1.-rays);
                float shock=bell((d+.046)/.087)*(.23+.49*rays);
                float core=1.16*bell(radius/.56)*bell(t/.26);
                float flare=bell(p.y/.030)*bell(p.x/.85)*bell(t/.23);
                float wave=smoothstep(0.,.018,t)*(1.-smoothstep(.19,.94,t))*(1.-smoothstep(.84,.99,radius))*_Strike.y;
                float white=(lip*.72+echo*.61+core*.54+flare*.88)*wave;
                float light=(lip+echo+shock+core+flare)*wave;
                float3 ink=lerp(_Tint.xyz,float3(1.,1.,1.),min(1.,white));
                float alpha=clamp(shade+(1.-shade)*min(light,1.),0.,1.);
                float3 rgb = saturate(ink*min(light,1.)/max(.001,alpha));
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    // Limit low-alpha bloom when the wave is blended in linear light.
                    rgb = SRGBToLinear(rgb) * lerp(.34, 1., alpha);
                #endif
                return half4(rgb,alpha);
            }
            ENDHLSL
        }
    }
}
