Shader "Langley/DeskSurface" {
 Properties {
    _MainTex ("Albedo",2D)="white"{}
    _Color ("Tint",Color)=(1,1,1,1)
    _EmissionMap ("Legends R / white LEDs G",2D)="black"{}
    _EmissionColor ("Indicator level",Color)=(1,1,1,1)
    _Gloss ("Smoothness",Range(0,1))=.4
    _Keyboard ("Keyboard",Float)=0
    [HideInInspector] _Cull ("Cull",Float)=2
    _Night ("Night bake",Float)=0
    _Field ("Night irradiance",3D)=""{}
    [HideInInspector] _Probe ("Probe fallback",Vector)=(0,0,0,1)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  Pass {
   Tags { "LightMode"="ForwardBase" }
   Cull [_Cull]
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   #include "UnityStandardUtils.cginc"
   sampler2D _MainTex, _EmissionMap;
   sampler3D _Field;
   float4 _UdonLangleyScreen;
   half4 _Color, _EmissionColor;
   half _Gloss, _Keyboard, _Night;

   struct Output {
       float4 pos:SV_POSITION;
       float2 uv:TEXCOORD0;
       float3 world:TEXCOORD1;
       half3 normal:TEXCOORD2;
       half3 irradiance:TEXCOORD3;
       UNITY_VERTEX_OUTPUT_STEREO
   };
   half3 lobe(float3 uv,float side) {
       uv.y+=side/6;
       return tex3Dlod(_Field,float4(uv,0)).rgb;
   }
   half3 nightLight(float3 p,half3 n) {
       float h=p.y;
       float y=h<.792 ? (h-.742)/.05 : h<.88 ? 1+(h-.792)/.088 :
               h<1.04 ? 2+(h-.88)/.16 : h<1.32 ? 3+(h-1.04)/.28 : 4+(h-1.32)/.33;
       float z=p.z<.636 ? (p.z-.1)/.067 : 8+(p.z-.636)/.31;
       float3 uv=(float3((p.x-.27)/.072,clamp(y,0,7),z)+.5)/float3(18,48,12);
       half3 weights=n*n;
       return weights.x*lobe(uv,n.x>0?0:1) + weights.y*lobe(uv,n.y>0?2:3)
             +weights.z*lobe(uv,n.z>0?4:5);
   }
   Output vert(appdata_base v){
       Output o;
       UNITY_SETUP_INSTANCE_ID(v);
       UNITY_INITIALIZE_OUTPUT(Output,o);
       UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
       o.pos=UnityObjectToClipPos(v.vertex);
       o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
       o.normal=UnityObjectToWorldNormal(v.normal);
       o.uv=v.texcoord;
       if(_Night>.5) o.irradiance=nightLight(o.world,o.normal);
       else o.irradiance=ShadeSH9(half4(o.normal,1));
       return o;
   }
   half4 frag(Output i):SV_Target {
       half3 n=normalize(i.normal);
       half3 v=normalize(UnityWorldSpaceViewDir(i.world));
       half3 incident=max(i.irradiance,0);
       half3 base=tex2D(_MainTex,i.uv).rgb*_Color.rgb;
       // Black photographed surfaces still reflect light. Restore a diffuse
       // floor without tinting bright details or changing the hue of the ball.
       base+=.015*exp2(-base*18);
       half gloss=_Gloss;
       half3 led=0;
       if(_Keyboard>.5){
           half2 mask=tex2D(_EmissionMap,i.uv).rg;
           bool cap=i.uv.y>.68;
           bool deck=i.uv.y>.35 && i.uv.y<.68;
           bool leather=i.uv.y>.14 && i.uv.y<.35;
           bool ring=all(abs(i.uv-float2(.3875,.099))<float2(.034,.028));
           gloss=leather?.26:cap?.38:.42;
           if(deck) base*=1.45;
           if(cap) base+=.006;
           if(leather) base=max(.017,base*1.55-.006);
           // A single slowly changing hue across the whole board, starting
           // at the pink in IMG_8275. Never derive emission from the albedo.
           float hue=frac(.925+(_Time.y-_UdonLangleyScreen.x)/19.0);
           half3 tint=saturate(abs(frac(hue+float3(0,.666667,.333333))*6-3)-1);
           tint=tint*tint*.86+.085;
           led=mask.g*_EmissionColor.rgb;
           led+=_UdonLangleyScreen.z*tint*(ring?.88:cap?mask.r*1.45:0);
       }
       float3 screen=float3(1.13,1.105,.214)-i.world;
       float dist2=dot(screen,screen);
       half3 s=normalize(screen);
       half lcd=_UdonLangleyScreen.y*saturate(-s.z)*.086/(dist2+.11);
       half3 spill=half3(.79,.88,1)*lcd;
       // Reflectance response of the coated polymer and the satin deck.
       half3 c=base*(incident*(_Keyboard>.5?1.04:1.42)+spill*saturate(dot(n,s)));
       float3 r=reflect(-v,n);
       half fresnel=.035+.38*pow(1-saturate(dot(n,v)),5);
       if (_Night<.5){
           float3 reflected=BoxProjectedCubemapDirection(r,i.world,unity_SpecCube0_ProbePosition,
                                                       unity_SpecCube0_BoxMin,unity_SpecCube0_BoxMax);
           half3 env=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflected,6*(1-gloss)),unity_SpecCube0_HDR);
           c+=env*fresnel*lerp(.26,1.45,gloss);
           half3 lamp=normalize(float3(1.54,2.38,1.79)-i.world);
           half d=saturate(dot(n,normalize(v+lamp)));
           c+=incident*pow(d,exp2(3+6*gloss))*fresnel*(.7+gloss*gloss*3);
           // Resolve the bright diffuser and window on the polished ball,
           // which are otherwise lost in the rough 64px room cubemap.
           if(gloss>.65) {
               float3 win=i.world+r*(i.world.x/max(-r.x,.001));
               half pane=(1-smoothstep(.77,.95,abs(win.z-1.83)))*(1-smoothstep(.57,.75,abs(win.y-1.415)));
               half lit=saturate(incident.r*3);
               c+=lit*(pane*fresnel*half3(1.36,1.47,1.68)+2.7*pow(saturate(dot(r,lamp)),820));
           }
       }
       c+=spill*pow(saturate(dot(r,s)),3+12*gloss)*fresnel*3;
       return half4(c+led,1);
   }
   ENDCG
  }
  UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
 }
}
