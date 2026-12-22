Shader "Langley/Prism"
{
    Properties
    {
        _IOR ("Glass IOR", Range(1.42,1.65)) = 1.52
        _Film ("Dichroic strength", Range(0,1)) = .94
        _Lamp ("Ceiling diffuser", Vector) = (1.54,2.38,1.79,1)
        _Light ("Direct light", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True" }
        GrabPass { "_LangleyPrismBackground" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            UNITY_DECLARE_SCREENSPACE_TEXTURE(_LangleyPrismBackground);
            float _IOR, _Film, _Light;
            float4 _Lamp;
            struct Input {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Frag {
                float4 pos : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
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
                o.p=v.vertex.xyz;
                o.n=v.normal;
                return o;
            }

            float3 environment(float3 dir)
            {
                float3 w=UnityObjectToWorldDir(dir);
                float3 l=normalize(_Lamp.xyz-unity_ObjectToWorld._m03_m13_m23);
                float lamp=smoothstep(.990,.996,dot(w,l));
                float3 room=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,w,0),unity_SpecCube0_HDR);
                return room*1.35+_Light*(lamp*float3(3.2,3.1,2.85)+.032+.023*w.y);
            }

            float3 fragColor(float3 p,float3 n)
            {
                float3 eye=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
                float3 view=normalize(p-eye);
                float3 d=refract(view,n,1/_IOR);
                // Glass-to-air critical angle: sides are total internal reflectors.
                // Unfold the path to the opposite face, then fold each wall crossing.
                float3 end=p+d/(-dot(n,d));
                float3 bounce=step(.50001,abs(end));
                float3 q=lerp(end,sign(end)-end,bounce);
                float3 outDir=view*(1-2*bounce);
                float4 grab=ComputeGrabScreenPos(UnityObjectToClipPos(float4(q,1)));
                float2 uv=grab.xy/max(grab.w,.0001);
                float3 bg=UNITY_SAMPLE_SCREENSPACE_TEXTURE(_LangleyPrismBackground,saturate(uv)).rgb;
                float margin=min(min(uv.x,uv.y),min(1-uv.x,1-uv.y));
                float3 through=lerp(environment(outDir),bg,smoothstep(0,.015,margin)*(1-.87*saturate(dot(bounce,1.0.xxx))));

                // The X is in XY, so a vertical beam turns sideways with the cube.
                // Count actual film crossings along the folded segments.
                float3 tWall=(.5*sign(d)-p)/float3(
                    abs(d.x)<1e-6?1e-6:d.x,abs(d.y)<1e-6?1e-6:d.y,abs(d.z)<1e-6?1e-6:d.z);
                tWall=lerp(10.0.xxx,tWall,bounce);
                float first=min(tWall.x,min(tWall.y,tWall.z));
                float3 mid=first<9?p+d*first:q;
                float2 a=p.xx+float2(p.y,-p.y);
                float2 b=q.xx+float2(q.y,-q.y);
                float2 m=mid.xx+float2(mid.y,-mid.y);
                float last=max(max(tWall.x*bounce.x,tWall.y*bounce.y),tWall.z*bounce.z);
                float3 late=q-d*(1-2*bounce)*(1/(-dot(n,d))-last);
                float2 h=last>first?late.xx+float2(late.y,-late.y):m;
                float2 crossMask=1-step(0,min(min(a*m,m*h),h*b));
                // Four right triangular prisms share the Z axis. The two
                // signed distances identify their quadrants on either end.
                float2 lineWidth=.0025+fwidth(a);
                float2 joint=(1-smoothstep(0,lineWidth,abs(a)))*abs(n.z);
                float3 A=float3(.70710678,.70710678,0);
                float3 B=float3(.70710678,-.70710678,0);
                float ca=abs(dot(d,A)), cb=abs(dot(d,B));
                float3 red=float3(1,.8*smoothstep(.24,.68,1-ca),.025);
                float3 blue=float3(.06,.69*smoothstep(.38,.82,cb),1);
                float3 ra=red*crossMask.x*_Film*smoothstep(.01,.47,ca);
                float3 rb=blue*crossMask.y*_Film*smoothstep(.01,.47,cb);
                float3 col=through*(1-ra)*(1-rb)
                    +environment(reflect(outDir,A))*ra*(1-rb)
                    +environment(reflect(outDir,B))*rb;
                // Finite coating bands shift towards shorter wavelengths at
                // grazing incidence. Include the residual transmitted light.
                float3 tintA=lerp(float3(1,.01,.32),float3(1,.58,.005),smoothstep(.42,.74,ca));
                float3 tintB=lerp(float3(.43,.03,1),float3(.005,.74,1),smoothstep(.30,.65,cb));
                float3 split=tintA*ra.r+tintB*rb.b;
                float3 l=normalize(mul(unity_WorldToObject,float4(_Lamp.xyz,1)).xyz-p);
                float glow=pow(saturate(dot(reflect(outDir,A),l)),24)
                          +pow(saturate(dot(reflect(outDir,B),l)),24);
                col+=_Light*((.07+.18*abs(ca-cb)+.55*glow)*split+.009*abs(outDir.y));
                col=lerp(col,through,.11*min(ra.r,rb.b));
                float3 edgeDist=.5-abs(p)+abs(n);
                float edge=min(edgeDist.x,min(edgeDist.y,edgeDist.z));
                float rim=1-smoothstep(.003,.012+fwidth(edge)*.45,edge);
                float3 exitDist=.5-abs(q)+abs(n);
                float backEdge=min(exitDist.x,min(exitDist.y,exitDist.z));
                float backRim=1-smoothstep(.001,.010+fwidth(backEdge)*.35,backEdge);
                col+=backRim*_Light*(.05+.22*split);
                float fresnel=.043+.957*pow(1-saturate(dot(-view,n)),5);
                float3 shine=environment(reflect(view,n));
                col=lerp(col,shine,fresnel);
                col=lerp(col,col*.56+_Light*float3(.25,.23,.19),max(joint.x,joint.y));
                float3 bevelN=normalize(n+sign(p)*saturate(1-edgeDist/.012));
                float3 bevel=environment(reflect(view,bevelN));
                float glint=pow(saturate(dot(reflect(view,bevelN),l)),42);
                return lerp(col,col*.30+bevel*.82+(.17+.12*split+2*glint)*_Light,rim);
            }
            float4 frag(Frag i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return float4(fragColor(i.p,i.n),1);
            }
            ENDCG
        }
    }
}
