#ifndef LANGLEY_CONTACT_INCLUDED
#define LANGLEY_CONTACT_INCLUDED
// Orthographic depth camera, 4.2 m square, pitched 8 degrees from vertical.
UNITY_DECLARE_DEPTH_TEXTURE(_MovingDepth);
// Intersect the shadow ray with each solid tabletop before accepting a
// lower receiver. Objects beneath a shelf still project onto the desk.
float blockerGap(float3 p,float top,float4 rect){
    float h=top-p.y;
    float2 at=p.xz-float2(0,h*.14054083);
    return h>.002 && all(at>=rect.xy) && all(at<=rect.zw) ? h/.9902681 : 10;
}
half MovingShadow(float3 p) {
    float3 q=p-float3(1.57,1,1.82);
    float2 uv=float2(q.x,dot(q.yz,float2(.1391731,.9902681)))/4.2+.5;
    if(any(abs(uv-.5)>.495)) return 1;
    float distanceToSurface=2.45+dot(q.yz,float2(-.9902681,.1391731));
    float stop=blockerGap(p,.829,float4(.251,.0525,1.470,.3195)); // MonitorRiser
    stop=min(stop,blockerGap(p,.730,float4(.060,.033,1.470,.643))); // ComputerDesk
    stop=min(stop,blockerGap(p,.750,float4(.0165,1.298,.4225,2.822))); // SewingDesk
    half coverage=0;
    [unroll] for(int y=-1;y<=1;y++)
    [unroll] for(int x=-1;x<=1;x++){
        float d=SAMPLE_DEPTH_TEXTURE(_MovingDepth,uv+float2(x,y)*.00082);
        #if defined(UNITY_REVERSED_Z)
            d=1-d;
        #endif
        float gap=distanceToSurface-5*d;
        coverage+=step(gap,stop+.001)*smoothstep(.001,.005,gap)*(1-.66*smoothstep(.06,1.6,gap));
    }
    return 1-coverage*(.38/9);
}
#endif
