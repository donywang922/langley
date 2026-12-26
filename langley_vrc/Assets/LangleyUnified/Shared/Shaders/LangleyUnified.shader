Shader "Langley/Unified"
{
    Properties
    {
        [ToggleUI] _ReceiveMoving ("Receive contact AO", Float) = 0
        [HideInInspector] _WheelStep ("Swatch detent", Float) = 0
        [Header(BaseColor Map or Vertex Color Fallback)]
        [Toggle(_USE_BASEMAP)] _UseBaseMap ("Use BaseColor Map", Float) = 0
        [MainTexture] _BaseMap ("BaseColor (RGB)", 2D) = "white" {}
        [Toggle(_MULTIPLY_VERTEX_COLOR)] _MultiplyVertexColor ("Multiply Vertex Color (Grayscale Tile)", Float) = 0
        _Color ("Tint Color (Instanced)", Color) = (1, 1, 1, 1)
        [Toggle(_ALPHATEST_ON)] _AlphaTest ("Alpha Cutout (Opaque Acrylic)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

        [Header(Mask Map R Metallic G AO B Detail A Smoothness)]
        [Toggle(_USE_MASKMAP)] _UseMaskMap ("Use Mask Map", Float) = 0
        _MaskMap ("Mask (R=Met G=AO B=Det A=Smooth)", 2D) = "white" {}
        _AOStrength ("AO Strength", Range(0, 1)) = 1.0

        [Header(Normal Map or Mesh Normal Fallback)]
        [Toggle(_USE_NORMALMAP)] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0

        [Header(Emission)]
        [Toggle(_USE_EMISSIONMAP)] _UseEmissionMap ("Use Emission Map", Float) = 0
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        [Toggle(_USE_VERTEX_EMISSION_MASK)] _UseVertexEmissionMask ("Use UV3.w Emission Mask", Float) = 0
        [Toggle(_KEYBOARD_RGB)] _KeyboardRGB ("Keyboard RGB Mode (Huntsman)", Float) = 0

        [Header(Detail Driven by DetailMask UV3.z or Mask.B)]
        [Toggle(_USE_DETAIL)] _UseDetail ("Enable Detail Micro-Surface", Float) = 0
        [Normal] _DetailNormalMap ("Detail Normal Map", 2D) = "bump" {}
        _DetailNormalScale ("Detail Normal Scale", Range(0, 2)) = 0.65
        _DetailScale ("Detail Tiling Scale", Float) = 24.0
        _DetailRoughnessBias ("Detail Roughness Bias", Range(-0.5, 0.5)) = 0.0
        _DetailMode ("Detail Mode (0=UV, 1=Triplanar, 2=FDM)", Float) = 1.0
        _PrintAxis ("FDM Print Axis (local)", Vector) = (0, 1, 0, 0)
        _DetailFadeStart ("Detail Fade Start (m)", Float) = 0.35
        _DetailFadeEnd ("Detail Fade End (m)", Float) = 1.10

        [Header(Misc)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
        _PolyOffsetFactor ("Polygon Offset Factor", Float) = 0
        _PolyOffsetUnits ("Polygon Offset Units", Float) = 0
        _NightDim ("Night Ambient Factor", Range(0, 1)) = 0.08
        [Toggle(_USE_NIGHT_LIGHTMAP)] _UseNightLightmap ("Use Baked Night Lightmap", Float) = 0
        _NightMap ("Night Lightmap", 2D) = "black" {}
        _NightST ("Night Lightmap ST", Vector) = (1, 1, 0, 0)
        _NightProbe ("Night Probe Fallback", Vector) = (0.015, 0.015, 0.018, 0)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        #include "UnityPBSLighting.cginc"
        #include "AutoLight.cginc"
        #include "LangleyPointShadow.cginc"

        half _ReceiveMoving;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        // Tight screen-space crevice contact AO applied ONLY to indirect/baked bounce
        // in ForwardBase (never ForwardAdd), grounding thin flat tools (ruler, scissors,
        // tweezers, cables) against the baked area light while letting real point-light
        // shadows handle directional casting cleanly.
        half ContactAOSample(float4 projected)
        {
            float2 uv = projected.xy / projected.w;
            float z = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
            float h = projected.w - LinearEyeDepth(z);
            return smoothstep(0.0006, 0.0028, h) * (1.0 - smoothstep(0.008, 0.032, h))
                 * saturate(120.0 * min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)));
        }
        half ContactAO(float3 world, half3 normal)
        {
            float3 eye = UnityWorldSpaceViewDir(world);
            half weight = smoothstep(0.84, 0.995, normal.y) * (1.0 - smoothstep(1.8, 3.2, dot(eye, eye)));
            half visibility = 1.0;
            float4 p = UnityWorldToClipPos(world);
            [branch] if (_ReceiveMoving >= 0.5 && weight > 0.0 && unity_OrthoParams.w <= 0.5 && p.w >= 0.025)
            {
                float4 dx = mul(UNITY_MATRIX_VP, float4(0.0026, 0, 0, 0));
                float4 dz = mul(UNITY_MATRIX_VP, float4(0, 0, 0.0026, 0));
                half inner = ContactAOSample(ComputeScreenPos(p + dx)) + ContactAOSample(ComputeScreenPos(p - dx))
                           + ContactAOSample(ComputeScreenPos(p + dz)) + ContactAOSample(ComputeScreenPos(p - dz));
                float4 a = (dx + dz) * 1.7;
                float4 b = (dx - dz) * 1.7;
                half outer = ContactAOSample(ComputeScreenPos(p + a)) + ContactAOSample(ComputeScreenPos(p - a))
                           + ContactAOSample(ComputeScreenPos(p + b)) + ContactAOSample(ComputeScreenPos(p - b));
                visibility = 1.0 - weight * min(0.38, inner * 0.14 + outer * 0.048);
            }
            return visibility;
        }

        sampler2D _BaseMap;
        float4 _BaseMap_ST;
        half _Cutoff;
        sampler2D _MaskMap;
        sampler2D _BumpMap;
        float _BumpScale;
        sampler2D _EmissionMap;
        half4 _EmissionColor;
        sampler2D _DetailNormalMap;
        float _DetailNormalScale;
        float _DetailScale;
        float _DetailRoughnessBias;
        float _DetailMode;
        float4 _PrintAxis;
        float _DetailFadeStart;
        float _DetailFadeEnd;
        half _AOStrength;
        half _NightDim;
        sampler2D _NightMap;
        float4 _NightST;
        half4 _NightProbe;

        // Global room properties driven by LangleyRoom Udon scripts
        float _UdonLangleyNight;
        float4 _UdonLangleyScreen;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct appdata_unified
        {
            float4 vertex    : POSITION;
            float3 normal    : NORMAL;
            float4 tangent   : TANGENT;
            float2 uv0       : TEXCOORD0;
            float2 uv1       : TEXCOORD1;
            float2 uv2       : TEXCOORD2;
            float4 uv3       : TEXCOORD3;
            float4 color     : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        #if defined(_SWATCH_CAM)
            #include "../../Items/34_Swatch_Wheel/Art/SwatchCam.cginc"
        #endif

        float3 ObjectPerturbToWorld(float3 perturbObj)
        {
            float3 ax = normalize(unity_ObjectToWorld._m00_m10_m20);
            float3 ay = normalize(unity_ObjectToWorld._m01_m11_m21);
            float3 az = normalize(unity_ObjectToWorld._m02_m12_m22);
            return ax * perturbObj.x + ay * perturbObj.y + az * perturbObj.z;
        }

        half3 SampleDetailNormalWS(float2 uv0, float3 objPos, float3 objNorm, float3 worldNorm, float3 worldTan, float3 worldBit)
        {
            half3 dts = half3(0, 0, 1);
            if (_DetailMode < 0.5)
            {
                // Mode 0: UV0 tiling
                dts = UnpackScaleNormal(tex2D(_DetailNormalMap, uv0 * _DetailScale), _DetailNormalScale);
                return normalize(worldTan * dts.x + worldBit * dts.y + worldNorm * dts.z);
            }
            else if (_DetailMode < 1.5)
            {
                // Mode 1: Object-space triplanar micro-detail
                float3 w = pow(abs(objNorm), 4.0);
                w /= max(w.x + w.y + w.z, 1e-5);
                half3 nx = UnpackScaleNormal(tex2D(_DetailNormalMap, objPos.zy * _DetailScale), _DetailNormalScale);
                half3 ny = UnpackScaleNormal(tex2D(_DetailNormalMap, objPos.xz * _DetailScale), _DetailNormalScale);
                half3 nz = UnpackScaleNormal(tex2D(_DetailNormalMap, objPos.xy * _DetailScale), _DetailNormalScale);
                // Blend tangent perturbations properly per axis
                float3 pX = float3(0, nx.y, nx.x);
                float3 pY = float3(ny.x, 0, ny.y);
                float3 pZ = float3(nz.x, nz.y, 0);
                float3 perturbObj = pX * w.x + pY * w.y + pZ * w.z;
                float3 worldPerturb = ObjectPerturbToWorld(perturbObj);
                worldPerturb -= worldNorm * dot(worldPerturb, worldNorm);
                return normalize(worldNorm + worldPerturb);
            }
            else
            {
                // Mode 2: FDM 3D-print layer lines orthogonal to _PrintAxis (in local Blender-converted space)
                // Note: bakeAxisConversion swaps Blender (x,y,z) -> Unity (x, z, y) approx; user controls _PrintAxis.
                float3 axis = normalize(_PrintAxis.xyz + float3(0, 1e-5, 0));
                float hCoord = dot(objPos, axis);
                float3 ref = abs(axis.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 uAxis = normalize(cross(ref, axis));
                float uCoord = dot(objPos, uAxis);
                half3 dn = UnpackScaleNormal(tex2D(_DetailNormalMap, float2(uCoord, hCoord) * _DetailScale), _DetailNormalScale);
                float3 perturbObj = axis * dn.y + uAxis * dn.x;
                float3 worldPerturb = ObjectPerturbToWorld(perturbObj);
                worldPerturb -= worldNorm * dot(worldPerturb, worldNorm);
                return normalize(worldNorm + worldPerturb);
            }
        }

        void EvalUnifiedSurface(
            float2 uv0, float4 uv3, float4 vcol, float3 objPos, float3 objNorm,
            float3 wPos, float3 wNorm, float3 wTan, float3 wBit,
            out half3 albedo, out half metallic, out half smoothness, out half ao, out half3 normalWS, out half3 emission)
        {
            half4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
            // Vertex color imported from FBX sRGB bytes -> convert to linear space
            half3 vlin = GammaToLinearSpace(saturate(vcol.rgb));

            #if defined(_USE_BASEMAP)
                half4 baseSample = tex2D(_BaseMap, uv0);
                #if defined(_ALPHATEST_ON)
                    clip(baseSample.a - _Cutoff);
                #endif
                albedo = baseSample.rgb * tint.rgb;
                #if defined(_MULTIPLY_VERTEX_COLOR)
                    albedo *= vlin;
                #endif
            #else
                albedo = vlin * tint.rgb;
            #endif

            half detailMask = 0.0;
            #if defined(_USE_MASKMAP)
                half4 mask = tex2D(_MaskMap, uv0);
                metallic = mask.r;
                ao = lerp(1.0, mask.g, _AOStrength);
                detailMask = mask.b;
                smoothness = mask.a;
            #else
                // Unity UV3 packed from Blender Surface: x=Roughness, y=Metallic, z=DetailMask, w=EmissionMask
                smoothness = saturate(1.0 - uv3.x);
                metallic = saturate(uv3.y);
                detailMask = saturate(uv3.z);
                ao = lerp(1.0, saturate(vcol.a), _AOStrength);
            #endif

            normalWS = normalize(wNorm);
            #if defined(_USE_NORMALMAP)
                half3 nts = UnpackScaleNormal(tex2D(_BumpMap, uv0), _BumpScale);
                normalWS = normalize(wTan * nts.x + wBit * nts.y + normalWS * nts.z);
            #endif

            #if defined(_USE_DETAIL)
                float camDist = distance(_WorldSpaceCameraPos, wPos);
                half detailFade = 1.0 - smoothstep(_DetailFadeStart, _DetailFadeEnd, camDist);
                half effDetail = detailMask * detailFade;
                if (effDetail > 0.005)
                {
                    half3 dNormWS = SampleDetailNormalWS(uv0, objPos, objNorm, normalWS, wTan, wBit);
                    half microCavity = saturate(length(dNormWS - normalWS) * 0.55);
                    albedo *= (1.0 - microCavity * 0.22 * effDetail);
                    normalWS = normalize(lerp(normalWS, dNormWS, effDetail));
                    smoothness = saturate(smoothness - _DetailRoughnessBias * effDetail);
                }
            #endif

            emission = half3(0, 0, 0);
            #if defined(_USE_EMISSIONMAP)
                half4 emap = tex2D(_EmissionMap, uv0);
                #if defined(_KEYBOARD_RGB)
                    bool isCap = uv0.y > 0.68;
                    bool isRing = all(abs(uv0 - float2(0.3875, 0.099)) < float2(0.034, 0.028));
                    float hue = frac(0.925 + (_Time.y - _UdonLangleyScreen.x) / 19.0);
                    half3 rgbTint = saturate(abs(frac(hue + float3(0, 0.666667, 0.333333)) * 6.0 - 3.0) - 1.0);
                    rgbTint = rgbTint * rgbTint * 0.86 + 0.085;
                    emission = emap.g * _EmissionColor.rgb;
                    emission += _UdonLangleyScreen.z * rgbTint * (isRing ? 0.88 : (isCap ? emap.r * 1.45 : 0.0));
                #else
                    emission = emap.rgb * _EmissionColor.rgb;
                #endif
            #elif defined(_USE_VERTEX_EMISSION_MASK)
                emission = saturate(uv3.w) * _EmissionColor.rgb;
            #endif
        }
        ENDCG

        // ------------------------------------------------------------------
        // ForwardBase
        // ------------------------------------------------------------------
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            Cull [_Cull]
            Offset [_PolyOffsetFactor], [_PolyOffsetUnits]

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertBase
            #pragma shader_feature_local_vertex _SWATCH_CAM
            #pragma fragment fragBase
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_BASEMAP
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _MULTIPLY_VERTEX_COLOR
            #pragma shader_feature_local _USE_MASKMAP
            #pragma shader_feature_local _USE_NORMALMAP
            #pragma shader_feature_local _USE_EMISSIONMAP
            #pragma shader_feature_local _USE_VERTEX_EMISSION_MASK
            #pragma shader_feature_local _KEYBOARD_RGB
            #pragma shader_feature_local _USE_DETAIL
            #pragma shader_feature_local _USE_NIGHT_LIGHTMAP

            struct v2fBase
            {
                float4 pos      : SV_POSITION;
                float2 uv0      : TEXCOORD0;
                float4 ambientOrLightmapUV : TEXCOORD1;
                float4 uv3      : TEXCOORD2;
                float3 wPos     : TEXCOORD3;
                float3 wNorm    : TEXCOORD4;
                float3 wTan     : TEXCOORD5;
                float3 wBit     : TEXCOORD6;
                float4 vcol     : COLOR;
                float3 objPos   : TEXCOORD7;
                float3 objNorm  : TEXCOORD8;
                UNITY_SHADOW_COORDS(9)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fBase vertBase(appdata_unified v)
            {
                v2fBase o;
                #if defined(_SWATCH_CAM)
                    SwatchPose(v);
                #endif
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_OUTPUT(v2fBase, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv0 = TRANSFORM_TEX(v.uv0, _BaseMap);
                o.uv3 = v.uv3;
                o.vcol = v.color;
                o.objPos = v.vertex.xyz;
                o.objNorm = v.normal;

                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                o.wPos = worldPos.xyz;
                half3 wNorm = UnityObjectToWorldNormal(v.normal);
                half3 wTan = UnityObjectToWorldDir(v.tangent.xyz);
                half tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                half3 wBit = cross(wNorm, wTan) * tangentSign;
                o.wNorm = wNorm;
                o.wTan = wTan;
                o.wBit = wBit;

                #ifdef LIGHTMAP_ON
                    o.ambientOrLightmapUV.xy = v.uv1.xy * unity_LightmapST.xy + unity_LightmapST.zw;
                    o.ambientOrLightmapUV.zw = 0;
                #else
                    o.ambientOrLightmapUV.rgb = ShadeSHPerVertex(wNorm, o.ambientOrLightmapUV.rgb);
                #endif

                UNITY_TRANSFER_SHADOW(o, v.uv1.xy);
                return o;
            }

            half4 fragBase(v2fBase i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half3 albedo, normalWS, emission;
                half metallic, smoothness, ao;
                EvalUnifiedSurface(i.uv0, i.uv3, i.vcol, i.objPos, i.objNorm, i.wPos, i.wNorm, i.wTan, i.wBit,
                    albedo, metallic, smoothness, ao, normalWS, emission);

                half3 specColor;
                half oneMinusReflectivity;
                half3 diffColor = DiffuseAndSpecularFromMetallic(albedo, metallic, specColor, oneMinusReflectivity);
                half3 viewDir = normalize(UnityWorldSpaceViewDir(i.wPos));

                UNITY_LIGHT_ATTENUATION(atten, i, i.wPos);

                UnityLight mainLight;
                mainLight.color = _LightColor0.rgb;
                mainLight.dir = _WorldSpaceLightPos0.xyz;

                UnityGIInput giInput;
                UNITY_INITIALIZE_OUTPUT(UnityGIInput, giInput);
                giInput.light = mainLight;
                giInput.worldPos = i.wPos;
                giInput.worldViewDir = viewDir;
                giInput.atten = atten;
                #if defined(LIGHTMAP_ON) || defined(DYNAMICLIGHTMAP_ON)
                    giInput.lightmapUV = i.ambientOrLightmapUV;
                    giInput.ambient = 0;
                #else
                    giInput.lightmapUV = 0;
                    giInput.ambient = i.ambientOrLightmapUV.rgb;
                #endif
                giInput.probeHDR[0] = unity_SpecCube0_HDR;
                giInput.probeHDR[1] = unity_SpecCube1_HDR;
                #if defined(UNITY_SPECCUBE_BLENDING) || defined(UNITY_SPECCUBE_BOX_PROJECTION)
                    giInput.boxMin[0] = unity_SpecCube0_BoxMin;
                #endif
                #ifdef UNITY_SPECCUBE_BOX_PROJECTION
                    giInput.boxMax[0] = unity_SpecCube0_BoxMax;
                    giInput.probePosition[0] = unity_SpecCube0_ProbePosition;
                    giInput.boxMax[1] = unity_SpecCube1_BoxMax;
                    giInput.boxMin[1] = unity_SpecCube1_BoxMin;
                    giInput.probePosition[1] = unity_SpecCube1_ProbePosition;
                #endif

                Unity_GlossyEnvironmentData glossEnv;
                glossEnv.roughness = 1.0 - smoothness;
                glossEnv.reflUVW = reflect(-viewDir, normalWS);

                UnityGI gi = UnityGlobalIllumination(giInput, 1.0, normalWS, glossEnv);
                // Separate diffuse vs specular AO and lift metallic environment reflections
                // without adding cool sky/probe sheen to matte black plastics (metallic = 0)
                gi.indirect.diffuse *= ao;
                half specAO = lerp(1.0, ao, 0.45);
                half3 specRefl = gi.indirect.specular * specAO;
                half specLuma = dot(specRefl, half3(0.2126, 0.7152, 0.0722));
                gi.indirect.specular = lerp(specRefl, lerp(specLuma.xxx, specRefl, 0.65) * 1.65, metallic);
                #if !defined(LIGHTMAP_ON)
                    // Compensate ~30% dimmer LightProbes at desk surfaces relative to baked desk lightmaps
                    gi.indirect.diffuse *= 1.28;
                #endif

                // Subtle crevice contact AO on indirect/baked bounce only (never touches ForwardAdd)
                half contactAO = ContactAO(i.wPos, normalize(i.wNorm));
                gi.indirect.diffuse *= contactAO;
                gi.indirect.specular *= lerp(1.0, contactAO, 0.5);

                // Night lighting support for LangleyRoom light switch
                half nightT = saturate(_UdonLangleyNight);
                #if defined(_USE_NIGHT_LIGHTMAP)
                    if (nightT > 0.001)
                    {
                        half3 nightIrr = _NightProbe.rgb;
                        #ifdef LIGHTMAP_ON
                            if (_NightProbe.w < 0.5)
                            {
                                float2 nuv = i.ambientOrLightmapUV.xy * _NightST.xy + _NightST.zw;
                                nightIrr = DecodeLightmap(tex2D(_NightMap, nuv));
                            }
                        #endif
                        gi.indirect.diffuse = lerp(gi.indirect.diffuse, nightIrr * ao, nightT);
                        gi.indirect.specular *= lerp(1.0, 0.04, nightT);
                        gi.light.color *= lerp(1.0, 0.02, nightT);
                    }
                #else
                    half nightMul = lerp(1.0, _NightDim, nightT);
                    gi.indirect.diffuse *= nightMul;
                    gi.indirect.specular *= nightMul;
                    gi.light.color *= nightMul;
                #endif

                half4 c = UNITY_BRDF_PBS(diffColor, specColor, oneMinusReflectivity, smoothness, normalWS, viewDir, gi.light, gi.indirect);

                // Subtle monitor spill light matching DeskSurface.shader
                float3 scrVec = float3(1.13, 1.105, 0.214) - i.wPos;
                float dist2 = dot(scrVec, scrVec);
                half3 sDir = normalize(scrVec);
                half lcd = _UdonLangleyScreen.y * saturate(-sDir.z) * 0.086 / (dist2 + 0.11);
                c.rgb += diffColor * half3(0.79, 0.88, 1.0) * lcd * saturate(dot(normalWS, sDir)) * ao;

                c.rgb += emission;
                c.a = 1.0;
                return c;
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // ForwardAdd
        // ------------------------------------------------------------------
        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            Cull [_Cull]
            Offset [_PolyOffsetFactor], [_PolyOffsetUnits]

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertAdd
            #pragma shader_feature_local_vertex _SWATCH_CAM
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_BASEMAP
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _MULTIPLY_VERTEX_COLOR
            #pragma shader_feature_local _USE_MASKMAP
            #pragma shader_feature_local _USE_NORMALMAP
            #pragma shader_feature_local _USE_DETAIL
            #pragma shader_feature_local _USE_NIGHT_LIGHTMAP

            struct v2fAdd
            {
                float4 pos      : SV_POSITION;
                float2 uv0      : TEXCOORD0;
                float4 uv3      : TEXCOORD1;
                float3 wPos     : TEXCOORD2;
                float3 wNorm    : TEXCOORD3;
                float3 wTan     : TEXCOORD4;
                float3 wBit     : TEXCOORD5;
                float4 vcol     : COLOR;
                float3 objPos   : TEXCOORD6;
                float3 objNorm  : TEXCOORD7;
                UNITY_SHADOW_COORDS(8)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fAdd vertAdd(appdata_unified v)
            {
                v2fAdd o;
                #if defined(_SWATCH_CAM)
                    SwatchPose(v);
                #endif
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_OUTPUT(v2fAdd, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv0 = TRANSFORM_TEX(v.uv0, _BaseMap);
                o.uv3 = v.uv3;
                o.vcol = v.color;
                o.objPos = v.vertex.xyz;
                o.objNorm = v.normal;

                o.wPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                half3 wNorm = UnityObjectToWorldNormal(v.normal);
                half3 wTan = UnityObjectToWorldDir(v.tangent.xyz);
                half tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.wNorm = wNorm;
                o.wTan = wTan;
                o.wBit = cross(wNorm, wTan) * tangentSign;

                UNITY_TRANSFER_SHADOW(o, v.uv1.xy);
                return o;
            }

            half4 fragAdd(v2fAdd i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half3 albedo, normalWS, emission;
                half metallic, smoothness, ao;
                EvalUnifiedSurface(i.uv0, i.uv3, i.vcol, i.objPos, i.objNorm, i.wPos, i.wNorm, i.wTan, i.wBit,
                    albedo, metallic, smoothness, ao, normalWS, emission);

                half3 specColor;
                half oneMinusReflectivity;
                half3 diffColor = DiffuseAndSpecularFromMetallic(albedo, metallic, specColor, oneMinusReflectivity);
                half3 viewDir = normalize(UnityWorldSpaceViewDir(i.wPos));

                LANGLEY_LIGHT_ATTENUATION(atten, i, i.wPos, normalize(i.wNorm));
                UnityLight light;
                light.color = _LightColor0.rgb * atten;
                light.dir = normalize(UnityWorldSpaceLightDir(i.wPos));

                UnityIndirect dummy;
                dummy.diffuse = 0;
                dummy.specular = 0;

                half4 c = UNITY_BRDF_PBS(diffColor, specColor, oneMinusReflectivity, smoothness, normalWS, viewDir, light, dummy);
                // Subtle AO in deep tight crevices only; primary occlusion comes purely from native Shadowmask + realtime shadows
                c.rgb *= lerp(1.0, ao, 0.25);
                return half4(c.rgb, 1.0);
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // ShadowCaster
        // ------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma shader_feature_local_vertex _SWATCH_CAM
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                float2 uv0 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fShadow vertShadow(appdata_unified v)
            {
                v2fShadow o;
                #if defined(_SWATCH_CAM)
                    SwatchPose(v);
                #endif
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_OUTPUT(v2fShadow, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.uv0 = TRANSFORM_TEX(v.uv0, _BaseMap);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            half4 fragShadow(v2fShadow i) : SV_Target
            {
                #if defined(_ALPHATEST_ON)
                    clip(tex2D(_BaseMap, i.uv0).a - _Cutoff);
                #endif
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }

        // ------------------------------------------------------------------
        // Meta (for Baked GI bounce)
        // ------------------------------------------------------------------
        Pass
        {
            Name "META"
            Tags { "LightMode"="Meta" }
            Cull Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertMeta
            #pragma fragment fragMeta
            #pragma shader_feature_local _USE_BASEMAP
            #pragma shader_feature_local _MULTIPLY_VERTEX_COLOR
            #pragma shader_feature_local _USE_EMISSIONMAP
            #pragma shader_feature_local _USE_VERTEX_EMISSION_MASK
            #pragma multi_compile_instancing
            #include "UnityMetaPass.cginc"

            struct v2fMeta
            {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float4 uv3 : TEXCOORD1;
                float4 vcol : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fMeta vertMeta(appdata_unified v)
            {
                v2fMeta o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityMetaVertexPosition(v.vertex, v.uv1, v.uv2, unity_LightmapST, unity_DynamicLightmapST);
                o.uv0 = TRANSFORM_TEX(v.uv0, _BaseMap);
                o.uv3 = v.uv3;
                o.vcol = v.color;
                return o;
            }

            half4 fragMeta(v2fMeta i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UnityMetaInput metaIN;
                UNITY_INITIALIZE_OUTPUT(UnityMetaInput, metaIN);
                half3 vlin = GammaToLinearSpace(saturate(i.vcol.rgb));
                half4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                #if defined(_USE_BASEMAP)
                    half3 albedo = tex2D(_BaseMap, i.uv0).rgb * tint.rgb;
                    #if defined(_MULTIPLY_VERTEX_COLOR)
                        albedo *= vlin;
                    #endif
                #else
                    half3 albedo = vlin * tint.rgb;
                #endif
                metaIN.Albedo = albedo;
                metaIN.SpecularColor = half3(0.04, 0.04, 0.04);
                // Do not inject uncalibrated baked emissive GI from meshes (matches Standard m_LightmapFlags=4;
                // actual room illumination is authored by the calibrated Baked Lighting rig).
                metaIN.Emission = half3(0, 0, 0);
                return UnityMetaFragment(metaIN);
            }
            ENDCG
        }
    }

    FallBack "Standard"
}
