Shader "Langley/WallMirror"
{
    Properties
    {
        [HideInInspector] _ReflectionTex0 ("Left", 2D) = "black" {}
        [HideInInspector] _ReflectionTex1 ("Right", 2D) = "black" {}
        _Origin ("Origin ZY and direction", Vector) = (0,0,1,0)
        _Radius ("Radius", Float) = 5
        _Sweep ("Sweep", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _ReflectionTex0, _ReflectionTex1;
            float4 _Origin;
            float _Radius, _Sweep;
            struct output
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                float2 wall : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            output vert(appdata_base v)
            {
                output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeNonStereoScreenPos(o.pos);
                o.wall = mul(unity_ObjectToWorld, v.vertex).zy;
                return o;
            }
            half4 frag(output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float edge = (_Radius * _Sweep - distance(i.wall, _Origin.xy)) * _Origin.z;
                clip(edge);
                half3 c = unity_StereoEyeIndex == 0
                    ? tex2Dproj(_ReflectionTex0, UNITY_PROJ_COORD(i.screen)).rgb
                    : tex2Dproj(_ReflectionTex1, UNITY_PROJ_COORD(i.screen)).rgb;
                float rim = exp2(-edge*120) + .24 * exp2(-abs(edge-.038)*160);
                return half4(c + half3(.35,.82,1)*rim,1);
            }
            ENDCG
        }
    }
}
