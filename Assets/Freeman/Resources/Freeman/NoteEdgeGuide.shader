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
                float4 _TriangleInk; // Premultiplied.
                float _AnchorFraction, _InsetTan, _RadiusTan;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                half level : TEXCOORD1;
                float sideDistance : TEXCOORD2;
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
                output.sideDistance = 1;
                float2 edges = float2(-1, 1);
                if (_Sides.w > 0)
                    edges = float2(ProjectBearing(_LeftRay.xyz, -1), ProjectBearing(_RightRay.xyz, 1));
                float t = input.position.z;
                if (_Sides.z > 0)
                {
                    // Keep an off-screen line off-screen. Its disappearance is the measurement.
                    float x = (left ? edges.x : edges.y) + side * (2 * t - 1) * .009;
                    output.positionCS = float4(x, input.position.y * .24, .5, 1);
                    output.local = float2(2 * t - 1, 0);
                    return output;
                }

                // Anchor each marker in this eye's visible span, then rotate it inward.
                edges = clamp(edges, -1, 1);
                float anchor = lerp(edges.x, edges.y, left ? _AnchorFraction : 1 - _AnchorFraction);
                float2 scale = float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);
                float2 shift = float2(UNITY_MATRIX_P._m02, UNITY_MATRIX_P._m12);
                float2 axisXY = (float2(anchor, 0) + shift) / scale;
                float delta = -side * _InsetTan;
                axisXY.x = (axisXY.x + delta) / (1 - axisXY.x * delta);
                float3 axis = normalize(float3(axisXY, -1));
                float3 up = normalize(float3(0, 1, axisXY.y));
                float3 outward = side * cross(axis, up);

                // Only rasterize a small quad tangent to the viewing direction.
                // Leave room for antialiasing around the unit circumcircle.
                output.local = float2(2 * t - 1, input.position.y) * 1.2;
                float3 ray = axis + (outward * output.local.x + up * output.local.y) * _RadiusTan;
                float2 xy = ray.xy * scale + ray.z * shift;
                // At the smallest calibration the two bases can overlap. When both
                // are visible, blend each half of the view only once.
                if (min(_Sides.x, _Sides.y) > 0)
                    output.sideDistance = side * (xy.x + ray.z * (edges.x + edges.y) * .5);
                output.positionCS = float4(xy * (output.level > 0 ? 1 : 0), -.5 * ray.z, -ray.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Sides.z > 0)
                {
                    half core = 1 - smoothstep(.60h, .86h, abs(input.local.x));
                    return half4(lerp(.08h, 1.0h, core), .01h, .015h, 1);
                }
                // In the tangent plane the vertices are (R, 0) and
                // (-R/2, ±sqrt(3)R/2). The local +X axis always points outward.
                float2 p = input.local;
                float d = max(-p.x, .5 * p.x + .8660254 * abs(p.y)) - .5;
                half coverage = saturate(.5 - d / max(fwidth(d), 1e-6));
                return _TriangleInk * (coverage * input.level * step(0, input.sideDistance));
            }
            ENDHLSL
        }
    }
}
