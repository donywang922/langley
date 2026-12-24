Shader "Langley/ShadowReceiver" {
 Properties {
    _Color("Tint", Color)=(1,1,1,1)
    _MainTex("Albedo",2D)="white"{}
    _Glossiness("Smoothness", Range(0,1))=.3
    _Metallic("Metallic", Range(0,1))=0
    _BumpMap("Normal",2D)="bump"{}
    _BumpScale("Normal strength",Float)=1
    _DetailNormalMap("Detail",2D)="bump"{}
    _DetailAlbedoMap("Detail UV",2D)="gray"{}
    _DetailNormalMapScale("Detail strength",Float)=1
    _MovingDepth("Moving depth",2D)="black"{}
 }
 SubShader {
    Tags {"RenderType"="Opaque"}
    CGPROGRAM
    #pragma target 3.5
    #pragma surface surf Standard addshadow
    #pragma shader_feature_local _NORMALMAP
    #pragma shader_feature_local _DETAIL_MULX2
    #include "UnityCG.cginc"
    #include "UnityStandardUtils.cginc"
    #include "MovingShadow.cginc"
    sampler2D _MainTex,_BumpMap,_DetailNormalMap;
    half4 _Color;
    half _Glossiness,_Metallic,_BumpScale,_DetailNormalMapScale;
    struct Input { float2 uv_MainTex; float2 uv_DetailAlbedoMap; float3 worldPos; };
    void surf(Input i,inout SurfaceOutputStandard o) {
        o.Albedo=tex2D(_MainTex,i.uv_MainTex).rgb*_Color.rgb;
        o.Metallic=_Metallic;
        o.Smoothness=_Glossiness;
        #ifdef _NORMALMAP
            o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale);
            #ifdef _DETAIL_MULX2
                o.Normal=BlendNormals(o.Normal,UnpackScaleNormal(tex2D(_DetailNormalMap,i.uv_DetailAlbedoMap),_DetailNormalMapScale));
            #endif
        #endif
        #if !defined(UNITY_PASS_META)
            o.Albedo*=MovingShadow(i.worldPos);
        #endif
    }
    ENDCG
 }
 Fallback "Standard"
}
