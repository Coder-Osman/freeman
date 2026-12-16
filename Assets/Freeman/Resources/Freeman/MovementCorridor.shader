Shader "Freeman/Movement Corridor"
{
    Properties
    {
        _HalfWidth ("Half width in metres", Float) = 0.875
        _EyeHeight ("Reference eye height", Float) = 1.65
        _WallHeight ("Wall height", Float) = 2.11
        _WallData ("Wall lengths and chevron intensities", Vector) = (1,1,1,1)
        _CornerRadius ("Clip corner radius", Float) = 0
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
                float _EyeHeight;
                float _WallHeight;
                float4 _WallData;
                float _CornerRadius;
                float4 _ClipRect;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 data : TEXCOORD0;
                float2 arrow : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 data : TEXCOORD0;
                float2 floorXZ : TEXCOORD1;
                float arrow : TEXCOORD2;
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
                output.arrow = input.arrow.x;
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

            // Distance to the two rounded arms of a chevron. Along increases
            // toward the tip on either side of the corridor and in either turn.
            float Chevron(float across, float along, float height)
            {
                float2 p = float2(height * .42 - along, abs(across));
                float2 arm = float2(.84, 1) * height;
                return length(p - arm * saturate(dot(p, arm) / dot(arm, arm)));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 d = input.data;
                float x = d.x * _HalfWidth;
                float s = d.z;
                float3 aa = max(fwidth(float3(x,d.y,s)) * .65, .0005);
                float2 clearance = min(input.floorXZ - _ClipRect.xy, _ClipRect.zw - input.floorXZ);
                float2 corner = max(_CornerRadius - clearance, 0);
                clip(_CornerRadius * _CornerRadius - dot(corner, corner));

                half glow = 0, accent = 0;
                if (d.y > .5)
                {
                    float h = (d.y - 1) * _WallHeight;
                    float eye = h - _EyeHeight;
                    float edge = abs(eye) - .325;
                    float lineAA = aa.y * _WallHeight;
                    float2 wall = d.x < 0 ? _WallData.xz : _WallData.yw;
                    wall.y *= saturate(input.arrow / max(d.w, .0001));
                    float mark = Chevron(eye, (frac(s / .49) - .5) * .49, .126);
                    glow = .09 * Band(h, .04, .12) + .025 * Band(eye, .24, .15)
                         + .06 * Band(edge, .009, .052) + .09 * wall.y * Band(mark, .012, .045);
                    accent = .60 * Band(h - .022, .008, lineAA)
                           + .32 * Band(edge, .004, lineAA)
                           + .43 * wall.y * Band(mark, .011, lineAA + aa.z);
                    d.w *= smoothstep(0, .16, wall.x - s);
                }
                else if (d.y < -.5)
                {
                    // A high-contrast sweep just above eye level. Keep the centre
                    // clear and shade the edges to stay readable over passthrough.
                    float offset = (d.y + 1.5) * .23;
                    float mark = min(Chevron(offset, s - .152, .039),
                                 min(Chevron(offset, s - .276, .052), Chevron(offset, s - .416, .066)));
                    float width = aa.z + aa.y * .23;
                    half ink = Band(mark, .012, width);
                    half halo = Band(mark, .018, width + .002);
                    half light = 1 - smoothstep(.012, .056, mark);
                    half backdrop = Band(offset, .066, .045) * (1 - smoothstep(.445, .57, s));
                    half3 color = lerp(half3(.008,.054,.071), half3(.025,.52,.45), light * .68);
                    color = lerp(color, half3(.008,.117,.136), halo);
                    color = lerp(color, half3(.44,1,.82), ink);
                    half tail = smoothstep(.49, .62, s) * Band(offset, .004, width);
                    color = lerp(color, half3(.16,.88,.76), tail);
                    half alpha = max(halo, .32 * backdrop + .46 * light) * lerp(.45, 1, smoothstep(.06,.42,s));
                    return half4(color, max(alpha, .44 * tail) * d.w * smoothstep(.025, .11, s));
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
