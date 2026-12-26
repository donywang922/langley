Shader "Langley/VerletCord" {
    Properties {
        _MainTex("Braid",2D)="white"{}
        _Color("Jacket",Color)=(1,1,1,1)
        _Braid("Weave",Float)=0
        _Row("Cord",Float)=0
        _Rest("Rest curves",2D)="black"{}
        _State("Verlet positions",2D)="black"{}
    }
    SubShader {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow
        #pragma target 3.5
        #include "CordGeometry.cginc"
        sampler2D _MainTex,_State,_Rest;
        float4 _Color;
        float _Braid,_Row,_UdonLangleyNight;
        struct Input {float2 uv_MainTex;};
        float4 pointAt(float j) {
            return tex2Dlod(_State,float4((clamp(j,0,23)+.5)/24,(_Row+.5)/8,0,0));
        }
        float3 cubic(float3 a,float3 b,float3 c,float3 d,float t){
            return b+.5*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a)));
        }
        float3 restAt(float u) {
            return tex2Dlod(_Rest,float4((saturate(u)*255+.5)/256,(_Row+.5)/4,0,0)).xyz;
        }
        void vert(inout appdata_full v) {
            float u=saturate(_Row<.5?v.color.r:(_Row<1.5?1-v.color.r:v.texcoord.x));
            float lead=outletFraction(_Row);
            float x=u<lead?u/lead:(u>1-lead?23-(1-u)/lead:1+21*(u-lead)/(1-2*lead));
            float j=min(22,floor(x)),t=x-j;
            float4 b=pointAt(j);
            // A parked mouse may be in its left-hand workstation position.
            float3 restPos=v.vertex.xyz;
            if(_Row==1) restPos+=smoothstep(0,.87,u)*mul((float3x3)unity_WorldToObject,pointAt(23).xyz-restAt(1));
            float4 live=cordEnd(_Row);
            if(b.w<=0){
                if(_Row==1 && pointAt(23).y>.5) v.vertex.xyz=restPos;
                return;
            }
            float3 a=pointAt(j-1).xyz,c=pointAt(j+1).xyz,d=pointAt(j+2).xyz;
            // Re-pin the first two samples to the current meter and the last two
            // to the current plug; CRT updates are scheduled on the next frame.
            if(_Row>1.5 && j<4) {
                float3 anchor=meterPoint(restAt(0));
                float3 shift=anchor-pointAt(0).xyz;
                a+=shift*saturate((5-j)/3);
                b.xyz+=shift*saturate((4-j)/3);
                c+=shift*saturate((3-j)/3);
                d+=shift*saturate((2-j)/3);
            }
            if(j>=18 && live.w>0) {
                // The pen renderer and its cord are siblings. Read their actual
                // render transform after Unity has evaluated the pendulum constraints.
                if(_Row>1.5) live.xyz=mul(unity_ObjectToWorld,float4(restAt(1),1)).xyz;
                float3 shift=live.xyz-pointAt(23).xyz;
                a+=shift*saturate((j-20)/3);
                b.xyz+=shift*saturate((j-19)/3);
                c+=shift*saturate((j-18)/3);
                d+=shift*saturate((j-17)/3);
                float3 axis=normalize(_Row>1.5?
                    mul((float3x3)unity_ObjectToWorld,float3(-.971,.238,-.018)):cordOutlet(_Row));
                if(j==20) d=live.xyz+axis*length(d-live.xyz);
                if(j==21) c=live.xyz+axis*length(c-live.xyz);
                if(j==22) b.xyz=live.xyz+axis*length(b.xyz-live.xyz);
            }
            // Linear inside the strain relief. Match the tangent on the
            // adjoining spline instead of smoothing back through the plug.
            if(j==0 || j==22){a=2*b.xyz-c;d=2*c-b.xyz;}
            if(j==1) a=c-normalize(b.xyz-a+1e-8)*length(c-b.xyz);
            if(j==21) d=b.xyz+normalize(d-c+1e-8)*length(c-b.xyz);
            float3 p=cubic(a,b.xyz,c,d,t);
            float3 tangent=normalize(cubic(a,b.xyz,c,d,t+.01)-cubic(a,b.xyz,c,d,t-.01)+1e-8);
            float3 center=restAt(u);
            float3 orig=normalize(restAt(u+.006)-restAt(u-.006)+1e-8);
            float3 dir=normalize(mul((float3x3)unity_WorldToObject,tangent));
            float3 axis=cross(orig,dir);
            float k=1/max(.0001,1+dot(orig,dir));
            float3 q=v.vertex.xyz-center;
            float3 bend=q+cross(axis,q)+cross(axis,cross(axis,q))*k;
            float3 n=v.normal;
            v.normal=normalize(lerp(n,n+cross(axis,n)+cross(axis,cross(axis,n))*k,b.w));
            float3 local=mul(unity_WorldToObject,float4(p,1)).xyz;
            if(_Row<1.5) {
                // Catmull-Rom can overshoot between supported nodes and while parking.
                float3 parked=mul(unity_ObjectToWorld,float4(restPos-q,1)).xyz;
                float3 centerWS=outsideBoard(lerp(parked,p,b.w));
                v.vertex.xyz=mul(unity_WorldToObject,float4(centerWS,1)).xyz+lerp(q,bend,b.w);
            } else v.vertex.xyz=lerp(restPos,local+bend,b.w);
        }
        void surf(Input i,inout SurfaceOutputStandard o){
            float h=tex2D(_MainTex,i.uv_MainTex).r;
            o.Albedo=lerp(1,.015,_UdonLangleyNight)*_Color.rgb*lerp(1,.54+.74*h,_Braid);
            o.Smoothness=lerp(.27,.14+.2*h,_Braid);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
