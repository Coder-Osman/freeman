Shader "Freeman/Movement Guide"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" "DisableBatching"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Attributes
            {
                float3 tip : POSITION;
                float4 corner : TEXCOORD0;
                float3 back : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 top : TEXCOORD0;
                float4 bottom : TEXCOORD1;
                float2 pixel : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Clip each arm before the perspective divide so a user turning
            // through an arrow never sees its behind-eye half mirrored.
            float4 ProjectArm(float4 a, float4 b, float2 scale)
            {
                float nearW = max(_ProjectionParams.y, .0001);
                if (max(a.w, b.w) < nearW) return 0;
                if (a.w < nearW) a = lerp(a, b, (nearW - a.w) / (b.w - a.w));
                if (b.w < nearW) b = lerp(b, a, (nearW - b.w) / (a.w - b.w));
                return float4(a.xy / a.w * scale, b.xy / b.w * scale);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float4 tip = TransformObjectToHClip(input.tip);
                float3 up = float3(0, input.corner.z, 0);
                float4 top = TransformObjectToHClip(input.back + up);
                float4 bottom = TransformObjectToHClip(input.back - up);
                float2 scale = _ScaledScreenParams.xy * .5;
                o.top = ProjectArm(tip, top, scale);
                o.bottom = ProjectArm(tip, bottom, scale);
                bool hideTop = max(tip.w, top.w) < _ProjectionParams.y;
                bool hideBottom = max(tip.w, bottom.w) < _ProjectionParams.y;
                if (hideTop) o.top = o.bottom;
                if (hideBottom) o.bottom = o.top;
                float2 lo = min(min(o.top.xy, o.top.zw), min(o.bottom.xy, o.bottom.zw));
                float2 hi = max(max(o.top.xy, o.top.zw), max(o.bottom.xy, o.bottom.zw));
                // A 12 pixel stroke on the reference 1280 x 720 canvas, independent of depth.
                float pad = _ScaledScreenParams.y / 120.0 + 1;
                o.pixel = lerp(lo - pad, hi + pad, input.corner.xy);
                o.positionCS = float4(o.pixel / scale, .5, 1);
                if (hideTop && hideBottom) o.positionCS = float4(2, 2, .5, 1);
                half alpha = input.corner.w;
                half3 rgb = half3(8.0 / 15.0, 1, .8) * alpha;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    rgb = SRGBToLinear(rgb);
                #endif
                o.color = half4(rgb, alpha);
                return o;
            }

            float ArmDistance(float2 p, float4 ends)
            {
                float2 offset = p - ends.xy;
                float2 arm = ends.zw - ends.xy;
                float t = saturate(dot(offset, arm) / max(dot(arm, arm), .00001));
                return length(offset - t * arm);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float d = min(ArmDistance(input.pixel, input.top), ArmDistance(input.pixel, input.bottom));
                return input.color * saturate(_ScaledScreenParams.y / 120.0 + .5 - d);
            }
            ENDHLSL
        }
    }
}
