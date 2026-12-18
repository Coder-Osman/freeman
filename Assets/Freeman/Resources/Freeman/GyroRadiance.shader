Shader "Freeman/Gyroscope radiance"
{
    Properties
    {
        _Energy ("Emission", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+2" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Energy;
            CBUFFER_END
            struct Attributes
            {
                float3 pos : POSITION;
                float3 band : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 band : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.pos);
                float3 centre = TransformWorldToView(world);
                float unit = length(TransformObjectToWorldDir(float3(1,0,0),false));
                centre.xy += v.band.xy * (.66*unit);
                o.pos = mul(UNITY_MATRIX_P,float4(centre,1));
                // Compensate for the greater density of samples when seen edge-on.
                float3 tangent = TransformObjectToWorldDir(float3(-v.pos.y,v.pos.x,0));
                float3 eye = GetWorldSpaceNormalizeViewDir(world);
                half projected = length(cross(tangent,eye));
                o.band = float3(v.band.xy, v.band.z*lerp(.22,1.,projected));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half d = dot(i.band.xy,i.band.xy);
                half falloff = .075h*exp(-23.h*d) + .009h*exp(-5.5h*d);
                half3 tint = i.band.z<0 ? half3(.031,.58,1.22) : half3(1,.53,.083);
                return half4(tint*falloff*abs(i.band.z)*_Energy,0);
            }
            ENDHLSL
        }
    }
}
