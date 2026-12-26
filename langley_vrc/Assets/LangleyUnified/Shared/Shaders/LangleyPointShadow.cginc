#ifndef LANGLEY_POINT_SHADOW_INCLUDED
#define LANGLEY_POINT_SHADOW_INCLUDED

// Custom point-light cubemap shadow sampling for Built-in RP.
// Unity's built-in UnitySampleShadowmap(float3 vec) multiplies dominantAxis by
// _LightProjectionParams.w (hardcoded 0.97 in Unity C++), creating a 3% distance
// blind zone (~6.1 cm on the desk, ~8.3 cm on the floor) where small objects cast
// no dynamic shadow at all, and uses a wide 4-tap tetrahedron (z = 1/128) that
// produces ghosted stepping artifacts.
//
// Here we bypass _LightProjectionParams.w and use an explicit meter-scale depth bias,
// geometric normal offset, and a receiver-plane-aligned 8-tap tangent-disk PCF.

#if defined(SHADOWS_CUBE)

inline half LangleySamplePointShadowmap(float3 worldPos, float3 geomNormalWS)
{
    float3 nWS = geomNormalWS * rsqrt(max(dot(geomNormalWS, geomNormalWS), 1e-10));
    float3 rawVec = worldPos - _LightPositionRange.xyz;
    float rawDist = length(rawVec);
    float3 dir = rawVec / max(rawDist, 1e-5);   // light -> receiver
    float3 lightDir = -dir;                      // receiver -> light
    float ndotl = saturate(dot(nWS, lightDir));
    float sinTheta = sqrt(saturate(1.0 - ndotl * ndotl));

    // Static lightmapped receivers (SHADOWS_SHADOWMASK in Shadowmask mode) are NOT
    // rendered into the realtime cubemap shadowmap, so they cannot self-shadow and
    // can safely use sub-millimeter bias — allowing 2 mm rulers, tweezers, scissors
    // and flat pliers to cast crisp, unclipped shadows right at contact.
    // Dynamic receivers (!SHADOWS_SHADOWMASK) keep a slope-scaled normal/depth bias
    // to stay completely free of shadow acne on curved meshes.
    #if defined(SHADOWS_SHADOWMASK)
        float normalOffset = 0.0004 * sinTheta;
        float depthBias = 0.0005 + 0.0004 * sinTheta;
        float pcfScale = 0.0018; // ~3.0 mm soft penumbra at desk, ~4.3 mm at floor
    #else
        float normalOffset = 0.0035 * sinTheta;
        float depthBias = _LightProjectionParams.z + 0.0012 + 0.0012 * sinTheta;
        float pcfScale = 0.0024;
    #endif
    float3 vec = rawVec + nWS * normalOffset;

    #if defined(SHADOWS_CUBE_IN_DEPTH_TEX)
        #if defined(SHADOWS_SOFT)
            float3 up = abs(dir.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
            float3 tanU = normalize(cross(up, dir));
            float3 tanV = cross(dir, tanU);

            float3 absBase = abs(vec);
            float baseDom = max(max(absBase.x, absBase.y), absBase.z);
            float r = baseDom * pcfScale;
            float invNdotL = 1.0 / max(ndotl, 0.35);

            // Deterministic 8-tap two-ring Poisson disk (zero stereo-eye mismatch in VR)
            static const float2 kDisk[8] = {
                float2( 0.44,  0.18),
                float2(-0.18,  0.44),
                float2(-0.44, -0.18),
                float2( 0.18, -0.44),
                float2( 0.92, -0.38),
                float2( 0.38,  0.92),
                float2(-0.92,  0.38),
                float2(-0.38, -0.92)
            };

            half shadow = 0.0;
            [unroll]
            for (int k = 0; k < 8; k++)
            {
                float3 off = (tanU * kDisk[k].x + tanV * kDisk[k].y) * r;
                float planeShift = clamp(dot(off, nWS) * invNdotL, -2.0 * r, 2.0 * r);
                float3 tv = vec + off + dir * planeShift;
                float3 av = abs(tv);
                float td = max(0.00001, max(max(av.x, av.y), av.z) - depthBias);
                float md = -_LightProjectionParams.x + _LightProjectionParams.y / td;
                #if defined(UNITY_REVERSED_Z)
                    md = 1.0 - md;
                #endif
                shadow += UNITY_SAMPLE_TEXCUBE_SHADOW(_ShadowMapTexture, float4(tv, md));
            }
            shadow *= 0.125;
            return lerp(_LightShadowData.r, 1.0, shadow);
        #else
            float3 absVec = abs(vec);
            float dominantAxis = max(max(absVec.x, absVec.y), absVec.z);
            dominantAxis = max(0.00001, dominantAxis - depthBias);
            float mydist = -_LightProjectionParams.x + _LightProjectionParams.y / dominantAxis;
            #if defined(UNITY_REVERSED_Z)
                mydist = 1.0 - mydist;
            #endif
            half shadow = UNITY_SAMPLE_TEXCUBE_SHADOW(_ShadowMapTexture, float4(vec, mydist));
            return lerp(_LightShadowData.r, 1.0, shadow);
        #endif
    #else
        // Non-depth-tex cubemap fallback (mobile / GLES)
        float dist = max(0.0, length(vec) - (0.0030 + 0.0015 * sinTheta));
        float mydist = dist * _LightPositionRange.w;
        #if defined(SHADOWS_SOFT)
            float z = 0.0035;
            float4 shadowVals;
            shadowVals.x = SampleCubeDistance(vec + float3( z,  z,  z));
            shadowVals.y = SampleCubeDistance(vec + float3(-z, -z,  z));
            shadowVals.z = SampleCubeDistance(vec + float3(-z,  z, -z));
            shadowVals.w = SampleCubeDistance(vec + float3( z, -z, -z));
            half4 shadows = (shadowVals < mydist.xxxx) ? _LightShadowData.rrrr : 1.0;
            return dot(shadows, 0.25);
        #else
            half shadowVal = UnityDecodeCubeShadowDepth(UNITY_SAMPLE_TEXCUBE(_ShadowMapTexture, vec));
            return shadowVal < mydist ? _LightShadowData.r : 1.0;
        #endif
    #endif
}

inline half LangleyComputePointForwardShadows(float2 lightmapUV, float3 worldPos, float3 geomNormalWS)
{
    float zDist = dot(_WorldSpaceCameraPos - worldPos, UNITY_MATRIX_V[2].xyz);
    float fadeDist = UnityComputeShadowFadeDistance(worldPos, zDist);
    half realtimeToBakedShadowFade = UnityComputeShadowFade(fadeDist);
    half shadowMaskAttenuation = UnitySampleBakedOcclusion(lightmapUV, worldPos);
    half realtimeShadowAttenuation = 1.0;

    #if defined(UNITY_FAST_COHERENT_DYNAMIC_BRANCHING) && defined(SHADOWS_SOFT) && !defined(LIGHTMAP_SHADOW_MIXING)
    UNITY_BRANCH
    if (realtimeToBakedShadowFade < (1.0 - 1e-2))
    #endif
    {
        realtimeShadowAttenuation = LangleySamplePointShadowmap(worldPos, geomNormalWS);
    }

    return UnityMixRealtimeAndBakedShadows(realtimeShadowAttenuation, shadowMaskAttenuation, realtimeToBakedShadowFade);
}

#endif // defined(SHADOWS_CUBE)

// Drop-in replacement for UNITY_LIGHT_ATTENUATION in ForwardAdd passes
#if defined(SHADOWS_CUBE) && (defined(POINT) || defined(POINT_COOKIE))
    #if defined(SHADOWS_SHADOWMASK)
        #define LANGLEY_READ_LM_UV(input) input._ShadowCoord.xy
    #else
        #define LANGLEY_READ_LM_UV(input) float2(0, 0)
    #endif

    #if defined(POINT)
        #define LANGLEY_LIGHT_ATTENUATION(destName, input, worldPos, geomNormalWS) \
            unityShadowCoord3 lightCoord = mul(unity_WorldToLight, unityShadowCoord4(worldPos, 1)).xyz; \
            fixed shadow = LangleyComputePointForwardShadows(LANGLEY_READ_LM_UV(input), worldPos, geomNormalWS); \
            fixed destName = tex2D(_LightTexture0, dot(lightCoord, lightCoord).rr).r * shadow;
    #else
        #define LANGLEY_LIGHT_ATTENUATION(destName, input, worldPos, geomNormalWS) \
            unityShadowCoord3 lightCoord = mul(unity_WorldToLight, unityShadowCoord4(worldPos, 1)).xyz; \
            fixed shadow = LangleyComputePointForwardShadows(LANGLEY_READ_LM_UV(input), worldPos, geomNormalWS); \
            fixed destName = tex2D(_LightTextureB0, dot(lightCoord, lightCoord).rr).r * texCUBE(_LightTexture0, lightCoord).w * shadow;
    #endif
#else
    #define LANGLEY_LIGHT_ATTENUATION(destName, input, worldPos, geomNormalWS) \
        UNITY_LIGHT_ATTENUATION(destName, input, worldPos);
#endif

#endif // LANGLEY_POINT_SHADOW_INCLUDED
