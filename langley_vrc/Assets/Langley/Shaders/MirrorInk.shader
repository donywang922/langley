Shader "Langley/MirrorInk"
{
    Properties
    {
        _MainTex ("Paint on white", 2D) = "white" {}
        _Intensity ("Room light", Float) = .55
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Intensity;
            struct output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            output vert(appdata_base v)
            {
                output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }
            half4 frag(output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 ink = tex2D(_MainTex,i.uv).rgb;
                // The project's RGB decal importer drops alpha. Keep white paper clear.
                half coverage = 1-smoothstep(.65,.97,min(ink.r,min(ink.g,ink.b)));
                return half4(ink * _Intensity,coverage*.96);
            }
            ENDCG
        }
    }
}
