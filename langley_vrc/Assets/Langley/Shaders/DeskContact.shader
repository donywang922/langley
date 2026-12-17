Shader "Langley/DeskContact" {
 Properties {
    _MainTex ("Occlusion R, lamp visibility loss G",2D)="black"{}
    _Shape ("Footprint",Float)=0
 }
 SubShader {
  Tags { "Queue"="AlphaTest+90" "RenderType"="Transparent" "DisableBatching"="True" }
  Pass {
   ZWrite Off
   Cull Off
   Blend DstColor Zero
   Offset -1,-1
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float _Shape;
   struct Output {
       float4 pos:SV_POSITION;
       float2 uv:TEXCOORD0;
       float3 worldXZHeight:TEXCOORD1;
       UNITY_VERTEX_OUTPUT_STEREO
   };
   Output vert(appdata_base v){
       Output o;
       UNITY_SETUP_INSTANCE_ID(v);
       UNITY_INITIALIZE_OUTPUT(Output,o);
       UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
       float3 center=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
       float3 w=mul(unity_ObjectToWorld,v.vertex).xyz;
       float2 tile=float2(fmod(_Shape,3),floor(_Shape/3));
       o.uv=(tile*170+6+(v.vertex.xy+.5)*160)/512;
       o.worldXZHeight=float3(w.xz,center.y);
       bool glass=center.x>.355 && center.x<.805 && center.z>.237;
       w.y=glass?.73365:.73045;
       o.pos=UnityWorldToClipPos(w);
       return o;
   }
   half4 frag(Output i):SV_Target {
       clip(min(i.worldXZHeight.xy-float2(.06,.033),float2(1.47,.643)-i.worldXZHeight.xy));
       float rise=(i.worldXZHeight.z-.733)*1000;
       float falloff=(1-smoothstep(1,45,rise))*smoothstep(-14,-4,rise);
       // Lamp visibility under the shelf is already included in the static bake.
       half2 shadow=tex2D(_MainTex,i.uv).rg;
       half occlusion=shadow.r*.57+shadow.g*.34*smoothstep(.31,.40,i.worldXZHeight.y);
       return half4((1-occlusion*falloff).xxx,1);
   }
   ENDCG
  }
 }
}
