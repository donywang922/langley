#ifndef LANGLEY_VBD
#define LANGLEY_VBD
// One sweep updates five independent sets of vertices. The implicit
// objective is divided by mass / dt^2. Coefficients are k*dt^2/m.
Texture2D<float4> _Inertia;
int _Phase;
static const float warp=14;
static const float bend=.39;
static const float3x3 I3=float3x3(1,0,0,0,1,0,0,0,1);

bool onGrid(int2 q) { return all(q>=0) && all(q<=LAST); }

// Gradient and local positive-semidefinite Hessian of 1/2 K (|d|-L)^2.
// Clamp transverse curvature in compression to avoid indefinite blocks.
void spring(inout float3 g,inout float3x3 H,float3 d,float L,float K)
{
    float len=max(length(d),.00001);
    float3 n=d/len;
    float tension=1-L/len;
    g+=K*tension*d;
    float t=saturate(tension);
    H+=K*(t*I3+(1-t)*float3x3(n.x*n,n.y*n,n.z*n));
}

void edge(inout float3 g,inout float3x3 H,float3 p,int2 q,float L,float K)
{
    if(onGrid(q)){
        float3 d=p-pos(q);
        spring(g,H,d,L,K);
        // Strain hardening beyond eight percent extension.
        if(length(d)>L*1.08) spring(g,H,d,L*1.08,K*8);
    }
}

// Quadratic discrete curvature along each fabric axis. Account for all
// three hinge triples in which this vertex occurs, including open hems.
void bending(inout float3 g,inout float3x3 H,float3 p,int2 k,int2 a,float K)
{
    float3 l=pos(k-a),r=pos(k+a);
    if(onGrid(k-a) && onGrid(k+a)){
        g+=2*K*(2*p-l-r);
        H+=4*K*I3;
    }
    if(onGrid(k-2*a)){
        g+=K*(p-2*l+pos(k-2*a));
        H+=K*I3;
    }
    if(onGrid(k+2*a)){
        g+=K*(p-2*r+pos(k+2*a));
        H+=K*I3;
    }
}

float3 vertexNewton(int2 k,float3 p)
{
    float3 g=p-_Inertia.Load(int3(k,0)).xyz;
    float3x3 H=I3;
    [unroll] for(int j=-1;j<=1;j+=2){
        edge(g,H,p,k+int2(j,0),pitch.x,warp);
        edge(g,H,p,k+int2(0,j),pitch.y,warp);
        edge(g,H,p,k+int2(j,j),length(pitch),.375*warp);
        edge(g,H,p,k+int2(j,-j),length(pitch),.375*warp);
    }
    bending(g,H,p,k,int2(1,0),bend);
    bending(g,H,p,k,int2(0,1),bend);

    // Symmetric 3x3 solve by cofactors, regularized by the inertia term.
    float3 a=cross(H[1],H[2]), b=cross(H[2],H[0]), c=cross(H[0],H[1]);
    float3 step=(a*g.x+b*g.y+c*g.z)/max(dot(H[0],a),1.e-6);
    float3 q=p-step*min(1,.035/max(length(step),.00001));
    q=avoidBody(q,readAt(k+int2(0,32)).xyz);
    return bounds(q);
}

float4 block(v2f_img i):SV_Target
{
    int2 k=int2(i.pos.xy);
    float4 value=readAt(k);
    [branch] if(k.y<32 && (uint(k.x)+2u*uint(k.y))%5u==uint(_Phase))
        value.xyz=vertexNewton(k,value.xyz);
    return value;
}
#endif
