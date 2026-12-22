Shader "Langley/OfficeChair"
{
    Properties
    {
        _MainTex ("Lever markings", 2D) = "black" {}
        _Light ("Room light", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:readFinish addshadow noforwardadd nolightmap
        #pragma target 3.5
        sampler2D _MainTex;
        half _Light;
        struct Input
        {
            float2 uv_MainTex;
            float2 finish;
            float4 color : COLOR;
            float3 worldNormal;
            float3 worldPos;
        };
        void readFinish(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.finish = v.texcoord1.xy;
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 uv = i.uv_MainTex;
            half3 base = i.color.rgb;
            if (i.finish.y > 1.5)
            {
                float inside = all(uv>=0) && all(uv<=1);
                base = lerp(base,half3(.62,.66,.68),inside*tex2D(_MainTex,uv).r);
            }
            else if (i.finish.y > .5)
            {
                float2 weave = cos(6.283185*uv)*saturate(1-fwidth(uv));
                base *= 1+.1*weave.y+.025*weave.x;
            }
            half3 lamp=normalize(float3(1.54,2.38,1.79)-i.worldPos);
            half diffuse=saturate(dot(normalize(i.worldNormal),lamp));
            o.Albedo = base*_Light;
            o.Smoothness = 1-i.color.a;
            o.Metallic = i.finish.x;
            o.Emission = o.Albedo*(.08+.22*diffuse);
        }
        ENDCG
    }
    Fallback "Standard"
}
