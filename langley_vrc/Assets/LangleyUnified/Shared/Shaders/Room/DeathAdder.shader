Shader "Langley/DeathAdder"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            Blend One One
            ColorMask RGB
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 mm : TEXCOORD0;
                float3 view : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 x = mul((float3x3)unity_ObjectToWorld,float3(1,0,0));
                float3 y = mul((float3x3)unity_ObjectToWorld,float3(0,1,0));
                o.mm = v.vertex.xy * float2(length(x),length(y)) * 1000;
                float3 eye = _WorldSpaceCameraPos;
                #if defined(USING_STEREO_MATRICES)
                    // Use the same beam intensity for both eyes at close range.
                    eye = (unity_StereoWorldSpaceCameraPos[0]+unity_StereoWorldSpaceCameraPos[1])*.5;
                #endif
                float3 dir = eye - mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                o.view = mul(float3x3(normalize(x),normalize(y),-normalize(cross(x,y))),dir);
                return o;
            }

            float spot(float2 p,float radius)
            {
                return exp2(-dot(p,p)/(radius*radius));
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Measured on the imported DeskDevices mesh. Offset the apparent
                // position for the depth of each emitter behind the overlay.
                float3 axis = normalize(i.view);
                float2 slope = (i.view.xy - i.mm*.001) / max(.02,i.view.z);
                float2 led = i.mm - float2(18.76,-1.16) - slope*.59;
                float2 lens = i.mm - float2(-.19,3.16);
                float2 p = lens - slope*1.96;
                float2 beam = axis.xy - float2(0,.055);
                float headOn = spot(beam,.118);
                float2 d = abs(p) - float2(.88,.46);
                float core = 1 - smoothstep(.03,.55,length(max(0,d)));
                float aperture = 1 - smoothstep(1.25,1.84,length(lens*float2(1,.72)));
                half3 c = half3(1,.095,.012) * (spot(led,.74)*1.9 + spot(led,2.05)*.11);
                c += half3(1,.53,.15) * spot(led,.46);
                c += aperture * (half3(.31,.009,.038)*core + half3(.13,.007,.03)*spot(p,1.38));
                c += headOn * (1-smoothstep(15,23,length(p))) * (half3(3,1.3,1.9)*core + half3(1,.12,.4) *
                    (.87*spot(p,2.43) + .36*spot(p,6.5) + .135*spot(p,11.8)));
                return half4(c * smoothstep(.32,.78,axis.z),0);
            }
            ENDCG
        }
    }
}
