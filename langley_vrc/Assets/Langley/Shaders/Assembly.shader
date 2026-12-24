Shader "Langley/Assembly" {
 Properties {
    _PaperAO("Paper occlusion",2D)="white"{}
    _MovingDepth("Moving depth",2D)="black"{}
 _Color("Color",Color)=(1,1,1,1)
 _MainTex("Surface",2D)="white"{}
 _Glossiness("Smoothness",Range(0,1))=.3
 _Glow("Glow",Color)=(0,0,0,1)
 _On("On",Float)=0
 _Mode("Mode",Float)=0
 _Panel("Screen",2D)="black"{}
 _Live("Camera",2D)="black"{}
 }
 SubShader {
 CGPROGRAM
    #include "UnityCG.cginc"
    #include "MovingShadow.cginc"
 #pragma surface surf Standard addshadow vertex:vert
 #pragma target 3.0
 #pragma shader_feature_local _RECEIVE_MOVING
 #pragma shader_feature_local _PAPER_AO
 sampler2D _PaperAO;
 sampler2D _MainTex,_Panel,_Live;
 float4 _Color,_Glow;
 float _Glossiness,_On,_Mode,_UdonLangleyNight,_Begin;
 float4 _RedDrop,_BlackDrop;
 void vert(inout appdata_full v){
    if(_Mode==8)v.vertex.xyz+=_RedDrop.xyz*v.texcoord2.x+_BlackDrop.xyz*v.texcoord2.y;
 }
 struct Input {float2 uv_MainTex;
 #ifdef _PAPER_AO
 float2 uv2_PaperAO;
 #endif
 float3 worldPos;};
 void surf(Input i,inout SurfaceOutputStandard o){
 float2 p=i.uv_MainTex;
 half3 base=tex2D(_MainTex,p).rgb*_Color.rgb;
 o.Albedo=base*lerp(1,.015,_UdonLangleyNight);
 o.Smoothness=_Glossiness;
 #if defined(_PAPER_AO) && !defined(UNITY_PASS_META)
 o.Albedo*=tex2D(_PaperAO,i.uv2_PaperAO).r;
 #endif
 #if !defined(UNITY_PASS_META) && defined(_RECEIVE_MOVING)
 o.Albedo*=MovingShadow(i.worldPos);
 #endif
 o.Emission=_Glow.rgb;
 if(_Mode==1)o.Emission=_On*float3(.04,.7,.95);
 if(_Mode==2)o.Emission=_UdonLangleyNight*float3(.045,.0001,.0001)*smoothstep(.15,.6,base.r);
 if(_Mode==3 || _Mode==4 || _Mode==5 || _Mode==6){
    o.Albedo=.008;
    half3 col=tex2D(_Panel,p).rgb;
    if(_Mode==3){
       float trace=( _Time.y-_Begin )*1.18;
       float order=p.y<.5 ? .25*saturate((p.x-.387)/.226) :
           .25+.38*step(.5,p.x)+.37*saturate((p.x-(p.x<.5?.162:.612))/.226);
       if(max(col.r,col.b)-col.g>.12 && trace<order)col=float3(.93,.965,1);
    }
    if(_Mode==4){
       float2 uv=(p-float2(.215,.105))/float2(.77,.81);
       if(all(uv>0)&&all(uv<1))col=tex2D(_Live,uv).rgb;
    }
    if(_Mode==5){
       float idx=floor(_Time.y*9)%6;
       col=tex2D(_Panel,float2(p.x,(p.y+idx)/6)).rgb;
    }
    o.Emission=col*_On*.78;
 }
 if(_Mode==7)o.Emission=base*_On*.55+_On*float3(.026,.08,.14);
 }
 ENDCG
 }
 Fallback "Diffuse"
}
