Shader "Langley/UnifiedTransparent"
{
    Properties
    {
        [Header(BaseColor Map or Vertex Color Fallback)]
        [Toggle(_USE_BASEMAP)] _UseBaseMap ("Use BaseColor Map", Float) = 0
        _BaseMap ("BaseColor (RGB)", 2D) = "white" {}
        _Color ("Tint Color (Instanced)", Color) = (1, 1, 1, 1)
        _Alpha ("Opacity", Range(0, 1)) = 0.25

        [Header(Mask Map R Metallic G AO B Detail A Smoothness)]
        [Toggle(_USE_MASKMAP)] _UseMaskMap ("Use Mask Map", Float) = 0
        _MaskMap ("Mask (R=Met G=AO B=Det A=Smooth)", 2D) = "white" {}
        _IOR ("IOR", Range(1.0, 2.5)) = 1.49

        [Header(Normal Map or Mesh Normal Fallback)]
        [Toggle(_USE_NORMALMAP)] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0

        [Header(Detail Driven by DetailMask UV3.z or Mask.B)]
        [Toggle(_USE_DETAIL)] _UseDetail ("Enable Detail Micro-Surface", Float) = 0
        [Normal] _DetailNormalMap ("Detail Normal Map", 2D) = "bump" {}
        _DetailRoughnessMap ("Detail Roughness Map", 2D) = "white" {}
        _DetailNormalScale ("Detail Normal Scale", Range(0, 2)) = 0.45
        _DetailScale ("Detail Tiling Scale", Float) = 180.0
        _DetailFadeStart ("Detail Fade Start (m)", Float) = 0.30
        _DetailFadeEnd ("Detail Fade End (m)", Float) = 0.95

        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 0
        _NightDim ("Night Ambient Factor", Range(0, 1)) = 0.08
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        LOD 250

        Pass
        {
            Name "FORWARD_TRANSPARENT"
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_BASEMAP
            #pragma shader_feature_local _USE_MASKMAP
            #pragma shader_feature_local _USE_NORMALMAP
            #pragma shader_feature_local _USE_DETAIL

            #include "UnityCG.cginc"
            #include "UnityStandardUtils.cginc"
            #include "Lighting.cginc"

            sampler2D _BaseMap, _MaskMap, _BumpMap, _DetailNormalMap, _DetailRoughnessMap;
            float4 _BaseMap_ST;
            float _BumpScale, _DetailNormalScale, _DetailScale, _DetailFadeStart, _DetailFadeEnd, _IOR, _Alpha;
            half _NightDim;
            float _UdonLangleyNight;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata_unified
            {
                float4 vertex  : POSITION;
                float3 normal  : NORMAL;
                float4 tangent : TANGENT;
                float2 uv0     : TEXCOORD0;
                float2 uv1     : TEXCOORD1;
                float2 uv2     : TEXCOORD2;
                float4 uv3     : TEXCOORD3;
                float4 color   : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                float2 uv0   : TEXCOORD0;
                float4 uv3   : TEXCOORD1;
                float3 wPos  : TEXCOORD2;
                float3 wNorm : TEXCOORD3;
                float3 wTan  : TEXCOORD4;
                float3 wBit  : TEXCOORD5;
                float4 vcol  : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_unified v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv0 = TRANSFORM_TEX(v.uv0, _BaseMap);
                o.uv3 = v.uv3;
                o.vcol = v.color;
                o.wPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                half3 wNorm = UnityObjectToWorldNormal(v.normal);
                half3 wTan = UnityObjectToWorldDir(v.tangent.xyz);
                half tSign = v.tangent.w * unity_WorldTransformParams.w;
                o.wNorm = wNorm;
                o.wTan = wTan;
                o.wBit = cross(wNorm, wTan) * tSign;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                half3 vlin = GammaToLinearSpace(saturate(i.vcol.rgb));
                #if defined(_USE_BASEMAP)
                    half3 albedo = tex2D(_BaseMap, i.uv0).rgb * tint.rgb;
                #else
                    half3 albedo = vlin * tint.rgb;
                #endif

                half smoothness, ao, detailMask;
                #if defined(_USE_MASKMAP)
                    half4 mask = tex2D(_MaskMap, i.uv0);
                    ao = mask.g;
                    detailMask = mask.b;
                    smoothness = mask.a;
                #else
                    smoothness = saturate(1.0 - i.uv3.x);
                    detailMask = saturate(i.uv3.z);
                    ao = lerp(1.0, saturate(i.vcol.a), 0.15);
                #endif

                half3 nWS = normalize(i.wNorm);
                #if defined(_USE_NORMALMAP)
                    half3 nts = UnpackScaleNormal(tex2D(_BumpMap, i.uv0), _BumpScale);
                    nWS = normalize(i.wTan * nts.x + i.wBit * nts.y + nWS * nts.z);
                #endif

                #if defined(_USE_DETAIL)
                    float camDist = distance(_WorldSpaceCameraPos, i.wPos);
                    half effDetail = detailMask * (1.0 - smoothstep(_DetailFadeStart, _DetailFadeEnd, camDist));
                    if (effDetail > 0.005)
                    {
                        float2 duv = i.uv0 * _DetailScale;
                        half3 dnts = UnpackScaleNormal(tex2D(_DetailNormalMap, duv), _DetailNormalScale);
                        half3 dnWS = normalize(i.wTan * dnts.x + i.wBit * dnts.y + nWS * dnts.z);
                        nWS = normalize(lerp(nWS, dnWS, effDetail));
                        half dRough = tex2D(_DetailRoughnessMap, duv).r;
                        smoothness = lerp(smoothness, saturate(1.0 - dRough), effDetail);
                    }
                #endif

                half3 vWS = normalize(UnityWorldSpaceViewDir(i.wPos));
                half ndv = saturate(dot(nWS, vWS));
                half f0 = pow((_IOR - 1.0) / (_IOR + 1.0), 2.0);
                half fresnel = f0 + (1.0 - f0) * pow(1.0 - ndv, 5.0);

                half3 sh = max(0, ShadeSH9(half4(nWS, 1.0)));
                half3 reflDir = reflect(-vWS, nWS);
                #ifdef UNITY_SPECCUBE_BOX_PROJECTION
                    reflDir = BoxProjectedCubemapDirection(reflDir, i.wPos, unity_SpecCube0_ProbePosition, unity_SpecCube0_BoxMin, unity_SpecCube0_BoxMax);
                #endif
                half3 env = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflDir, 6.0 * (1.0 - smoothness)), unity_SpecCube0_HDR);

                half nightMul = lerp(1.0, _NightDim, saturate(_UdonLangleyNight));
                half3 diffuse = albedo * sh * ao * nightMul;
                half3 spec = env * fresnel * nightMul;

                // Main directional light specular highlight
                half3 lDir = normalize(_WorldSpaceLightPos0.xyz);
                half3 h = normalize(lDir + vWS);
                half ndh = saturate(dot(nWS, h));
                half specPow = exp2(2.0 + 9.0 * smoothness);
                spec += _LightColor0.rgb * pow(ndh, specPow) * fresnel * nightMul;

                half outAlpha = saturate(_Alpha + fresnel * (1.0 - _Alpha));
                return half4(diffuse + spec, outAlpha);
            }
            ENDCG
        }
    }

    FallBack "Transparent/Diffuse"
}
