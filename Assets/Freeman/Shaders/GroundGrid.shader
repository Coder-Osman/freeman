Shader "Freeman/Ground Grid"
{
    Properties
    {
        _BaseColor ("Grid color", Color) = (0.22, 0.29, 0.39, 0.28)
        _Cells ("Cells per side", Float) = 7
        _Spacing ("Cell spacing (metres)", Float) = 0.75
        _LineWidth ("Line width (metres)", Float) = 0.008
        _FadeDistance ("Fade distance (metres)", Float) = 12
        _CornerRadius ("Clip corner radius", Float) = 0
        _ClipRect ("Visible grid bounds", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Cells, _Spacing, _LineWidth, _FadeDistance;
                float _CornerRadius;
                float4 _ClipRect;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 gridPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                // The 10 m Unity plane's UV axes run opposite to the playfield.
                output.gridPosition = (input.positionOS.xz * .1 + .5) * _Cells;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.gridPosition;
                float2 normalizedGrid = uv / _Cells;
                float2 clearance = min(normalizedGrid - _ClipRect.xy, _ClipRect.zw - normalizedGrid);
                float2 corner = max(_CornerRadius - clearance, 0);
                clip(_CornerRadius * _CornerRadius - dot(corner, corner));
                float2 derivative = max(fwidth(uv), 0.0001);
                float2 distanceToLine = abs(frac(uv - 0.5) - 0.5);
                float halfWidth = _LineWidth / _Spacing * 0.5;
                float2 coverage = 1 - smoothstep(halfWidth, halfWidth + derivative, distanceToLine);
                float grid = max(coverage.x, coverage.y);
                float distanceFade = 1 - smoothstep(_FadeDistance * 0.35, _FadeDistance,
                    distance(input.positionWS.xz, GetCameraPositionWS().xz));
                return half4(_BaseColor.rgb, _BaseColor.a * grid * distanceFade);
            }
            ENDHLSL
        }
    }
}
