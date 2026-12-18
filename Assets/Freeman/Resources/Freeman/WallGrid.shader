Shader "Freeman/Wall Grid"
{
    Properties
    {
        _Wall ("Width, height, cell spacing and score height", Vector) = (6,3.5,.7,2.55)
        _Unit ("Score layout unit", Float) = .003
        _Lobby ("Lobby title", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-15" }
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
                float4 _Wall;
                float _Unit, _Lobby;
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
                output.metres = (input.positionOS.xy + float2(0,.5)) * _Wall.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.metres;
                float2 aa = max(fwidth(p) * .65, .0006);
                float2 d = abs(frac(p / _Wall.z + .5) - .5) * _Wall.z;
                float2 lines = 1 - smoothstep(.003 - aa, .003 + aa, d);
                float2 weight = saturate(.005 / aa);
                half grid = max(lines.x * weight.x, lines.y * weight.y);
                half junction = 1 - smoothstep(.006, .014 + min(aa.x,aa.y), length(d));
                float edge = _Wall.x * .5 - abs(p.x);
                half seam = 1 - smoothstep(.005 - aa.x, .005 + aa.x, edge);
                half base = 1 - smoothstep(.007 - aa.y, .007 + aa.y, abs(p.y - .035));
                half rim = max(seam, base);
                half haze = 1 - smoothstep(0, .48, min(edge, p.y));
                half opacity = .035 + .20 * grid + .24 * junction + .42 * rim + .08 * haze;
                half3 color = lerp(half3(.018,.075,.15), half3(.19,.46,.72), saturate(grid + junction));
                color = lerp(color, half3(.25,.85,.93), rim);
                // The display shares its scale with the wall text, even in narrow rooms.
                float2 q = (p - float2(0, _Wall.w)) / _Unit;
                float2 px = aa / _Unit;
                float2 mask = 1 - smoothstep(lerp(float2(432,88),float2(264,86),_Lobby),
                    lerp(float2(520,142),float2(360,133),_Lobby),abs(q));
                half back = mask.x * mask.y;
                half divider = (1 - _Lobby) * (1 - smoothstep(1, 1 + aa.x / _Unit, min(abs(q.x + 207), abs(q.x - 193)))) *
                               (1 - smoothstep(34, 75, abs(q.y)));
                half rule = (1 - smoothstep(1.5 - px.y, 1.5 + px.y, abs(q.y + 77))) *
                            (1 - smoothstep(lerp(370,224,_Lobby), lerp(500,308,_Lobby), abs(q.x)));
                color = lerp(color, half3(.005,.017,.036), back);
                color = lerp(color, half3(.22,.54,.63), divider);
                color = lerp(color, q.x < lerp(193,52,_Lobby) ? half3(.28,.61,.99) : half3(.16,.95,.72), .78 * rule);
                opacity = lerp(opacity, .83, back);
                return half4(color, saturate(opacity) * smoothstep(0, .55, _Wall.y - p.y));
            }
            ENDHLSL
        }
    }
}
