Shader "Langley/UnifiedDuvetFabric" {
 Properties {
    _Rest ("Settled fold",2D)="black"{}
    _State ("Simulation",2D)="black"{}
    _Contact ("Mattress shadow",2D)="white"{}
    _Crease ("Cotton creases",2D)="bump"{}
    _Live ("Running",Float)=0
    _Dusk ("Room switch",Float)=0
 }
 SubShader {
   Tags { "Queue"="Geometry+32" "RenderType"="Opaque" "DisableBatching"="True" }
   Cull Off
   CGINCLUDE
   #include "UnityCG.cginc"
   #include "Lighting.cginc"
   #include "AutoLight.cginc"
   #include "Assets/LangleyUnified/Shared/Shaders/LangleyPointShadow.cginc"
   #include "Assets/LangleyUnified/Shared/Shaders/Room/DuvetSurface.cginc"
   sampler2D _Crease, _Contact;
   float _Dusk, _UdonLangleyNight;
   struct inputData {
       float4 vertex:POSITION;
       UNITY_VERTEX_INPUT_INSTANCE_ID
   };
   struct interpolators {
       float4 pos:SV_POSITION;
       float2 uv:TEXCOORD0;
       float3 world:TEXCOORD1;
       half3 normal:TEXCOORD2;
       half3 tangent:TEXCOORD3;
       half3 details:TEXCOORD4;
       UNITY_VERTEX_OUTPUT_STEREO
   };
   interpolators surface(inputData v)
   {
       interpolators o;
       UNITY_SETUP_INSTANCE_ID(v);
       UNITY_INITIALIZE_OUTPUT(interpolators,o);
       UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
       float2 uv=v.vertex.xz;
       float3 n,dx;
       float side=v.vertex.y;
       float3 local=quiltPoint(uv,side,n,dx);
       o.pos=UnityObjectToClipPos(float4(local,1));
       o.world=mul(unity_ObjectToWorld,float4(local,1)).xyz;
       o.normal=n*side;
       o.tangent=unit(dx);
       o.uv=uv;
       int2 k=int2(uv*LAST+.5);
       float3 hollow=(node(k+int2(2,0))+node(k-int2(2,0))+node(k+int2(0,2))+node(k-int2(0,2))).xyz*.25-local;
       o.details=half3(side,saturate(dot(hollow,o.normal)*19),local.y);
       return o;
   }
   float threadBand(float x,float width) {
       float aa=clamp(fwidth(x)*.68,.0001,.024);
       return 1-smoothstep(width-aa,width+aa,abs(frac(x+.5)-.5));
   }
   half3 cotton(float2 uv,half side){
       float2 m=uv*float2(1.674,1.922);
       float2 squares=m/.186;
       float2 cell=floor(squares);
       float2 inside=frac(squares);
       float shaft=threadBand(squares.x,.039);
       float weft=threadBand(squares.y,.041);
       half3 color=half3(.48,.49,.473);
       color*=.965+.04*cos(UNITY_PI*cell.x)*cos(UNITY_PI*cell.y);
       color=lerp(color,half3(.78,.76,.68),max(shaft,weft));
       float dash=threadBand(squares.x+.43,.031)*step(.20,inside.y)*step(inside.y,.87);
       float crossbar=threadBand(squares.y-.10,.036)*step(.09,inside.x)*step(inside.x,.88);
       half3 accent=lerp(half3(.206,.171,.235),half3(.043,.06,.113),step(.6,frac(cell.x*.32+cell.y*.47)));
       accent=lerp(accent,half3(.65,.46,.53),step(.8,frac(cell.x*.613+cell.y*.489)));
       color=lerp(color,accent,max(dash*step(.38,frac(cell.x*.29+cell.y*.31)),crossbar));
       float bands=frac(m.y/.57);
       float stripe=threadBand(m.y/.022,.089)*(1-smoothstep(.37,.389,bands));
       float pair=max(threadBand(m.x/.49,.009),threadBand(m.x/.49+.038,.008));
       float broad=max(threadBand(m.y/.57+.138,.014),threadBand(m.y/.57+.168,.008));
       half3 lining=lerp(half3(.121,.163,.180),half3(.286,.352,.374),step(.51,bands));
       lining=lerp(lining,half3(.82,.76,.607),max(stripe,max(pair,broad)));
       if(side<0) color=lining;
       float h=hem(uv);
       color=lerp(color,half3(.26,.31,.31),1-smoothstep(.002,.004,h));
       float stitch=1-smoothstep(.0003,.0012,abs(h-.008));
       return color*(1-.29*stitch*(.35+.65*threadBand((m.x+m.y)*135,.32)));
   }
   half4 shade(interpolators i):SV_Target
   {
       float3 v=unit(UnityWorldSpaceViewDir(i.world));
       float3 n=unit(i.normal);
       float3 fn=unit(cross(ddy(i.world),ddx(i.world)));
       fn*=sign(dot(fn,n));
       n=unit(lerp(n,fn,.31));
       if(dot(v,n)<0) n=-n;
       float3 geomN = n;
       float3 t=unit(i.tangent);
       float3 b=unit(cross(n,t));
       half3 fine=UnpackNormal(tex2D(_Crease,i.uv*float2(3.3,3.9)));
       half3 grain=UnpackNormal(tex2D(_Crease,i.uv.yx*float2(11,13)));
       fine.xy+=.46*grain.xy;
       n=unit(n+1.28*(fine.x*t+fine.y*b));
       half3 albedo=cotton(i.uv,i.details.x);
       half3 probes=max(.03,ShadeSH9(half4(n,1)));
       half3 lux=probes*.88+.035;
       half nightT=max(saturate(_Dusk),saturate(_UdonLangleyNight));
       if(nightT>.001) {
           // Calibrated to IMG_8195: warm soft directional streetlight from blinds (-X), near-black away from window
           half winDot=saturate(dot(n,unit(float3(-1,.38,.22))));
           half3 nightLux=half3(.0065,.0062,.0055)*(.12+.88*winDot);
           lux=lerp(lux,nightLux,nightT);
       }
       half ao=(1-.61*i.details.y)*lerp(.57,1,smoothstep(.009,.112,i.details.z));
       half rim=pow(1-saturate(dot(v,n)),3)*(1.0-0.85*nightT);
       return half4((albedo+.067*rim)*lux*ao,1);
   }
   struct addData {
       float4 pos:SV_POSITION;
       float2 uv:TEXCOORD0;
       float3 world:TEXCOORD1;
       half3 normal:TEXCOORD2;
       half3 tangent:TEXCOORD3;
       half3 details:TEXCOORD4;
       UNITY_SHADOW_COORDS(5)
       UNITY_VERTEX_OUTPUT_STEREO
   };
   addData surfaceAdd(inputData v)
   {
       addData o;
       UNITY_SETUP_INSTANCE_ID(v);
       UNITY_INITIALIZE_OUTPUT(addData,o);
       UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
       float2 uv=v.vertex.xz;
       float3 n,dx;
       float side=v.vertex.y;
       float3 local=quiltPoint(uv,side,n,dx);
       v.vertex=float4(local,1);
       o.pos=UnityObjectToClipPos(v.vertex);
       o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
       o.normal=n*side;
       o.tangent=unit(dx);
       o.uv=uv;
       int2 k=int2(uv*LAST+.5);
       float3 hollow=(node(k+int2(2,0))+node(k-int2(2,0))+node(k+int2(0,2))+node(k-int2(0,2))).xyz*.25-local;
       o.details=half3(side,saturate(dot(hollow,o.normal)*19),local.y);
       UNITY_TRANSFER_SHADOW(o, float2(0,0));
       return o;
   }
   half4 shadeAdd(addData i):SV_Target
   {
       UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
       float3 v=unit(UnityWorldSpaceViewDir(i.world));
       float3 n=unit(i.normal);
       float3 fn=unit(cross(ddy(i.world),ddx(i.world)));
       fn*=sign(dot(fn,n));
       n=unit(lerp(n,fn,.31));
       if(dot(v,n)<0) n=-n;
       float3 geomN = n;
       float3 t=unit(i.tangent);
       float3 b=unit(cross(n,t));
       half3 fine=UnpackNormal(tex2D(_Crease,i.uv*float2(3.3,3.9)));
       half3 grain=UnpackNormal(tex2D(_Crease,i.uv.yx*float2(11,13)));
       fine.xy+=.46*grain.xy;
       n=unit(n+1.28*(fine.x*t+fine.y*b));
       half3 albedo=cotton(i.uv,i.details.x);
       half ao=(1-.35*i.details.y)*lerp(.75,1,smoothstep(.009,.112,i.details.z));
       LANGLEY_LIGHT_ATTENUATION(atten, i, i.world, geomN);
       half3 lDir=normalize(UnityWorldSpaceLightDir(i.world));
       half ndl=saturate(dot(n,lDir));
       return half4(albedo * _LightColor0.rgb * (atten * ndl * ao * 0.92), 1);
   }
   struct shadowData {
       float4 pos:SV_POSITION;
       float3 uvh:TEXCOORD0;
       UNITY_VERTEX_OUTPUT_STEREO
   };
   shadowData shadowVert(inputData v){
       shadowData o;
       UNITY_SETUP_INSTANCE_ID(v);
       UNITY_INITIALIZE_OUTPUT(shadowData,o);
       UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
       float3 p=float3((v.vertex.x-.5)*1.50,.005,(v.vertex.z-.5)*1.98);
       o.uvh=float3(v.vertex.xz,0);
       if(v.vertex.y<0) p=0;
       o.pos=UnityObjectToClipPos(float4(p,1));
       return o;
   }
   half4 shadowFrag(shadowData i):SV_Target{
       half w=_Live*.89*smoothstep(0,.026,hem(i.uvh.xy))*(1-tex2D(_Contact,i.uvh.xy).r);
       return half4((1-w).xxx,1);
   }
   ENDCG
   Pass {
       ZWrite Off
       Blend DstColor Zero
       CGPROGRAM
       #pragma target 4.5
       #pragma vertex shadowVert
       #pragma fragment shadowFrag
       ENDCG
   }
   Pass {
       Tags { "LightMode"="ForwardBase" }
       CGPROGRAM
       #pragma target 4.5
       #pragma vertex surface
       #pragma fragment shade
       ENDCG
   }
   Pass {
       Name "FORWARD_DELTA"
       Tags { "LightMode"="ForwardAdd" }
       Blend One One
       ZWrite Off
       CGPROGRAM
       #pragma target 4.5
       #pragma multi_compile_fwdadd_fullshadows
       #pragma vertex surfaceAdd
       #pragma fragment shadeAdd
       ENDCG
   }
 }
}
