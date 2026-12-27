#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <atomic>
#include <algorithm>
#include <cmath>
#include <new>
#include <initializer_list>
#include <iterator>
#include <cstring>
#include "ps.h"
#include "capture.h"
#include "water.h"
#include "lens.h"
#include "vs.h"
using Microsoft::WRL::ComPtr;
using Tex=ID3D11Texture2D;
using SRV=ID3D11ShaderResourceView;
using Desc=D3D11_TEXTURE2D_DESC;
using Device=ID3D11Device;
using Ctx=ID3D11DeviceContext;
struct Constants {
    float vp[16],inv[16],eye[4],size[4],optics[4],control[4];
    float oldVP[16],shift[4],oldSize[4],z[4],surface[4],glazing[4];
    float polarizer[4],coat[4],coatExtra[4];
};
struct Packet {
    Constants k;
    Tex *tex[8]; // color, depth/stencil, normals, sky, exposure, auxiliary depth, background, opaque IDs
    int command;
};
struct FaceData {float vp[16],delta[4],dims[4];};
struct GPUFrame {Constants k;FaceData faces[6];float progress[4];};
static_assert(sizeof(GPUFrame)==976,"shader constants");
static_assert(sizeof(Constants)==384 && offsetof(Packet,command)==448 && sizeof(Packet)==456,"ABI");
static std::atomic<int> status{0},waterStatus{0},lensStatus{0};
static std::atomic<int> pending{0};
static std::atomic<bool> hasPhoto{false};
static std::atomic<int> ready{0},rayCount{0};
#define API extern "C" __declspec(dllexport)
API int LensStatus() { return lensStatus.load(); }
API int WaterStatus() { return waterStatus.load(); }
API int GlassStatus() { return status.load(); }
API int GlassPhoto() { return hasPhoto.load()?1:0; }
API int GlassViews() {return ready.load();}
API int GlassRays() {return rayCount.load();}
API int GlassSize() { return sizeof(Packet); }
API Packet* GlassQueue(const Packet* src) {
    // Up to four events per frame: water, glass, one surround face and lens.
    if(!src || pending.load()>=12) return nullptr;
    auto p=new(std::nothrow) Packet(*src);
    if(p){
        for(auto& t:p->tex) if(t){
            Tex* actual=nullptr;
            t->QueryInterface(__uuidof(ID3D11Texture2D),reinterpret_cast<void**>(&actual));
            t=actual;
        }
        ++pending;
    }
    return p;
}
API void GlassCancel(Packet* p) {
    if(!p) return;
    for(auto t:p->tex) if(t) t->Release();
    delete p; --pending;
}
static Desc desc(Tex* t){Desc d{}; if(t)t->GetDesc(&d); return d;}
static DXGI_FORMAT typed(DXGI_FORMAT f) {
    switch(f){
    case DXGI_FORMAT_R16G16B16A16_TYPELESS: return DXGI_FORMAT_R16G16B16A16_FLOAT;
    case DXGI_FORMAT_R8G8B8A8_TYPELESS: return DXGI_FORMAT_R8G8B8A8_UNORM;
    case DXGI_FORMAT_R32G32_TYPELESS: return DXGI_FORMAT_R32G32_FLOAT;
    case DXGI_FORMAT_R16G16_TYPELESS: return DXGI_FORMAT_R16G16_FLOAT;
    case DXGI_FORMAT_R32_TYPELESS: return DXGI_FORMAT_R32_FLOAT;
    case DXGI_FORMAT_R32G8X24_TYPELESS: return DXGI_FORMAT_R32_FLOAT_X8X24_TYPELESS;
    case DXGI_FORMAT_R24G8_TYPELESS: return DXGI_FORMAT_R24_UNORM_X8_TYPELESS;
    default: return f;
    }
}
static ComPtr<SRV> view(Device* dev,Tex* t,bool stencil=false,bool cube=false) {
    ComPtr<SRV> v; if(!t) return v;
    Desc d=desc(t);
    if(d.SampleDesc.Count!=1 || (!cube && d.ArraySize!=1)) return v;
    D3D11_SHADER_RESOURCE_VIEW_DESC s{};
    s.Format=typed(d.Format);
    if(stencil){
        if(d.Format==DXGI_FORMAT_R32G8X24_TYPELESS) s.Format=DXGI_FORMAT_X32_TYPELESS_G8X24_UINT;
        else if(d.Format==DXGI_FORMAT_R24G8_TYPELESS) s.Format=DXGI_FORMAT_X24_TYPELESS_G8_UINT;
        else return v;
    }
    if(cube){
        if(!(d.MiscFlags&D3D11_RESOURCE_MISC_TEXTURECUBE) || d.ArraySize<6) return v;
        s.ViewDimension=D3D11_SRV_DIMENSION_TEXTURECUBE; s.TextureCube.MipLevels=d.MipLevels;
    } else {s.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D; s.Texture2D.MipLevels=1;}
    dev->CreateShaderResourceView(t,&s,&v); return v;
}
struct Copy {
    ComPtr<Tex> tex;
    ComPtr<SRV> srv;
    bool ensure(Device* dev,Tex* t){
        Desc d=desc(t),o=desc(tex.Get());
        if(!t || d.SampleDesc.Count!=1 || d.ArraySize!=1) return false;
        if(srv && d.Format==o.Format && d.Width==o.Width && d.Height==o.Height && d.MipLevels==o.MipLevels) return true;
        tex.Reset();srv.Reset();
        d.Usage=D3D11_USAGE_DEFAULT;d.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        d.CPUAccessFlags=0; d.MiscFlags=0;
        if(FAILED(dev->CreateTexture2D(&d,nullptr,&tex))) return false;
        srv=view(dev,tex.Get());return srv!=nullptr;
    }
};
struct Photo {
    Copy color,depth,exposure;
    Constants k{};
};
struct Surround {
    ComPtr<Tex> array;
    ComPtr<SRV> srv;
    ComPtr<ID3D11RenderTargetView> slices[6];
    Constants cameras[6]{};
    bool ensure(Device* d,UINT w,UINT h){
        Desc a=desc(array.Get());
        if(slices[5] && a.Width==w && a.Height==h)return true;
        *this=Surround{};ready=0;
        if(!w || !h || w>1536 || h>1536)return false;
        a.Width=w;a.Height=h;a.MipLevels=1;a.ArraySize=6;a.SampleDesc.Count=1;
        a.Format=DXGI_FORMAT_R32G32B32A32_FLOAT;
        a.BindFlags=D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE;
        if(FAILED(d->CreateTexture2D(&a,nullptr,&array)) ||
           FAILED(d->CreateShaderResourceView(array.Get(),nullptr,&srv)))return false;
        D3D11_RENDER_TARGET_VIEW_DESC v{};v.Format=a.Format;v.ViewDimension=D3D11_RTV_DIMENSION_TEXTURE2DARRAY;
        v.Texture2DArray.ArraySize=1;
        for(UINT i=0;i<6;i++){
            v.Texture2DArray.FirstArraySlice=i;
            if(FAILED(d->CreateRenderTargetView(array.Get(),&v,&slices[i])))return false;
        }
        return true;
    }
};
struct History {
    ComPtr<ID3D11Buffer> buffer;
    ComPtr<ID3D11UnorderedAccessView> uav;
    UINT width=0,height=0;
    unsigned long long frames=0;
    int lastViews=0;
    bool ensure(Device* d,UINT w,UINT h){
        if(uav && width==w && height==h)return true;
        *this=History{};
        if(!w || !h || 1ull*w*h>33554432)return false;
        D3D11_BUFFER_DESC b{};b.ByteWidth=w*h*16;b.StructureByteStride=16;
        b.BindFlags=D3D11_BIND_UNORDERED_ACCESS;b.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;
        D3D11_UNORDERED_ACCESS_VIEW_DESC v{};v.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;
        v.Buffer.NumElements=w*h;
        if(FAILED(d->CreateBuffer(&b,nullptr,&buffer)) ||
           FAILED(d->CreateUnorderedAccessView(buffer.Get(),&v,&uav)))return false;
        width=w;height=h;
        return true;
    }
};
struct Renderer {
    ComPtr<Device> dev;
    ComPtr<Ctx> dc;
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> ps,capturePS,waterPS,lensPS;
    ComPtr<ID3D11Buffer> cb;
    ComPtr<ID3D11SamplerState> sampler;
    ComPtr<ID3D11RasterizerState> raster;
    Copy scene,post;
    Photo photo;
    Surround surround;
    History history;
    bool init(Device* d) {
        if(d==dev.Get() && raster) return true;
        *this=Renderer{}; hasPhoto=false;ready=0;rayCount=0;dev=d;
        if(FAILED(d->CreateDeferredContext(0,&dc))) return false;
        if(FAILED(d->CreateVertexShader(vertexCode,sizeof(vertexCode),nullptr,&vs)) ||
           FAILED(d->CreatePixelShader(lensCode,sizeof(lensCode),nullptr,&lensPS)) ||
           FAILED(d->CreatePixelShader(waterCode,sizeof(waterCode),nullptr,&waterPS)) ||
           FAILED(d->CreatePixelShader(captureCode,sizeof(captureCode),nullptr,&capturePS)) ||
           FAILED(d->CreatePixelShader(pixelCode,sizeof(pixelCode),nullptr,&ps))) return false;
        D3D11_BUFFER_DESC b{};b.ByteWidth=sizeof(GPUFrame);b.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        if(FAILED(d->CreateBuffer(&b,nullptr,&cb))) return false;
        D3D11_SAMPLER_DESC s{};s.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;s.MaxLOD=32;s.MaxAnisotropy=1;
        s.AddressU=s.AddressV=s.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        s.ComparisonFunc=D3D11_COMPARISON_NEVER;
        if(FAILED(d->CreateSamplerState(&s,&sampler))) return false;
        D3D11_RASTERIZER_DESC r{};r.FillMode=D3D11_FILL_SOLID;r.CullMode=D3D11_CULL_NONE;r.DepthClipEnable=TRUE;
        return SUCCEEDED(d->CreateRasterizerState(&r,&raster));
    }
    bool draw(GPUFrame& data,ID3D11RenderTargetView* target,ID3D11PixelShader* shader,
              SRV** views,UINT n,ID3D11UnorderedAccessView* uav=nullptr){
        dc->UpdateSubresource(cb.Get(),0,nullptr,&data,0,0);
        D3D11_VIEWPORT viewport{0,0,data.k.size[0],data.k.size[1],0,1};
        dc->RSSetViewports(1,&viewport);dc->RSSetState(raster.Get());
        if(uav)dc->OMSetRenderTargetsAndUnorderedAccessViews(1,&target,nullptr,1,1,&uav,nullptr);
        else dc->OMSetRenderTargets(1,&target,nullptr);
        dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        dc->VSSetShader(vs.Get(),nullptr,0);dc->PSSetShader(shader,nullptr,0);
        dc->PSSetConstantBuffers(0,1,cb.GetAddressOf());
        dc->PSSetSamplers(0,1,sampler.GetAddressOf());
        dc->PSSetShaderResources(0,n,views);
        dc->Draw(3,0);
        ComPtr<ID3D11CommandList> list;
        if(FAILED(dc->FinishCommandList(FALSE,&list))) return false;
        ComPtr<Ctx> main;dev->GetImmediateContext(&main);
        main->ExecuteCommandList(list.Get(),TRUE);
        return true;
    }
    bool capture(Packet& p,int face){
        if(!p.tex[0] || !p.tex[1] || !p.tex[4])return false;
        ComPtr<Device> d;p.tex[0]->GetDevice(&d);
        if(!d || !init(d.Get()))return false;
        GPUFrame data{};data.k=p.k;
        auto& k=data.k;
        for(auto t:{p.tex[0],p.tex[1]}){
            auto a=desc(t);
            if(a.Width<k.size[0] || a.Height<k.size[1])return false;
        }
        auto c=view(d.Get(),p.tex[0]),z=view(d.Get(),p.tex[1]),ex=view(d.Get(),p.tex[4]);
        if(!c || !z || !ex || !surround.ensure(d.Get(),UINT(k.size[0]),UINT(k.size[1])))return false;
        SRV* views[]={c.Get(),z.Get(),nullptr,nullptr,nullptr,ex.Get()};
        dc->ClearState();
        if(!draw(data,surround.slices[face].Get(),capturePS.Get(),views,6))return false;
        k.size[2]=1.f/k.size[0];k.size[3]=1.f/k.size[1];
        surround.cameras[face]=k;
        int n=0;for(auto& cam:surround.cameras)if(cam.size[0]>0)n++;
        ready=n;
        return true;
    }
    int straighten(Packet& p){
        auto& k=p.k;
        auto color=p.tex[0];
        if(!color || k.size[0]<1 || k.size[1]<1)return -1;
        float horizontal=std::sqrt(k.eye[0]*k.eye[0]+k.eye[2]*k.eye[2]);
        // A near-vertical view has no well-conditioned horizontal vanishing line.
        if(horizontal<.42f || std::abs(k.optics[0])<.001f || std::abs(k.optics[1])<.001f)return 2;
        float rx=k.eye[2]/horizontal,rz=-k.eye[0]/horizontal;
        GPUFrame frame{};frame.k.size[0]=k.size[0];frame.k.size[1]=k.size[1];
        auto h=frame.k.vp;
        // Reproject level-camera right and world up through the original
        // non-jittered VP. The centre ray stays fixed, like a shifted lens.
        for(int r:{0,1,3}){
            h[r]=(rx*k.vp[r]+rz*k.vp[8+r])/k.optics[0];
            h[4+r]=k.vp[4+r]/k.optics[1];
            if(!std::isfinite(h[r]) || !std::isfinite(h[4+r]))return -2;
        }
        h[15]=1;
        if(std::abs(h[0]-1)+std::abs(h[1])+std::abs(h[3])+std::abs(h[4])+
           std::abs(h[5]-1)+std::abs(h[7])<.00001f)return 1;
        // Largest centred output rectangle whose four corners are inside
        // the input frustum. For each corner require |scale*x| <= 1+scale*w.
        float crop=1;
        for(float u:{-1.f,1.f})for(float v:{-1.f,1.f}){
            float x=h[0]*u+h[4]*v,y=h[1]*u+h[5]*v,w=h[3]*u+h[7]*v;
            crop=std::max(crop,std::max(std::abs(x),std::abs(y))-w);
        }
        for(int i=0;i<8;i++)h[i]/=crop;
        ComPtr<Device> d;color->GetDevice(&d);
        if(!d || !init(d.Get()))return -3;
        Desc cd=desc(color);
        if(cd.Width<k.size[0] || cd.Height<k.size[1] || !post.ensure(d.Get(),color))return -4;
        D3D11_RENDER_TARGET_VIEW_DESC rt{};rt.Format=typed(cd.Format);
        rt.ViewDimension=D3D11_RTV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11RenderTargetView> target;
        if(FAILED(d->CreateRenderTargetView(color,&rt,&target)))return -5;
        dc->ClearState();dc->CopyResource(post.tex.Get(),color);
        SRV* views[]={post.srv.Get()};
        return draw(frame,target.Get(),lensPS.Get(),views,1)?1:-6;
    }
    void prepareHistory(GPUFrame& data,int valid,int command,bool exposed){
        const auto& k=data.k;
        if(k.glazing[2]>1.5f && exposed && history.ensure(dev.Get(),UINT(k.size[0]),UINT(k.size[1]))){
            if(k.glazing[2]>2.5f || command!=0 || valid!=history.lastViews)history.frames=0;
            if(!history.frames){
                UINT zero[4]={};
                dc->ClearUnorderedAccessViewUint(history.uav.Get(),zero);
            }
            history.lastViews=valid;
            data.progress[0]=1;
            data.progress[1]=float(history.frames & 0xFFFFFF);
            data.progress[2]=1.f/float(history.frames+1);
            data.progress[3]=history.frames?1.f:0.f;
        }else history=History{};
    }
    int render(Packet& p) {
        bool water=p.command==20;
        auto& k=p.k;
        Tex *color=p.tex[0],*depth=p.tex[1],*normal=p.tex[2],*sky=p.tex[3],*exp=p.tex[4];
        if(!color || !depth || !normal) return -1;
        ComPtr<Device> d; color->GetDevice(&d);
        if(!d || !init(d.Get())) return -2;
        Desc cd=desc(color),dd=desc(depth),nd=desc(normal);
        for(auto info:{cd,dd,nd})
            if(info.SampleDesc.Count!=1 || info.ArraySize!=1 || info.Width<k.size[0] || info.Height<k.size[1]) return -3;
        k.size[2]=1.f/cd.Width;k.size[3]=1.f/cd.Height;
        if(!scene.ensure(d.Get(),color)) return -4;
        D3D11_RENDER_TARGET_VIEW_DESC rt{};rt.Format=typed(cd.Format);rt.ViewDimension=D3D11_RTV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11RenderTargetView> target;
        if(FAILED(d->CreateRenderTargetView(color,&rt,&target))) return -5;
        auto z=view(d.Get(),depth),n=view(d.Get(),normal);
        if(!z || !n) return -6;
        auto gz=view(d.Get(),p.tex[5]),gs=view(d.Get(),water?depth:p.tex[5],true);
        auto gd=desc(p.tex[5]);
        k.surface[2]=gz&&gs && p.tex[5]!=depth && gd.Width>=k.size[0] && gd.Height>=k.size[1]?1.f:0.f;
        // A missing private mask must not fall back to the main stencil or to glass.
        auto ids=view(d.Get(),p.tex[7],true);
        auto idd=desc(p.tex[7]);
        if(water || !ids || p.tex[7]==depth || p.tex[7]==p.tex[5] ||
           idd.Width!=gd.Width || idd.Height!=gd.Height || idd.Format!=gd.Format)
            k.coatExtra[3]=0;
        auto behind=view(d.Get(),p.tex[6]);
        auto bd=desc(p.tex[6]);
        k.glazing[1]=behind && bd.Width>=k.size[0] && bd.Height>=k.size[1]?1.f:0.f;
        if(water && (!k.surface[2] || !k.glazing[1] || p.tex[6]==color))return -10;
        auto env=view(d.Get(),sky,false,true),ex=view(d.Get(),exp);
        k.control[2]=env&&ex?1.f:0.f;
        if(p.command<0){photo=Photo{};hasPhoto=false;}
        bool taking=(p.command==1);
        if(taking){
            hasPhoto=false;
            if(!ex || !photo.color.ensure(d.Get(),color) || !photo.depth.ensure(d.Get(),depth) ||
               !photo.exposure.ensure(d.Get(),exp)) {photo=Photo{};return -8;}
            photo.k=k;
        }
        k.control[3]=!water && hasPhoto && ex?1.f:0.f;
        if(k.control[3]){
            memcpy(k.oldVP,photo.k.vp,sizeof k.oldVP);
            memcpy(k.oldSize,photo.k.size,sizeof k.oldSize);
            for(int i=0;i<3;i++) k.shift[i]=k.eye[i]-photo.k.eye[i];
            k.shift[3]=photo.k.optics[2];
            k.z[2]=photo.k.z[0];k.z[3]=photo.k.z[1];
        }
        // Record on an isolated context. Unity's immediate-context state is restored on execution.
        dc->ClearState();
        dc->CopyResource(scene.tex.Get(),color);
        if(taking){
            dc->CopyResource(photo.color.tex.Get(),color);
            dc->CopyResource(photo.depth.tex.Get(),depth);
            dc->CopyResource(photo.exposure.tex.Get(),exp);
        }
        GPUFrame data{};data.k=k;
        int valid=0;
        if(k.glazing[3]>0 && ex && surround.srv){
            for(int i=0;i<6;i++){
                auto& s=surround.cameras[i];auto& f=data.faces[i];
                if(s.size[0]<=0)continue;
                float dist2=0;
                for(int a=0;a<3;a++){
                    f.delta[a]=k.eye[a]-s.eye[a];
                    dist2+=f.delta[a]*f.delta[a];
                }
                if(dist2>96*96)continue;
                memcpy(f.vp,s.vp,sizeof f.vp);memcpy(f.dims,s.size,sizeof f.dims);
                f.delta[3]=s.optics[2];valid++;
            }
        }
        if(!valid)data.k.glazing[3]=0;
        SRV* views[]={scene.srv.Get(),z.Get(),n.Get(),water?gs.Get():nullptr,env.Get(),ex.Get(),
            photo.color.srv.Get(),photo.depth.srv.Get(),photo.exposure.srv.Get(),gz.Get(),water?nullptr:gs.Get(),behind.Get(),surround.srv.Get(),ids.Get()};
        if(water)return draw(data,target.Get(),waterPS.Get(),views,UINT(std::size(views)))?1:-9;
        prepareHistory(data,valid,p.command,ex!=nullptr);
        if(!draw(data,target.Get(),ps.Get(),views,UINT(std::size(views)),history.uav.Get()))return -9;
        if(history.uav)history.frames++;
        rayCount=history.frames>536870911?2147483647:int(history.frames*4);
        if(taking) hasPhoto=true;
        return k.surface[2]==0?3:(k.control[2]?1:2);
    }
};
static Renderer renderer;
API void __stdcall GlassRender(int eventId,Packet* p) {
    if(eventId==2){renderer=Renderer{};status=0;waterStatus=0;lensStatus=0;hasPhoto=false;ready=0;rayCount=0;return;}
    if(eventId==3){renderer.surround=Surround{};ready=0;renderer.history.frames=0;return;}
    if(eventId==4){renderer.history=History{};rayCount=0;return;}
    if(eventId==6){
        // A sun drag can change the light every frame. Reuse the GPU allocations.
        for(auto& face:renderer.surround.cameras)face=Constants{};
        ready=0;renderer.history.frames=0;rayCount=0;return;
    }
    if(eventId==5){renderer.post=Copy{};lensStatus=0;return;}
    // Release scratch colour on effects-off. The user's captured view and
    // independent perspective pass survive until cleared or the city unloads.
    if(eventId==7){renderer.scene=Copy{};status=0;waterStatus=0;return;}
    if(!p)return;
    if(p->command>=10 && p->command<16){
        if(!renderer.capture(*p,p->command-10))ready=-1;
    }else if(p->command==20)waterStatus=renderer.render(*p);
    else if(p->command==30)lensStatus=renderer.straighten(*p);
    else status=renderer.render(*p);
    GlassCancel(p);
}
