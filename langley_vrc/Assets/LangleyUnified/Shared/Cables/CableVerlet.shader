Shader "Langley/CableVerlet"
{
    Properties {
        _Rest ("Rest curves", 2D) = "black" {}
        _Lengths ("Rest lengths", Vector) = (1.148,1.357,.60,.45)
    }
    SubShader {
        Cull Off ZWrite Off ZTest Always
        Pass {
            CGPROGRAM
            #include "UnityCustomRenderTexture.cginc"
            #pragma target 4.5
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment integrate
            #include "CordGeometry.cginc"
            #define N 24
            sampler2D _Rest;
            float4 _Lengths;
            float3 rest(int row, float u) {
                float3 p=tex2Dlod(_Rest,float4((u*255+.5)/256,(row+.5)/4,0,0)).xyz;
                return row<2?p:meterPoint(p);
            }
            float4 state(int index, int row) {
                return tex2Dlod(_SelfTexture2D,float4((index+.5)/N,(row+.5)/8,0,0));
            }
            // Project the swept node onto the entry face. Preserve tangential motion
            // and release the node as soon as it slides past the edge of the slab.
            float3 support(float3 from,float3 p) {
                if(all(p.xz>deskMin.xz) && all(p.xz<deskMax.xz)) {
                    if(from.y>=deskMax.y) p.y=max(p.y,deskMax.y);
                    else if(from.y<=deskMin.y) p.y=min(p.y,deskMin.y);
                    else if(p.y>deskMin.y && p.y<deskMax.y) {
                        if(from.z>=deskMax.z) p.z=deskMax.z;
                        else if(from.z<=deskMin.z) p.z=deskMin.z;
                        else if(from.x>=deskMax.x) p.x=deskMax.x;
                        else if(from.x<=deskMin.x) p.x=deskMin.x;
                        else p=outsideBoard(p);
                    }
                }
                return p;
            }

            // Limit the next link to a 60 degree cone, including fully folded poses.
            float3 turnLimit(float3 basePos,float3 axis,float3 nextPos,float segment) {
                float3 d=nextPos-basePos;
                float along=dot(d,axis);
                if(along>=.5*length(d)) return nextPos;
                float3 lateral=d-axis*along;
                if(dot(lateral,lateral)<1e-8)
                    lateral=abs(axis.z)<.95?float3(0,0,1)-axis*axis.z:float3(1,0,0)-axis*axis.x;
                return basePos+segment*(.5*axis+.8660254*normalize(lateral));
            }
            // A link can jump across the entire thickness without either node
            // entering the wood. Slide both endpoints around the same nearest edge.
            void routeLink(inout float3 a,inout float3 b, bool front) {
                if(min(a.y,b.y)>=deskMax.y || max(a.y,b.y)<=deskMin.y) return;
                // A corner also needs clearance if one endpoint is on the side face.
                if(any(min(a.xz,b.xz)>=deskMax.xz) || any(max(a.xz,b.xz)<=deskMin.xz)) return;
                // Both devices start on the front of this desk. A hand pulling
                // down across that rim must not reroute the cord behind the PC.
                if(front) {
                    a.z=max(a.z,deskMax.z+.002);
                    b.z=max(b.z,deskMax.z+.002);
                    return;
                }
                float2 mid=(a.xz+b.xz)*.5;
                float2 gaps=min(mid-deskMin.xz,deskMax.xz-mid);
                if(gaps.y<=gaps.x) {
                    if(mid.y>.338) {a.z=max(a.z,deskMax.z+.002);b.z=max(b.z,deskMax.z+.002);}
                    else {a.z=min(a.z,deskMin.z-.002);b.z=min(b.z,deskMin.z-.002);}
                } else {
                    if(mid.x>.765) {a.x=max(a.x,deskMax.x+.002);b.x=max(b.x,deskMax.x+.002);}
                    else {a.x=min(a.x,deskMin.x-.002);b.x=min(b.x,deskMin.x-.002);}
                }
            }

            // Reserve two short, rigid leads even after a teleport or overextension.
            // Index 1 and N-2 are the first and last points of the flexible span.
            float4 integrate(v2f_customrendertexture i) : SV_Target {
                int2 pixel=(int2)(i.globalTexcoord.xy*float2(N,8));
                int row=pixel.y & 3, at=pixel.x;
                float4 end=cordEnd(row);
                if(end.w<=0) return row==1 && at==N-1 ? float4(end.xyz,0) : 0;
                float dt=clamp(_UdonLangleyOrigin.w,.002,.032);
                float3 start=rest(row,0), tip=end.xyz;
                float3 outlet=cordOutlet(row);
                float lead=_Lengths[row]*outletFraction(row);
                float3 root=start+normalize(rest(row,.008)-start)*lead;
                float3 tail=tip+normalize(outlet)*lead;
                if(row<2) tail=support(tip,tail);
                bool history=pixel.y>=4;
                float stamp=history?dt:end.w;
                if(at==0) return float4(start,stamp);
                if(at==1) return float4(root,stamp);
                if(at==N-2) return float4(tail,stamp);
                if(at==N-1) return float4(tip,stamp);

                float freeLength=_Lengths[row]-2*lead;
                float span=distance(root,tail);
                float w=(at-1.0)/(N-3);
                bool reset=state(0,row).w<=0 || distance(start,state(0,row).xyz)>.35 || distance(tip,state(N-1,row).xyz)>.45;
                // A hand below the desk needs a path around its rim even when taut.
                // Route to the front or nearest side, then along the underside.
                bool below=row<2 && tail.y<deskMin.y;
                bool front=below && tail.z>.25 && tail.x>deskMin.x && tail.x<deskMax.x;
                float3 rim=float3(tail.x,deskMax.y,deskMax.z+.004);
                if(below && !front) {
                    float nearX=tail.x<.765?deskMin.x-.004:deskMax.x+.004;
                    if(abs(nearX-tail.x)<deskMax.z-tail.z) rim=float3(nearX,deskMax.y,tail.z);
                    if(tail.z<deskMin.z) rim=float3(tail.x,deskMax.y,deskMin.z-.004);
                }
                float3 lip=float3(rim.x,deskMin.y,rim.z);
                float first=distance(root,rim), last=distance(lip,tail);
                float through=first+(deskMax.y-deskMin.y)+last;
                if(below) span=through;
                if(span>=freeLength || reset) {
                    float3 curve=lerp(root,tail,w);
                    if(below) {
                        float travel=w*through;
                        curve=travel<first?lerp(root,rim,travel/max(.0001,first)):
                            (travel>through-last?lerp(tail,lip,(through-travel)/max(.0001,last)):
                            rim-float3(0,travel-first,0));
                    } else if(span<freeLength) {
                        curve=rest(row,(lead+w*freeLength)/_Lengths[row])+(tip-rest(row,1))*w;
                    }
                    float stride=max(freeLength,span)/(N-3);
                    if(at==2) curve=turnLimit(root,normalize(root-start),curve,stride);
                    if(at==N-3) curve=turnLimit(tail,normalize(outlet),curve,stride);
                    return float4(row<2?outsideBoard(curve):curve,stamp);
                }
                if(history) return float4(state(at,row).xyz,dt);

                float3 p[N];
                float3 old[N];
                float segment=freeLength/(N-3);
                p[1]=root; p[N-2]=tail;
                old[1]=root; old[N-2]=tail;
                [loop] for(int j=2;j<N-2;j++){
                    float3 now=state(j,row).xyz;
                    float4 prev=state(j,row+4);
                    float3 delta=(now-prev.xyz)*clamp(dt/max(.002,prev.w),.2,3)*exp(-dt*3.8);
                    if(row<2 && abs(now.y-deskMax.y)<.0002) delta.xz*=exp(-dt*15);
                    old[j]=now;
                    p[j]=now+delta*min(1,.085/max(.00001,length(delta)))-float3(0,9.81*dt*dt,0);
                }
                [loop] for(int k=2;k<N-2;k++)
                    p[k]+=(old[k-1]+old[k+1]-2*old[k])*min(.16,dt*dt*(row<2?310:205));
                [loop] for(int iteration=0;iteration<8;iteration++) {
                    [loop] for(int m=1;m<N-2;m++){
                        int a=((iteration & 1)==0)?m:N-2-m;
                        int b=a+1;
                        float3 d=p[b]-p[a];
                        float3 dp=d*(1-segment/max(.000001,length(d)));
                        if(a>1)p[a]+=dp*(b==N-2?1:.5);
                        if(b<N-2)p[b]-=dp*(a==1?1:.5);
                    }
                    p[2]=turnLimit(root,normalize(root-start),p[2],segment);
                    p[N-3]=turnLimit(tail,normalize(outlet),p[N-3],segment);
                    if(row<2) {
                        [loop] for(int s=2;s<N-2;s++) p[s]=support(old[s],p[s]);
                        [loop] for(int h=2;h<N-3;h++) routeLink(p[h],p[h+1],front);
                    }
                }
                return float4(p[at],end.w);
            }
            ENDCG
        }
    }
}
