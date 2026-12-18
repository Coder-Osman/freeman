Shader "Freeman/Ice Hold"
{
    Properties
    {
        _BaseColor ("Opacity", Color) = (1,1,1,1)
        _Palette ("Tap, Flick or paired Hold", Float) = 0
        _Span ("Visible start, visible end and full length in radii", Vector) = (0,1,0,0)
        _Flow ("Radius, spacing, phase and head cover", Vector) = (.035,3.35,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ HOLD_WATER HOLD_CONTACT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Palette;
                float4 _Span;
                float4 _Flow;
            CBUFFER_END

            struct Attributes
            {
                float3 vertex : POSITION;
                #if !defined(HOLD_CONTACT)
                    float3 section : TEXCOORD0;
                    float3 radial : TEXCOORD1;
                    float3 axis : TEXCOORD2;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                #if defined(HOLD_CONTACT)
                    float2 uv : TEXCOORD0;
                #else
                    float4 section : TEXCOORD0;
                    float3 eye : TEXCOORD1;
                    float across : TEXCOORD2;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                #if defined(HOLD_CONTACT)
                    o.positionCS = TransformObjectToHClip(input.vertex);
                    o.uv = input.vertex.xy * 1.16;
                #else
                    float3 p = TransformWorldToView(TransformObjectToWorld(input.vertex));
                    float3 radial = mul((float3x3)UNITY_MATRIX_MV, input.radial);
                    float3 axis = mul((float3x3)UNITY_MATRIX_MV, input.axis);
                    float3 lateral = cross(radial * _Flow.x - p, axis);
                    o.across = dot(radial, lateral) * rsqrt(max(dot(lateral,lateral), 1e-8));
                    #if defined(HOLD_WATER)
                        p -= radial * (.094 * _Flow.x);
                    #endif
                    o.eye = -p;
                    // Only fan centres have zero scale. Interpolate cap depth
                    // separately from the width used to project the bevel rails.
                    o.section = float4(input.section, input.section.y == 0 ? 1. : 0.);
                    o.section.z *= input.section.y;
                    o.positionCS = mul(UNITY_MATRIX_P, float4(p, 1));
                #endif
                return o;
            }

            float Bell(float x) { return exp(-x*x); }
            float Ridge(float d, float width, float aa)
            {
                return (1-smoothstep(max(0., width-aa), width+aa, abs(d))) * min(1., 1.6*width/aa);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                bool gold = _Palette > 1.5;
                bool pink = _Palette > .5;
                half3 deep = gold ? half3(.2,.034,.002) : pink ? half3(.18,.002,.12) : half3(.009,.028,.26);
                half3 tint = gold ? half3(1.38,.51,.015) : pink ? half3(1.52,.025,.38) : half3(.001,.61,1.6);
                half3 light = gold ? half3(2.5,1.81,.57) : pink ? half3(2.37,1.12,1.73) : half3(1.04,2.32,2.38);
                half3 col;
                float alpha;
                #if defined(HOLD_CONTACT)
                    float r = length(i.uv);
                    float aa = max(.001, fwidth(r)*.7);
                    float rim = Ridge(r-1, .027, aa);
                    float outline = Ridge(r-.898, .009, aa);
                    float center = 1-smoothstep(.070-aa, .094+aa, r);
                    float edge = exp(-13*abs(r-.98));
                    col = deep*.11 + tint*(edge*.28+rim+.6*outline) + light*(.66*rim+1.42*center);
                    alpha = saturate((1-smoothstep(.24,1.06,r))*.64+edge*.55+rim+outline+center);
                #else
                    // Derivatives give flat faces even at a clipped or oblique end.
                    float3 E = normalize(i.eye);
                    float3 N = cross(ddx(i.eye), ddy(i.eye));
                    N *= rsqrt(max(dot(N,N), 1e-22));
                    if (dot(N,E) < 0) N = -N;
                    float key = saturate(.48 + .57*N.y - .24*N.x);
                    float d = i.section.x;
                    float remaining = _Span.y-d;
                    float around = i.section.z / max(.0001, i.section.y);
                    float rim = abs(frac(around*.5)*2-1);
                    bool cap = i.section.w > .0001;
                    #if defined(HOLD_WATER)
                        // Short chevrons circulate at a fixed cadence. Neither spacing nor
                        // phase depends on how far the player has already travelled.
                        const float size = .67;
                        float z = lerp(abs(i.across), rim, .42);
                        float u = d/_Flow.y - _Flow.z;
                        float slope = 3.35/_Flow.y;
                        float x = (frac(u+slope*.241*z+.5)-.5)/size;
                        float y = z/size;
                        float aa = max(.001, fwidth(u)*.67+max(.0005,fwidth(z))*.14)/size;
                        float mask = (1-smoothstep(.52,.96,y))*smoothstep(2./3.,1.,i.section.y);
                        float lip = Ridge(x, max(.001, .024-.010*y)*slope, aa);
                        float wake = (1-smoothstep(-aa,aa,x))*exp(min(0.,x)*(10+4*y));
                        col = deep*(.42+.42*key) + tint*(.008+.052*key+.11*z*z);
                        col *= 1-.32*Bell((x-.055)*13)*mask;
                        col += mask*(tint*(.31*wake+.29*Bell(x*15)) + light*(1.18*lip+.055*wake));
                        alpha = cap ? 0 : .96;
                    #else
                        float face = frac(around);
                        float fw = max(.001, fwidth(around)*.66);
                        float cut = Ridge(min(face,1-face), max(.014,fw*1.19), fw);
                        float border = Ridge(i.section.w,.035,max(.001,fwidth(i.section.w)*.65));
                        float endEdge = Ridge(_Span.z-d,.017,max(.001,fwidth(d)*.65));
                        if (cap)
                        {
                            float edge = 1 - i.section.w;
                            col = deep*(.45+.38*key) + tint*(.06+.18*edge*edge+.08*key);
                            col += (tint*.85+light*.30)*border;
                            alpha = .98;
                        }
                        else
                        {
                            float fres = pow(1-saturate(dot(N,E)), 3.);
                            float3 reflection = reflect(-E,N);
                            float sheen = Bell((reflection.y-.48+.21*reflection.x)*5);
                            float edge = rim*rim*rim*rim;
                            col = deep*(.14+.71*key) + tint*(.004+.134*key+.13*fres+.07*sheen);
                            col += light*(.025*sheen+.020*key*key) + tint*edge*(.38+.16*key);
                            col += (tint*1.14+light*.45)*(cut+.54*endEdge);
                            alpha = min(.98,.29+.19*key+.32*edge+cut+.62*endEdge);
                        }
                    #endif
                    // The preview window is a soft reveal, not a second endpoint.
                    alpha *= lerp(1., smoothstep(0.,.65,remaining), smoothstep(0.,.65,_Span.z-_Span.y));
                    float start = d-_Span.x;
                    float coupling = smoothstep(0., min(.98,.46*(_Span.y-_Span.x)), start);
                    alpha *= lerp(coupling, smoothstep(.92,1.74,start), _Flow.w);
                    col *= .83;
                #endif
                // Local highlight rolloff, without a full-screen bloom pass on the headset.
                col = 1-exp(-1.28*col);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    col = LinearToSRGB(col);
                #endif
                return half4(col, alpha*_BaseColor.a);
            }
            ENDHLSL
        }
    }
}
