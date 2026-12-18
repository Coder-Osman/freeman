Shader "Freeman/Gyroscope ice"
{
    Properties
    {
        _Recess ("Recess", Vector) = (0, .002, .015, 1)
        _Body ("Body", Vector) = (.002, .41, 1, 1)
        _Bevel ("Bevel", Vector) = (.033, .72, 1, 1)
        _Reflection ("Reflection", Vector) = (.35, .92, 1, 1)
        _Pearl ("Pearl", Vector) = (.63, .96, 1, 1)
        _SurfaceBloom ("Local light return", Range(0,2)) = 1
        _Centre ("Centre and inverse scale", Vector) = (0, 0, 0, 1)
        _Light ("Opacity and flash", Vector) = (1, 0, 0, 0)
        [HideInInspector] _DepthWrite ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite [_DepthWrite]
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Centre;
                half4 _Recess, _Body, _Bevel, _Reflection, _Pearl;
                half _SurfaceBloom;
                float4 _Light;
            CBUFFER_END
            struct Attributes
            {
                float3 pos : POSITION;
                float3 normal : NORMAL;
                half4 finish : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
                half4 finish : TEXCOORD2;
                float depth : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(v.pos);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.finish = v.finish;
                o.depth = (v.pos.z-.11)/1.45+.11;
                return o;
            }
            // Integrate narrow reflections over the pixel footprint. A highlight on
            // the shaft can otherwise blink on and off as it moves between pixels.
            float Glint(float d,float sharpness)
            {
                float width = fwidth(d);
                float scale = rcp(1+sharpness*width*width/6);
                return sqrt(scale)*exp(-sharpness*scale*d*d);
            }
            float3 Suspension(float3 n,float3 r,float rim,float3 finish,float depth)
            {
                float key = saturate(.47+.43*n.y-.31*n.x);
                float a = dot(r,normalize(float3(.82,-.32,.28)))+.15;
                float b = dot(r,normalize(float3(.22,.84,.5)))-.21;
                float glint = .60*Glint(a,95)+.82*Glint(a,1800)+.48*Glint(b,530);
                float window = smoothstep(.14,.86,r.y)*(.42+.55*pow(abs(r.x),4));
                float3 rgb = 1.6*_Recess.rgb+1.15*_Body.rgb*finish.x*(.16+.77*key);
                rgb += finish.z*(lerp(_Body.rgb,_Bevel.rgb,.45)*(window+.52*rim)+_Reflection.rgb*glint);
                float3 inlay = lerp(1.54*_Body.rgb,2.2*_Pearl.rgb,smoothstep(.32,1.22,finish.y));
                rgb += 1.25*finish.y*inlay*(.70+.44*key);
                // The web lens adds the filtered inlay light back before exposure.
                // Approximate the tight lobe with the facing facet and the wider
                // lobe with the colour of the adjacent bevel, separately per eye.
                float nearSide = smoothstep(-1.5,.47,depth);
                rgb *= lerp(.35,1.,nearSide);
                float3 tight = rgb*(.25+.27*finish.y);
                float3 wide = lerp(_Body.rgb,_Bevel.rgb,.58)*(.095+.12*finish.z+.052*rim);
                float3 scatter = .72*tight+wide*lerp(.61,1.,nearSide);
                return rgb+_SurfaceBloom*(scatter*float3(1.18,1.10,1.22)+.54*finish.y*_Pearl.rgb);
            }

            float3 Flywheel(float3 r,float rim,float z,float4 finish)
            {
                const float3 tint = float3(1.,.43,.032);
                if (finish.a>2.5) return (.32*finish.rgb+.024*tint)*.52;
                if (finish.a>1.5)
                {
                    float3 foil = finish.rgb*(.39+.61*smoothstep(-.08,-.05,z));
                    return foil+_SurfaceBloom*(.48*foil+.33*_Pearl.rgb);
                }
                float key = pow(saturate(dot(r,normalize(float3(-.7,.84,.62)))),12.);
                float strip = pow(saturate(1.-abs(dot(r,normalize(float3(.64,.24,.74)))-.18)),16.);
                float wall = 1.-smoothstep(.035,.08,z);
                float3 rgb = finish.rgb*(1.-wall*.59)+tint*(.15*rim+.15*strip);
                rgb += float3(1.,.78,.38)*key*(.7+wall)+tint*.028*(1.-wall*.68);
                rgb *= .36+.64*smoothstep(.028,.088,abs(z+.016));
                rgb += tint*Glint(z+.033,430.*430.)*(.075+.44*strip);
                // Light from the two rims reaches the side wall without filling its groove.
                float lips = smoothstep(.024,.088,abs(z+.016));
                float3 bounce = lerp(.024*tint,.34*tint+.05*_Pearl.rgb,lips);
                // Let the broad rear facet and radial seams show through the gold.
                float rear = 1.-smoothstep(-.144,-.09,z);
                return rgb+_SurfaceBloom*(.46*rgb+bounce*(1.-.69*rear));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 e = normalize(-TransformWorldToView(i.world));
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_V,i.normal));
                if (dot(e,n)<0) n=-n;
                float3 r = reflect(-e,n);
                float rim = pow(1-saturate(dot(e,n)),3);
                float3 offset = mul((float3x3)UNITY_MATRIX_V,(i.world-_Centre.xyz)*_Centre.w);
                float3 rgb;
                if (i.finish.a<.5)
                    rgb = Suspension(n,r,rim,i.finish.rgb,dot(offset,e)*(9.2/(5.2*4.9)));
                else
                    rgb = 1.144*Flywheel(r,rim,i.depth,i.finish);

                // One reflection climbs the assembly as the score wave leaves the pivot.
                float age = _Light.z;
                float front = ((offset.y+2.76)/(1.55*4.9)-4.9*age)/.19;
                float hit = step(0,age)*exp(-front*front)*(1-smoothstep(.06,.22,age));
                rgb += hit*(.31+.55*rim)*float3(.75,1.22,1.82)+.28*_Light.y*rim*_Pearl.rgb;

                // Local exposure only. The rest of the score canvas keeps its own transfer.
                float3 color = pow(saturate(1-exp(-1.28*rgb)),.51);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color = SRGBToLinear(color);
                #endif
                return half4(color,_Light.x*(i.finish.a>2.5?.53:1.));
            }
            ENDHLSL
        }
    }
}
