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
                o.p = (v.uv - .5) * float2(640,124);
                o.color = v.color;
                return o;
            }

            float ink(float d, float aa) { return 1 - smoothstep(-aa,aa,d); }

            // A round leading edge follows the note. The other end is a cut prism.
            float plate(float2 p)
            {
                float x = p.x - .46 * p.y;
                float endCut = max((x - 278) * .91, (p.x + p.y - 327) * .707);
                return max(length(float2(min(0.,p.x+248),p.y))-49, endCut);
            }

            float symbol(float2 p, bool draw)
            {
                if (!draw) return max(-p.x - 10, dot(float2(p.x,abs(p.y)), float2(.5,.866))-9)-1;
                // Pencil with a separate cap, bevel and point.
                float2 q = float2(p.x+p.y,p.y-p.x)*.7071;
                float shaft = max(abs(q.y)-6, max(-13-q.x,q.x-11));
                float cap = length(max(abs(q-float2(17,0))-float2(1.5,4),0))-2;
                float nib = max(q.x+14.7, abs(q.y)-.68*(q.x+23.7));
                return min(shaft,min(cap,nib));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.p;
                float aa = max(.35,.58*fwidth(p.x));
                bool draw = i.color.r > i.color.b;
                half selected = saturate((i.color.a-.6)*2.5);
                half3 hue = i.color.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    hue = LinearToSRGB(hue);
                #endif
                half3 frost = lerp(hue,1,.78);
                float d = plate(p);
                float face = ink(d,aa);
                float bevel = ink(plate(p+float2(1,4)),aa);
                float x = p.x-.46*p.y;
                float h = saturate(p.y/98+.5);
                float2 note = p + float2(248,0);
                float r = length(note);
                float nearNote = saturate(1-r/162);
                float intensity = .45+.55*selected;

                half3 body = lerp(half3(.032,.044,.106),half3(.07,.093,.18),h);
                body += hue * (.025 + .19*selected + nearNote*.33*intensity + .09*h*h);
                // Broad facets, kept clear of the title text.
                float facet = smoothstep(65.,220.,x)*.10 + step(172.,x)*.08 + step(211.,x)*.12;
                body += hue * intensity * facet;
                body += frost * (.04 + .035*selected) * saturate((p.y - 12 - p.x*.067)*.8);
                float rim = ink(abs(d+1)-.95,aa);
                float insetRim = ink(abs(d+5.4)-.46,aa);
                float sheen = saturate(.36+.48*h+.34*nearNote);
                body += hue * exp2(-.20*abs(d)) * intensity * .63;
                body += hue * insetRim * (.12+.31*selected);
                body = lerp(body,lerp(hue,frost,sheen*selected),rim*intensity);
                // A narrow luminous lip on the two opposing bevels.
                float strip = max(ink(abs(x+118)-71,aa)*step(0.,p.y), ink(abs(x-178)-50,aa)*step(p.y,0.));
                body += frost * strip * ink(abs(d+2)-1.6,aa)*(.18+.68*selected);

                // The action glyph sits on a smaller, recessed note.
                if (r<56)
                {
                    float ring = ink(abs(r-37)-1.35,aa);
                    float arc = ink(abs(r-42)-1.25,aa)*smoothstep(20.,22.,abs(note.y+.39*note.x));
                    float bloom = exp2(-.30*abs(r-36));
                    half3 disc = half3(.022,.034,.10)+hue*(.19+.18*selected+.08*h+.53*bloom);
                    disc += hue*.17*smoothstep(1.,14.,-note.y-.36*note.x);
                    body = lerp(body,disc,ink(r-38,aa));
                    body += hue*(bloom*.38 + arc*.7) + frost*ring*intensity;
                    float mark = symbol(note,draw);
                    body += hue * .45*exp2(-.37*abs(mark));
                    body = lerp(body,lerp(frost,1,selected),ink(mark,aa));
                }

                // A short waveform, then a pair of beveled arrowheads.
                float k = floor((p.x-11)/6);
                float wave = .5+.5*sin(1.68*k+(draw ? 2. : 0.))*cos(.41*k+.5);
                float envelope = saturate(1-abs(p.x-102)/100);
                float amplitude = 1.1+envelope*wave*wave*29;
                float bar = max(abs(p.x-14-k*6)-1.35,abs(p.y)-amplitude);
                body += hue*ink(bar,aa)*envelope*(.36+.39*selected);
                float lead = p.x+.80*abs(p.y);
                float right = max(abs(lead-251)-4.8,abs(p.y)-14);
                float left = max(abs(lead-236)-4.8,abs(p.y)-14);
                body = lerp(body, frost, ink(left,aa)*(.18+.38*selected));
                body = lerp(body, lerp(hue,1,.86),ink(right,aa)*(.72+.28*selected));

                half3 rgb = lerp(hue*bevel*.26,body,face);
                float alpha = max(bevel*.9,face*.99);
                rgb += hue * intensity * .72 * (1-face)*saturate(exp2(-.35*abs(d))-.04);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb = SRGBToLinear(saturate(rgb));
                #endif
                return half4(rgb,alpha);
            }
            ENDHLSL
        }
    }
}
