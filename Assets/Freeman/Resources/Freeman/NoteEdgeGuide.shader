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

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Sides; // Left and right levels, red calibration lines, use measured bearings.
                float4 _LeftRay, _RightRay;
                float _Opacity;
                float _AnchorFraction, _InsetTan, _RadiusTan;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float3 profile : TEXCOORD0; // side, radius, calibration / bevel / crown
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                half level : TEXCOORD1;
                float sideDistance : TEXCOORD2;
                float2 profile : TEXCOORD3;
                half3 normal : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float ProjectBearing(float3 direction, float side)
            {
                float4 p = mul(UNITY_MATRIX_VP, float4(direction, 0));
                return p.w > .0001 ? clamp(p.x / p.w, -2.0, 2.0) : side * 2.0;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Keep the calibration strips and both markers in a single draw.
                if ((input.profile.z < 0) != (_Sides.z > 0))
                {
                    output.positionCS = float4(0, 0, .5, 1);
                    return output;
                }
                bool left = input.profile.x < 0;
                float side = left ? -1 : 1;
                output.level = left ? _Sides.x : _Sides.y;
                output.sideDistance = 1;
                float2 edges = float2(-1, 1);
                if (_Sides.w > 0)
                    edges = float2(ProjectBearing(_LeftRay.xyz, -1), ProjectBearing(_RightRay.xyz, 1));
                if (_Sides.z > 0)
                {
                    // Keep an off-screen line off-screen. Its disappearance is the measurement.
                    float x = (left ? edges.x : edges.y) + side * input.position.x * .009;
                    output.positionCS = float4(x, input.position.y * .24, .5, 1);
                    output.local = float2(input.position.x, 0);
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

                // Lift the crown towards each eye while the outer rim stays on
                // the original 5-degree tangent circle. Both eyes share the same cuts.
                output.local = input.position.xy;
                output.profile = input.profile.yz;
                output.normal = input.normal;
                float3 ray = axis + (outward * input.position.x + up * input.position.y
                                  - axis * input.position.z) * _RadiusTan;
                float2 xy = ray.xy * scale + ray.z * shift;
                // At the smallest calibration the two bases can overlap. When both
                // are visible, blend each half of the view only once.
                if (min(_Sides.x, _Sides.y) > 0)
                    output.sideDistance = side * (xy.x + ray.z * (edges.x + edges.y) * .5);
                output.positionCS = float4(xy * (output.level > 0 ? 1 : 0), -.5 * ray.z, -ray.z);
                return output;
            }

            float Ridge(float r, float center, float width, float pixel)
            {
                float d = abs(r - center);
                return (1 - smoothstep(max(0., width - pixel), width + pixel, d))
                     * min(1., 1.6 * width / pixel);
            }

            // Polished edges and a deeper, faceted face. Work in linear light.
            // All highlights are fixed to the small prism, with no travelling glints.
            half3 Ice(float2 p, float2 profile, half3 normal)
            {
                float r = profile.x;
                float pixel = max(.001, .55 * fwidth(r));
                float key = saturate(dot(normal, float3(-.38, .81, .45)));
                float sky = saturate(.47 + .59 * p.y - .18 * p.x);
                float3 reflected = reflect(float3(0, 0, -1), normal);
                float highlight = saturate(.54 * p.y - .34 * p.x + .74 * reflected.y);
                const half3 ink = half3(.002, .032, .035);
                const half3 jade = half3(.001, .52, .235);
                const half3 mint = half3(.028, .94, .60);
                const half3 frost = half3(.72, 1., .95);

                half3 col;
                if (profile.y > .5)
                {
                    // The three central facets pick up the sky at different angles.
                    float sheen = smoothstep(.18, .55, highlight);
                    col = ink + jade * (.045 + .19 * sky + .16 * reflected.y);
                    col += mint * (.14 * r * r + .18 * sheen);
                    col += frost * (.07 * sheen * sheen);
                }
                else
                {
                    // A deep channel separates the raised rails. Mirror the broad
                    // reflections across the field so both cues carry equal weight.
                    float rim = smoothstep(.74, .97, r);
                    float glint = pow(saturate(key), 6.);
                    float facet = .52 + .48 * sin(5.4 * p.x - 3.2 * p.y + 2.1 * reflected.x);
                    col = ink + jade * (.04 + .20 * rim + .15 * key);
                    col += mint * (.10 * sky + .38 * glint + .23 * facet * key);
                    col += frost * (.30 * glint * facet + .12 * highlight);
                }

                // Confine the two soft shoulders and their bright cores to the glass.
                float outer = abs(r - .87);
                float inner = abs(r - .64);
                col += mint * (.60 * exp2(-outer * 27.) + .40 * exp2(-inner * 24.));
                col += frost * ((.78 + .36 * sky) * Ridge(r, .87, .018, pixel)
                              + (.52 + .24 * sky) * Ridge(r, .64, .013, pixel));
                col += (mint * .52 + frost * .23) * Ridge(r, .992, .012, pixel);
                return saturate(col);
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
                half3 color = Ice(p, input.profile, input.normal);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    color = LinearToSRGB(color);
                #endif
                half alpha = _Opacity * coverage * input.level * step(0, input.sideDistance);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
