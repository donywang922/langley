Shader "Langley/WindowBlinds"
{
    Properties
    {
        _MainTex ("Joinery", 2D) = "white" {}
        _NightMap ("Room at night", 2D) = "black" {}
        _NightST ("Night atlas", Vector) = (1,1,0,0)
        _Lift ("Travel (m)", Float) = 0
        _Dark ("Lights off", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _NightMap;
            float4 _NightST;
            float _Lift, _Dark;
            struct Input {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 lm : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // World-space dimensions from Blender/build_room.py blinds(). The long
            // rails and blades have vertices only at their ends. Cords are inboard.
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
                if (abs(p.z - 1.83) < .84)
                {
                    if (p.y < 1) p.y += _Lift;
                }
                else if (p.y < .8345)
                    p.y += _Lift;
                else if (abs(p.z - 1.83) < .8735)
                {
                    // Recover the centreline before rotating the blade flat. The
                    // tilt term keeps both edges on the same discrete blade index.
                    float pitch = (1.998 - .855) / 29;
                    float index = round((p.y - .855 - (p.x + .030) * 1.03553) / pitch);
                    float center = .855 + index * pitch;
                    // Only flatten a slat when the accumulating stack reaches it.
                    float stack = .837 + _Lift + index * .0046;
                    float angle = radians(46.0) * saturate(1.0 + (stack - center) / .018);
                    float s, c;
                    sincos(angle, s, c);
                    float2 d = p.xy - float2(-.030, center);
                    p.x = -.030 + dot(d, float2(c,s));
                    p.y = max(center, stack) + dot(d, float2(-s,c));
                }
                o.pos = UnityWorldToClipPos(p);
                o.uv = v.uv;
                o.lm = v.uv1 * unity_LightmapST.xy + unity_LightmapST.zw;
                return o;
            }

            half4 frag(Output i) : SV_Target
            {
                half3 light = .45;
                #if defined(LIGHTMAP_ON)
                light = DecodeLightmap(UNITY_SAMPLE_TEX2D(unity_Lightmap, i.lm));
                #endif
                if (_Dark > .5) light = DecodeLightmap(tex2D(_NightMap, i.lm * _NightST.xy + _NightST.zw));
                return half4(tex2D(_MainTex, i.uv).rgb * light, 1);
            }
            ENDCG
        }
    }
}
