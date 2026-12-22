Shader "Langley/BunnyThrow"
{
    Properties
    {
        _MainTex ("Embroidery", 2D) = "white" {}
        _Motion ("Cloth state", 2D) = "black" {}
        [NoScaleOffset] _Pile ("Fleece tilt RG and height B", 2D) = "gray" {}
        _Loft ("Pile length (mm)", Range(0,3)) = 1.12
        _Nap ("Brushed fibre contrast", Range(0,1.5)) = 1
        _Light ("Room light", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "AutoLight.cginc"
        sampler2D _MainTex, _Motion, _Pile;
        half _Light, _Nap, _Loft;

        float3 swing(float2 pattern, float weight)
        {
            float2 uv = (pattern * float2(160, 100) + .5) / float2(161, 101);
            float2 d = tex2Dlod(_Motion, float4(uv, 0, 0)).xy * weight;
            return float3(d.x, dot(d, d) * 1.45, d.y);
        }

        // Seamless triplanar sampling in undisturbed local space so coral-fleece nap
        // moves rigidly with the cloth without swimming and preserves separate embroidery UVs.
        float4 tuft(float3 p, float3 n)
        {
            float3 w = n * n;
            w *= w;
            w /= max(.0001, w.x + w.y + w.z);
            float3 a = tex2D(_Pile, p.zy).rgb - .5;
            float3 b = tex2D(_Pile, p.xz).rgb - .5;
            float3 c = tex2D(_Pile, p.xy).rgb - .5;
            float3 slope = float3(0, a.g, a.r) * w.x + float3(b.r, 0, b.g) * w.y + float3(c.rg, 0) * w.z;
            return float4(2.0 * (slope - n * dot(n, slope)), dot(float3(a.b, b.b, c.b), w));
        }

        // Smooth plush mask: 1 on clean fleece, 0 on dense satin embroidery stitches.
        half plush(half3 ink)
        {
            return smoothstep(.62, .95, min(ink.x, min(ink.y, ink.z)));
        }

        // Multiple-scattering cream fleece tint in occluded folds (warmer & richer in deep crevices,
        // clean soft butter-cream on exposed ridges — never muddy grey).
        half3 scatterAO(half ao)
        {
            half a = saturate(ao);
            half3 warmBounce = lerp(half3(.76, .66, .43), half3(1.0, 1.0, 1.0), pow(a, .62));
            return warmBounce * lerp(.27, 1.0, pow(a, 1.12));
        }
        ENDCG

        // Main coral-fleece & satin-embroidery ForwardBase pass
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma target 3.5

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 localPos : TEXCOORD2;
                float3 localNorm : TEXCOORD3;
                half4 col : TEXCOORD4; // r=baked AO, g=baked sky/lamp vis, b=seam cavity, a=motion weight
                SHADOW_COORDS(5)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.localPos = v.vertex.xyz;
                o.localNorm = v.normal;
                o.uv = v.texcoord.xy;
                o.col = v.color;
                v.vertex.xyz += swing(v.texcoord1.xy, v.color.a);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                TRANSFER_SHADOW(o);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 p = i.localPos;
                float3 nLoc = normalize(i.localNorm);

                // Clean warm pastel butter-cream fleece base (matches IMG_8631 / real_fleece.jpg)
                half3 ink = tex2D(_MainTex, i.uv).rgb;
                half fuzz = plush(ink);
                half3 creamBase = half3(.985, .902, .640);
                // Keep embroidery hues clean and true instead of over-yellowing them
                half3 baseDye = lerp(ink * half3(1.0, .985, .94), creamBase * ink, fuzz);

                // Two-scale silky coral-fleece nap:
                // 1) Fine plush micro-tufts (11.5 cm tile -> subtle velvety grain up close, zero dirty speckles)
                // 2) Macro hand-brushed nap flow (36 cm tile -> soft silky cloud shading at 1-3 m)
                float4 micro = tuft(p / .115, nLoc);
                float4 macroNap = tuft(p / .36 + float3(.17, .05, .13), nLoc);

                float3 worldSmoothN = normalize(UnityObjectToWorldNormal(nLoc));
                float3 fibreTilt = _Nap * fuzz * (micro.xyz * .48 + macroNap.xyz * .62);
                float3 worldFibreN = normalize(UnityObjectToWorldNormal(normalize(nLoc + fibreTilt)));

                float3 V = normalize(UnityWorldSpaceViewDir(i.worldPos));
                // Room ceiling lamp + soft window fill from blinds side (-X)
                float3 L_lamp = normalize(float3(1.54, 2.38, 1.79) - i.worldPos);
                float3 L_win  = normalize(float3(-1.0, .42, .25));
                float3 H_lamp = normalize(L_lamp + V);

                // Baked raytraced AO (r), directional ceiling visibility (g), and seam/hem cavity (b)
                half ao = saturate(i.col.r * i.col.b);
                half skyVis = saturate(i.col.g);
                half3 aoBounce = scatterAO(ao);

                // Soft wrapped diffuse for plush fibers (microfibers scatter light past the terminator)
                half ndlRaw = dot(worldFibreN, L_lamp);
                half ndlSmooth = dot(worldSmoothN, L_lamp);
                half wrapDiff = saturate((ndlRaw + .38) / 1.38);
                half winDiff = saturate((dot(worldFibreN, L_win) + .35) / 1.35);

                // Subtle hand-brushed silky nap shimmer (light & view angle interacting with macro nap lean)
                // Clean, smooth, velvety — NOT high-frequency noisy speckles!
                half napShimmer = _Nap * fuzz * ((ndlRaw - ndlSmooth) * .22 + macroNap.w * .14 + micro.w * .055);
                half3 albedo = baseDye * saturate(1.0 + napShimmer);

                // Room ambient GI from Unity LightProbes + directional room lights masked by baked visibility
                half3 probes = max(half3(.04, .04, .045), ShadeSH9(half4(worldFibreN, 1)));
                half shadowAtten = lerp(.65, 1.0, SHADOW_ATTENUATION(i));

                // Day vs night lighting balance matching LangleyRoom ceiling lamp & window light
                half dayLamp = (.35 * wrapDiff * lerp(.20, 1.0, skyVis) + .12 * winDiff * lerp(.32, 1.0, ao)) * shadowAtten;
                half3 directLight = half3(1.0, .98, .94) * dayLamp;
                half3 ambientLight = probes * .62 + half3(.048, .046, .042);

                // Physically-inspired Charlie/Velvet microfiber grazing sheen on exposed lit ridges
                half ndv = saturate(dot(worldSmoothN, V));
                half ndvFibre = saturate(dot(worldFibreN, V));
                half grazing = pow(1.0 - ndv, 2.35) * .65 + pow(1.0 - ndvFibre, 1.9) * .35;
                half sheenMask = fuzz * pow(ao, 1.25) * (.32 + .68 * skyVis) * (.45 + .55 * wrapDiff);
                half3 velvetSheen = half3(1.0, .96, .84) * grazing * sheenMask * .28;

                // Delicate silk satin-stitch highlight on the embroidered eyes, cheeks, nose & apple
                half embMask = 1.0 - fuzz;
                half satinSpec = pow(saturate(dot(worldSmoothN, H_lamp)), 18.0) * embMask * skyVis * .26;

                half3 litColor = (albedo * (ambientLight + directLight) + velvetSheen + baseDye * satinSpec) * aoBounce;
                // Gentle filmic shoulder roll-off so top hood crown keeps creamy warmth instead of clipping white
                litColor = litColor / (1.0 + max(0.0, litColor - .82) * .45);

                // Night mode scaling (OfficeChair sets _Light = 0.07 when ceiling lamp is off)
                half nightMix = smoothstep(.15, .85, _Light);
                half3 nightColor = albedo * half3(.026, .028, .036) * (.45 + .55 * winDiff) * aoBounce;
                half3 finalColor = lerp(nightColor, litColor, nightMix);

                return half4(finalColor, 1.0);
            }
            ENDCG
        }

        // Shadow caster with matching cloth motion displacement
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma target 3.5

            struct v2fS
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fS vertShadow(appdata_full v)
            {
                v2fS o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2fS, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                v.vertex.xyz += swing(v.texcoord1.xy, v.color.a);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                return o;
            }

            float4 fragShadow(v2fS i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i);
            }
            ENDCG
        }

        // Delicate translucent microfiber rim shell along exposed grazing silhouettes (kept for ChairSmoke & close-up softness)
        Pass
        {
            Name "FibreTips"
            Tags { "LightMode"="Always" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex tips
            #pragma fragment scatter
            #pragma multi_compile_instancing
            #pragma target 3.5

            struct Rim
            {
                float4 pos : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 norm : TEXCOORD1;
                float3 tint : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float3 strength : TEXCOORD4; // x=dist fade, y=rim, z=ao
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Rim tips(appdata_full v)
            {
                Rim o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Rim, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p = v.vertex.xyz;
                o.norm = v.normal;
                o.uv = v.texcoord.xy;
                v.vertex.xyz += swing(v.texcoord1.xy, v.color.a);
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 V = UnityWorldSpaceViewDir(world);
                half3 N = normalize(UnityObjectToWorldNormal(v.normal));
                half fade = 1.0 - smoothstep(1.2, 2.5, length(V));
                half rim = 1.0 - smoothstep(.04, .44, abs(dot(N, normalize(V))));
                half ao = saturate(v.color.r * v.color.b);
                o.strength = float3(fade, rim, ao);
                v.vertex.xyz += v.normal * (.00085 * _Loft * fade * smoothstep(.25, .75, ao));
                o.pos = UnityObjectToClipPos(v.vertex);
                half3 sh = max(half3(.22, .22, .22), ShadeSH9(half4(N, 1)));
                o.tint = half3(.99, .955, .82) * (.42 + .58 * sh) * lerp(.5, 1.0, saturate(v.color.g));
                return o;
            }

            half4 scatter(Rim i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half aoGate = smoothstep(.38, .82, i.strength.z);
                clip(i.strength.x * i.strength.y * aoGate - .02);
                float3 nLoc = normalize(i.norm);
                float4 micro = tuft(i.p / .115, nLoc);
                half clusters = tuft(i.p / .24, nLoc).w;
                half3 ink = tex2D(_MainTex, i.uv).rgb;
                half coverage = smoothstep(-.08, .20, micro.w + .75 * clusters);
                half alpha = coverage * i.strength.x * i.strength.y * aoGate * plush(ink) * saturate(_Loft) * .46;
                half3 col = i.tint * lerp(.06, 1.0, smoothstep(.15, .85, _Light)) * (1.03 + .18 * micro.w);
                return half4(col, alpha);
            }
            ENDCG
        }
    }
    Fallback "Standard"
}
