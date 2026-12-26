#ifndef LANGLEY_DUVET
#define LANGLEY_DUVET

// The solver and renderer use metres relative to the centre of the made bed.
#define LAST 31
static const float2 pitch = float2(.054,.062);
static const float bottom = .038;
static const float3 limit = float3(.718,1.18,.964);

float3 initialFold(float2 uv,float flat)
{
    float u=1-uv.x, v=uv.y;
    if(flat>.5) {
        float waves=sin(18*u+4*sin(4*v)+2*v)+.52*sin(26*u-11*v+4*u*v);
        return float3((uv.x-.5)*1.39,.435+.054*waves+.02*cos(22*v-7*u), (v-.5)*1.82);
    }

    // Loose S fold, with a returned foot exposing the reverse as in IMG_8186.
    float s=u*1.674+.044*sin(9*v+1.3)+.021*cos(21*v);
    float base=.589-.077*cos(4*v)+.053*sin(10*v);
    float width=.493-.045*cos(8*v+1);
    float a=clamp((s-base)/.046,0,UNITY_PI);
    float b=clamp((s-base-.1445-width)/.047,0,UNITY_PI);
    float x=-.59+min(s,base)+.046*sin(a)-clamp(s-base-.1445,0,width)
            -.047*sin(b)+max(s-base-.292-width,0);
    float y=.049+.055*(1-cos(a))+.055*(1-cos(b));
    float t=v*1.922+.032*sin(8*u);
    float fold=1.855-.33*smoothstep(.24,.84,u)+.044*sin(4*u+.75);
    float c=clamp((t-fold)/.068,0,UNITY_PI);
    float z=-.774+min(t,fold)+.068*sin(c)-max(t-fold-.214,0);
    y+=.068*(1-cos(c))+.019*sin(22*v+14*u)+.014*cos(31*v-18*u);
    x+=.038*sin(10*v+1.4)+.025*cos(16*v+2*u)+.018*cos(29*v+9*u);
    z+=.046*sin(9*u+2*v)+.022*sin(20*u+16*v)-.062*sin(2.6*v+3*u)*v;
    float ripple=sin(12*u+2*sin(8*v));
    y+=.054*ripple*ripple+.024*cos(11*v-4*u);
    // Leave excess length to settle into irregular folds instead of a tight roll.
    z=z*.88-.064+.041*cos(9*u-17*v);
    x=x*.88-.02+.073*sin(6*v+1.7*u)+.046*sin(23*v+10*u);
    y+=.083+.042*sin(23*v+3*cos(11*u))+.021*cos(37*v+7*u);
    // Roll one end back obliquely, gathering the top layers near the pillow.
    float turn=max(0,.07+.21*smoothstep(.52,.94,u)-t);
    float angle=min(UNITY_PI,turn/.059);
    z+=.88*(turn-.059*sin(angle)+max(0,turn-.059*UNITY_PI));
    y+=.059*(1-cos(angle));
    float gather=1-smoothstep(.20,.78,v);
    x+=gather*(-.063-.16*(x+.22)+.074*cos(15*v-4*u));
    z+=.062*sin(5*u+8*v)-.060;
    float kink=smoothstep(.90,1.55,s)*sin(10*v+.5);
    x+=.084*kink;
    y+=.08*abs(kink);
    return float3(x,max(bottom,y),z);
}
#endif
