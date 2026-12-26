Shader "Langley/ChairContact"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest+90" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off
            Blend DstColor Zero
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Output
            {
                float4 pos:SV_POSITION;
                float2 p:TEXCOORD0;
                float2 delta:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(appdata_base v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.p=v.vertex.xy*float2(1.35,1.42)+float2(0,.067);
                o.delta=mul((float3x3)unity_ObjectToWorld,float3(o.p/float2(1.35,1.42),0)).xz;
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                float2 p=i.p;
                half shade=.37*exp(-8*dot(p,p));
                // Curtain and the two folded corners on the carpet.
                float d=length(float2(p.x, (p.y-.16)*1.38));
                shade+=.36*exp(-180*(d-.35)*(d-.35))*smoothstep(-.12,.1,p.y);
                float2 corner=(float2(abs(p.x),p.y)-float2(.365,.076))*float2(15,6);
                shade+=.32*exp(-dot(corner,corner));
                [unroll] for (int k=0;k<5;k++)
                {
                    float a=.3141593+1.256637*k;
                    float2 r=i.delta-.298*float2(cos(a),sin(a))-.016*float2(cos(a*.44+.75),sin(a*.44+.75));
                    shade+=.57*exp(-640*dot(r,r));
                }
                return half4((1-min(.81,shade)).xxx,1);
            }
            ENDCG
        }
    }
}
