Shader "Langley/Optic" {
 Properties { [HideInInspector] _Center("Center",Vector)=(0,0,0,0)
_Color("Tint",Color)=(1,1,1,1)}
 SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent"}
 GrabPass {"_LangleyLensScene"}
 Pass {
 Cull Off ZWrite Off
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _LangleyLensScene;
 struct v2f {float4 pos:SV_POSITION;float4 uv:TEXCOORD0;float4 origin:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO};
 float4 _Center;
 v2f vert(appdata_base v){
 UNITY_SETUP_INSTANCE_ID(v);
 v2f o; UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.pos=UnityObjectToClipPos(v.vertex);
 o.uv=ComputeGrabScreenPos(o.pos);
 o.origin=ComputeGrabScreenPos(UnityObjectToClipPos(_Center.xyz));
 return o;
 }
 fixed4 frag(v2f i):SV_Target{
 float2 a=i.uv.xy/i.uv.w,b=i.origin.xy/max(.001,i.origin.w);
 return tex2D(_LangleyLensScene,lerp(b,a,.59))*float4(.94,.98,1,1);
 }
 ENDCG
 }
 }
}
