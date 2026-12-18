Shader "Freeman/Rank Letter"
{
    Properties
    {
        _Rank ("Material, saturation, word offset, reveal", Vector) = (0,.105,0,1)
        _Phase ("Light phase", Float) = 0
        _Casting ("Finish reveal", Float) = 1
        _ImpactFlash ("Impact flash", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Rank;
                float _Phase, _Casting, _ImpactFlash;
                float4x4 _RankToPanel;
                float _RankPanelZ;
            CBUFFER_END
            #include "RankProjection.hlsl"
            struct Attributes
            {
                float3 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 coord : TEXCOORD0;
                float3 normalV : TEXCOORD1;
                float3 sight : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 panel = mul(_RankToPanel, float4(input.vertex, 1)).xyz;
                o.positionCS = RankClipPosition(input.vertex, panel.z);
                o.coord = float4((input.vertex.x + _Rank.z)*.01,input.vertex.y*.01,-input.vertex.z*.01,abs(input.normal.z));
                // Light in the study's frame, even on rotated walls.
                o.normalV = mul((float3x3)_RankToPanel, input.normal) * float3(1, 1, -1);
                o.sight = float3(-panel.xy, 1000. + panel.z);
                return o;
            }
            float bell(float x,float width){x/=width;return exp(-x*x);}
            float RankWave(float x){return .5+.5*cos(x);}
            float RankHash(float2 p){
              float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
              q+=dot(q,q.yzx+33.33);
              return frac((q.x+q.y)*q.z);
            }
            float RankNoise(float2 p){
              float2 f=frac(p),i=floor(p);f=f*f*(3.-2.*f);
              return lerp(lerp(RankHash(i),RankHash(i+float2(1,0)),f.x),lerp(RankHash(i+float2(0,1)),RankHash(i+1.),f.x),f.y);
            }
            // Refracted light in adjoining triangular facets, stable in object space.
            float facets(float2 p,float t){
              p=float2(p.x-.42*p.y,.35*p.x+.85*p.y);
              float2 a=floor(p),f=frac(p);
              float cut=step(f.x+f.y,1.);
              float seed=RankHash(a+7.71*cut);
              return .7*RankWave(6.28*seed+t)+.3*lerp(1.-f.y,f.x,seed);
            }
            float3 spectrum(float h){
              return .035+.965*clamp(abs(frac(h+float3(0.,.666667,.333333))*6.-3.)-1.,0.,1.);
            }
            float3 Pigment(float2 p,float3 r){
              float t=_Phase;
              float x=p.x,y=p.y;
              float u=x+.086*r.x,v=y+.10*r.y;
              float3 pigment = 0;
              // D
              if(_Rank.x==0){
                // Directional grain is fixed in the surface, only the light rolls.
                float rough=(RankNoise(p*float2(9.,570.))-.5)*.19+(RankNoise(p*float2(2.,245.))-.5)*.087;
                float k=v-.25*u+.12*cos(t+.8*u);
                float sheen=.44+.45*bell(k-.23,.23)+.31*bell(k+.45,.156)-.12*bell(k+.08,.086);
                pigment = float3(.69,.83,1.)*(sheen+rough)+.14*bell(k-.29,.068);
              }
              // C
              else if(_Rank.x==1){
                float coat=sin(4.*u+1.6*v+.8*cos(t))*.13+v-.09*sin(t);
                float3 pearl=lerp(float3(.42,.76,1.),float3(1.,.53,.92),RankWave(6.*coat+.68*sin(t)));
                pigment = pearl*(.79+.19*cos(6.*coat))+.27*bell(coat-.19,.245)+.12*bell(coat+.43,.08);
              }
              // B
              else if(_Rank.x==2){
                float k=u*.8-v*.32+.31*cos(t);
                float sand=(RankHash(floor(p*380.))-.5)*.062;
                float3 ink=lerp(float3(.18,.3,.7),float3(.29,.83,1.),smoothstep(-.56,.4,v+.22*sin(3.*u-t)));
                pigment = ink*(.84+.19*cos(4.*k))+.21*bell(k+.15,.25)+sand;
              }
              // A
              else if(_Rank.x==3){
                float h=sin(7.*u+3.*v+t)+cos(9.*v-2.*u-t);
                float w=v+.086*h;
                float3 sea=lerp(float3(.005,.29,.68),float3(.02,1.,.96),smoothstep(-.49,.25,w));
                pigment = sea+.28*bell(w+.12,.064)+.20*bell(w-.3,.13);
              }
              // AA
              else if(_Rank.x==4){
                float jade=RankNoise(3.*p+float2(.26*sin(t),.29*cos(t)));
                float vein=RankNoise(8.*p+.9*jade);
                float h=.7*v+.17*u+.52*jade+.15*vein+.1*sin(3.*u+t);
                float3 agate=lerp(float3(.025,.555,.46),float3(.04,1.,.49),smoothstep(-.34,.57,h));
                pigment = agate+float3(.21,.28,.26)*bell(h-.52,.122)+float3(.16,.18,.12)*bell(h-.21,.023);
              }
              // AAA
              else if(_Rank.x==5){
                float ridge=v+.18*sin(3.*u-t)+.045*cos(9.*u+2.*t);
                float heat=RankWave(4.25*ridge+.9*u);
                float3 honey=lerp(float3(.89,.145,.014),float3(1.,.8,.055),heat);
                pigment = honey*(.9+.1*RankWave(9.*ridge))+.24*bell(ridge-.11,.085)+.15*bell(ridge+.31,.047);
              }
              // S
              else if(_Rank.x==6){
                float ice=facets(float2(u,v)*3.6,t)+.27*facets(p*9.,-t);
                float d=v+.33*u+.17*sin(t);
                float3 cold=lerp(float3(.0,.19,.98),float3(.015,.96,1.),smoothstep(-.45,.235,d+.13*ice));
                pigment = cold*(.8+.28*ice)+.28*bell(d-.29,.056)+.155*pow(ice,3.);
              }
              // SS
              else if(_Rank.x==7){
                float bend=v+.16*sin(3.3*u-t)+.12*cos(2.6*u+t);
                float light=smoothstep(-.012,.03,bend+.09);
                float3 mirror=lerp(float3(.74,.003,.56),float3(1.,.024,.24),RankWave(3.*u+t+.8*v));
                mirror=lerp(mirror,float3(1.,.006,.52),.57*light);
                pigment = mirror*(.85+.2*RankWave(9.*bend))+.45*bell(bend-.14,.096)+.28*bell(bend+.32,.035);
              }
              // SSS
              else if(_Rank.x==8){
                float a=.775+.212*u+.1*v+.077*sin(1.9*u-t)+.047*cos(4.*v+t);
                float d=v-.25*sin(u*2.+t);
                pigment = spectrum(a)*(.88+.12*facets(p*4.,t))+.22*bell(d-.12,.083)+.09*bell(d+.28,.04);
              }
              // Molten gold
              else {
                float h=v+.13*sin(5.*u+2.*v+t)+.084*cos(8.*v-3.*u-t);
                float pool=RankWave(5.*h-.54*cos(t)+1.6*u);
                float3 gold=lerp(float3(.97,.18,0.),float3(1.,.91,.006),pool);
                gold.g+=.15*bell(h-.33,.032)+.24*bell(h+.35,.09);
                pigment = gold+.5*bell(h-.035,.054)+.28*bell(h+.38,.036);
              }
              return pigment;
            }
            // Only the letter receives the reveal. Its dark side, bevel and face
            // light in succession. All distances are in the local word frame.
            float3 CastFinish(float3 base,float2 p,float frontal,float t){
              float d;
              float3 rim;
              float edge=1.-frontal;
              if(_Rank.x==6){
                float cell=facets(p*6.,.7);
                d=1.74*t-.87+p.y-.38*p.x+.13*(cell-.5);
                rim=float3(.36,.91,1.);
              } else if(_Rank.x==7){
                d=1.68*t-1.39+abs(p.x)+.35*p.y;
                rim=lerp(float3(1.,.19,.52),float3(.57,.74,1.),step(0.,p.x));
              } else if(_Rank.x==8){
                d=3.73*t-1.93-p.x+.37*p.y;
                rim=spectrum(.72+.32*p.x+.22*d+.13*p.y);
              } else {
                d=1.18*t-.225-length(p*float2(.93,1.04))+.05*sin(12.*p.y-4.*p.x);
                rim=float3(1.,.42,.04);
              }
              float trail=smoothstep(-.065,.115,d);
              float heat=bell(d,.158);
              float core=bell(d,.034);
              float3 seed=base*(.13+.28*edge)+rim*(.05+.39*edge);
              float3 lit=lerp(seed,base,trail);
              if(_Rank.x==8) lit+=.37*spectrum(1.1-2.2*d+.16*p.y)*bell(d-.24,.14);
              if(_Rank.x==9) lit+=float3(1.,.51,.16)*.62*bell(t-.41,.062);
              float envelope=1.-smoothstep(.77,1.,t);
              return lerp(base,lit+rim*heat*.93+float3(.91,.99,1.)*core*.88,envelope);
            }
            half4 Frag(Varyings input) : SV_Target {
              UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
              float3 coord=input.coord.xyz, normalV=input.normalV, sight=input.sight;
              float side=input.coord.w;
              float3 n=normalize(normalV), v=normalize(sight);
              float3 r=reflect(-v,n);
              float2 p=coord.xy;
              float3 color=Pigment(p,r);
              // Preserve perceived brightness of the metal while controlling the
              // saturation of its reflected colour independently for every rank.
              float peak=max(max(color.r,color.g),color.b);
              float floorC=min(min(color.r,color.g),color.b);
              float bleaching=_Rank.x==6?.30:(_Rank.x==9?.48:.65);
              float saturation=_Rank.y*(1.-bleaching*smoothstep(.97,1.44,peak));
              float3 albedo=lerp(float3(1.,1.,1.),(color-floorC)/max(peak-floorC,.0001),saturation);
              albedo*=min(peak,1.)*(.92+.08*_Rank.y);
              float lambert=dot(n,normalize(float3(-.36,.81,.47)));
              float strip=r.y-.33*r.x+.15*sin(_Phase+.51*p.x);
              float edge=bell(strip-.6,.105)+.54*bell(strip+.24,.078);
              float fresnel=pow(1.-clamp(dot(n,v),0.,1.),3.);
              float frontal=smoothstep(.94,.9999,side);
              float bevel=smoothstep(.01,.56,side);
              float3 wall=albedo*(.28+.24*lambert+.14*cos(35.*coord.z))+albedo*.46*bell(coord.z+.053,.014);
              float3 chamfer=albedo*(.91+.67*lambert)+.22*max(lambert,0.)+.52*edge;
              float3 surface=lerp(wall,chamfer,bevel)+.12*edge+.12*fresnel;
              float gloss=bell(strip-.31,.15);
              float3 face=albedo*(.93+.09*n.z)+.042*gloss;
              float3 rgb = lerp(surface,face,frontal);
              if(_Casting<1.) rgb=CastFinish(rgb,p,frontal,_Casting);
              rgb=lerp(rgb,float3(1.,1.,1.),_ImpactFlash*(.75-.41*frontal));
              rgb=saturate(rgb);
              #if !defined(UNITY_COLORSPACE_GAMMA)
                  rgb = SRGBToLinear(rgb);
              #endif
              return half4(rgb,_Rank.w);
            }
            ENDHLSL
        }
    }
}
