Shader "Langley/ThrowMotion"
{
    Properties
    {
        _Inertia ("Local delta v, yaw impulse and dt", Vector) = (0,0,0,0)
        [NoScaleOffset] _Mask ("Cloth mask (R=mobility, G=damping, B=maxAmp, A=valid)", 2D) = "black" {}
    }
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
            sampler2D _Mask;

            // RG = horizontal displacement (dx, dz) in Swivel local meters.
            // BA = horizontal velocity (vx, vz).
            // _Mask bakes real chair-contact pins, damping, max amplitude, and valid-cloth island isolation.
            float4 stepCloth(v2f_customrendertexture i) : SV_Target
            {
                float dt = min(0.025, _Inertia.w);
                if (dt <= 0.0) return 0;

                float2 uv = i.globalTexcoord.xy;
                float4 m = tex2D(_Mask, uv);
                if (m.a < 0.5) return 0;

                float mob = m.r;
                float pin = smoothstep(0.004, 0.06, mob);
                if (pin <= 0.0001) return 0;

                float2 du = float2(1.0 / 81.0, 0.0);
                float2 dv = float2(0.0, 1.0 / 51.0);
                float4 s = tex2D(_SelfTexture2D, uv);

                // Masked Neumann free-edge Laplacian:
                // - Outside empty barrier pixels (a < 0.5) reflect s.xy so silhouette edges swing freely
                //   and isolated ear boxes never bleed into the main blanket.
                // - Pinned cloth cells (a >= 0.5, mob == 0) hold s == 0, naturally pulling neighbours via tension.
                float2 sL = tex2D(_Mask, uv - du).a > 0.5 ? tex2D(_SelfTexture2D, uv - du).xy : s.xy;
                float2 sR = tex2D(_Mask, uv + du).a > 0.5 ? tex2D(_SelfTexture2D, uv + du).xy : s.xy;
                float2 sD = tex2D(_Mask, uv - dv).a > 0.5 ? tex2D(_SelfTexture2D, uv - dv).xy : s.xy;
                float2 sU = tex2D(_Mask, uv + dv).a > 0.5 ? tex2D(_SelfTexture2D, uv + dv).xy : s.xy;
                float2 tension = sL + sR + sD + sU - 4.0 * s.xy;

                // Moment arm for swivel yaw impulse (separate accurate arm for isolated bunny ears)
                float2 arm = float2(0.40 - 0.24 * abs(uv.x * 2.0 - 1.0), 0.72 * (0.5 - uv.x));
                if (uv.y < 0.17 && (uv.x < 0.14 || uv.x > 0.86))
                {
                    float earSign = uv.x < 0.5 ? -1.0 : 1.0;
                    arm = float2(0.49, -0.10 * earSign);
                }

                float2 impulse = _Inertia.xy + _Inertia.z * arm;

                // Stiffness scaled for 81x51 grid spacing (CFL-stable down to 40 fps)
                float kTension = lerp(110.0, 50.0, mob);
                float kRestore = lerp(180.0, 16.0, mob);
                float2 vel = s.zw + dt * (kTension * tension - kRestore * s.xy);
                vel += clamp(impulse, -2.5, 2.5) * (0.48 * mob);
                vel *= exp(-dt * lerp(2.5, 7.6, m.g));

                float2 p = s.xy + dt * vel;

                // Soft one-way backrest cushioning (-Z swings toward chair backrest):
                // Upper/mid backrest zone cushions tightly (~1.5 cm) so cloth never pokes through backrest;
                // lower hem below the seat opens up smoothly while +Z outward swing stays 100% free.
                float maxAmp = max(0.001, m.b * 0.20);
                float belowBack = smoothstep(0.62, 0.85, uv.y);
                float minZ = -maxAmp * lerp(0.12, 0.36, belowBack);
                if (p.y < minZ)
                {
                    p.y = minZ;
                    vel.y = max(0.0, vel.y * -0.15);
                }

                float plen = length(p);
                if (plen > maxAmp)
                {
                    p *= maxAmp / plen;
                }

                return float4(p, vel) * pin;
            }
            ENDCG
        }
    }
}
