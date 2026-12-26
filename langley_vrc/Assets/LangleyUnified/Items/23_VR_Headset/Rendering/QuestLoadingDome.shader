Shader "Langley/QuestLoadingDome"
{
    Properties
    {
        _PanelTex ("Front Loading Panel (RGBA)", 2D) = "black" {}
        _TopColor ("Top Void Color", Color) = (0.005, 0.195, 0.252, 1)
        _MidColor ("Horizon Void Color", Color) = (0.005, 0.179, 0.231, 1)
        _BotColor ("Bottom Void Color", Color) = (0.008, 0.158, 0.207, 1)
        _BokehColor ("Bokeh Tint", Color) = (0.28, 0.56, 0.62, 1)
        _BokehIntensity ("Bokeh Intensity", Range(0, 0.6)) = 0.16
        _PanelHalfW ("Panel Half Tan-X", Range(0.25, 1.1)) = 0.56
        _PanelAspect ("Panel Aspect (W/H)", Float) = 1.6623
    }

    SubShader
    {
        Tags { "Queue"="Overlay+10" "RenderType"="Opaque" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        Cull Front
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _PanelTex;
            half4 _TopColor;
            half4 _MidColor;
            half4 _BotColor;
            half4 _BokehColor;
            half _BokehIntensity;
            float _PanelHalfW;
            float _PanelAspect;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            // Seamless 3D directional bokeh field (zero UV seam or pole distortion)
            half BokehLayer(float3 dir, float scale, float drift)
            {
                float3 p = dir * scale + float3(0.0, -drift, 0.0);
                float3 id = floor(p);
                float3 f = frac(p);
                half acc = 0.0;
                [unroll]
                for (int x = -1; x <= 1; x++)
                [unroll]
                for (int y = -1; y <= 1; y++)
                [unroll]
                for (int z = -1; z <= 1; z++)
                {
                    float3 offs = float3(x, y, z);
                    float3 h = Hash33(id + offs);
                    // Only ~35% of cells spawn a bokeh orb
                    float active = step(0.62, h.x);
                    float3 center = offs + 0.15 + 0.70 * h;
                    float dist = length(f - center);
                    float rad = lerp(0.18, 0.42, h.y);
                    float orb = smoothstep(rad, rad * 0.25, dist) * active * lerp(0.35, 1.0, h.z);
                    acc += orb;
                }
                return saturate(acc);
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);

                // 360-degree dark teal VRChat loading void
                half upT = saturate(d.y * 1.15);
                half dnT = saturate(-d.y * 1.15);
                half3 bg = lerp(_MidColor.rgb, _TopColor.rgb, upT);
                bg = lerp(bg, _BotColor.rgb, dnT);

                // Soft subtle 3D bokeh orbs across the full 360 sphere
                half b1 = BokehLayer(d, 5.5, _Time.y * 0.04);
                half b2 = BokehLayer(d + float3(1.7, 0.3, -2.1), 11.0, _Time.y * 0.07);
                bg += _BokehColor.rgb * (_BokehIntensity * (b1 * 0.65 + b2 * 0.45));

                // Rectilinear front loading card projection (+Z forward)
                if (d.z > 0.15)
                {
                    float halfH = _PanelHalfW / max(_PanelAspect, 0.1);
                    float2 proj = d.xy / d.z;
                    float2 uv = float2(proj.x / (_PanelHalfW * 2.0) + 0.5, proj.y / (halfH * 2.0) + 0.5);
                    if (uv.x > 0.0 && uv.x < 1.0 && uv.y > 0.0 && uv.y < 1.0)
                    {
                        half4 card = tex2D(_PanelTex, uv);
                        bg = lerp(bg, card.rgb, card.a);
                    }
                }

                return half4(bg, 1.0);
            }
            ENDCG
        }
    }
}
