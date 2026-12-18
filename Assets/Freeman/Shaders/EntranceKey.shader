Shader "Freeman/Entrance Key"
{
    Properties { [PerRendererData] _MainTex ("UI texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Attributes
            {
                float3 vertex : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformObjectToHClip(v.vertex);
                o.p = (v.uv - .5) * float2(408,124);
                o.color = v.color;
                return o;
            }

            float ink(float d, float aa) { return 1 - smoothstep(-aa,aa,d); }

            // The blade and its two trailing fins share a sloped cut.
            float blade(float2 p)
            {
                float x = p.x - p.y*.46;
                float ends = max((x-142.)*.91, (-p.x-132.));
                float cuts = max(p.x+p.y-192., -p.x+p.y-158.)*.7071;
                return max(max(abs(p.y)-40.,ends),cuts)-3.;
            }

            float glyph(float2 p, bool workshop)
            {
                if (!workshop)
                    return max(-p.x-10., dot(float2(p.x,abs(p.y)), float2(.50,.866))-9.5)-1.3;

                // Split the cap, shaft and nib of the workshop stylus.
                float2 q = float2(p.x+p.y,p.y-p.x)*.7071;
                float shaft = max(abs(q.y)-5.4, abs(q.x)-10.5);
                float cap = length(max(abs(q-float2(16.5,0))-float2(1.5,3.4),0))-2.;
                float nib = max(q.x+13., abs(q.y)-.62*(q.x+22.));
                return min(shaft,min(cap,nib));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.p;
                float aa = max(.38, .58*fwidth(p.x));
                bool workshop = i.color.r > i.color.b;
                half focused = step(.8, i.color.a);
                half power = max(i.color.r,i.color.b);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    power = LinearToSRGB(power.xxx).r;
                #endif
                half selected = saturate((power-.51)/.49);
                half3 hue = workshop ? half3(1,.095,.40) : half3(.025,.46,1);
                half3 light = workshop ? half3(1,.42,.72) : half3(.10,.90,1);
                half3 frost = lerp(light,1,.74);

                float x = p.x - .46*p.y;
                float d = blade(p);
                float face = ink(d,aa);
                float base = ink(blade(p+float2(0,4)),aa);
                float h = saturate(p.y/86.+.5);
                float edge = abs(d);
                float nearEnd = smoothstep(52.,160.,x);
                float nearGem = 1.-smoothstep(-123.,-28.,p.x);
                // Deep ink under the lettering, transparent ice at both ends.
                half3 body = lerp(half3(.018,.027,.080),half3(.042,.075,.156),h);
                body += hue * power * (.09 + .20*h*h + .5*nearGem + .17*nearEnd);
                body += light * power * (.05*ink(17.+p.x*.095-p.y,aa) + .08*nearEnd*h);
                body += hue * power * (.20*ink(107.-x,aa)+.28*ink(127.-x,aa));
                body += hue * power * (.64*exp2(-.20*edge) + .20*ink(abs(d+6.)-.55,aa));
                float hot = saturate(.22+.47*h+.46*nearEnd+.32*nearGem);
                half3 rim = lerp(hue,frost,hot*selected+.14);
                body = lerp(body, rim * (.71+.29*selected), ink(abs(d+1.)-1.15,aa));
                float cut = max(ink(abs(x+44.)-34.,aa)*step(0.,p.y),ink(abs(x-68.)-35.,aa)*step(p.y,0.));
                body += frost * cut * ink(abs(d+1.6)-1.7,aa)*power*.62;
                half3 rgb = lerp(hue*.34*power*base,body,face);
                float alpha = max(.95*base,.99*face);
                rgb += hue * power * (1.-face) * .65 * saturate(exp2(-.32*edge)-.04);

                // Free-standing, cut-glass tail. Leave a real gap between the fins.
                float f1 = max(abs(x-155.)-3.8,abs(p.y-1.)-35.);
                float f2 = max(abs(x-167.)-2.,abs(p.y-4.)-24.);
                float fins = ink(min(f1,f2),aa);
                rgb += hue*focused*.38*exp2(-.38*abs(f1));
                half3 fin = lerp(hue,light,h)*(.48+.52*focused)*(.70+.46*step(x,161.));
                fin += frost * ink(abs(f1)-.65,aa)*(.18+.32*focused)*h;
                rgb = lerp(rgb,fin,fins);
                alpha = max(alpha,fins);

                // Faceted rhombus with an independently lit, recessed action glyph.
                float2 q = p + float2(126.,0.);
                if (abs(q.x)<78.)
                {
                    float2 local = float2(q.x-.12*q.y,q.y);
                    float2 a = abs(local);
                    float gem = max((a.x+.99*a.y-55.)*.71,max(a.x-50.,a.y-50.))-1.6;
                    float fill = ink(gem,aa);
                    float outer = ink(gem-3.,aa);
                    float seam = ink(abs(gem+8.5)-.5,aa);
                    float top = ink(-local.y,aa);
                    float facet = ink(a.x-a.y,aa);
                    float shine = saturate(.48+q.y*.008-q.x*.006);
                    half3 glass = half3(.023,.032,.103) + hue*power*(.09 + .34*shine);
                    glass += hue*power*(.47*exp2(-abs(gem+8.)*.16)+.29*seam);
                    glass += light*power*(.10*ink(local.y*.82+local.x-4.,aa)+.09*facet*top);
                    // Alternating polished faces and a dark groove just inside the rim.
                    float bevelLight = saturate(.14+.36*top+.25*facet+.22*shine);
                    half3 bevel = lerp(hue,light,bevelLight);
                    bevel *= .41 + .58*smoothstep(-6.,-2.,gem);
                    bevel += frost*.28*ink(22.-a.x,aa)*step(0.,local.x*local.y);
                    glass = lerp(glass,bevel*power,ink(-gem-6.5,aa));
                    glass = lerp(glass,lerp(light,frost,.26+.72*shine)*(.73+.27*selected),ink(abs(gem+1.)-1.1,aa));
                    float mark = glyph(q*1.04,workshop);
                    glass += light * .52 * power * exp2(-.46*abs(mark));
                    glass = lerp(glass,lerp(frost,1,.65+.35*selected),ink(mark,aa));
                    rgb = lerp(lerp(rgb, half3(.018,.032,.075),outer), glass,fill);
                    rgb += hue * power * (1.-fill)*.72*saturate(exp2(-.36*abs(gem))-.05);
                    alpha = max(alpha,outer);
                }
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb = SRGBToLinear(saturate(rgb));
                #endif
                return half4(rgb,alpha);
            }
            ENDHLSL
        }
    }
}
