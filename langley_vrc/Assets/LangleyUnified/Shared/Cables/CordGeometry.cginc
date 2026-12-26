#ifndef LANGLEY_CORD_DESK
#define LANGLEY_CORD_DESK
// These are set during PostLateUpdate. The simulation texture may be one frame older.
float4 _UdonLangleyOrigin, _UdonLangleyRight, _UdonLangleyUp;
float3 meterPoint(float3 p) {
    float3 x=_UdonLangleyRight.xyz,y=_UdonLangleyUp.xyz;
    return _UdonLangleyOrigin.xyz+x*p.x+y*p.y+cross(x,y)*p.z;
}
float4 _UdonLangleyPad, _UdonLangleyMouse, _UdonLangleyRed, _UdonLangleyBlack;
float4 _UdonLangleyPadDir, _UdonLangleyMouseDir, _UdonLangleyRedDir, _UdonLangleyBlackDir;
float4 cordEnd(float row) {
    return row<.5?_UdonLangleyPad:(row<1.5?_UdonLangleyMouse:(row<2.5?_UdonLangleyRed:_UdonLangleyBlack));
}
float3 cordOutlet(float row) {
    return (row<.5?_UdonLangleyPadDir:(row<1.5?_UdonLangleyMouseDir:(row<2.5?_UdonLangleyRedDir:_UdonLangleyBlackDir))).xyz;
}
// Reserve a fixed fraction of the rest arc at each exit (12-16 mm).
float outletFraction(float row) {
    return row<.5?.014:(row<1.5?.012:(row<2.5?.020:.025));
}
// ComputerDesk tabletop in world metres, expanded by the braided jacket radius.
static const float3 deskMin = float3(.0576,.6936,.0306);
static const float3 deskMax = float3(1.4724,.7324,.6454);

float3 outsideBoard(float3 p) {
    float3 lo=p-deskMin, hi=deskMax-p, depth=min(lo,hi);
    if(any(depth<=0)) return p;
    float3 face=lerp(deskMin,deskMax,step(hi,lo));
    if(depth.y<=min(depth.x,depth.z)) p.y=face.y;
    else if(depth.x<depth.z) p.x=face.x;
    else p.z=face.z;
    return p;
}
#endif
