Shader "Langley/DuvetSolver" {
 Properties {
   _MainTex("Positions and history",2D)="black"{}
   _Rest("Settled fold",2D)="black"{}
   _Inertia("Implicit target",2D)="black"{}
   _Above("Upper depth",2D)="black"{}
   _Below("Lower depth",2D)="black"{}
 }
 SubShader {
   Cull Off ZWrite Off ZTest Always
   CGINCLUDE
   #include "UnityCG.cginc"
   #include "Duvet.cginc"
   // Integer addressing avoids filtering, UV conventions and half-texel offsets.
   // Rows 0..31 position, 32..63 previous position, 64 persistent grab records.
   Texture2D<float4> _MainTex, _Rest;
   float _Seed;
   int _VBD;
   float4 _Left, _Right, _Aim;
   Texture2D<float> _Above, _Below;
   float _HasDepth;
   float _Flat;
   float4 readAt(int2 p) { return _MainTex.Load(int3(p,0)); }
   float3 pos(int2 p) { return readAt(clamp(p,0,LAST)).xyz; }
   float3 bounds(float3 p) { return clamp(p,float3(-limit.x,bottom,-limit.z),limit); }

   float4 reset(v2f_img i):SV_Target
   {
       int2 k=int2(i.pos.xy);
       if(k.y==64) return -1;
       if(_Flat<.5 && _Seed<.5) return _Rest.Load(int3(k.x,k.y&31,0));
       return float4(initialFold(float2(k.x,k.y&31)/LAST,_Flat),1);
   }

   float4 choose(int2 k)
   {
       if(k.x>1) return -1;
       float4 hand=k.x==0 ? _Left : _Right;
       if(hand.w<.5) return -1;
       if(hand.w<1.5) return readAt(k);
       float best=1e5;
       float4 choice=-1;
       [loop] for(int j=0;j<1024;++j){
           int2 q=int2(j&31,j>>5);
           float3 d=pos(q)-hand.xyz;
           float depth=dot(_Aim.xyz,d);
           float score=dot(d,d);
           if(dot(_Aim.xyz,_Aim.xyz)>.5){
               float miss=max(0,score-depth*depth);
               if(depth<0 || depth>2.45 || miss>.0036) continue;
               score=depth+miss*36;
           } else if(score>.0144) continue;
           if(score<best) { best=score; choice=float4(q,depth,1); }
       }
       return choice;
   }

   float4 predict(v2f_img i):SV_Target
   {
       int2 k=int2(i.pos.xy);
       if(k.y==64) return choose(k);
       if(k.y>=32) return readAt(k-int2(0,32));
       float3 p=pos(k);
       float3 velocity=(p-readAt(k+int2(0,32)).xyz)*.949;
       velocity*=min(1,.035/max(.00001,length(velocity)));
       velocity.xz*=lerp(.03,1,smoothstep(bottom,bottom+.014,p.y));
       velocity*=lerp(.42,1,step(.0081,readAt(k).w));
       p+=velocity;
       p.y-=.002725;
       return float4(bounds(p),1);
   }

   float3 link(float3 p,int2 q,float rest)
   {
       float3 delta=pos(q)-p;
       float len=max(.00001,length(delta));
       float gain=len>rest ? 1 : .82;
       return all(q>=0)&&all(q<=LAST) ? delta*(gain*(1-rest/len)) : 0;
   }
   float3 repel(float3 p,int2 k,bool held,out float nearestSq)
   {
       // The effective diameter includes the gap between discrete samples.
       // Exclude only adjacent vertices of the same piece of cloth.
       float3 sum=0;
       float hits=0;
       float3 old=readAt(k+int2(0,32)).xyz;
       nearestSq=1;
       [loop] for(int j=0;j<1024;++j) {
           int2 other=int2(j&31,j>>5);
           float3 d=p-pos(other);
           float d2=dot(d,d);
           if(all(abs(k-other)<=1)) continue;
           nearestSq=min(nearestSq,d2);
           if(d2<.0081) {
               if(d2<1.e-8) d=float3(0,j>k.y*32+k.x?-.001:.001,0);
               float3 push=d*(.090*rsqrt(max(1.e-6,d2))-1);
               if(held){
                   // Separate on the previous side of the contact plane, even
                   // when a pull would push this node through the other layer.
                   float3 axis=old-readAt(other+int2(0,32)).xyz;
                   axis*=rsqrt(max(1.e-8,dot(axis,axis)));
                   push=axis*(.090-dot(d,axis));
               }
               sum+=push;
               hits++;
           }
       }
       return p+sum*(.61/max(.55+.45*hits,1));
   }
   float3 avoidBody(float3 p,float3 previous)
   {
       if(_HasDepth<.5) return p;
       // Orthographic camera pairs have opposite screen-up axes. Both
       // frusta span the same 1.60 m in Y. Empty depth never makes a solid.
       int2 pixel=clamp(int2((p.xz/float2(1.56,2.08)+.5)*float2(96,128)),0,int2(95,127));
       int2 inverse=int2(pixel.x,127-pixel.y);
       // Built-in depth-only camera targets use the projection's native Y.
       #if !UNITY_UV_STARTS_AT_TOP
           float upper=_Above.Load(int3(inverse,0));
           float lower=_Below.Load(int3(pixel,0));
       #else
           float upper=_Above.Load(int3(pixel,0));
           float lower=_Below.Load(int3(inverse,0));
       #endif
       #if defined(UNITY_REVERSED_Z)
           upper=1-upper;
           lower=1-lower;
       #endif
       float top=1.25-1.60*upper;
       float base=-.35+1.60*lower;
       if(upper>=.99999 || lower>=.99999 || top<base || top<.001 || top>.97) return p;
       // A hovering limb can pass over the duvet. A reclining body against
       // the sheet must lift it, including when the player lies down later.
       bool below=base>bottom+.055 && previous.y<(base+top)*.5;
       float push=below?min(0,base-.037-p.y):max(0,top+.037-p.y);
       p.y+=clamp(push,-.009,.009);
       return p;
   }
   float3 pull(float3 p,int2 k,float4 grip,float4 hand)
   {
       if(grip.w<0 || hand.w<.5) return p;
       float2 offset=(float2(k)-grip.xy)*pitch;
       float weight=exp(-dot(offset,offset)*94);
       float3 target=bounds(hand.xyz+_Aim.xyz*clamp(grip.z+_Aim.w,.22,2.45));
       float3 anchor=pos(int2(grip.xy));
       // A hand gathering a hem against the mattress pinches it upwards.
       // Give the fold room to roll over, rather than driving it under the sheet.
       float2 border=min(grip.xy,LAST-grip.xy);
       float edge=1-smoothstep(2,5,min(border.x,border.y));
       float3 from=readAt(int2(grip.xy)+int2(0,32)).xyz;
       float gather=smoothstep(.002,.025,length(target.xz-from.xz));
       target.y=max(target.y,bottom+.112*edge*gather);
       float3 d=target-anchor;
       float3 advance=d*min(.92,(_VBD==0?.006:.012)/max(.00001,length(d)));
       float3 pin=anchor+advance;
       if(all(k==int2(grip.xy))) return pin;
       p+=advance*weight;
       // Long-range attachment: a point cannot be farther from the hand
       // than its material distance across the unfolded quilt.
       float3 r=pin-p;
       float excess=max(0,length(r)-length(offset)*1.045);
       return p+r*(min(.006,excess*.82)/max(.00001,length(r)));
   }
   #include "DuvetVBD.cginc"
   float3 elasticPBD(int2 k,float3 p)
   {
       float3 correction=0;
       [unroll] for(int j=-1;j<=1;j+=2){
           correction+=link(p,k+int2(j,0),pitch.x)+link(p,k+int2(0,j),pitch.y);
           correction+=.56*(link(p,k+int2(j,j),length(pitch))+link(p,k+int2(-j,j),length(pitch)));
           correction+=.32*(link(p,k+int2(2*j,0),2*pitch.x)+link(p,k+int2(0,2*j),2*pitch.y));
       }
       return p+correction*.145;
   }
   float4 solvePoint(int2 k,bool contact,bool finish)
   {
       float3 p=pos(k);
       [branch] if(_VBD==0) p=elasticPBD(k,p);
       // Keep the nearest non-neighbour distance in alpha for both friction
       // and the two rendered shells, reusing the contact search.
       float nearestSq=1;
       float3 previous=readAt(k+int2(0,32)).xyz;
       bool held=_Left.w>.5 || _Right.w>.5;
       if(contact && !held) p=repel(p,k,false,nearestSq);
       p=avoidBody(p,previous);
       // Keep hand attachment and self-contact outside the elastic solve.
       p=pull(p,k,readAt(int2(0,64)),_Left);
       p=pull(p,k,readAt(int2(1,64)),_Right);
       if(held){
           // Bound the entire fixed step, including inertia and both hands.
           float3 travel=p-previous;
           p=previous+travel*min(1,.026/max(.00001,length(travel)));
           if(contact) p=repel(bounds(p),k,true,nearestSq);
       }
       p=bounds(p);
       if(finish)
       {
           // Friction must also cancel drift created by the constraint passes.
           // Project the complete tangential step, with lower sliding friction
           // after the static threshold is exceeded.
           float3 delta=p-previous;
           float bed=1-smoothstep(bottom+.003,bottom+.020,max(p.y,previous.y));
           float contactWeight=max(bed,.45*(1-step(.0081,nearestSq)));
           float travel=length(delta.xz);
           float drag=contactWeight*lerp(.0055,.0028,smoothstep(.004,.011,travel));
           p.xz-=delta.xz*min(1,drag/max(travel,.00001));
           float tolerance=lerp(.00065,.00195,contactWeight);
           if(_VBD!=0 && !held) tolerance*=1.28;
           if(length(p-previous)<tolerance) p=previous;
       }
       if(!all(abs(p)<2)) p=initialFold(float2(k)/LAST,_Flat);
       return float4(p,nearestSq);
   }
   float4 relax(int2 k,bool contact,bool finish)
   {
       float4 result=readAt(k);
       [branch] if(k.y<32) result=solvePoint(k,contact,finish);
       return result;
   }
   float4 project(v2f_img i):SV_Target { return relax(int2(i.pos.xy),false,false); }
   float4 collide(v2f_img i):SV_Target { return relax(int2(i.pos.xy),true,false); }
   float4 settle(v2f_img i):SV_Target { return relax(int2(i.pos.xy),true,true); }
   float4 occlusion(v2f_img i):SV_Target {
       float2 xz=(i.uv-.5)*float2(1.50,1.98);
       float sum=0;
       [loop] for(int j=0;j<1024;j++){
           float3 p=pos(int2(j&31,j>>5));
           float2 d=xz-p.xz-float2(.26,-.24)*p.y;
           float width=.070+p.y*.29;
           float f=saturate(1-dot(d,d)/(width*width));
           sum+=f*f/(width*width*(1+p.y*5));
       }
       return exp2(-.0057*sum);
   }
   ENDCG
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment reset
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment predict
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment project
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment collide
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment occlusion
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment settle
     ENDCG
   }
   Pass {
     CGPROGRAM
     #pragma target 4.5
     #pragma vertex vert_img
     #pragma fragment block
     ENDCG
   }
 }
}
