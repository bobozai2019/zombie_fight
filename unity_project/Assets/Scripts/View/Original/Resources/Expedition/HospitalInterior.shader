Shader "Expedition/HospitalInterior"
{
    Properties { _GunLight ("Flash", Float) = 0
        _Safe ("Camp", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _GunLight, _Safe;
            struct Vertex { float4 pos:POSITION; float4 color:COLOR; float3 n:NORMAL; float2 uv:TEXCOORD0;  };
            struct Output { float4 pos:SV_POSITION; float4 color:COLOR; float3 n:TEXCOORD0; float3 p:TEXCOORD1;float2 uv:TEXCOORD2;  };
            Output vert(Vertex v){
                Output o;
                o.pos=TransformObjectToHClip(v.pos.xyz);
                o.p=v.pos.xyz; o.n=v.n; o.color=v.color; o.uv=v.uv; 
                return o;
            }
            float noise(float2 p){
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            half4 frag(Output i):SV_Target{
                float3 p=i.p, n=i.n;
                float2 uv=abs(n.y)>.5?p.xz:float2(abs(n.x)>.5?p.z:p.x,p.y);
                float2 tile=uv/.78;
                float fine=noise(floor(uv*32)), patchy=noise(floor(uv*4));
                float3 col=i.color.rgb;
                float kind=round(i.uv.x);
                float2 edge=abs(frac(tile)-.5);
                float seam=max(edge.x,edge.y);
                float2 axis=abs(p.xz);
                float a=max(axis.x,axis.y), b=min(axis.x,axis.y);
                float crossHall=smoothstep(3.55,3.7,a);
                float lamp=length(float2(a-4.2*round(a/4.2),b));
                float pool=exp(-.42*lamp*lamp);
                float3 lit=float3(.39,.48,.59)+float3(.44,.52,.53)*pool;
                lit+=float3(.16,.20,.22)*saturate(p.y*.3);
                lit+=float3(.21,.14,.06)*exp(-1.1*abs(a-3.6))*saturate(p.y/3);
                if(kind==1){
                    col*=.89+.19*noise(floor(tile));
                    col*=1-.53*smoothstep(.473,.496,seam);
                    col+=.058*step(.458,seam)*(1-step(.482,seam));
                    col+=float3(.16,.22,.23)*exp(-1.85*b*b)*(pool+.15)*(.45+fine*.55);
                    col*=1-crossHall*.64*smoothstep(1.55,2.16,b);
                    float stain=length((p.xz-float2(-1.55,1.27))*float2(1.6,1));
                    if(_Safe<.5&&(stain<.44+.24*patchy+.16*fine||length(p.xz-float2(.46,5.1))<.13+patchy*.27))
                        col=lerp(col,float3(.34,.045,.042),.68+.3*fine);
                }
                if(kind==2){
                    float2 j=abs(frac(uv*float2(1.3,2.6))-.5);
                    if(p.y<1.27)col*=1-.38*step(.482,max(j.x,j.y));
                    else col*=1-.17*step(.493,j.x);
                    col*=.62+.38*saturate(min(p.y,3.61-p.y)*2);
                    if(fine*.38+patchy*.62>.84)col*=.74;
                }
                if(kind==3){
                    col*=1-.48*step(.478,seam);
                    col*=.68+.54*pool;
                }
                if(kind==4&&frac((uv.x+uv.y)*2.9)<.49)col=float3(.11,.115,.13);
                col*=.935+.085*fine+.055*patchy;
                float3 rgb=col*lit*(.87+.13*abs(n.z)+.1*max(n.y,0));
                if(kind==5)rgb=col;
                if(abs(kind-6)<.1){
                    float3 normal=TransformObjectToWorldNormal(n);
                    rgb=col*(.80+.18*normal.y+.10*normal.x-.07*normal.z);
                }
                if(kind==7){
                    float3 norm=TransformObjectToWorldNormal(n);
                    float diffuse=saturate(dot(norm,normalize(float3(-.54,.84,-.42))));
                    float rim=saturate(dot(norm,normalize(float3(.83,.35,.54))));
                    rgb=col*(float3(.49,.56,.62)+diffuse*float3(.63,.61,.55))+float3(.10,.17,.18)*rim;
                }
                if(_Safe>.5)rgb*=float3(1.17,1.08,.92);
                float distanceToEye=distance(TransformObjectToWorld(p),_WorldSpaceCameraPos);
                rgb=lerp(rgb,float3(.065,.118,.16),saturate((distanceToEye-4.0)/19.0)*.68);
                rgb+=_GunLight*float3(.38,.21,.075)*saturate(1-distanceToEye/8);
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb=SRGBToLinear(saturate(rgb));
                #endif
                return half4(rgb,1);
            }
            ENDHLSL
        }
    }
}
