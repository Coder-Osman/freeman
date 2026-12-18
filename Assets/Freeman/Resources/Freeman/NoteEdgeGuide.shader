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
                float4 _Sides; // Left and right levels, red calibration lines, use measured bearings.
                float4 _LeftRay, _RightRay;
                float4 _Band; // Outer and fade fractions of the view, peak opacity, tan(dot radius).
                float4 _Dot; // Premultiplied ink, replacing the white under the dot.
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
                float4 cone : TEXCOORD1;
                half level : TEXCOORD2;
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
                output.level = left ? _Sides.x : _Sides.y;
                float2 edges = float2(-1, 1);
                if (_Sides.w > 0)
                    edges = float2(ProjectBearing(_LeftRay.xyz, -1), ProjectBearing(_RightRay.xyz, 1));
                float t = input.position.z;
                if (_Sides.z > 0)
                {
                    // Keep an off-screen line off-screen. Its disappearance is the measurement.
                    float x = (left ? edges.x : edges.y) + side * (2 * t - 1) * .009;
                    output.positionCS = float4(x, input.position.y * .24, .5, 1);
                    output.intensity = 2 * t - 1;
                    output.cone = 0;
                    return output;
                }

                // Measure both sections across the calibrated view. Draw past
                // the measured edge at the same opacity to avoid a visible seam.
                edges = clamp(edges, -1, 1);
                float edge = left ? edges.x : edges.y;
                float span = max(edges.y - edges.x, .001);
                float fadeWidth = span * _Band.y;
                float center = edge - side * span * _Band.x;
                float inner = center - side * fadeWidth;

                // Reconstruct this eye's rays at unit depth, including lens shift.
                // The dot is a cone about the ray through the band junction at mid-height.
                float2 scale = float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);
                float2 shift = float2(UNITY_MATRIX_P._m02, UNITY_MATRIX_P._m12);
                float2 axisXY = (float2(center, 0) + shift) / scale;
                float3 axis = normalize(float3(axisXY, -1));
                // A narrow calibration can make the dot wider than the gradient.
                // Bound the projected cone so the quad does not crop it.
                float reach = abs(scale.x) * _Band.w * (1 + dot(axisXY, axisXY))
                            / max(.001, 1 - length(axisXY) * _Band.w);
                float limit = center - side * max(fadeWidth, reach);
                float x = lerp(clamp(limit, -1, 1), side, t);
                float2 xy = float2(x, input.position.y);
                output.positionCS = float4(xy * (output.level > 0 ? 1 : 0), .5, 1);
                output.intensity = (x - inner) * side / fadeWidth;
                float3 ray = float3((xy + shift) / scale, -1);
                output.cone = float4(cross(ray, axis), dot(ray, axis) * _Band.w);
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
                // The perpendicular component reaches the cone at tan(angular radius)
                // times the axial distance. Smooth only the outer pixel of the dot.
                float radius = max(0, input.cone.w);
                float d = dot(input.cone.xyz, input.cone.xyz) - radius * radius;
                half coverage = saturate(.5 - d / max(fwidth(d), 1e-6));
                half white = saturate(input.intensity) * _Band.z;
                // Fade the composed, premultiplied result once for each side.
                return lerp(white.xxxx, _Dot, coverage) * input.level;
            }
            ENDHLSL
        }
    }
}
