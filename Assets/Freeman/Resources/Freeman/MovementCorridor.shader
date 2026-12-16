Shader "Freeman/Movement Corridor"
{
    Properties
    {
        _HalfWidth ("Half width in metres", Float) = 0.84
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
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HalfWidth;
                float _TargetCount;
                float4 _Targets[32];
                float _CornerRadius;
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
                float3 world : TEXCOORD2;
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
                output.world = TransformObjectToWorld(input.positionOS.xyz);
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

            // Project the protected note volumes from the current XR eye. A
            // transparent note centre must be clear even if the guide is closer.
            float Clearance(float3 world)
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(world - eye);
                float visibility = 1;
                [loop] for (int i = 0; i < (int)_TargetCount; ++i)
                {
                    float3 toNote = _Targets[i].xyz - eye;
                    float along = dot(ray, toNote);
                    if (along <= 0) continue;
                    float3 offset = toNote - along * ray;
                    float r2 = _Targets[i].w * _Targets[i].w;
                    visibility = min(visibility, smoothstep(r2, r2 * 1.72, dot(offset, offset)));
                }
                return visibility;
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

                half3 mint = half3(.53, 1, .80);
                half alpha;
                if (d.y > .5)
                {
                    // Two rounded strokes per mark. Units are arm lengths.
                    float2 p = float2(.10 - s, abs(d.y - 1));
                    float2 arm = float2(.10, .20);
                    float mark = length(p - arm * saturate(dot(p, arm) / dot(arm, arm)));
                    float width = aa.z + .5 * aa.y;
                    alpha = .38 * Band(mark, .012, width);
                }
                else if (d.y < -.5)
                {
                    // Isolated, progressively larger chevrons above the sightline.
                    float offset = (d.y + 1.5) * .23;
                    float mark = min(Chevron(offset, s - .152, .039),
                                 min(Chevron(offset, s - .276, .052), Chevron(offset, s - .416, .066)));
                    float width = aa.z + aa.y * .23;
                    half ink = Band(mark, .010, width);
                    half edge = Band(mark, .015, width + .002);
                    mint = lerp(half3(.008, .075, .09), mint, ink);
                    alpha = edge * lerp(.48, .88, smoothstep(.06, .42, s));
                }
                else
                {
                    float edge = _HalfWidth - abs(x);
                    alpha = .42 * Band(edge - .010, .007, aa.x)
                          + .37 * Arrow(x, s, .128, .56, aa.z + .56 * aa.x);
                }
                alpha *= d.w;
                clip(alpha - .002);
                return half4(mint, alpha * Clearance(input.world));
            }
            ENDHLSL
        }
    }
}
