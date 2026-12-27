using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace ArthaixGlass {
// Keep opaque colour and depth from the same camera and frame. No water
// component, material or simulation setting is ever modified by this pass.
internal sealed class FrameCopy {
    RenderTexture copy;
    IntPtr pointer;
    bool dynamicScale,depthCopy;
    int frame=-1;
    Camera camera;
    public void Release(){
        frame=-1;camera=null;pointer=IntPtr.Zero;
        if(copy){copy.Release();Object.Destroy(copy);copy=null;}
    }
    public IntPtr Get(Camera current){
        if(!copy || !copy.IsCreated() || camera!=current || frame!=Time.frameCount)return IntPtr.Zero;
        // Dynamic resolution may reallocate a native surface without
        // replacing its managed RenderTexture.
        return dynamicScale?(depthCopy?copy.GetNativeDepthBufferPtr():copy.GetNativeTexturePtr()):pointer;
    }
    public void Record(CustomPassContext ctx,bool depth){
        frame=-1;
        var src=depth?ctx.cameraDepthBuffer?.rt:ctx.cameraColorBuffer?.rt;
        if(!src || src.antiAliasing!=1 || (depth && src.graphicsFormat!=GraphicsFormat.None))return;
        if(!copy || !copy.IsCreated() || dynamicScale!=src.useDynamicScale || copy.width!=src.width || copy.height!=src.height ||
            copy.graphicsFormat!=src.graphicsFormat || (depth && copy.depthStencilFormat!=src.depthStencilFormat)){
            Release();
            var d=src.descriptor;
            if(!depth)d.depthStencilFormat=GraphicsFormat.None;
            d.enableRandomWrite=false;
            copy=new RenderTexture(d){name=depth?"Arthaix opaque depth":"Arthaix scene HDR"};
            if(!copy.Create()){Release();return;}
            dynamicScale=copy.useDynamicScale;depthCopy=depth;
            pointer=depth?copy.GetNativeDepthBufferPtr():copy.GetNativeTexturePtr();
            if(pointer==IntPtr.Zero){Release();return;}
        }
        if(depth)ctx.cmd.CopyTexture(src,copy);
        else ctx.cmd.CopyTexture(src,0,0,copy,0,0);
        camera=ctx.hdCamera.camera;frame=Time.frameCount;
    }
}
[Serializable]
internal sealed class OpaquePass : CustomPass {
    public readonly FrameCopy color=new FrameCopy(),depth=new FrameCopy();
    bool warned;
    protected override void Cleanup(){color.Release();depth.Release();}
    protected override void Execute(CustomPassContext ctx){
        try{depth.Record(ctx,true);color.Record(ctx,false);}
        catch(Exception e){
            Cleanup();
            if(!warned)Mod.Log.Warn("Opaque capture: "+e.Message);
            warned=true;
        }
    }
}
[Serializable]
internal sealed class SurfacePass : CustomPass {
    [NonSerialized]public Driver owner;
    readonly FrameBuilder builder=new FrameBuilder();
    readonly FrameCopy standalone=new FrameCopy();
    FrameCopy background;
    Camera source;
    bool warned;
    public IntPtr Background()=>background?.Get(source)??IntPtr.Zero;
    protected override void Cleanup(){standalone.Release();background=null;source=null;}
    protected override void Execute(CustomPassContext ctx){
        background=null;
        if(!owner || !owner.prefs.active)return;
        source=ctx.hdCamera.camera;
        var prefs=owner.prefs;
        var opaque=owner.opaquePass;
        try{
            if(prefs.water && builder.TryBuild(ctx,out var p,settings:prefs)){
                p.command=20;
                p.auxDepth=opaque.depth.Get(source);
                p.behind=opaque.color.Get(source);
                p.optics.w=prefs.screenshot?Options.MaxSteps:72;
                p.glazing.z=prefs.screenshot?1:0;
                p.glazing.w=owner.surround.Running?1:0;
                if(p.auxDepth!=IntPtr.Zero && p.behind!=IntPtr.Zero)
                    FrameBuilder.Submit(ctx.cmd,ref p);
            }
            // The plugin event consumes opaque colour first. Reuse its allocation
            // for the sharp view through Gls, now including the shaded water.
            if(owner.NeedBackground){
                var dst=prefs.water?opaque.color:standalone;
                if(prefs.water)standalone.Release();
                dst.Record(ctx,false);
                background=dst;
            }else standalone.Release();
        }catch(Exception e){
            if(!warned)Mod.Log.Warn("Surface pass: "+e.Message);
            warned=true;
        }
    }
}
}
