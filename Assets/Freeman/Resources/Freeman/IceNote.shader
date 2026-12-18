Shader "Freeman/Pure Ice"
{
    Properties
    {
        _BaseColor ("Tint and opacity", Color) = (1,1,1,1)
        _Ice ("Approach scale, hit, width, radius", Vector) = (1.1,0,1,.065)
        [HideInInspector] _Gold ("Simultaneous heads", Float) = 0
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
                float _Gold;
                float _ZWrite;
                float _Cull;
            CBUFFER_END
            struct Attributes
            {
                float3 vertex : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half3 goldColor : TEXCOORD1;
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
                half3 rgb = lerp(input.color.rgb, input.goldColor, _Gold);
                half alpha = input.color.a * _BaseColor.a;
                half d = saturate((_Ice.x - 1.1) * .25);
                half progress = 1.0h - d;
                half charge = pow(progress, 6.0h);
                // Both lips of the target share one ramp. At 50% and 75% it
                // reaches .1875 and .4921875. Ease the last 8% to a level finish.
                half finish = saturate((progress - .92h) / .08h);
                half rim = .5h * progress * progress * (1.0h + progress)
                    + .2h * finish * finish * (1.0h - finish);
                half white = _Ice.y * lerp(.94h, .90h, _BaseColor.a);
                if (input.uv.y > 1.5)
                {
                    // Preserve the original exposure and sharpness of the closing line.
                    alpha *= _BaseColor.a * (.57h + .43h * charge);
                    if (input.uv.y > 2.5) alpha *= .32h; // Soft shoulders only.
                }
                else if (input.uv.y > .5)
                {
                    // Fade the halo at grazing angles so its flat outer skirt
                    // doesn't protrude beyond the bevel in a side view.
                    white *= .78h; // Keep the halo softer than the shell.
                    half3 axis = TransformObjectToWorldDir(half3(0, 0, 1));
                    half facing = abs(dot(axis, GetWorldSpaceNormalizeViewDir(positionWS)));
                    alpha *= smoothstep(.05h, .82h, facing) * (.28h + .05h * charge + .04h * _Ice.y);
                    // Delay the bright halo peaks over the two lips as well.
                    alpha *= lerp(.08h, 1.0h, rim);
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
                        half3 reflection = lerp(half3(1,1,1), half3(1,.78h,.38h), _Gold);
                        rgb += reflection * (.13h * grazing * grazing + .17h * pow(key, 12.0h));
                    }
                    // Start with one colour across the trim and underlying glass.
                    // The solid shell keeps its coverage. Fade in the thin inlays
                    // to avoid blending the same translucent base colour twice.
                    if (input.uv.y < -.5 && rim < 1.0h)
                    {
                        if (_ZWrite < .5h) alpha *= rim;
                        half3 glass = _BaseColor.r > _BaseColor.b
                            ? half3(.49h, .08h, .245h) : half3(.055h, .29h, .47h);
                        glass = lerp(glass, half3(.46h, .274h, .039h), _Gold);
                        half face = smoothstep(-.06h, .095h, -input.vertex.z);
                        rgb = lerp(glass * (.70h + .30h * face), saturate(rgb), rim);
                    }
                }
                // The flash only partially covers the facets and halo. Remove the
                // underlying gold on hit so even the softer edges stay neutral.
                if (_Gold > .5h && _Ice.y > .5h) rgb = Luminance(saturate(rgb)).xxx;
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
