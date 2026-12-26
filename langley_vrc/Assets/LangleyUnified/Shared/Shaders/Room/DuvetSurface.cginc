#ifndef LANGLEY_DUVET_SURFACE
#define LANGLEY_DUVET_SURFACE
#include "Duvet.cginc"

Texture2D<float4> _State, _Rest;
float _Live;
float4 node(int2 k) {
    int3 address=int3(clamp(k,0,LAST),0);
    return _Live<.5 ? _Rest.Load(address) : _State.Load(address);
}
float3 unit(float3 v) { return v*rsqrt(max(dot(v,v),1.e-12)); }
float hem(float2 uv){ return min(min(uv.x,uv.y),min(1-uv.x,1-uv.y)); }

// Cubic B-spline weights at the preceding, current and next half-grid samples,
// and the derivative at the current sample. Only knots and midpoints occur.
float4 weights(float x) {
    float3 a=abs(x+float3(.5,0,-.5));
    float3 b=max(2-a,0), c=max(1-a,0);
    float d=max(2-abs(x),0), e=max(1-abs(x),0);
    return float4((b*b*b-4*c*c*c)/6,sign(x)*(.5*d*d-2*e*e));
}

float3 quiltPoint(float2 uv,float side,out float3 n,out float3 dx) {
    float2 grid=round(uv*(2*LAST))*.5;
    float2 f=frac(grid);
    // The same 5x5 control net gives all nine neighbouring surface samples.
    // Work in relative coordinates for stability on almost flat patches.
    int2 k=int2(grid);
    float3 origin=node(k).xyz;
    float3 patch[9];
    float3 dz=0;
    dx=0;
    float nearestSq=1;
    [unroll] for(int j=0;j<9;j++) patch[j]=0;
    [unroll] for(int y=-2;y<=2;y++){
        float4 v=weights(y-f.y);
        float3 row[3];
        row[0]=row[1]=row[2]=0;
        float3 slope=0;
        [unroll] for(int x=-2;x<=2;x++){
            float4 u=weights(x-f.x);
            float4 a=node(k+int2(x,y));
            if(all(abs(float2(x,y)-f)<=1.5)) nearestSq=min(nearestSq,a.w);
            a.xyz-=origin;
            [unroll] for(int col=0;col<3;col++) row[col]+=u[col]*a.xyz;
            slope+=u.w*a.xyz;
        }
        dx+=v.y*slope;
        dz+=v.w*row[1];
        [unroll] for(int i=0;i<9;i++) patch[i]+=v[i/3]*row[i%3];
    }
    n=unit(cross(dz,dx));
    // Bound the offset by the radius of a sphere tangent here and passing
    // through each neighbour. This prevents the lining folding over itself.
    // Reserve 4 cm in quadrature for contacts between discrete cloth points.
    float cap=.415*sqrt(max(.0001,nearestSq-.0016));
    [unroll] for(int i=0;i<9;i++){
        if(i==4) continue;
        float3 d=patch[i]-patch[4];
        if(dot(d,d)>1.e-10) cap=min(cap,.16*dot(d,d)/max(1.e-8,abs(dot(n,d))));
    }
    float edge=smoothstep(0,.031,hem(uv));
    float loft=.034+.0032*sin(31*uv.x+sin(uv.y*26))*sin(24*uv.y+6*uv.x);
    loft+=.0028*sin(93*uv.x+12*uv.y+2*sin(14*uv.y))*sin(60*uv.y+sin(38*uv.x));
    loft+=.0017*sin(110*uv.y-15*uv.x+sin(36*uv.x));
    float wrinkles=.006*sin(53*uv.x+8*sin(5*uv.y)+5*cos(9*uv.x+4*uv.y))*
                 cos(29*uv.y+sin(19*uv.x))+.004*sin(79*uv.y+5*sin(9*uv.x-5*uv.y));
    // A deeply compressed contact also pinches the adjacent samples. Taper
    // the padding over the whole crease, including its less curved shoulders.
    cap*=lerp(.23,1,smoothstep(.0036,.0064,nearestSq));
    // Scale the wrinkle and padding together so the two hems still coincide.
    float offset=(side*edge*loft+wrinkles)*min(1,cap/(loft+abs(wrinkles)));
    float3 local=origin+patch[4]+n*offset;
    local.y=max(.001,local.y);
    return local;
}
#endif
