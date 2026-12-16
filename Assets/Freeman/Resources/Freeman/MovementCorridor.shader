Shader "Freeman/Movement Corridor"
{
    Properties
    {
        _HalfWidth ("Half width in metres", Float) = 0.875
        _ClipRect ("Room bounds in playfield space", Vector) = (-10000,-10000,10000,10000)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HalfWidth;
                float4 _ClipRect;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 data : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 data : TEXCOORD0;
                float2 floorXZ : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.floorXZ = input.positionOS.xz;
                output.data = input.data;
                return output;
            }

            float Band(float d, float radius, float aa)
            {
                return 1 - smoothstep(radius - aa, radius + aa, abs(d));
            }

            // Repeating open chevrons. The tip lies further along the trail than the wings.
            float Arrow(float across, float along, float size, float spacing, float aa)
            {
                float phase = frac((along + abs(across) * .56) / spacing) - .5;
                return Band(phase * spacing, size * .125, aa) * Band(across, size, aa);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 d = input.data;
                float x = d.x * _HalfWidth;
                float s = d.z;
                float3 aa = max(fwidth(float3(x,d.y,s)) * .65, .0005);
                clip(min(input.floorXZ - _ClipRect.xy, _ClipRect.zw - input.floorXZ));

                half glow, accent;
                if (d.y > .5)
                {
                    // Translucent side panels, with a light rim below eye level.
                    float h = d.y - 1;
                    float rim = h - .91;
                    float marks = Band(frac(s / .6) - .5, .014, aa.z / .6);
                    glow = .012 + .12 * pow(1 - saturate(h), 4) + .065 * Band(rim, .04, .04);
                    accent = .66 * Band(h - .014, .006, aa.y) + .44 * Band(rim, .0038, aa.y)
                         + marks * (.28 * Band(h - .055, .038, aa.y) + .36 * Band(h - .887, .018, aa.y));
                    glow *= 1 - smoothstep(.92, 1, h);
                }
                else if (d.y < -.5)
                {
                    // A horizontal sweep at a pivot signals rotation, not a step.
                    float offset = (d.y + 1.5) * .15;
                    glow = .065 * Band(offset, .002, .006);
                    accent = .7 * Arrow(offset, s, .051, .215, aa.z + aa.y * .15);
                }
                else
                {
                    float edge = _HalfWidth - abs(x);
                    glow = .018 + .12 * Band(edge, .015, .095);
                    accent = .72 * Band(edge - .015, .011, aa.x)
                         + .52 * Arrow(x, s, .145, .56, aa.z + .56 * aa.x);
                }
                half3 tint = lerp(half3(.018,.44,.51), half3(.24,1,.80), saturate(accent * 2));
                return half4(tint, saturate(glow + accent) * d.w);
            }
            ENDHLSL
        }
    }
}
