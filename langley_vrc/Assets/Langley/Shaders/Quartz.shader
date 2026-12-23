Shader "Langley/Quartz" {
 Properties {_Color("Tint",Color)=(1,1,1,1)}
 SubShader {
 CGPROGRAM
 #pragma surface surf Standard
 #pragma target 3.0
 float _UdonLangleyNight;
 struct Input { float4 color:COLOR; float3 viewDir; };
 void surf(Input i,inout SurfaceOutputStandard o){
 o.Albedo=lerp(1,.015,_UdonLangleyNight)*i.color.rgb;
 o.Smoothness=.81;
 float f=pow(saturate(dot(normalize(i.viewDir),normalize(float3(.35,.6,.7)))),110);
 o.Emission=(1-_UdonLangleyNight)*f*float3(.9,.75,1);
 }
 ENDCG
 }
 Fallback "Diffuse"
}
