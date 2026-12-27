using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace ArthaixGlass {
[Serializable]
internal sealed class WindowPass : CustomPass {
    [NonSerialized]public Driver owner;
    Matrix4x4 lastView,lastProjection;
    Vector4 lastOptics,lastGlass,lastFilter,lastCoat,lastExtra;
    int lastFrame=-1;
    bool lastWater;
    float ShotMode(Camera cam,ref Packet p){
        var o=owner.prefs;
        if(!o.screenshot || !o.progressive || !o.glass){lastFrame=-1;return o.screenshot?1:0;}
        var view=cam.worldToCameraMatrix;
        var proj=cam.nonJitteredProjectionMatrix;
        var optics=new Vector4(o.strength,o.bow,o.otherGlass,o.frontalSky);
        var glass=new Vector4(o.mask,o.glsReflection,o.clarity,o.surround?1:0);
        bool reset=lastWater!=o.water || lastFrame!=Time.frameCount-1 || !lastView.Equals(view) || !lastProjection.Equals(proj)
            || !lastOptics.Equals(optics) || !lastGlass.Equals(glass) || !lastFilter.Equals(p.polarizer)
            || !lastCoat.Equals(p.coat) || !lastExtra.Equals(p.coatExtra);
        lastFilter=p.polarizer;lastCoat=p.coat;lastExtra=p.coatExtra;
        lastWater=o.water;lastView=view;lastProjection=proj;lastFrame=Time.frameCount;lastOptics=optics;lastGlass=glass;
        return reset?3:2;
    }
    readonly FrameBuilder builder=new FrameBuilder();
    IntPtr glassPtr,opaquePtr;
    RenderTexture glassDepth,opaqueIds;
    static readonly ShaderTagId[] windows={new ShaderTagId("DepthOnly")};
    static readonly ShaderTagId[] depthPasses={new ShaderTagId("TransparentDepthPrepass"),new ShaderTagId("DepthOnly")};
    static void Release(ref RenderTexture rt,ref IntPtr ptr){
        ptr=IntPtr.Zero;
        if(rt){rt.Release();Object.Destroy(rt);rt=null;}
    }
    protected override void Cleanup(){Release(ref glassDepth,ref glassPtr);Release(ref opaqueIds,ref opaquePtr);}
    static bool Ensure(ref RenderTexture rt,ref IntPtr ptr,RenderTexture source,string label){
        if(rt && rt.IsCreated() && rt.width==source.width && rt.height==source.height
            && rt.depthStencilFormat==source.depthStencilFormat && rt.useDynamicScale==source.useDynamicScale){
            if(rt.useDynamicScale)ptr=rt.GetNativeDepthBufferPtr();
            return ptr!=IntPtr.Zero;
        }
        Release(ref rt,ref ptr);
        rt=new RenderTexture(source.descriptor){name=label};
        if(rt.Create()){
            ptr=rt.GetNativeDepthBufferPtr();
            if(ptr!=IntPtr.Zero)return true;
        }
        Release(ref rt,ref ptr);return false;
    }
    static void DrawDepth(CustomPassContext ctx,bool transparent){
        var descList=new RendererListDesc(transparent?depthPasses:windows,ctx.cameraCullingResults,ctx.hdCamera.camera){
            renderQueueRange=transparent?RenderQueueRange.transparent:RenderQueueRange.opaque,
            sortingCriteria=SortingCriteria.CommonOpaque,
            stateBlock=new RenderStateBlock(RenderStateMask.Depth){
                depthState=new DepthState(transparent,transparent?CompareFunction.LessEqual:CompareFunction.Equal)}
        };
        var list=ctx.renderContext.CreateRendererList(descList);
        ctx.cmd.DrawRendererList(list);
    }
    static void BeginIDs(CustomPassContext ctx,RenderTexture target){
        // Camera depth provides visibility. Erase RoadClip and all other camera IDs.
        ctx.cmd.CopyTexture(ctx.cameraDepthBuffer.rt,target);
        ctx.cmd.SetRenderTarget(target);
        ctx.cmd.SetViewport(new Rect(0,0,ctx.hdCamera.actualWidth,ctx.hdCamera.actualHeight));
        ctx.cmd.ClearRenderTarget(RTClearFlags.Stencil,Color.clear,1f,0);
    }
    void Auxiliary(CustomPassContext ctx,ref Packet p){
        var src=ctx.cameraDepthBuffer.rt;
        if(!src || src.antiAliasing!=1 || src.graphicsFormat!=GraphicsFormat.None)return;
        if(!Ensure(ref glassDepth,ref glassPtr,src,"Arthaix glass IDs"))return;
        // Never replay an opaque 128 into the transparent 128 (Glf/Glm/Wim) target.
        bool separate=owner.vehicleCount>0;
        if(separate){
            if(!Ensure(ref opaqueIds,ref opaquePtr,src,"Arthaix window and vehicle IDs"))return;
            p.opaqueIDs=opaquePtr;
            if(p.opaqueIDs==IntPtr.Zero)return;
        }else Release(ref opaqueIds,ref opaquePtr);
        try{
            if(separate){
                BeginIDs(ctx,opaqueIds);
                DrawDepth(ctx,false);
            }
            BeginIDs(ctx,glassDepth);
            if(!separate && owner.WindowCount>0 && owner.prefs.mask<2)DrawDepth(ctx,false);
            if(owner.transparentCount>0)DrawDepth(ctx,true);
            p.auxDepth=glassPtr;
        }finally{
            CoreUtils.SetRenderTarget(ctx.cmd,ctx.cameraColorBuffer,ctx.cameraDepthBuffer,ClearFlag.None);
        }
    }
    protected override void Execute(CustomPassContext ctx){
        if(!owner || owner.glassPaused || !owner.prefs.active || !owner.prefs.NeedsMaterials || ctx.hdCamera.camera.orthographic)return;
        try{
            if(!builder.TryBuild(ctx,out var p,settings:owner.prefs))return;
            var prefs=owner.prefs;
            p.eye.w=prefs.RenderRange;
            p.optics=new Vector4(prefs.strength,prefs.bow,p.optics.z,prefs.RenderSteps);
            p.control=new Vector4(prefs.RenderDebug,prefs.mask,0,0);
            p.command=owner.command;
            p.surface=new Vector4(prefs.otherGlass,1-prefs.frontalSky,0,prefs.clarity);
            Auxiliary(ctx,ref p);
            p.coat=new Vector4(prefs.coatThreshold,prefs.coatGain,prefs.coatSharpness,prefs.coatEdge);
            p.coatExtra=new Vector4(prefs.coatSoftness,prefs.coatSky,prefs.glass?0:1,
                                    prefs.vehicles && p.opaqueIDs!=IntPtr.Zero?1:0);
            p.glazing=new Vector4(prefs.glsReflection,0,ShotMode(ctx.hdCamera.camera,ref p),owner.surround.Running?1:0);
            p.behind=owner.surfacePass.Background();
            if(FrameBuilder.Submit(ctx.cmd,ref p))owner.command=0;
        }catch(Exception e){
            lastFrame=-1;
            owner.glassPaused=true;
            Mod.Log.Warn("Glass pass paused. Toggle effects to retry. "+e);
        }
    }
}
}
