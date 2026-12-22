Shader "Langley/Workstation" {
 Properties {
    _MainTex ("Application",2D) = "white" {}
    _Mode ("Application ID",Float) = 0
    _Orbit ("Orbit",Vector) = (0.42,-0.64,0,0)
    _Note ("Key",Float) = -1
 }
 SubShader {
  Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float _Mode, _Note;
   float4 _Orbit;
   bool rect(float2 p,float2 c,float2 h) { return all(abs(p-c)<h); }
   float2 rotate(float2 p,float a){
       return float2(cos(a)*p.x-sin(a)*p.y,sin(a)*p.x+cos(a)*p.y);
   }
   // Orthographic view of the default cube, evaluated in the monitor plane for both eyes.
   half3 viewport(float2 uv,half3 bg){
       float3 ro=float3((uv-float2(.413,.484))*float2(1.77778,1),-1);
       if (any(abs(ro.xy)>.34)) return bg;
       float3 rd=float3(0,0,1);
       ro.yz=rotate(ro.yz,_Orbit.x); rd.yz=rotate(rd.yz,_Orbit.x);
       ro.xz=rotate(ro.xz,_Orbit.y); rd.xz=rotate(rd.xz,_Orbit.y);
       float3 t=(-sign(rd)*.183-ro)/(rd+1e-6);
       float3 hit=abs(ro+rd*max(t.x,max(t.y,t.z)));
       if (any(hit>.184)) {
           // The static preview in the source viewport is underneath the live cube.
           if (abs(uv.x-.413)<.048 && abs(uv.y-.484)<.089) return .052;
           return bg;
       }
       if (dot(step(.178,hit),1.0.xxx)>1.5) return half3(.95,.37,.056);
       float3 n=step(.1829,hit)*-sign(rd);
       n.xz=rotate(n.xz,-_Orbit.y); n.yz=rotate(n.yz,-_Orbit.x);
       return (.11+.55*saturate(dot(n,normalize(float3(-.46,.72,-.59))))).xxx;
   }
   half4 frag(v2f_img i):SV_Target {
       float2 p=i.uv;
       half3 c=tex2D(_MainTex,p).rgb;
       if(_Mode==3){
           c=lerp(half3(.021,.013,.044),half3(.146,.044,.19),p.y);
           if(rect(p,float2(.30,.535),float2(.164,.292)))
               c=tex2D(_MainTex,(p-float2(.30,.535))*float2(1.71,1.71)+.5).rgb;
           if(rect(p,float2(.69,.52),float2(.162,.31)) && frac(p.x*62)<.64 &&
             abs(p.y-.52)<.043+.15*abs(sin(floor(p.x*62)*9.4+_Time.y*2.6)))
               c=lerp(half3(.99,.18,.46),half3(.33,.75,1),p.y);
           if(p.y<.148 || p.y>.957) c=half3(.011,.012,.021);
           if(abs(p.y-.139)<.006) c=p.x<.42 ? half3(.97,.19,.33):.17;
           if(length((p-float2(.42,.139))*float2(1.78,1))<.013) c=1;
           float2 q=(p-float2(.5,.069))*float2(1.78,1);
           if(length(q)<.047) c=.93;
           if(abs(q.y)<.023 && abs(q.x)<.016 && abs(q.x)>.005) c=.01;
           if(abs(abs(q.x)-.12)<.016 && abs(q.y)<.018) c=.7;
       }
       if(_Mode==4 && rect(p,float2(.44,.48),float2(.35,.384))) c=half3(.91,.892,.85);
       if(_Mode==5) c=viewport(p,c);
       if(_Mode==6 && _Note>=0 && p.x>.61 && p.x<.935 && abs(p.y-.508+_Note*.017)<.007)
           c=half3(.18,.87,.52);
       return half4(c,1);
   }
   ENDCG
  }
 }
}
