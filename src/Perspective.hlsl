#include "Reflections.hlsli"

// The first two columns of vp contain the fitted homography in NDC.
// Catmull-Rom reconstruction keeps fine window frames sharp. Clamp each
// result to the central footprint to avoid halos at high contrast edges.
float4 cubicWeights(float t){
    float t2=t*t,t3=t2*t;
    return float4(-.5*t+t2-.5*t3,1-2.5*t2+1.5*t3,.5*t+2*t2-1.5*t3,-.5*t2+.5*t3);
}
float4 PerspectivePS(float4 pos:SV_Position):SV_Target {
    float2 ndc=pos.xy/size.xy*float2(2,-2)+float2(-1,1);
    float4 projected=mul(vp,float4(ndc,0,1));
    float2 p=screenUV(projected)*size.xy-.5;
    float4 wx=cubicWeights(frac(p.x)),wy=cubicWeights(frac(p.y));
    int2 cell=int2(floor(p));
    float4 sum=0,lo=1e10,hi=-1e10;
    [unroll]for(int y=0;y<4;y++){
        [unroll]for(int x=0;x<4;x++){
            int2 at=clamp(cell+int2(x-1,y-1),0,int2(size.xy)-1);
            float4 c=Scene.Load(int3(at,0));
            sum+=c*wx[x]*wy[y];
            if(x>=1 && x<=2 && y>=1 && y<=2){lo=min(lo,c);hi=max(hi,c);}
        }
    }
    return clamp(sum,lo,hi);
}
