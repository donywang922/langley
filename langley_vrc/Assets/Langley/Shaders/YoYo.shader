Shader "Langley/YoYo"
{
    Properties
    {
        _MainTex ("Cup and string", 2D) = "white" {}
        _Free ("Unwound fraction", Range(0,1)) = 0
        _Light ("Room light", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:unwind addshadow noforwardadd nolightmap
        #pragma target 3.0
        sampler2D _MainTex;
        half _Free, _Light;
        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
            fixed4 color : COLOR;
        };

        void unwind(inout appdata_full v)
        {
            // Keep the winding outside the 6.35 mm bearing. Tuck the
            // loose finger loop inside the coil as soon as it is thrown.
            if (v.color.b > .5)
            {
                float r = length(v.vertex.xz);
                float coil = lerp(.006, min(.013, r), sqrt(saturate(1 - _Free)));
                float3 p = float3(v.vertex.x, clamp(v.vertex.y, -.0019, .0019), v.vertex.z);
                p.xz *= coil / max(r, .0001);
                v.vertex.xyz = lerp(v.vertex.xyz, p, saturate(_Free * 30));
            }
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            o.Albedo = tex2D(_MainTex, i.uv_MainTex).rgb * _Light;
            o.Metallic = i.color.g;
            o.Smoothness = 1 - i.color.r;
            // The low resolution room probe loses the ceiling diffuser.
            // Match the workstation's broad satin lobe and small highlights.
            half3 n = normalize(i.worldNormal);
            half3 view = normalize(UnityWorldSpaceViewDir(i.worldPos));
            half3 lamp = normalize(float3(1.54,2.38,1.79) - i.worldPos);
            half h = saturate(dot(n,normalize(lamp+view)));
            half3 sheen = lerp(o.Albedo, half3(.92,.86,.82), .08);
            o.Emission = o.Albedo * (.12 + .46 * saturate(dot(n,lamp))) +
                _Light * o.Metallic * (sheen * pow(h,36)*1.3 + .18 * pow(h,210));
        }
        ENDCG
    }
    Fallback "Standard"
}
