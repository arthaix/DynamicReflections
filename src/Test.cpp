// Load the exact production plugin and draw into synthetic HDRP-format buffers.
#include "Render.cpp"
#include <vector>
#include <cstdio>
#include <cmath>
#include <cstdlib>
constexpr int W=160,H=96,M=W*H;
struct Pixel{float r,g,b,a;};
struct Depth{float z;unsigned stencil;};
static unsigned pack(float x,float y,float z){
    float len=abs(x)+abs(y)+abs(z);x/=len;y/=len;
    if(z<0){float u=x;x=(1-abs(y))*(u<0?-1:1);y=(1-abs(u))*(y<0?-1:1);}
    int a=(int)round((x*.5+.5)*4095),b=(int)round((y*.5+.5)*4095);
    return (a&255)|((b&255)<<8)|(((a>>8)|((b>>8)<<4))<<16)|(16u<<24);
}
void check(bool good,const char* name){
    printf("%s %s\n",good?"PASS":"FAIL",name);
    if(!good)exit(1);
}
int main(int argc,char** argv){
    auto dll=LoadLibraryW(L".\\Mods\\ArthaixGlass\\GlassD3D11.bin");
    check(dll!=nullptr,"production library");
    auto packetSize=(decltype(&GlassSize))GetProcAddress(dll,"GlassSize");
    check(packetSize && packetSize()==sizeof(Packet),"plugin packet size");
    auto submit=(decltype(&GlassQueue))GetProcAddress(dll,"GlassQueue");
    auto render=(decltype(&GlassRender))GetProcAddress(dll,"GlassRender");
    auto waterState=(decltype(&WaterStatus))GetProcAddress(dll,"WaterStatus");
    auto state=(decltype(&GlassStatus))GetProcAddress(dll,"GlassStatus");
    auto stored=(decltype(&GlassPhoto))GetProcAddress(dll,"GlassPhoto");
    auto viewsReady=(decltype(&GlassViews))GetProcAddress(dll,"GlassViews");
    auto rays=(decltype(&GlassRays))GetProcAddress(dll,"GlassRays");
    check(viewsReady && rays,"automatic and progressive interfaces");
    ComPtr<Device> d; ComPtr<Ctx> c;
    auto driver=argc>1?D3D_DRIVER_TYPE_HARDWARE:D3D_DRIVER_TYPE_WARP;
    HRESULT hr=D3D11CreateDevice(nullptr,driver,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&d,nullptr,&c);
    if(FAILED(hr)){printf("device HRESULT %08lx\n",hr);return 2;}
    check(d->GetFeatureLevel()>=D3D_FEATURE_LEVEL_11_0,argc>1?"D3D11 hardware":"D3D11 WARP");
    auto make=[&](DXGI_FORMAT format,UINT flags,int width=W,int height=H, bool cube=false){
        Desc spec{};spec.Width=width;spec.Height=height;spec.ArraySize=cube?6:1;
        spec.MipLevels=1;spec.SampleDesc.Count=1;spec.Format=format;
        spec.BindFlags=D3D11_BIND_SHADER_RESOURCE|flags;
        if(cube)spec.MiscFlags=D3D11_RESOURCE_MISC_TEXTURECUBE;
        ComPtr<Tex> t;
        if(FAILED(d->CreateTexture2D(&spec,nullptr,&t)))exit(3);
        return t;
    };
    auto color=make(DXGI_FORMAT_R32G32B32A32_FLOAT,D3D11_BIND_RENDER_TARGET);
    auto depth=make(DXGI_FORMAT_R32G8X24_TYPELESS,D3D11_BIND_DEPTH_STENCIL);
    auto normal=make(DXGI_FORMAT_R8G8B8A8_UNORM,0);
    auto aux=make(DXGI_FORMAT_R32G8X24_TYPELESS,D3D11_BIND_DEPTH_STENCIL);
    auto sky=make(DXGI_FORMAT_R32G32B32A32_FLOAT,0,1,1,true);
    auto ex=make(DXGI_FORMAT_R32G32_FLOAT,0,1,1);
    auto uploadZ=[&](Tex* dest,const std::vector<Depth>& pixels){
        Desc spec=desc(dest);spec.BindFlags=0;
        ComPtr<Tex> tmp; D3D11_SUBRESOURCE_DATA data{pixels.data(),W*sizeof(Depth),0};
        if(FAILED(d->CreateTexture2D(&spec,&data,&tmp)))exit(4);
        c->CopyResource(dest,tmp.Get());
    };
    Pixel blue{0,0,2,1};
    for(int i=0;i<6;i++)c->UpdateSubresource(sky.Get(),i,nullptr,&blue,sizeof(Pixel),0);
    float exposure[2]={1,1};
    c->UpdateSubresource(ex.Get(),0,nullptr,exposure,8,0);
    Desc read=desc(color.Get());read.Usage=D3D11_USAGE_STAGING;read.BindFlags=0;read.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
    ComPtr<Tex> stage;d->CreateTexture2D(&read,nullptr,&stage);
    Packet p{};auto& k=p.k;
    k.vp[0]=k.vp[5]=k.vp[11]=1;k.vp[14]=.1f;
    k.inv[0]=k.inv[5]=k.inv[14]=1;k.inv[11]=10;
    k.z[1]=.1f;k.eye[3]=450;k.size[0]=W;k.size[1]=H;
    k.optics[0]=1.7f;k.optics[2]=80000;k.optics[3]=80;k.surface[0]=1.55f;
    p.tex[0]=color.Get();p.tex[1]=depth.Get();p.tex[2]=normal.Get();
    p.tex[3]=sky.Get();p.tex[4]=ex.Get();p.tex[5]=aux.Get();
    std::vector<Pixel> col(M,Pixel{.1f,.1f,.1f,.67f});
    std::vector<unsigned> norm(M,pack(0,0,-1));
    std::vector<Depth> z(M,Depth{.01f,64}),glass(M,Depth{0,0});
    auto run=[&](int x,int y){
        c->UpdateSubresource(color.Get(),0,nullptr,col.data(),W*sizeof(Pixel),0);
        c->UpdateSubresource(normal.Get(),0,nullptr,norm.data(),W*4,0);
        uploadZ(depth.Get(),z);uploadZ(aux.Get(),glass);
        D3D11_VIEWPORT viewport{4,5,21,32,0,1};c->RSSetViewports(1,&viewport);
        ComPtr<ID3D11RenderTargetView> bound;d->CreateRenderTargetView(color.Get(),nullptr,&bound);
        c->OMSetRenderTargets(1,bound.GetAddressOf(),nullptr);
        render(1,submit(&p));
        if(p.command!=20 && p.command!=30 && state()!=((!p.tex[5]||p.tex[5]==p.tex[1])?3:1)){printf("render status %d\n",state());exit(5);}
        UINT count=1;D3D11_VIEWPORT out{};c->RSGetViewports(&count,&out);
        if(out.Width!=21 || out.TopLeftY!=5)exit(6);
        c->OMSetRenderTargets(0,nullptr,nullptr);
        c->CopyResource(stage.Get(),color.Get());
        D3D11_MAPPED_SUBRESOURCE map{};
        if(FAILED(c->Map(stage.Get(),0,D3D11_MAP_READ,0,&map)))exit(7);
        Pixel r=((Pixel*)((char*)map.pData+y*map.RowPitch))[x];
        c->Unmap(stage.Get(),0);
        printf("pixel %.4f %.4f %.4f alpha %.4f  ",r.r,r.g,r.b,r.a);
        return r;
    };
    // Compare only plugins with the same packet layout.
    // These are linear RGB measurements, before tone mapping.
    {
        auto initial=k;
        k.optics[0]=3.8f;k.eye[3]=0;k.optics[3]=500;
        for(int i=0;i<M;i++){glass[i]=z[i];norm[i]=pack(.855f,0,-.52f);}
        auto dark=run(80,24);
        col[24*W+80].r=.7f;
        auto light=run(80,24);
        float contrast=(light.r-dark.r)/.6f;
        printf("MEASURE transmitted window contrast %.5f\n",contrast);
        if(waterState && argc<=2)check(contrast>.23f,"high gain retains window detail away from grazing incidence");
        k.optics[0]=1.7f;
        for(int i=0;i<M;i++){
            int x=i%W;
            z[i]={x==119?.1f/14.f:x>=100?0.f:.01f,64};
            glass[i]=z[i];norm[i]=pack(.8660254f,0,-.5f);
            col[i]=x==119?Pixel{2,0,0,1}:x>=100?Pixel{0,0,2,1}:Pixel{.1f,.1f,.1f,1};
        }
        auto edge=run(80,48);
        printf("MEASURE silhouette red %.5f blue %.5f\n",edge.r,edge.b);
        if(waterState && argc<=2)check(edge.r>.85f && edge.b<.06f,"depth-aware reflection rejects sky beyond silhouette");
        if(argc>2 && !strcmp(argv[2],"compare"))return 0;
        k=initial;
        for(int i=0;i<M;i++){
            z[i]={.01f,64};glass[i]={0,0};norm[i]=pack(0,0,-1);
            col[i]={.1f,.1f,.1f,.67f};
        }
    }
    int idx=24*W+80;
    // RoadClip can leave both user bits set. Reproduce the reported maxed-out Gls
    // settings and test every high-bit combination with dry and smooth surfaces.
    k.glazing[0]=3.8f;k.surface[3]=.5115f;k.optics[0]=3.2164f;
    k.eye[3]=1200;k.optics[3]=160;
    auto behind=make(DXGI_FORMAT_R32G32B32A32_FLOAT,0);
    std::vector<Pixel> stripes(M);
    for(int i=0;i<M;i++)stripes[i]=(i&1)?Pixel{.0f,.0f,.0f,1}:Pixel{1,1,1,1};
    c->UpdateSubresource(behind.Get(),0,nullptr,stripes.data(),W*sizeof(Pixel),0);
    p.tex[6]=behind.Get();
    for(unsigned bits:{192u,128u,64u,0u,255u,202u,138u}){
        z[idx].stencil=bits;
        norm[idx]=pack(0,1,0)&0xffffff;
        auto road=run(80,24);
        check(memcmp(&road,&col[idx],sizeof(Pixel))==0,"RoadClip with no private glass writes no pixel");
    }
    z[idx].stencil=192;norm[idx]=pack(0,0,-1);
    k.glazing[2]=1;k.eye[3]=0;k.optics[3]=500;
    auto photoRoad=run(80,24);
    check(memcmp(&photoRoad,&col[idx],sizeof(Pixel))==0,"photo mode excludes RoadClip");
    k.glazing[2]=0;
    p.tex[5]=nullptr;
    auto absent=run(80,24);check(absent.r==.1f && absent.b==.1f,"missing mask fails closed");
    p.tex[5]=p.tex[1];
    auto alias=run(80,24);check(alias.r==.1f && alias.b==.1f,"camera depth cannot stand in for private mask");
    p.tex[5]=aux.Get();
    k.glazing[0]=1.25f;k.optics[0]=1.7f;k.eye[3]=450;k.optics[3]=80;
    for(auto& a:glass)a={.01f,64};
    k.control[0]=1;
    auto r=run(80,24);check(r.g>.99f && r.r<.03f,"private SG_Win over main RoadClip");
    z[idx].stencil=0;
    glass[idx]={.01f,0};
    k.control[0]=0;
    norm[idx]=pack(0,0,-1)&0xffffff;
    r=run(80,24);check(r.r==.1f && r.b==.1f,"polished vertical metal excluded");
    norm[idx]|=0xff000000;
    r=run(80,24);check(r.b==.1f && r.a==.67f,"matte unchanged");
    glass[idx]={.01f,64};norm[idx]=pack(0,0,-1);
    r=run(80,24);check(r.b>.45f && r.a==.67f,"sky Fresnel and alpha");
    auto fullSky=r;
    {
        auto initial=k;
        auto setCPL=[&](float x,float y,float strength){
            k.polarizer[0]=x;k.polarizer[1]=y;k.polarizer[3]=strength;
        };
        // At Brewster incidence almost all reflected light is s-polarised.
        norm[idx]=pack(.80f,0,-.60f);
        auto off=run(80,24);
        setCPL(1,0,0);
        auto zero=run(80,24);
        check(!memcmp(&off,&zero,sizeof(Pixel)),"CPL zero strength is identical to off");
        setCPL(1,0,1);
        auto cut=run(80,24);
        setCPL(0,1,1);
        auto pass=run(80,24);
        check(cut.b<pass.b-.15f && pass.b<=off.b+.0001f && cut.a==off.a,"CPL rotation changes window reflection only");
        setCPL(-1,0,1);
        auto halfTurn=run(80,24);
        check(fabs(halfTurn.b-cut.b)<.00001f,"CPL half turn repeats the same transmission");
        setCPL(1,0,.5f);
        auto half=run(80,24);
        check(fabs(half.b-(cut.b+off.b)*.5f)<.0001f,"CPL strength interpolates in scene linear light");
        setCPL(1,0,1);
        int front=71*W+80;
        norm[front]=pack(.00625f,-.48958f,1);
        auto frontal=run(80,71);
        setCPL(0,0,0);
        auto frontalOff=run(80,71);
        check(fabs(frontal.b-frontalOff.b)<.0001f && frontal.b>.25f,"CPL stable head-on where reflection is visible");
        norm[front]=pack(0,0,-1);
        auto ids=make(DXGI_FORMAT_R32G8X24_TYPELESS,D3D11_BIND_DEPTH_STENCIL);
        std::vector<Depth> opaque(M,Depth{.01f,0});
        p.tex[7]=ids.Get();uploadZ(ids.Get(),opaque);
        z[idx]={.01f,128};glass[idx]={.01f,0};norm[idx]=pack(0,0,-1);
        k.coat[0]=0;k.coat[1]=4;k.coat[2]=.75f;k.coat[3]=1;
        k.coatExtra[0]=.08f;k.coatExtra[1]=1;k.coatExtra[2]=1;k.coatExtra[3]=1;
        auto untagged=run(80,24);
        check(!memcmp(&untagged,&col[idx],sizeof(Pixel)),"vehicle threshold zero ignores untagged paint and camera road stencil");
        p.tex[7]=p.tex[1];
        r=run(80,24);check(r.b==.1f,"vehicle mask rejects main camera alias");
        p.tex[7]=nullptr;
        r=run(80,24);check(r.b==.1f,"vehicle mask missing fails closed");
        p.tex[7]=ids.Get();opaque[idx].stencil=128;uploadZ(ids.Get(),opaque);
        k.coat[0]=.60f;k.coat[1]=1.35f;
        k.control[1]=2;
        auto glossy=run(80,24);
        check(glossy.b>.19f && glossy.a==.67f,"glossy vehicle works with glass off and Gls-only scope");
        k.control[0]=1;
        r=run(80,24);check(r.r>.99f && r.g>.5f && r.b<.06f,"gold vehicle mask");
        k.control[0]=0;k.coatExtra[3]=0;
        r=run(80,24);check(r.b==.1f,"vehicle off leaves paint unchanged");
        k.coatExtra[3]=1;
        norm[idx]=(norm[idx]&0xffffff)|(160u<<24);
        r=run(80,24);check(r.b==.1f,"vehicle matte trim below threshold unchanged");
        norm[idx]=(norm[idx]&0xffffff)|(112u<<24);
        r=run(80,24);check(r.b>.11f && r.b<glossy.b-.01f,"vehicle soft transition");
        k.coatExtra[0]=0;
        r=run(80,24);check(r.b==.1f,"vehicle hard cutoff");
        k.coat[0]=.4f;
        r=run(80,24);check(r.b>.19f,"vehicle threshold admits less glossy material");
        norm[idx]=pack(0,0,-1);
        k.coat[1]=0;
        r=run(80,24);check(r.b==.1f,"vehicle reflectivity zero");
        k.coat[1]=1.35f;k.coatExtra[1]=0;
        r=run(80,24);check(r.b==.1f,"vehicle sky mix independent");
        k.coatExtra[1]=1;
        norm[idx]=pack(.99f,0,-.14f);
        auto rim=run(80,24);k.coat[3]=0;
        auto flat=run(80,24);
        check(rim.b>flat.b+.25f,"vehicle edge Fresnel boost");
        norm[idx]=pack(.80f,0,-.60f);k.coat[3]=1;
        setCPL(1,0,1);auto paintCut=run(80,24);
        setCPL(0,1,1);auto paintPass=run(80,24);
        check(paintCut.b<paintPass.b-.05f,"CPL rotates on the vehicle top coat");
        setCPL(0,0,0);
        for(unsigned bits:{128u,192u}){
            glass[idx]={.02f,bits};
            r=run(80,24);check(r.b==.1f,"transparent surface in front blocks vehicle clear coat");
        }
        glass[idx]={.005f,0};
        r=run(80,24);check(r.b==.1f,"occluded body rejected");
        glass[idx]={.01f,0};
        opaque[idx].stencil=64;uploadZ(ids.Get(),opaque);
        k.control[1]=0;k.coatExtra[2]=0;
        norm[idx]=pack(0,0,-1);
        r=run(80,24);check(fabs(r.b-fullSky.b)<.0001f,"separate opaque pass retains original windows");
        k=initial;p.tex[7]=nullptr;
        z[idx]={.01f,0};glass[idx]={.01f,64};
    }
    k.surface[1]=.67f;
    r=run(80,24);check(r.b<fullSky.b*.65f && r.b>.13f && r.a==.67f,"front sky attenuation preserves partial reflection");
    norm[idx]=pack(.99f,0,-.14f);
    auto grazing=run(80,24);k.surface[1]=0;
    r=run(80,24);check(fabs(grazing.b-r.b)<.0001f && r.b>.3f,"grazing sky strength preserved");
    norm[idx]=pack(0,0,-1);
    k.control[0]=1;
    glass[idx]={.01f,128};
    r=run(80,24);check(r.b>.99f && r.r>.7f,"private Glf/Glm/Wim");
    z[idx].stencil=0;
    for(auto& a:glass)a={.02f,128};
    r=run(80,24);check(r.b>.99f && r.r>.7f,"private depth visible");
    k.control[0]=0;
    r=run(80,24);check(r.b>.3f,"transparent reconstructed normal");
    k.control[1]=2;
    k.surface[3]=.94f;k.glazing[0]=1.25f;
    for(auto& a:glass)a={.02f,192};
    auto white=run(80,24),black=run(81,24);
    check(white.r-black.r>.80f && black.b>.1f && white.a==.67f,"Gls one-pixel contrast with sky reflection");
    k.polarizer[1]=k.polarizer[3]=1;
    auto clearWhite=run(80,24),clearBlack=run(81,24);
    check(clearWhite.r-clearBlack.r>white.r-black.r+.005f && clearBlack.b<black.b && clearWhite.a==.67f,
          "CPL suppresses glare over Gls without blurring the transmitted image");
    k.polarizer[1]=k.polarizer[3]=0;
    k.glazing[2]=1;k.optics[3]=500;k.eye[3]=0;
    white=run(80,24);black=run(81,24);
    check(white.r-black.r>.80f && black.b>.1f && white.a==.67f,"photo preserves one-pixel transmission and alpha");
    // The part visible through a window must stay live while only the
    // reflected light is being accumulated.
    k.glazing[2]=3;k.surface[1]=.67f;
    run(80,24);
    stripes[idx]={.75f,.75f,.75f,1};
    c->UpdateSubresource(behind.Get(),0,nullptr,stripes.data(),W*sizeof(Pixel),0);
    k.glazing[2]=2;auto moving=run(80,24);
    k.glazing[2]=3;auto reset=run(80,24);
    check(fabs(moving.r-reset.r)<.003f && fabs(moving.b-reset.b)<.003f,"accumulation keeps the transmitted scene live");
    stripes[idx]={1,1,1,1};
    c->UpdateSubresource(behind.Get(),0,nullptr,stripes.data(),W*sizeof(Pixel),0);
    k.surface[1]=0;
    k.glazing[2]=0;k.optics[3]=80;k.eye[3]=450;
    k.glazing[0]=0;k.surface[3]=1;
    white=run(80,24);black=run(81,24);
    check(white.r==1 && black.r==0 && black.b==0,"Gls pixel-identical full transmission");
    k.surface[3]=0;
    r=run(80,24);check(r.r==.1f && r.b==.1f,"Gls clarity disabled");
    k.surface[3]=1;
    for(auto& a:glass)a={0,0};
    z[idx]={.01f,192};
    r=run(80,24);check(r.r==.1f,"no fallback to camera stencil in Gls mode");
    glass[idx]={.01f,64};
    r=run(80,24);check(r.r==.1f,"Gls-only mode excludes SG_Win");
    glass[idx]={.01f,128};
    r=run(80,24);check(r.r==.1f,"Gls-only mode excludes other glass");
    z[idx]={.01f,0};k.control[1]=0;
    for(auto& a:glass)a={.005f,128};
    r=run(80,24);check(r.r==.1f && r.b==.1f,"occluded glass rejected");
    glass[idx]={.005f,64};
    r=run(80,24);check(r.r==.1f && r.b==.1f,"occluded window rejected");
    for(int i=0;i<M;i++){
        bool right=i%W>=100;
        z[i]={right?.1f/14:.01f,64};
        glass[i]={z[i].z,64};
        norm[i]=pack(.8660254f,0,-.5f);
        col[i]=right?Pixel{2,0,0,1}:Pixel{.1f,.1f,.1f,1};
    }
    r=run(80,48);check(r.r>.4f && r.g<.1f,"live SSR hit");
    k.eye[3]=0;k.optics[3]=320;
    r=run(80,48);check(r.r>.4f && r.g<.1f,"unlimited live SSR with 320-step budget");
    k.optics[3]=500;
    r=run(80,48);check(r.r>.4f && r.g<.1f,"unlimited live SSR with 500-step budget");
    auto normal500=r;
    k.glazing[2]=1;
    r=run(80,48);
    check(fabs(r.r-normal500.r)<.01f && r.a==normal500.a,"photo maintains brightness on uniform reflection");
    for(int i=0;i<M;i++)if(i%W>=100)col[i]=i%2?Pixel{2,0,0,1}:Pixel{0,2,0,1};
    k.glazing[2]=0;
    {
        auto old=k;
        int center=48*W+80;
        auto ids=make(DXGI_FORMAT_R32G8X24_TYPELESS,D3D11_BIND_DEPTH_STENCIL);
        std::vector<Depth> opaque(M,Depth{.01f,0});
        opaque[center].stencil=128;glass[center].stencil=0;
        uploadZ(ids.Get(),opaque);p.tex[7]=ids.Get();
        k.coat[0]=.6f;k.coat[1]=2;k.coat[2]=1;k.coat[3]=1;k.coatExtra[3]=1;
        auto crisp=run(80,48);
        k.coat[2]=0;
        auto soft=run(80,48);
        check(fabs(crisp.r-crisp.g)>fabs(soft.r-soft.g)+.001f,"vehicle sharpness restores contrast of reflected stripes");
        k.glazing[2]=3;
        auto startCoat=run(80,48);
        k.glazing[2]=2;
        auto nextCoat=run(80,48);
        check(!memcmp(&startCoat,&nextCoat,sizeof(Pixel)) && startCoat.r>.12f,"four fresh vehicle rays stay stable during glass accumulation");
        render(4,nullptr);
        glass[center].stencil=64;k=old;p.tex[7]=nullptr;
    }
    auto single=run(80,48);
    k.glazing[2]=1;
    auto multi=run(80,48),second=run(80,48);
    check(fabs(multi.r-multi.g)<fabs(single.r-single.g) && fabs(multi.r-single.r)>.001f,
          "rotated four-ray pattern filters reflected one-pixel stripes");
    check(memcmp(&multi,&second,sizeof(Pixel))==0,"still capture is deterministic");
    k.glazing[2]=3;
    auto start=run(80,48);check(rays()==4 && fabs(start.r-multi.r)<.0001f,"first progressive frame uses four rays");
    k.glazing[2]=2;
    auto accumulated=run(80,48);check(rays()==8 && fabs(accumulated.r-start.r)>.00001f,"additional subpixel samples change reflection");
    run(80,48);check(rays()==12,"progressive ray counter");
    k.glazing[2]=3;
    r=run(80,48);check(rays()==4 && fabs(start.r-r.r)<.0001f,"motion reset discards previous samples");
    render(4,nullptr);check(rays()==0,"history release");
    k.glazing[2]=0;
    auto restored=run(80,48);
    check(memcmp(&single,&restored,sizeof(Pixel))==0,"toggle off returns original rendering");
    for(int i=0;i<M;i++)if(i%W>=100)col[i]=Pixel{2,0,0,1};
    k.eye[3]=5;
    r=run(80,48);check(r.r==.1f && r.g==.1f,"short numeric range");
    for(int i=0;i<M;i++){z[i].z*=.005f;glass[i].z=z[i].z;}
    k.eye[3]=1200;
    r=run(80,48);check(r.r==.1f,"2 km window beyond 1200 m");
    k.eye[3]=18000;
    r=run(80,48);check(r.r>.4f,"2 km window inside 18000 m");
    k.eye[3]=0;
    r=run(80,48);check(r.r>.4f,"2 km window without range cutoff");
    k.glazing[2]=1;
    r=run(80,48);check(r.r>.4f,"photo at two kilometres");
    for(int i=0;i<M;i++){z[i]={.005f,0};glass[i]=z[i];norm[i]=pack(0,0,-1);col[i]={0,2,0,1};}
    k.vp[0]=k.vp[11]=-1;k.inv[0]=k.inv[14]=-1;
    p.command=1;run(80,48);check(stored()==1,"opposite capture");
    for(int i=0;i<M;i++){z[i]={.01f,64};glass[i]=z[i];col[i]={.1f,.1f,.1f,.67f};}
    k.vp[0]=k.vp[11]=1;k.inv[0]=k.inv[14]=1;
    p.command=0;
    r=run(80,55);check(r.g>.5f && r.r<.1f,"offscreen saved geometry hit");
    k.glazing[2]=0;
    r=run(80,55);check(r.g>.5f && r.r<.1f,"saved view retained after photo mode");
    k.control[0]=2;
    r=run(80,55);check(r.g>.95f,"source debug");
    p.command=-1;run(80,55);check(!stored(),"clear view");
    k.control[0]=0;
    for(int i=0;i<M;i++){z[i]={.005f,0};glass[i]=z[i];col[i]={0,4,0,1};}
    k.vp[0]=k.vp[11]=-1;k.inv[0]=k.inv[14]=-1;
    exposure[0]=2;c->UpdateSubresource(ex.Get(),0,nullptr,exposure,8,0);
    p.command=15;run(80,55);check(viewsReady()==1 && !stored(),"hidden rear camera writes one face without manual photo");
    exposure[0]=1;c->UpdateSubresource(ex.Get(),0,nullptr,exposure,8,0);
    for(int i=0;i<M;i++){z[i]={.01f,64};glass[i]=z[i];col[i]={.1f,.1f,.1f,.67f};}
    k.vp[0]=k.vp[11]=1;k.inv[0]=k.inv[14]=1;
    p.command=0;k.glazing[3]=1;k.surface[1]=.67f;
    r=run(80,55);check(fabs(r.g-.72f)<.015f && r.r<.1f && r.a==.67f,"offscreen hit, exposure normalized and geometry undimmed");
    k.glazing[2]=3;
    r=run(80,55);check(r.g>.5f && rays()==4,"automatic hit with screenshot accumulation");
    k.glazing[2]=0;k.glazing[3]=0;
    r=run(80,55);check(r.g<.11f && !rays(),"disable automatic reflections and history");
    k.glazing[3]=1;k.eye[0]=150;
    r=run(80,55);check(r.g<.11f,"ignore stale captures after camera jump");
    k.eye[0]=0;k.eye[3]=15;
    r=run(80,55);check(r.g<.11f,"automatic reflections respect numeric range");
    k.eye[3]=0;
    for(int i=0;i<5;i++){p.command=10+i;run(80,55);}
    check(viewsReady()==6,"six independent slices");
    p.command=0;r=run(80,55);check(r.g>.5f,"other captures preserve rear view");
    k.glazing[2]=2;run(80,55);run(80,55);
    check(rays()==8 && viewsReady()==6,"sun change starts with live views and history");
    render(6,nullptr);check(!rays() && !viewsReady(),"sun change invalidates history and all faces");
    r=run(80,55);check(r.g<.11f && rays()==4,"previous sunlight is absent from the next reflection");
    k.glazing[2]=0;p.command=10;run(80,55);p.command=0;
    check(viewsReady()==1,"surround resumes after sunlight changes");
    render(3,nullptr);r=run(80,55);check(!viewsReady() && r.g<.11f,"release surround resources");
    k.glazing[3]=0;k.surface[1]=0;
    // A red building at z=20 above a level river. Camera is 2.604m above
    // the water. A reflected ray from pixel (80,60) hits the opposite bank.
    check(waterState!=nullptr,"dedicated water shader export");
    for(int i=0;i<M;i++){
        int y=i/W;
        bool river=y>=56;
        float zEye=river?125.f/(y-47.5f):20.f;
        z[i]={.1f/zEye,river?24u:0u};
        glass[i]={.1f/(zEye+50),0};
        norm[i]=pack(0,1,0);
        col[i]=river?Pixel{.08f,.12f,.18f,.61f}:Pixel{1.8f,.05f,.04f,1};
        stripes[i]={.60f,.53f,.36f,1};
    }
    c->UpdateSubresource(behind.Get(),0,nullptr,stripes.data(),W*sizeof(Pixel),0);
    p.tex[6]=behind.Get();p.command=20;k.optics[3]=72;k.control[0]=0;
    int sample=60*W+80;
    r=run(80,60);check(waterState()==1 && r.r>.37f && r.b<.18f && r.a==.61f,"river reflects the opposite facade with native alpha");
    k.glazing[2]=1;k.optics[3]=500;
    r=run(80,60);check(r.r>.37f && rays()==0,"water screenshot quality leaves glass history alone");
    p.command=0;k.glazing[2]=3;
    run(80,60);check(rays()==4,"start a glass accumulation before water");
    p.command=20;k.glazing[2]=1;
    run(80,60);check(rays()==4,"water does not reset or advance an existing accumulation");
    render(4,nullptr);
    for(auto flag:{0u,8u,16u,64u,128u,192u}){
        z[sample].stencil=flag;
        r=run(80,60);check(!memcmp(&r,&col[sample],sizeof(Pixel)),"no water on opaque, glass, partial stencil or RoadClip");
    }
    z[sample].stencil=24;
    auto bed=glass[sample];
    glass[sample]=z[sample];r=run(80,60);
    check(!memcmp(&r,&col[sample],sizeof(Pixel)),"reject unchanged opaque depth");
    glass[sample]=bed;
    for(int i=0;i<56*W;i++){z[i]={0,0};col[i]={0,0,2,1};}
    auto deep=run(80,60);
    check(deep.b>.3f && deep.r<.08f,"sky visible in deep water");
    k.polarizer[3]=1;k.polarizer[0]=1;
    auto waterPass=run(80,60);
    k.polarizer[0]=0;k.polarizer[1]=1;
    auto waterCut=run(80,60);
    check(fabs(waterPass.b-deep.b)<.001f && waterCut.b<deep.b-.03f && waterCut.a==deep.a,"CPL rotates on water, preserves alpha");
    k.polarizer[1]=k.polarizer[3]=0;
    auto overhead=run(80,92);
    check(overhead.b<deep.b && overhead.r<.08f,"sky fades toward overhead view");
    for(int i=56*W;i<M;i++)glass[i].z=.1f/(.1f/z[i].z+.5f);
    auto shallow=run(80,92);
    check(shallow.r>overhead.r+.12f && shallow.g>overhead.g && shallow.a==overhead.a,"bottom visible through shallow water");
    col[sample]={4,4,4,.61f};
    r=run(80,60);check(r.r>3.99f && r.g>3.99f,"preserve native sun and foam highlights");
    p.tex[6]=nullptr;
    r=run(80,60);check(waterState()<0 && r.r==4,"missing scene copy skips water safely");
    p.tex[6]=behind.Get();p.command=0;k.glazing[2]=0;
    // Restore the alternating high contrast background for the format tests.
    for(int i=0;i<M;i++)stripes[i]=(i&1)?Pixel{0,0,0,1}:Pixel{1,1,1,1};
    c->UpdateSubresource(behind.Get(),0,nullptr,stripes.data(),W*sizeof(Pixel),0);
    for(auto fmt:{DXGI_FORMAT_R11G11B10_FLOAT,DXGI_FORMAT_R16G16B16A16_FLOAT}){
        auto hdr=make(fmt,D3D11_BIND_RENDER_TARGET);
        auto d24=make(DXGI_FORMAT_R24G8_TYPELESS,D3D11_BIND_DEPTH_STENCIL);
        D3D11_DEPTH_STENCIL_VIEW_DESC ds{};
        ds.Format=DXGI_FORMAT_D24_UNORM_S8_UINT;ds.ViewDimension=D3D11_DSV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11DepthStencilView> dsv;
        if(FAILED(d->CreateDepthStencilView(d24.Get(),&ds,&dsv)))exit(8);
        c->ClearDepthStencilView(dsv.Get(),D3D11_CLEAR_DEPTH|D3D11_CLEAR_STENCIL,.01f,192);
        ComPtr<ID3D11RenderTargetView> rt;
        d->CreateRenderTargetView(hdr.Get(),nullptr,&rt);
        float zero[4]={};c->ClearRenderTargetView(rt.Get(),zero);
        for(auto& a:glass)a={.02f,192};
        uploadZ(aux.Get(),glass);
        p.tex[0]=hdr.Get();p.tex[1]=d24.Get();p.tex[5]=aux.Get();
        p.command=0;k.control[0]=0;k.control[1]=2;
        render(1,submit(&p));
        auto rd=desc(hdr.Get());rd.BindFlags=0;rd.Usage=D3D11_USAGE_STAGING;rd.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
        ComPtr<Tex> out;d->CreateTexture2D(&rd,nullptr,&out);
        c->CopyResource(out.Get(),hdr.Get());
        D3D11_MAPPED_SUBRESOURCE map{};
        if(FAILED(c->Map(out.Get(),0,D3D11_MAP_READ,0,&map)))exit(9);
        auto row=(unsigned*)map.pData;
        bool ok=fmt==DXGI_FORMAT_R11G11B10_FLOAT ? ((row[80]&2047)==960 && row[81]==0) :
                 (row[160]==0x3c003c00 && row[162]==0);
        c->Unmap(out.Get(),0);
        check(ok && state()==1,fmt==DXGI_FORMAT_R11G11B10_FLOAT?"D24S8 + R11G11B10 Gls":"D24S8 + half float Gls");
    }
    p.tex[0]=color.Get();p.tex[1]=depth.Get();p.tex[5]=aux.Get();
    // Input red encodes the lateral coordinate of a vertical wall.
    // Test both tilt directions, both signs of the HDRP render-texture Y
    // projection and a rotated camera. Parallel lines must stay parallel.
    auto lensState=(decltype(&LensStatus))GetProcAddress(dll,"LensStatus");
    check(lensState!=nullptr,"architecture pass export");
    p.command=30;k.optics[0]=1.25f;
    for(float sign:{-1.f,1.f})for(float tilt:{-.5f,.5f}){
        float cs=std::sqrt(1-tilt*tilt),yaw=.7f,dx=std::sin(yaw),dz=std::cos(yaw);
        k.eye[0]=cs*dx;k.eye[1]=tilt;k.eye[2]=cs*dz;k.optics[1]=sign*1.6f;
        for(int a=0;a<3;a++){
            k.vp[a*4]=k.optics[0]*(a==0?dz:a==2?-dx:0);
            k.vp[a*4+1]=k.optics[1]*(a==0?-tilt*dx:a==1?cs:-tilt*dz);
            k.vp[a*4+3]=k.eye[a];
        }
        for(int i=0;i<M;i++){
            float x=2*(i%W+.5f)/W-1,y=1-2*(i/W+.5f)/H;
            col[i]={.5f+.25f*x/(1-y*tilt/(cs*k.optics[1])),.33f,.2f,.72f};
        }
        auto top=run(121,6),bottom=run(121,89);
        check(lensState()==1 && fabs(top.r-bottom.r)<.0002f && top.r>.55f,
              "upright lines at opposite ends of the frame");
        auto corner=run(0,0);
        check(fabs(corner.g-.33f)<.0001f && fabs(corner.a-.72f)<.0001f,"perspective crop avoids black borders");
    }
    k.eye[0]=k.eye[2]=0;k.eye[1]=1;
    auto overheadLens=run(80,45);
    check(lensState()==2 && !memcmp(&overheadLens,&col[45*W+80],sizeof(Pixel)),"skip singular top-down correction");
    render(7,nullptr);check(state()==0 && lensState()==2,"effects off preserves independent lens");
    render(5,nullptr);check(lensState()==0,"perspective resources released");
    render(2,nullptr);check(state()==0,"cleanup and D3D state restore");
    return 0;
}
