Shader "Freeman/Gyroscope impact"
{
    Properties
    {
        _Pulse ("Origin, radius and seconds", Vector) = (0,0,0,0)
        _Letter ("SSS color and energy", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Pulse, _Letter;
            CBUFFER_END
            struct Attributes { float3 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 panel : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformObjectToHClip(v.pos);
                o.panel = v.pos.xy*float2(1000,720);
                return o;
            }
            float bell(float x) { return exp(-x*x); }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_Pulse.w < 0)
                {
                    float2 uv = i.panel/float2(500,360);
                    float d = dot(uv,uv);
                    return half4(_Pulse.x*float3(.035,.53,1)*(.34*exp(-d*8)+1.2*exp(-d*105)),0);
                }
                float2 p = i.panel-_Pulse.xy;
                float r = length(p), t = _Pulse.w, front = _Pulse.z;
                float wave = r-front;
                float edge = min(490-abs(i.panel.x),350-abs(i.panel.y));
                float a = atan2(p.y,p.x);
                float ice = .75+.18*sin(7*a-17*t)+.07*cos(11*a+9*t);
                float fade = (1-smoothstep(.03,.41,t))*smoothstep(0,32,edge);
                float3 blue = float3(.03,.49,1);
                float3 gold = float3(1,.42,.045);
                // The first front crosses each UI pivot when its damped kick begins.
                float3 c = ice*fade*(float3(.55,.95,1)*bell(wave/2.3)
                     + blue*(.41*bell(wave/13)+.16*bell((wave+26)/32))
                     + gold*.57*bell((wave+15)/3.2));
                if (_Letter.w>0.)
                {
                    float light = fade * (.32*bell(wave/2.3)+.15*bell(wave/11)+.056*bell((wave+22)/30));
                    return half4((_Letter.rgb+.12)*light*_Letter.w,0);
                }
                float ground = length(p*float2(1,4.6));
                float floorRing = (ground-front*.86);
                c += (1-smoothstep(.01,.26,t))*gold*(1.4*bell(floorRing/7)+.42*bell(floorRing/30));
                c += exp(-t*13)*(gold*3.8*bell(ground/145)+blue*.77*bell(r/167));
                c += exp(-t*22)*float3(2,1.8,1)*bell(p.y/3.5)*bell(p.x/415);
                float ray = (a+3.141593)*8.594367;
                float id = frac(sin(floor(ray)*75.241)*5443.23);
                float streak = bell((frac(ray)-.5)*max(r*.052,7))*bell((r-front*(.42+.74*id))/19);
                c += lerp(blue,gold,id)*streak*2.1*exp(-12*t);
                return half4(c*smoothstep(0,12,edge),0);
            }
            ENDHLSL
        }
    }
}
