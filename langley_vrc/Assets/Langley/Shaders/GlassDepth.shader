Shader "Langley/GlassDepth" {
 SubShader {
    Tags {"RenderType"="Opaque"}
    Pass {
        ColorMask 0
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"
        float4 vert(appdata_base v):SV_POSITION {
            if(unity_OrthoParams.w<.5 || abs(unity_OrthoParams.y-4.2)>.001)
                return float4(2,2,2,1);
            return UnityObjectToClipPos(v.vertex);
        }
        half4 frag(float4 pixel:SV_POSITION):SV_Target {
            // The glass only partially blocks incident light.
            clip(frac((floor(pixel.x)+floor(pixel.y))*.5)-.25);
            return 0;
        }
        ENDCG
    }
 }
}
