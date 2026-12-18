Shader "Freeman/Entrance"
{
    Properties { [NoScaleOffset] _MainTex ("Glyph distances", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float4 data : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float4 data : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.color = input.color;
                o.data = input.data;
                o.data.z = round(input.data.z * 255);
                return o;
            }

            // Premultiplied coverage for solid ice, additive for the light
            // around it. No camera post-processing or opaque video backdrop.
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.data.xy;
                half kind = round(i.data.z), light = i.data.w;
                half3 tint = i.color.rgb;
                half3 mid = sqrt(tint);
                half3 ice = lerp(mid, 1, .74h);
                half3 rgb;
                half alpha;
                if (kind < 5.5h)
                {
                    float2 tile = float2(fmod(kind, 3), floor(kind / 3));
                    float2 st = (tile + uv) / float2(3, 2);
                    half d = (SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, st, 0).r - .5h) * 44;
                    half aa = clamp(fwidth(d) * .5h, .48h, 3.h);
                    half r = abs(d);
                    half inside = smoothstep(-aa, aa, d);
                    half rim = 1 - smoothstep(1.6h - aa, 1.6h + aa, r);
                    half edge = exp2(-.33h * r);
                    half glow = saturate(exp2(-.14h * r) - .105h);
                    half slope = saturate(dot(uv - .5, float2(.56, 1.1)) + .5);
                    half grad = 2 * abs(slope - .5h);
                    half shine = smoothstep(.34h,.37h,slope) * (1 - smoothstep(.37h,.56h,slope));
                    half3 core = half3(.012,.026,.060) + tint * (.12h + grad * grad * .55h) + mid * shine * .19h;
                    core = lerp(core, ice, light);
                    rgb = core * inside + tint * (.48h * edge + .53h * glow) + ice * rim * .99h;
                    alpha = saturate(inside + rim);
                }
                else if (kind < 6.5h) // 19-unit side walls
                {
                    rgb = tint * (.14h + .46h * light) + mid * (.22h * smoothstep(.79h,1.h,uv.y));
                    alpha = 1;
                }
                else if (kind < 7.5h) // Closing rail
                {
                    half r = 2 * abs(uv.y - .5);
                    half aa = min(.65h, fwidth(r) + .09h);
                    half stripe = 1 - smoothstep(.16h-aa, .16h+aa, r);
                    rgb = tint * exp2(-4 * r) + ice * stripe;
                    alpha = stripe;
                }
                else if (kind < 8.5h) // Ice chip facets
                {
                    rgb = tint * light;
                    alpha = 0;
                }
                else // Contact pulse
                {
                    float2 p = 2 * uv - 1;
                    rgb = mid * saturate(exp2(-5 * dot(p,p)) - .032h);
                    alpha = 0;
                }
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb = SRGBToLinear(saturate(rgb));
                #endif
                return half4(rgb, alpha) * i.color.a;
            }
            ENDHLSL
        }
    }
}
