Shader "Langley/Flex" {
 Properties {
 _MainTex("Braid",2D)="white"{}
 _Color("Jacket",Color)=(1,1,1,1)
 _Braid("Weave",Float)=0
 _Delta("Plug displacement",Vector)=(0,0,0,0)
 _Bend("Swing",Vector)=(0,0,0,0)
 _Reverse("Reverse",Float)=0
 }
 SubShader {
 CGPROGRAM
 #pragma surface surf Standard vertex:vert addshadow
 #pragma target 3.0
 sampler2D _MainTex;
 float4 _Delta,_Bend,_Color;
 float _Reverse,_Braid;
 float _UdonLangleyNight;
 struct Input {float2 uv_MainTex;};
 void vert(inout appdata_full v){
 float u=abs(v.color.r-_Reverse);
 float w=1-smoothstep(.025,.82,u);
 v.vertex.xyz+=w*_Delta.xyz+4*w*(1-w)*_Bend.xyz;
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
