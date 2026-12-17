Shader "Hidden/Langley/CheckDuvet" {
 Properties { _State ("State",2D)="black"{} _Rest ("Rest",2D)="black"{} _Live ("Running",Float)=0 }
 SubShader {
    Pass {
        Cull Off ZWrite Off ZTest Always
        CGPROGRAM
        #pragma target 4.5
        #pragma vertex vert_img
        #pragma fragment inspect
        #include "UnityCG.cginc"
        #include "../Shaders/DuvetSurface.cginc"
        float4 inspect(v2f_img i):SV_Target {
            int2 k=int2(i.pos.xy);
            float3 n,t;
            float3 p=quiltPoint(float2(k.x,k.y%63)/62,k.y<63?1:-1,n,t);
            return float4(p,k.y);
        }
        ENDCG
    }
 }
}
