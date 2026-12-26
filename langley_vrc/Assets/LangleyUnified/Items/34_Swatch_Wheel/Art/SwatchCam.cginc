// Only m19 enables this vertex variant. Slot zero is the fixed cam crest.
// UV2.x: -2 base, -1 rotating carrier, 0..79 chips. UV2.y: authored lift.
float _WheelStep;
float CamLift(float x)
{
    // Measured m19 ramp in millimetres. The steep edge releases one chip per detent.
    x -= 80.0 * floor((x+1.0)/80.0);
    float h = 10.389 * saturate(1+x);
    h -= dot(saturate(x-float4(0,1,2,3)),float4(1.530,3.382,2.451,1.615));
    h -= dot(saturate(x-float2(4,5)),float2(1.229,.182));
    return max(0,h)*.001;
}
void SwatchPose(inout appdata_unified v)
{
    if (v.uv2.x < -1.5) return;
    float s,c;
    sincos(-_WheelStep * (6.28318530718/80.0),s,c);
    float2x2 r = float2x2(c,-s,s,c);
    v.vertex.xy = mul(r,v.vertex.xy);
    v.normal.xy = mul(r,v.normal.xy);
    v.tangent.xy = mul(r,v.tangent.xy);
    if (v.uv2.x >= 0)
        v.vertex.z += -CamLift(v.uv2.x-_WheelStep)-v.uv2.y;
}
