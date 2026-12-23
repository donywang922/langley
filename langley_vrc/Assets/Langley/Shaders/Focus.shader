Shader "Langley/Focus" {
 SubShader {
 Tags {"Queue"="Transparent+2" "RenderType"="Transparent"}
 Pass {
 ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
 Offset -1,-1
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
 v2f vert(appdata_base v) {
 UNITY_SETUP_INSTANCE_ID(v);v2f o;UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;
 }
 float _UdonLangleyNight;
 half4 frag(v2f i):SV_Target {
 float r=length(i.uv);
 float ring=exp(-140*(r-.67)*(r-.67));
 float spot=exp(-13*r*r);
 return float4(lerp(.015,float3(1.3,1.18,.98),saturate(spot*4)),(.31*ring+.66*spot)*(1-_UdonLangleyNight));
 }
 ENDCG
 }
 }
}
