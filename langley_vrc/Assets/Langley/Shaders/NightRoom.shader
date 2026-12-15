Shader "Langley/NightRoom"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _NightMap ("Baked night", 2D) = "white" {}
        _NightST ("Atlas remapping", Vector) = (1,1,0,0)
        _Probe ("Diffuse probe", Vector) = (0,0,0,0)
        _EmissionMap ("Indicators", 2D) = "black" {}
        [HDR] _EmissionColor ("LED intensity", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex, _NightMap, _EmissionMap;
            float4 _MainTex_ST, _NightST;
            half4 _Probe, _Color, _EmissionColor;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 lm : TEXCOORD1;
                half facing : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.facing = saturate(dot(UnityObjectToWorldNormal(v.normal), normalize(float3(-1,.55,.45))));
                // For static batches Unity has already applied the daytime atlas transform.
                float2 day = v.uv1 * unity_LightmapST.xy + unity_LightmapST.zw;
                o.lm = day * _NightST.xy + _NightST.zw;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half3 light = _Probe.rgb * (.42 + i.facing);
                if (_Probe.w < .5)
                    light = DecodeLightmap(tex2D(_NightMap, i.lm));
                half3 diffuse = tex2D(_MainTex, i.uv).rgb * _Color.rgb * light;
                half3 leds = tex2D(_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                return half4(diffuse + leds, 1);
            }
            ENDCG
        }
    }
}
