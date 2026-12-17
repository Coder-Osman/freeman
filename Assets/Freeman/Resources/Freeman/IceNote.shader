Shader "Freeman/Pure Ice"
{
    Properties
    {
        _BaseColor ("Tint and opacity", Color) = (1,1,1,1)
        _Ice ("Approach scale, hit, width, radius", Vector) = (1.1,0,1,.065)
        [HideInInspector] _ZWrite ("Write depth", Float) = 0
        [HideInInspector] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _Ice;
                float _ZWrite;
                float _Cull;
            CBUFFER_END
            struct Attributes
            {
                float3 vertex : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionWS = TransformObjectToWorld(input.vertex);
                o.positionCS = TransformWorldToHClip(positionWS);
                half3 rgb = input.color.rgb;
                half alpha = input.color.a * _BaseColor.a;
                half d = saturate((_Ice.x - 1.1) * .25);
                half charge = pow(1.0h - d, 6.0h);
                // Ease in the outer white edge. Keep the final closure and misses unchanged.
                half entry = smoothstep(.08h, .65h, d);
                half white = _Ice.y * lerp(.94h, .90h, _BaseColor.a);
                if (input.uv.y > 1.5)
                {
                    // The closing rim is independent of the body's depth and specular response.
                    alpha *= _BaseColor.a * (.57h + .43h * charge);
                    if (input.uv.y > 2.5) alpha *= .32h; // Soft shoulders only.
                    else alpha *= 1.0h - .45h * entry;
                }
                else if (input.uv.y > .5)
                {
                    // Fade the halo at grazing angles so its flat outer skirt
                    // doesn't protrude beyond the bevel in a side view.
                    white *= .78h; // A faint blue/pink halo keeps Tap and Flick distinct.
                    half3 axis = TransformObjectToWorldDir(half3(0, 0, 1));
                    half facing = abs(dot(axis, GetWorldSpaceNormalizeViewDir(positionWS)));
                    alpha *= smoothstep(.05h, .82h, facing) * (.28h + .05h * charge + .04h * _Ice.y);
                }
                else
                {
                    // Broad, per-eye highlights confined to the solid shell. No
                    // animated scan line, star sprites or post-processing pass.
                    if (_ZWrite > .5)
                    {
                        half3 normalWS = TransformObjectToWorldNormal(input.normal);
                        half3 eye = GetWorldSpaceNormalizeViewDir(positionWS);
                        half grazing = 1.0h - saturate(abs(dot(normalWS, eye)));
                        half3 reflected = reflect(-eye, normalWS);
                        half key = saturate(dot(reflected, half3(-.56h,.67h,.49h)));
                        rgb += .13h * grazing * grazing + .17h * pow(key, 12.0h);
                    }
                    // The bright bevel beneath this line shows through an alpha-only fade.
                    if (input.uv.y < -.5) rgb *= 1.0h - .32h * entry;
                }
                // Keep the whole successful hit, including the halo, white as it fades.
                rgb = lerp(rgb, half3(1,1,1), white);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb = SRGBToLinear(saturate(rgb));
                #endif
                o.color = half4(rgb, saturate(alpha));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return i.color;
            }
            ENDHLSL
        }
    }
}
