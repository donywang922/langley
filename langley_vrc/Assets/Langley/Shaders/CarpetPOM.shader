Shader "Langley/CarpetPOM"
{
    Properties
    {
    _MovingDepth("Moving depth",2D)="black"{}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 0.85
        _HeightMap ("Height Map", 2D) = "gray" {}
        _HeightScale ("POM Depth (UV)", Range(0.0, 0.08)) = 0.028
        _GrazingBias ("Grazing Clamp", Range(0.08, 0.6)) = 0.22
        _MinSteps ("Min Ray Steps", Range(4, 32)) = 10
        _MaxSteps ("Max Ray Steps", Range(8, 48)) = 28
        _CavityAO ("Crevice AO", Range(0, 0.65)) = 0.26
        _MicroShadow ("Micro Self-Shadow", Range(0, 0.85)) = 0.34
        _SheenStrength ("Carpet Velvet Sheen", Range(0, 0.5)) = 0.14
        _Glossiness ("Smoothness", Range(0, 1)) = 0.06
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _FadeStart ("POM Fade Start (m)", Float) = 2.0
        _FadeEnd ("POM Fade End (m)", Float) = 4.2
        _CeilingLightPos ("Ceiling Light World Pos", Vector) = (1.54, 2.38, 1.79, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5

        #include "UnityCG.cginc"
    #include "MovingShadow.cginc"

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _HeightMap;

        fixed4 _Color;
        half _BumpScale;
        half _HeightScale;
        half _GrazingBias;
        half _MinSteps;
        half _MaxSteps;
        half _CavityAO;
        half _MicroShadow;
        half _SheenStrength;
        half _Glossiness;
        half _Metallic;
        float _FadeStart;
        float _FadeEnd;
        float4 _CeilingLightPos;

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
            float3 worldPos;
            float3 tsLightDir;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            TANGENT_SPACE_ROTATION;
            float3 worldP = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 objLightDir = mul((float3x3)unity_WorldToObject, _CeilingLightPos.xyz - worldP);
            o.tsLightDir = mul(rotation, objLightDir);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 baseUV = IN.uv_MainTex;
            float2 ddxUV = ddx(baseUV);
            float2 ddyUV = ddy(baseUV);
            float3 v = normalize(IN.viewDir);

            float dist = distance(_WorldSpaceCameraPos, IN.worldPos);
            float fade = 1.0 - smoothstep(_FadeStart, _FadeEnd, dist);
            float effHeight = _HeightScale * fade;

            float2 uv = baseUV;
            float hitHeight = tex2Dgrad(_HeightMap, baseUV, ddxUV, ddyUV).r;

            if (effHeight > 0.0002 && v.z > 0.01)
            {
                float numLayers = round(lerp(_MaxSteps, _MinSteps, saturate(v.z)));
                float layerDepth = 1.0 / numLayers;
                float2 maxOffset = (v.xy / (v.z + _GrazingBias)) * effHeight;
                float2 deltaUV = maxOffset / numLayers;

                float currentLayerDepth = 0.0;
                float2 currentUV = baseUV;
                float currentMapDepth = 1.0 - hitHeight;

                [loop]
                for (int i = 0; i < 48; i++)
                {
                    if (currentLayerDepth >= currentMapDepth || i >= (int)numLayers)
                        break;
                    currentUV -= deltaUV;
                    currentLayerDepth += layerDepth;
                    currentMapDepth = 1.0 - tex2Dgrad(_HeightMap, currentUV, ddxUV, ddyUV).r;
                }

                float2 prevUV = currentUV + deltaUV;
                float afterDepth = currentMapDepth - currentLayerDepth;
                float prevMapDepth = 1.0 - tex2Dgrad(_HeightMap, prevUV, ddxUV, ddyUV).r;
                float beforeDepth = prevMapDepth - (currentLayerDepth - layerDepth);
                float weight = saturate(afterDepth / min(-1e-5, afterDepth - beforeDepth));
                uv = lerp(currentUV, prevUV, weight);
                hitHeight = tex2Dgrad(_HeightMap, uv, ddxUV, ddyUV).r;
            }

            float microShadow = 1.0;
            if (effHeight > 0.0002 && _MicroShadow > 0.001)
            {
                float3 l = normalize(IN.tsLightDir);
                if (l.z > 0.05)
                {
                    float2 shadowStep = (l.xy / (l.z + 0.25)) * effHeight * (1.0 - hitHeight);
                    float maxOcc = 0.0;
                    [unroll]
                    for (int s = 1; s <= 4; s++)
                    {
                        float frac = s * 0.25;
                        float sampleH = tex2Dgrad(_HeightMap, uv + shadowStep * frac, ddxUV, ddyUV).r;
                        float rayH = hitHeight + (1.0 - hitHeight) * frac;
                        maxOcc = max(maxOcc, (sampleH - rayH) * (1.0 - frac * 0.35));
                    }
                    microShadow = 1.0 - saturate(maxOcc * 2.8) * _MicroShadow * fade;
                }
            }

            fixed4 albedo = tex2Dgrad(_MainTex, uv, ddxUV, ddyUV) * _Color;
            float3 normalTS = UnpackScaleNormal(tex2Dgrad(_BumpMap, uv, ddxUV, ddyUV), _BumpScale);

            float cavity = lerp(1.0 - _CavityAO * fade, 1.0, hitHeight);
            float fresnel = pow(1.0 - saturate(dot(normalTS, v)), 3.2);
            float sheen = fresnel * _SheenStrength * lerp(0.35, 1.15, hitHeight) * fade;
            float avgComp = 1.0 + _CavityAO * 0.35 * fade + _MicroShadow * 0.12 * fade;

            o.Albedo = saturate(albedo.rgb * cavity * microShadow * avgComp + sheen * albedo.rgb * 0.85);
            #if !defined(UNITY_PASS_META)
            o.Albedo*=MovingShadow(IN.worldPos);
            // Ground contact for the 50 x 40 cm carton, rotated 12 degrees.
            float2 offset=IN.worldPos.xz-float2(1.630,3.220);
            float2 localXZ=mul(float2x2(.978148,-.207912,.207912,.978148),offset);
            float edge=length(max(abs(localXZ)-float2(.25,.20),0));
            o.Albedo*=1-.32*(1-smoothstep(0,.034,edge))-.16*(1-smoothstep(0,.14,edge));
            #endif
            o.Normal = normalTS;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = albedo.a;
        }
        ENDCG
    }

    FallBack "Standard"
}
