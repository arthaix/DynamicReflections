#include "Reflections.hlsli"

float fresnel(float c) {
    // Unpolarised air / soda-lime glass. Account for the rear interface.
    float n=1.52,ct=sqrt(1-(1-c*c)/(n*n));
    float rs=(c-n*ct)/(c+n*ct),rp=(ct-n*c)/(ct+n*c);
    float r=.5*(rs*rs+rp*rp);
    return 2*r/(1+r);
}
float3 neighbor(int2 xy,uint bits,float3 center){
    if(any(xy<0) || any(xy>=int2(size.xy)) || (GlassStencil.Load(int3(xy,0)).y&192u)!=bits)
        return center+float3(1e6,1e6,1e6);
    xy=clamp(xy,0,int2(size.xy)-1);
    float z=AuxDepth.Load(int3(xy,0));
    return reconstruct(float2(xy)+.5,max(z,1e-8));
}
float3 shorter(float3 a,float3 b){return dot(a,a)<dot(b,b)?a:b;}
// Rotated subpixel grid. The pattern is fixed, so paused frames need no history.
static const float2 shotOffsets[4]={
    float2(-.375,-.125),float2(.125,-.375),float2(.375,.125),float2(-.125,.375)
};
// Store premultiplied reflected radiance only. The view through a window
// remains live, even when a stationary screenshot integrates many frames.
// Keep the original 16-byte footprint. Metadata is half-depth, coverage and
// a rolling frame stamp to reject pixels that were occluded last frame.
float4 integrate(int2 pixel,float4 sampleValue,float dist){
    if(progress.x<.5)return sampleValue;
    uint index=(uint)pixel.y*(uint)size.x+(uint)pixel.x;
    uint frame=(uint)progress.y&255u;
    float exposure=max(Exposure.Load(0),1e-8);
    float4 current=float4(sampleValue.rgb/exposure,sampleValue.a);
    if(progress.w>.5){
        ReflectionSample old=History[index];
        float depth=f16tof32(old.metadata&65535u);
        float coverage=((old.metadata>>16)&255u)/255.0;
        float difference=length(old.rgb-current.rgb)/max(.0001,length(current.rgb)+length(old.rgb));
        bool recent=((old.metadata>>24)==((frame-1u)&255u));
        if(recent && abs(depth-dist)<max(.025,dist*.002) && difference<.55 && abs(coverage-current.a)<.30)
            current=lerp(float4(old.rgb,coverage),current,progress.z);
    }
    ReflectionSample next;
    next.rgb=current.rgb;
    next.metadata=f32tof16(min(dist,65504))|((uint)round(saturate(current.a)*255)<<16)|(frame<<24);
    History[index]=next;
    return float4(current.rgb*exposure,current.a);
}

float4 PS(float4 pos:SV_Position):SV_Target {
    int3 pixel=int3(pos.xy,0);
    float z=Z.Load(pixel);
    // CS2 RoadClip uses both high bits on the camera. Never classify that stencil.
    // Both IDs come from isolated replays. A nearer glass sheet vetoes the coat.
    if(surface.z<=0)discard;
    float gz=AuxDepth.Load(pixel);
    uint bits=GlassStencil.Load(pixel).y&192u;
    uint opaque=0;
    if(coatExtra.w>0 && bits==0)opaque=OpaqueStencil.Load(pixel).y&192u;
    bool body=opaque==128u;
    bool tagged=bits==64u || opaque==64u;
    bool gls=bits==192u;
    bool glass=(bits&128u)!=0;
    bool visible=gz>1e-8 && gz>=z*.9997 && (!(tagged || body) || (z>1e-8 && gz<=z*1.0003));
    bool selectedGlass=coatExtra.z==0 && (control.y==0?(glass||tagged):control.y==1?tagged:control.y==2?gls:glass&&!gls);
    bool selected=visible && (body || selectedGlass);
    if(!selected && control.x!=1)discard;
    float4 base=Scene.Load(pixel);
    if(!selected)return float4(base.rgb*.16,base.a);
    z=gz;
    float4 nr=Normals.Load(pixel);
    // HDRP normals alpha stores perceptual roughness. No smoothness-only fallback.
    float gate=1;
    if(body){
        float smoothness=1-saturate(nr.a);
        float start=max(0,coat.x-coatExtra.x);
        gate=coat.x>start?smoothstep(start,coat.x,smoothness):step(coat.x,smoothness);
    }
    if(control.x==1){
        float3 category=body?float3(1,.58,.04):gls?float3(.02,.55,1):glass?float3(.8,.08,1):float3(.02,1,.65);
        return float4(lerp(base.rgb*.16,category,gate),base.a);
    }
    if(gate<=0)discard;
    // Sample at the original pixel with no blur, colour-pyramid mip or refraction
    // offset. Leave a controllable portion of the game's lit glass on top.
    if(gls && glazing.y>0) {
        float3 clearView=Behind.Load(pixel).rgb;
        base.rgb=lerp(base.rgb,clearView,surface.w);
    }
    float3 P=reconstruct(pos.xy,z);
    float dist=length(P);
    if((eye.w>0 && dist>eye.w) || dist<.1)return base;
    float3 I=P/dist;
    float3 N=decode(nr.rgb);
    if(glass){
        int2 x=int2(1,0),y=int2(0,1);
        float3 du=shorter(neighbor(pixel.xy+x,bits,P)-P,P-neighbor(pixel.xy-x,bits,P));
        float3 dv=shorter(neighbor(pixel.xy+y,bits,P)-P,P-neighbor(pixel.xy-y,bits,P));
        float3 g=cross(du,dv);
        if(dot(g,g)<1e-16 || max(length(du),length(dv))>dist*.045)return base;
        N=normalize(g);
        nr.a=.045;
    }
    N*=dot(N,I)<0?1:-1;
    float3 planeNormal=N;
    float3 T=normalize(float3(N.z,0,-N.x)+float3(1e-6,0,0));
    float3 B=cross(N,T);
    float3 world=P+eye.xyz;
    // Small low-frequency bowing of glazing, anchored in world coordinates.
    float2 phase=float2(dot(world,T),world.y)*float2(3.55,2.04);
    float2 slope=sin(phase)*(.7+.3*cos(phase.yx));
    if(tagged)N=normalize(N+optics.y*(T*slope.x+B*slope.y)*(1-smoothstep(65,260,dist)));
    float rough=min(.42,nr.a);
    float facing=saturate(-dot(I,N));
    float f=fresnel(facing);
    float skyScale=1-surface.y*smoothstep(.35,.94,facing);
    float weight=(f+.12*(1-f))*optics.x;
    if(glass)weight=gls?f*glazing.x:(f+.065*(1-f))*surface.x;
    if(body){
        // A single dielectric top coat over the original lit paint.
        float rim=pow(1-facing,5);
        weight=(.04+.96*rim*coat.w)*coat.y;
        skyScale=coatExtra.y;
        rough=lerp(.42+.40*saturate(nr.a),.015+.05*saturate(nr.a),coat.z);
    }
    // Strong user gain used to clip the entire pane to 100% reflection.
    // Roll off that gain while retaining the grazing-angle Fresnel peak.
    float shoulder=lerp(.26,.5,1-smoothstep(.04,.40,facing));
    if(weight>.5)weight=.5+shoulder*(1-exp(-min(20,(weight-.5)/shoulder)));
    if(eye.w>0)weight*=1-smoothstep(.72,1,dist/eye.w);
    weight*=body?gate:1-smoothstep(.22,.48,nr.a);
    weight*=cplTransmission(I,N,body?1.50:1.52);
    if(weight<=0 && control.x!=2)return base;
    float3 cool=body?float3(1,1,1):glass?float3(.955,1,.985):float3(.94,1,1.025);
    int samples=glazing.z>.5?4:1;
    float4 sum=0;
    float2 jitter=body?float2(0,0):frac(progress.y*float2(.618033989,.414213562));
    [loop] for(int sampleID=0;sampleID<samples;sampleID++){
        float3 origin=P, incident=I;
        if(samples>1){
            // Intersect each camera ray with this pixel's local glass plane.
            // Never borrow depth or normals from a neighbouring frame or wall.
            float2 offset=frac(shotOffsets[sampleID]+.5+jitter)-.5;
            float3 sub=reconstruct(pos.xy+offset,z);
            float den=dot(sub,planeNormal);
            if(den < -dist*.005){
                float ratio=dot(P,planeNormal)/den;
                if(abs(ratio-1)<.08){
                    origin=sub*ratio;
                    incident=normalize(sub);
                }
            }
        }
        float3 R=reflect(incident,N);
        float4 ss=traceScene(origin+N*.045,R,false,rough,-1);
        float4 other=0;
        if(control.w>0 && ss.a<.99) other=traceScene(origin+N*.045,R,true,rough,-1);
        float4 autoHit=0;
        if(ss.a<.99 && other.a<.99)autoHit=traceSurround(origin+N*.045,incident,R,rough);
        float skyW=control.z*smoothstep(-.075,.055,R.y)*skyScale;
        float3 sky=Sky.SampleLevel(linearClamp,R,rough*4).rgb*Exposure.Load(0);
        float3 fallback=lerp(sky*skyW,autoHit.rgb,autoHit.a);
        float3 reflected=lerp(lerp(fallback,other.rgb,other.a),ss.rgb,ss.a);
        float rest=(1-ss.a)*(1-other.a);
        float coverage=1-rest*(1-autoHit.a)*(1-skyW);
        if(control.x==2) return float4(ss.a,(1-ss.a)*other.a+rest*autoHit.a,rest*(1-autoHit.a)*skyW,base.a);
        sum+=float4(reflected*cool,coverage);
    }
    // Vehicles may move with the camera fixed. Retain four fresh samples
    // in shot mode without blending paint across frames.
    float4 reflection=sum/samples;
    if(!body)reflection=integrate(pixel.xy,reflection,dist);
    float3 result=base.rgb*(1-reflection.a*weight)+reflection.rgb*weight;
    return float4(clamp(result,0,64000),base.a);
}
