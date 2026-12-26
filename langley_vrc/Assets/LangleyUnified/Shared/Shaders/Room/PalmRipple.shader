Shader "Langley/PalmRipple"
{
    Properties { _Touch ("Centre ZY, age and charge", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Touch;
            struct output
            {
                float4 pos : SV_POSITION;
                float2 wall : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            output vert(appdata_base v)
            {
                output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wall = mul(unity_ObjectToWorld, v.vertex).zy;
                return o;
            }
            half4 frag(output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.wall - _Touch.xy;
                float r = length(p);
                clip(.38-r);
                float wave = _Touch.z * .51 - r;
                float band = abs(frac(wave/.16+.5)-.5)*.16;
                float alpha = smoothstep(-.005,.003,wave) * saturate(1-r/.38)
                            * (.88*exp2(-band*145) + .34*exp2(-band*32));
                float charge = _Touch.w;
                float arc = atan2(p.x,p.y+.00001) * .159155;
                float ring = 1-smoothstep(.0015,.004,abs(r-.088));
                float progress = step(frac(arc),charge);
                alpha = lerp(alpha,.42+.58*progress,ring) + .15*exp2(-abs(r-.088)*48);
                half3 colour = lerp(half3(.12,.71,1), half3(.26,1,.59),step(1,charge));
                colour = lerp(colour,half3(.025,.16,.25),ring*(1-progress));
                return half4(colour,saturate(alpha));
            }
            ENDCG
        }
    }
}
