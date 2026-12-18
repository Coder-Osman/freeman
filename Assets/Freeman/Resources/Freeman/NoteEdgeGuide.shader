Shader "Freeman/Note Edge Guide"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" "DisableBatching"="True" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Sides; // Left, right, red calibration lines, use measured bearings.
                float4 _LeftRay, _RightRay;
                float4 _Band; // Outer and fade fractions of the view, peak opacity.
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half intensity : TEXCOORD0;
                float3 arrow : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float ProjectBearing(float3 direction, float side)
            {
                float4 p = mul(UNITY_MATRIX_VP, float4(direction, 0));
                return p.w > .0001 ? clamp(p.x / p.w, -2.0, 2.0) : side * 2.0;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                bool left = input.position.x < 0;
                float side = left ? -1 : 1;
                float enabled = left ? _Sides.x : _Sides.y;
                float2 edges = float2(-1, 1);
                if (_Sides.w > 0)
                    edges = float2(ProjectBearing(_LeftRay.xyz, -1), ProjectBearing(_RightRay.xyz, 1));
                float2 size = _ScaledScreenParams.xy;
                float t = input.position.z;
                if (_Sides.z > 0)
                {
                    // Keep an off-screen line off-screen. Its disappearance is the measurement.
                    float x = (left ? edges.x : edges.y) + side * (2 * t - 1) * .009;
                    output.positionCS = float4(x, input.position.y * .24, .5, 1);
                    output.intensity = 2 * t - 1;
                    output.arrow = 0;
                    return output;
                }

                // Measure both sections across the calibrated view. Draw past
                // the measured edge at the same opacity to avoid a visible seam.
                edges = clamp(edges, -1, 1);
                float edge = left ? edges.x : edges.y;
                float span = max(edges.y - edges.x, .001);
                float fadeWidth = span * _Band.y;
                float inner = edge - side * (span * _Band.x + fadeWidth);
                float x = lerp(inner, side, t);
                output.positionCS = float4(float2(x, input.position.y) * enabled, .5, 1);
                // Clamp after interpolation to keep the outer band at peak opacity.
                output.intensity = (x - inner) * side / fadeWidth;
                float inset = (edge - x) * side * .5 - .025 * span * .5;
                output.arrow = float3(inset * size.x, input.position.y * .5 * size.y,
                                      .022 * min(size.x * span * .5, size.y));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Sides.z > 0)
                {
                    half core = 1 - smoothstep(.60h, .86h, abs(input.intensity));
                    return half4(lerp(.08h, 1.0h, core), .01h, .015h, 1);
                }
                half alpha = saturate(input.intensity) * _Band.z;
                // Signed pixel distance to the triangle. Outline the outside only,
                // keeping the same opacity for the triangle and its outline.
                float d = min((input.arrow.x - abs(input.arrow.y)) * .707107, input.arrow.z - input.arrow.x);
                float width = clamp(input.arrow.z * .1, 1.5, 3.5);
                half outline = saturate(d + width + .5) - saturate(d + .5);
                half white = alpha * (1.0h - .97h * outline);
                return half4(white, white, white, alpha);
            }
            ENDHLSL
        }
    }
}
