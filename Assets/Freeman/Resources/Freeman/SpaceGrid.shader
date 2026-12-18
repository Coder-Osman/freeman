Shader "Freeman/Space Grid"
{
    Properties
    {
        _Dimensions ("Width, height and floor flag", Vector) = (6, 3.5, 0, 0)
        _Workshop ("Workshop backdrop", Float) = 0
        _ShowSky ("Transparent entry walls", Float) = 0
        _Passthrough ("Entry passthrough", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-20" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Dimensions;
                float _Workshop, _ShowSky, _Passthrough;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 metres : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.metres = (input.positionOS.xy + .5) * _Dimensions.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.metres;
                float2 aa = max(.66 * fwidth(p), .0006);
                float2 edge = min(p, _Dimensions.xy - p);
                float2 gap = abs(frac(p * 2 + .5) - .5) * .5;
                float2 strokes = (1 - smoothstep(.003 - aa, .003 + aa, gap)) * saturate(.006 / aa);
                half lattice = max(strokes.x, strokes.y);
                half junction = 1 - smoothstep(.006, .012 + min(aa.x, aa.y), length(gap));
                float2 rim = 1 - smoothstep(.006 - aa, .006 + aa, edge);
                half seam = max(rim.x, rim.y);
                half ground = _Dimensions.z;
                half fade = lerp(1 - smoothstep(2.35, 3.5, p.y), 1, ground);
                half glow = 1 - smoothstep(0, .55, lerp(p.y, min(edge.x, edge.y), ground));
                half3 color = half3(.0016,.0025,.004) + ground * .0025 + glow * half3(.002,.006,.009);
                color = lerp(color, half3(.054,.067,.081), lattice * .82);
                color = lerp(color, half3(.13,.19,.23), junction);
                color = lerp(color, half3(.09,.24,.25), seam * .72);
                half open = max(_Workshop, _ShowSky * (1 - ground));
                half alpha = lerp(1, .04 + .52 * lattice + .4 * junction + .6 * seam, open);
                // Preserve the grid lines without covering the camera feed with the entry floor.
                alpha = lerp(alpha, .52 * lattice + .4 * junction + .6 * seam, _Passthrough);
                return half4(color, saturate(alpha) * fade);
            }
            ENDHLSL
        }
    }
}
