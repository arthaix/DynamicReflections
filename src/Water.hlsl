// Runs between HDRP's deferred water lighting and forward glass.
// Scene has native shadows, pollution, foam and sunlight. Behind is the
// opaque scene from this camera, AuxDepth is the matching bottom depth.
#define WATER_PASS
#include "Reflections.hlsli"

float luma(float3 c){return dot(c,float3(.2126,.7152,.0722));}

float3 shallowWater(float3 lit,int3 pixel,float3 p,float3 incident,float3 normal,float path){
    // Refract the view ray at an air-water boundary. Only borrow a bottom
    // texel if it remains submerged, close in depth and inside the viewport.
    float3 bent=refract(incident,normal,1/1.333);
    float3 target=p+bent*path;
    float4 clip=mul(vp,float4(target,1));
    float2 xy=screenUV(clip)*size.xy;
    float2 offset=xy-(pixel.xy+.5);
    float2 bounded=(pixel.xy+.5)+offset*min(1,14/max(.001,length(offset)));
    int3 tap=int3(clamp(bounded,0,size.xy-1),0);
    float depth=AuxDepth.Load(tap);
    float3 bed=Behind.Load(pixel).rgb;
    if(clip.w>.1 && isWater(tap) && depth>1e-8 && depth<Z.Load(tap)){
        float3 alt=reconstruct(tap.xy+.5,depth);
        float agreement=1-smoothstep(.15,.55,abs(alt.y-target.y)/max(.4,path));
        bed=lerp(bed,Behind.Load(tap).rgb,agreement);
    }
    // Beer-Lambert transmission. Preserve the native scattering colour as
    // the path through water increases, rather than adding a constant tint.
    float3 transmission=exp(-path*float3(.88,.47,.38));
    return lerp(lit,bed,transmission*.64);
}

float4 WaterPS(float4 pos:SV_Position):SV_Target {
    int3 pixel=int3(pos.xy,0);
    if(!isWater(pixel))discard;
    float z=Z.Load(pixel),bedZ=AuxDepth.Load(pixel);
    if(z<1e-8 || bedZ>=z)discard;
    float4 original=Scene.Load(pixel);
    float3 p=reconstruct(pos.xy,z);
    float3 I=normalize(p);
    if(I.y>=-.0005)discard;
    // WaterPrepareSSR has already written the animated wave normals.
    float3 n=decode(Normals.Load(pixel).rgb);
    if(n.y<.35)discard;
    float dist=length(p);
    n=normalize(lerp(n,float3(0,1,0),.18+.32*smoothstep(200,1500,dist)));
    float facing=saturate(-dot(I,n));
    float3 R=reflect(I,n);
    float3 lit=original.rgb;
    float3 body=lit;
    float thickness=bedZ>1e-8?max(0,p.y-reconstruct(pos.xy,bedZ).y):100;
    float path=thickness/ max(.35,sqrt(1-(1-facing*facing)/1.776889));
    [branch] if(path<12)body=shallowWater(lit,pixel,p,I,n,path);

    // Keep the lit hue and existing shadowing in deep water. A subtle
    // spectral shift gives the near bank and the deep channel separation.
    body*=lerp(float3(1,1,1),float3(.78,.96,1.035),smoothstep(.15,4,path));
    float3 start=p+n*clamp(.015+dist*.00022,.015,.25);
    float4 live=0,probe=0;
    [branch] if(R.y>.001){
        live=traceScene(start,R,false,.115,-1);
        if(live.a<.99 && glazing.w>0 && (glazing.z>.5 || R.y<.62))
            probe=traceSurround(start,I,R,.115);
    }
    float coverage=1-(1-live.a)*(1-probe.a);
    float3 sky=Sky.SampleLevel(linearClamp,R,1.1).rgb*Exposure.Load(0);
    float skyWeight=control.z*smoothstep(.001,.08,R.y);
    float3 reflected=lerp(lerp(lerp(body,sky,skyWeight),probe.rgb,probe.a),live.rgb,live.a);
    // Air-water normal-incidence reflectance ~2%. Replace part of the
    // broad native reflection only where we found actual geometry.
    float f=.02037+.97963*pow(1-facing,5);
    float amount=lerp(.66*f,min(.88,1.12*f+.105*(1-facing)),coverage);
    amount*=cplTransmission(I,n,1.333);
    float3 result=lerp(body,reflected,amount);
    // Fade exactly at shore, keep bright foam and native specular peaks
    // above their local neighbourhood. No assumptions about time of day.
    int2 maxP=int2(size.xy)-1;
    float3 nearby=0;
    [unroll]for(int j=0;j<4;j++){
        int2 delta=int2((j&1)?2:-2,(j&2)?2:-2);
        int3 q=int3(clamp(pixel.xy+delta,0,maxP),0);
        nearby+=isWater(q)?Scene.Load(q).rgb:lit;
    }
    float preserve=smoothstep(1.45,3.8,luma(lit)/max(.0001,luma(nearby)*.25));
    float shore=smoothstep(.004,.075,thickness);
    result=lerp(lit,result,shore*(1-preserve));
    return float4(clamp(result,0,64000),original.a);
}
