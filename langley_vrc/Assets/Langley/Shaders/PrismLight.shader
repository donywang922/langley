Shader "Langley/PrismLight"
{
    Properties
    {
        _Lamp ("Ceiling diffuser", Vector) = (1.54,2.38,1.79,1)
        _Light ("Direct light", Range(0,1)) = 1
        _HalfSize ("Half edge (m)", Float) = .01
        _Gain ("Caustic gain", Range(0,3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Front ZTest Always ZWrite Off
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Lamp;
            float _HalfSize, _Light, _Gain;
            struct Input {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Frag {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                float3 ray : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Frag vert(Input v)
            {
                Frag o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.screen=ComputeScreenPos(o.pos);
                o.ray=mul(unity_ObjectToWorld,v.vertex).xyz-_WorldSpaceCameraPos;
                return o;
            }

            float beam(float3 p,float3 n,float3 dir,float3 axis)
            {
                float t=dot(p,dir);
                float3 u=normalize(cross(dir,abs(dot(dir,axis))>.96?axis.zxy:axis));
                float3 v=cross(u,dir);
                float2 delta=abs(float2(dot(p,u),dot(p,v)));
                float w=_HalfSize+.045*t;
                float blur=.00055+.085*max(0,t);
                float mask=1-smoothstep(w-blur,w+blur,max(delta.x,delta.y));
                return mask*smoothstep(0,.008,t)*saturate(dot(n,-dir)*3)/(1+15*t+140*t*t);
            }

            float4 frag(Frag i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float z=SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,i.screen.xy/i.screen.w);
                #if !defined(UNITY_REVERSED_Z)
                    z=lerp(UNITY_NEAR_CLIP_VALUE,1,z);
                #endif
                // Solve clip.z / clip.w along this eye's ray, including the
                // off-axis terms of a mirror's oblique near plane.
                float3 ray=i.ray/i.screen.w;
                float3 vr=mul((float3x3)UNITY_MATRIX_V,ray);
                float depth=UNITY_MATRIX_P._m23/(z-dot(UNITY_MATRIX_P[2].xyz,vr));
                float3 center=unity_ObjectToWorld._m03_m13_m23;
                float3 delta=(_WorldSpaceCameraPos-center)+ray*depth;
                float3x3 basis=(float3x3)unity_WorldToObject*length(unity_ObjectToWorld._m00_m10_m20);
                float3 p=mul(basis,delta);
                float3 n=normalize(cross(ddx(p),ddy(p)));
                n*=dot(n,mul(basis,ray))>0?-1:1;
                float dist=length(p);
                clip(min(.32-dist,depth));
                float3 d=normalize(mul(basis,center-_Lamp.xyz));
                float3 a=reflect(d,float3(.70710678,.70710678,0));
                float3 b=reflect(d,float3(.70710678,-.70710678,0));
                float3 forward=float3(0,0,1);
                float3 right=float3(1,0,0);
                float direct=beam(p,n,d,right);
                float3 c=direct*float3(.035,.095,.055);
                c+=beam(p,n,normalize(a+.22*d),forward)*float3(.59,.32+.21*d.z,.018);
                c+=beam(p,n,normalize(b+.22*d),forward)*float3(.025,.33-.23*d.z,.70);
                c+=beam(p,n,normalize(reflect(d,right)+.16*d),forward)*float3(.30,.042,.22);
                c+=beam(p,n,normalize(reflect(d,forward)+.16*d),right)*float3(.04,.21,.23);
                float fade=_Light*(1-smoothstep(.20,.32,dist));
                return float4(c*fade*_Gain,.37*direct*fade);
            }
            ENDCG
        }
    }
}
