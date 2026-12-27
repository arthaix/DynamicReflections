// Dynamic Reflections | HDRP D3D11. Coordinates in metres relative to the camera.
// Use HDR scene radiance before tonemapping. No read/write alias on Scene.
struct FaceData {
    column_major float4x4 projection;
    float4 delta;
    float4 dims;
};
cbuffer Frame : register(b0) {
    column_major float4x4 vp, invVP;
    float4 eye;                // world origin, max distance
    float4 size;               // viewport xy, reciprocal allocation zw
    float4 optics;             // reflection mix, bow, frustum radius, trace budget
    float4 control;            // debug, mask policy, sky available, saved view available
    column_major float4x4 oldVP;
    float4 shift;              // current origin - saved origin
    float4 oldSize;
    float4 zParams;            // m22,m23 of current and saved projection
    float4 surface;            // other glass, sky reduction, private depth, Gls clarity
    float4 glazing;            // Gls reflection, background, screenshot, automatic views
    float4 polarizer;          // world-space transmission axis, strength [0,1]
    float4 coat;               // smoothness threshold, gain, sharpness, grazing boost
    float4 coatExtra;          // transition width, sky mix, glass disabled, opaque IDs valid
    FaceData faces[6];
    float4 progress;           // accumulate, sequence index, weight, reuse history
};
struct ReflectionSample {float3 rgb; uint metadata;};
RWStructuredBuffer<ReflectionSample> History : register(u1);
Texture2D<float4> Scene : register(t0);
Texture2D<float> Z : register(t1);
Texture2D<float4> Normals : register(t2);
Texture2D<uint2> Stencil : register(t3);
TextureCube<float4> Sky : register(t4);
Texture2D<float> Exposure : register(t5);
Texture2D<float4> Saved : register(t6);
Texture2D<float> SavedZ : register(t7);
Texture2D<float> SavedExposure : register(t8);
Texture2D<float> AuxDepth : register(t9);
Texture2D<uint2> GlassStencil : register(t10);
Texture2D<float4> Behind : register(t11);
Texture2DArray<float4> Surround : register(t12);
Texture2D<uint2> OpaqueStencil : register(t13);
SamplerState linearClamp : register(s0);

// A camera CPL for unpolarised incident light. Suppress only the polarised
// part of our reflection. Keep the unpolarised image at its original exposure.
float cplTransmission(float3 I,float3 N,float n){
    if(polarizer.w<=0)return 1;
    float c=saturate(abs(dot(I,N)));
    float ct=sqrt(1-(1-c*c)/(n*n));
    float rs=(c-n*ct)/(c+n*ct),rp=(ct-n*c)/(ct+n*c);
    float degree=saturate((rs*rs-rp*rp)/max(1e-7,rs*rs+rp*rp));
    float3 s=cross(I,N);
    float3 axis=polarizer.xyz-I*dot(I,polarizer.xyz);
    float denom=dot(axis,axis)*dot(s,s);
    if(denom<1e-8)return 1;
    float alignment=dot(axis,s);
    return 1-polarizer.w*degree*(1-saturate(alignment*alignment/denom));
}

float4 VS(uint id : SV_VertexID) : SV_Position {
    return float4(id==2?3:-1,id==1?3:-1,0,1);
}
// Keep only the active viewport of each HDRP buffer. Alpha stores linear eye
// depth in metres. Remove per-camera exposure before storing radiance.
float4 CapturePS(float4 pos:SV_Position):SV_Target {
    int3 p=int3(pos.xy,0);
    float z=Z.Load(p);
    float d=z<1e-8?0:zParams.y/max(z+zParams.x,1e-8);
    return float4(Scene.Load(p).rgb/max(Exposure.Load(0),1e-8),d);
}
int cubeFace(float3 v){
    float3 a=abs(v);
    if(a.x>=max(a.y,a.z))return v.x>=0?0:1;
    if(a.y>=a.z)return v.y>=0?2:3;
    return v.z>=0?4:5;
}
float3 decode(float3 enc) {
    uint3 b=(uint3)round(enc*255.0);
    float2 xy=float2(b.xy | (uint2(b.z&15,b.z>>4)<<8))*(2.0/4095.0)-1;
    float3 n=float3(xy,1-abs(xy.x)-abs(xy.y));
    n.xy-=sign(n.xy)*saturate(-n.z);
    return normalize(n);
}
float2 screenUV(float4 clip) { return clip.xy/clip.w*float2(.5,-.5)+.5; }
float edgeWeight(float2 uv) { float2 e=min(uv,1-uv); return smoothstep(0,.045,min(e.x,e.y)); }
bool clipHalf(float a,float b,inout float lo,inout float hi) {
    if(abs(b)<1e-7) return a>=0;
    float t=-a/b;
    if(b>0) lo=max(lo,t); else hi=min(hi,t);
    return hi>lo;
}
float linearZ(float z,float2 ab){
    return z<1e-8?0:ab.y/max(z+ab.x,1e-8);
}
bool isWater(int3 pixel){
    // HDRP clears bits 0..5 after opaque rendering and sets both
    // WaterSurface (16) and TraceReflectionRay (8) on the water GBuffer.
    return (Stencil.Load(pixel).y&24u)==24u;
}
float sourceDepth(int3 p,bool saved,float2 ab,int face){
    float z=0;
    if(face>=0)z=Surround.Load(int4(p.xy,max(0,face),0)).a;
    else z=linearZ(saved?SavedZ.Load(p):Z.Load(p),ab);
    return z;
}
float depthGap(float4 q, bool saved, float2 dims, float2 ab,int face) {
    int3 p=int3(clamp(screenUV(q)*dims,0,dims-1),0);
    float d=sourceDepth(p,saved,ab,face);
    return d>0?q.w-d:-1e6;
}
// Reconstruct colour only from the same depth layer as the hit. Hardware
// bilinear sampling alone pulls bright sky across dark rooflines.
float3 filteredHit(float2 uv,float4 dim,float hitZ,bool saved,float2 ab,int face,float rough,float t){
    float2 xy=uv*dim.xy-.5;
    float2 f=frac(xy);
    float3 sum=0;
    float total=0;
    float tolerance=.12+hitZ*(.002+3/max(1,dim.y));
    [unroll] for(int i=0;i<4;i++){
        int2 off=int2(i&1,i>>1);
        int3 p=int3(clamp(floor(xy)+off,0,dim.xy-1),0);
        float2 w=lerp(1-f,f,float2(off));
        float d=sourceDepth(p,saved,ab,face);
        float k=w.x*w.y*(1-smoothstep(tolerance,tolerance*2,abs(d-hitZ)))*(d>0);
        float3 rgb=0;
        if(face>=0)rgb=Surround.Load(int4(p.xy,max(0,face),0)).rgb;
        else rgb=saved?Saved.Load(p).rgb:Scene.Load(p).rgb;
        sum+=rgb*k;
        total+=k;
    }
    float3 c=sum/max(1e-6,total);
    if(face>=0)c*=Exposure.Load(0);
    else if(saved)c*=clamp(Exposure.Load(0)/max(SavedExposure.Load(0),1e-8),.05,20);
    // Keep an extra roughness footprint on rough glass. Gate each tap at
    // discontinuities, including edges of bridges and thin mullions.
    float radius=clamp(rough*rough*t*dim.y/max(.5,hitZ)*.14,0,2.4);
    if(!saved && radius>.55){
        [unroll]for(int j=0;j<4;j++){
            float2 dir=float2((j&1)?1:-1,(j&2)?1:-1);
            int3 p=int3(clamp(uv*dim.xy+dir*radius,0,dim.xy-1),0);
            float d=linearZ(Z.Load(p),ab);
            float k=.25*(1-smoothstep(tolerance,3*tolerance,abs(d-hitZ)))*(d>0);
            sum+=Scene.Load(p).rgb*k;
            total+=k;
        }
        c=sum/max(1e-6,total);
    }
    return c;
}
// Intersect with the finite view frustum, including rays entering from behind
// the saved camera. Test in linear eye depth, bisect the first plausible hit.
float4 traceScene(float3 from,float3 dir,bool saved,float rough,int face) {
    float4 a=saved?mul(oldVP,float4(from+shift.xyz,1)):mul(vp,float4(from,1));
    float4 b=saved?mul(oldVP,float4(dir,0)):mul(vp,float4(dir,0));
    float2 ab=saved?zParams.zw:zParams.xy;
    float4 dim=saved?oldSize:size;
    // A zero range means no user limit. Bound work by the source frustum instead.
    float farHit=saved?length(from+shift.xyz)+shift.w:length(from)+optics.z;
    if(face>=0){
        FaceData f=faces[clamp(face,0,5)];
        float3 relative=from+f.delta.xyz;
        a=mul(f.projection,float4(relative,1));
        b=mul(f.projection,float4(dir,0));
        farHit=length(relative)+f.delta.w;
        dim=f.dims;
    }
    float lo=.12,hi=eye.w>0?min(eye.w,farHit):farHit;
    if(dim.x<=0 || hi<=lo)return 0;
    if(!clipHalf(a.w-.15,b.w,lo,hi)) return 0;
    if(!clipHalf(a.w+a.x,b.w+b.x,lo,hi)) return 0;
    if(!clipHalf(a.w-a.x,b.w-b.x,lo,hi)) return 0;
    if(!clipHalf(a.w+a.y,b.w+b.y,lo,hi)) return 0;
    if(!clipHalf(a.w-a.y,b.w-b.y,lo,hi)) return 0;
    float2 span=(screenUV(a+hi*b)-screenUV(a+lo*b))*dim.xy;
    float pixels=length(span);
    if(!saved && pixels<2) return 0;
    // Merge a screen-uniform sequence with a logarithmic depth sequence.
    // The former catches thin silhouettes, the latter handles rays aimed
    // along the probe's axis where projected distance approaches zero.
    int budget=(int)clamp(optics.w,16,500);
    int nScreen=(int)min(floor(budget*.76),ceil(pixels*1.35));
    int nDepth=min(budget-nScreen,max(64,(budget+3)>>2));
    int count=nDepth+nScreen;
    float prev=lo,last=depthGap(a+lo*b,saved,dim.xy,ab,face);
    float w0=max(.15,(a+lo*b).w),w1=max(.15,(a+hi*b).w);
    float scale=max(1,w0*.12);
    float extent=log2(1+(hi-lo)/scale);
    int si=1,di=1;
    [loop] for(int i=0;i<count;i++){
        float fraction=saturate((float)si/(nScreen+1));
        float ts=lerp(lo,hi,fraction*w0/lerp(w1,w0,fraction));
        float td=lo+scale*(exp2(extent*di/nDepth)-1);
        float t;
        if(si<=nScreen && ts<td){t=ts;si++;}
        else{t=min(hi,td);di++;}
        float4 q=a+t*b;
        float gap=depthGap(q,saved,dim.xy,ab,face);
        // A single-pixel mullion may end before the next sample. Solve the
        // previous texel's depth plane analytically, then recheck the hit UV.
        bool crossing=(last<=0 && gap>=0) || (saved && last>=0 && gap<=0);
        float dt=(abs(b.w)>1e-6 && (saved || b.w>0))?-last/b.w:-1;
        bool thin=!crossing && dt>=0 && dt<=t-prev;
        if(crossing || thin) {
            float l=thin?prev+dt:prev,h=thin?l:t;
            int iterations=thin?0:(glazing.z>.5?12:(budget>=320?9:6));
            [loop] for(int j=0;j<iterations;j++) {
                float m=(l+h)*.5;
                float dg=depthGap(a+b*m,saved,dim.xy,ab,face);
                if((dg<0)==(last<0)) l=m; else h=m;
            }
            float ht=(h+l)*.5;
            float4 hit=a+b*ht;
            float2 uv=screenUV(hit);
            float err=abs(depthGap(hit,saved,dim.xy,ab,face));
            float tol=.08+.002*hit.w+abs(b.w)*(h-l);
            float confidence=(1-smoothstep(tol,tol*2,err))*edgeWeight(uv);
            if(!saved) confidence*=smoothstep(1.5,5,length((uv-screenUV(a))*dim.xy));
            if(confidence>.01) {
#ifdef WATER_PASS
                int3 hitPixel=int3(clamp(uv*dim.xy,0,dim.xy-1),0);
                if(!saved && isWater(hitPixel)){last=gap;prev=t;continue;}
#endif
                float3 c=filteredHit(uv,dim,hit.w,saved,ab,face,rough,ht);
                if(eye.w>0)confidence*=1-smoothstep(.8,1,ht/eye.w);
                return float4(c,confidence);
            }
        }
        last=gap; prev=t;
    }
    return 0;
}
float3 reconstruct(float2 center,float z) {
    float2 ndc=center/size.xy*float2(2,-2)+float2(-1,1);
    float4 p=mul(invVP,float4(ndc,z,1));
    return p.xyz/p.w;
}

float4 traceSurround(float3 start,float3 incident,float3 R,float rough){
    float4 autoHit=0;
    [branch] if(glazing.w>0){
        // A ray starts at the pane, not the probe. Check the lateral
        // sector it travels through before the distant sector.
        int farFace=cubeFace(R);
        int side=cubeFace(incident+R);
        if(side==cubeFace(incident) || dot(incident,R)<-.995)side=farFace;
        [loop] for(int j=0;j<2;j++){
            float4 h=traceScene(start,R,true,rough,j==0?side:farFace);
            if(h.a>autoHit.a)autoHit=h;
            if(autoHit.a>.98 || side==farFace)break;
        }
    }
    return autoHit;
}
