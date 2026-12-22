Shader "Langley/ThrowMotion"
{
    Properties { _Inertia ("Local delta v, yaw impulse and dt", Vector) = (0,0,0,0) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #include "UnityCustomRenderTexture.cginc"
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment stepCloth
            #pragma target 3.5
            float4 _Inertia;

            // RG is horizontal displacement from the settled pattern, BA is
            // velocity. Neighbour tension propagates motion across the sheet.
            float4 stepCloth(v2f_customrendertexture i) : SV_Target
            {
                float dt = min(.025, _Inertia.w);
                if (dt <= 0) return 0;
                float2 uv = i.globalTexcoord.xy;
                float2 du = float2(1.0/161,0);
                float2 dv = float2(0,1.0/101);
                float4 s = tex2D(_SelfTexture2D, uv);
                float2 tension = tex2D(_SelfTexture2D,uv+du).xy + tex2D(_SelfTexture2D,uv-du).xy
                               + tex2D(_SelfTexture2D,uv+dv).xy + tex2D(_SelfTexture2D,uv-dv).xy - 4*s.xy;
                float free = smoothstep(.04,.75,uv.y);
                float2 arm = float2(.4-.27*abs(uv.x*2-1), .74*(.5-uv.x));
                float2 impulse = _Inertia.xy + _Inertia.z * arm;
                float2 vel = s.zw + dt * (410*tension - lerp(218,48,free)*s.xy);
                vel += clamp(impulse,-2,2) * (.09+.26*free);
                vel *= exp(-dt * (5.1 + 6*smoothstep(.88,1,uv.y)));
                float2 p = s.xy + dt*vel;
                float pin = smoothstep(.025,.11,uv.y);
                p *= min(1, .077 / max(.00001,length(p)));
                return float4(p,vel)*pin;
            }
            ENDCG
        }
    }
}
