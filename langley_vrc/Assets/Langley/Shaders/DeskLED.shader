Shader "Langley/DeskLED" {
 SubShader {
  Tags { "Queue"="Geometry+30" }
  Pass {
   Blend One One
   Offset -2,-4
   ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct v2f {
     float4 pos:SV_POSITION;
     float2 uv:TEXCOORD0;
     float3 local:TEXCOORD1;
     UNITY_VERTEX_OUTPUT_STEREO
   };
   v2f vert(appdata_base v){
     v2f o;
     UNITY_SETUP_INSTANCE_ID(v);
     UNITY_INITIALIZE_OUTPUT(v2f,o);
     UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
     o.pos=UnityObjectToClipPos(v.vertex);
     o.uv=v.texcoord;
     o.local=mul((float3x3)unity_ObjectToWorld,v.vertex.xyz);
     return o;
   }
   half4 frag(v2f i):SV_Target {
     float f=floor(i.local.x/.03247+4)*.83;
     return half4(.47*pow(.5+.5*cos(f+float3(0,2.094,4.189)),2),1);
   }
   ENDCG
  }
 }
}
