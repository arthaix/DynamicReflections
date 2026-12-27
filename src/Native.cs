using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ArthaixGlass {
[StructLayout(LayoutKind.Sequential, Pack=8)]
internal struct Packet {
    public Matrix4x4 vp,inverse;
    public Vector4 eye,size,optics,control;
    public Matrix4x4 previous;
    public Vector4 shift,oldSize,z,surface,glazing,polarizer,coat,coatExtra;
    public IntPtr color,depth,normal,sky,exposure,auxDepth,behind,opaqueIDs;
    public int command;
}
internal static class Native {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern IntPtr LoadLibraryW(string file);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr lib,string symbol);
    internal delegate IntPtr Queue(ref Packet frame);
    internal delegate void Cancel(IntPtr packet);
    internal delegate int Read();
    static IntPtr lib;
    public static IntPtr render;
    public static Queue queue;
    public static Cancel cancel;
    public static Read status,photo,views,rays,water,lens;
    static T Get<T>(string s) where T:Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(GetProcAddress(lib,s));
    public static void Load(string path){
        if(lib==IntPtr.Zero)lib=LoadLibraryW(Path.GetFullPath(path));
        if(lib==IntPtr.Zero)throw new IOException("Native library error "+Marshal.GetLastWin32Error());
        render=GetProcAddress(lib,"GlassRender");
        queue=Get<Queue>("GlassQueue");cancel=Get<Cancel>("GlassCancel");
        lens=Get<Read>("LensStatus");water=Get<Read>("WaterStatus");status=Get<Read>("GlassStatus");photo=Get<Read>("GlassPhoto");
        views=Get<Read>("GlassViews");rays=Get<Read>("GlassRays");
        if(render==IntPtr.Zero || Get<Read>("GlassSize")()!=Marshal.SizeOf<Packet>())
            throw new InvalidOperationException("Native interface mismatch");
    }
    // The module remains loaded so render-thread callbacks cannot outlive its code.
    public static void Reset(int eventId=2){
        using(var cmd=new CommandBuffer()){
            cmd.IssuePluginEventAndData(render,eventId,IntPtr.Zero);
            Graphics.ExecuteCommandBuffer(cmd);
        }
    }
}

// One camera-relative projection and exposure convention for every pass.
internal sealed class FrameBuilder {
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static readonly FieldInfo skyManager=typeof(HDRenderPipeline).GetField("m_SkyManager",flags);
    // Bind only methods with the expected HDRP signature. Missing optional
    // resources should not take the entire render pass down after an update.
    static readonly Type[] signature={typeof(HDCamera)};
    static readonly MethodInfo getSky=skyManager?.FieldType.GetMethod("GetSkyReflection",flags,null,signature,null);
    static readonly MethodInfo getExposure=typeof(HDRenderPipeline).GetMethod("GetExposureTexture",flags,null,signature,null);
    readonly object[] args=new object[1];
    bool noSky,noExposure;
    Texture Optional(HDRenderPipeline pipe,bool sky,ref bool unavailable){
        if(unavailable)return null;
        try{
            var method=sky?getSky:getExposure;
            var target=sky?skyManager?.GetValue(pipe):pipe;
            if(method==null || !(sky?typeof(Texture):typeof(RTHandle)).IsAssignableFrom(method.ReturnType))
                throw new MissingMethodException(sky?"GetSkyReflection":"GetExposureTexture");
            if(target==null)return null;
            var value=method.Invoke(target,args);
            return sky?value as Texture:(value as RTHandle)?.rt;
        }catch(Exception e){
            unavailable=true;
            Mod.Log.Warn((sky?"Sky":"Exposure")+" fallback: "+e.Message);
            return null;
        }
    }

    public bool TryBuild(CustomPassContext ctx,out Packet p,bool capture=false,Options settings=null){
        p=default;
        var c=ctx.hdCamera;
        var color=ctx.cameraColorBuffer?.rt;
        var depth=ctx.cameraDepthBuffer?.rt;
        var normal=ctx.cameraNormalBuffer?.rt;
        if(!color || !depth || (!capture && !normal) || c.actualWidth<1 || c.actualHeight<1)return false;
        var v=c.mainViewConstants;
        var view=v.viewMatrix;
        view.SetColumn(3,new Vector4(0,0,0,1));
        var vp=v.projMatrix*view;
        var proj=v.projMatrix;
        float dx=(1+Mathf.Abs(proj.m02))/Mathf.Max(.00001f,Mathf.Abs(proj.m00));
        float dy=(1+Mathf.Abs(proj.m12))/Mathf.Max(.00001f,Mathf.Abs(proj.m11));
        float radius=c.camera.farClipPlane*Mathf.Sqrt(1+dx*dx+dy*dy);
        var o=v.worldSpaceCameraPos;
        var pipe=RenderPipelineManager.currentPipeline as HDRenderPipeline;
        args[0]=c;
        Texture sky=null,exposure=null;
        if(pipe!=null){
            if(!capture)sky=Optional(pipe,true,ref noSky);
            exposure=Optional(pipe,false,ref noExposure);
        }
        args[0]=null;
        p=new Packet{
            vp=vp,inverse=vp.inverse,eye=new Vector4(o.x,o.y,o.z,0),
            size=new Vector4(c.actualWidth,c.actualHeight,0,0),
            optics=new Vector4(0,0,radius,0),
            z=new Vector4(v.projMatrix.m22,v.projMatrix.m23,0,0),
            color=color.GetNativeTexturePtr(),depth=depth.GetNativeDepthBufferPtr(),normal=capture?IntPtr.Zero:normal.GetNativeTexturePtr(),
            sky=sky?sky.GetNativeTexturePtr():IntPtr.Zero,
            exposure=exposure?exposure.GetNativeTexturePtr():IntPtr.Zero
        };
        if(settings!=null && settings.cpl && settings.cplStrength>0){
            float angle=(settings.cplAngle%180f)*Mathf.Deg2Rad;
            var t=c.camera.transform;
            var axis=t.right*Mathf.Cos(angle)+t.up*Mathf.Sin(angle);
            p.polarizer=new Vector4(axis.x,axis.y,axis.z,settings.cplStrength*.01f);
        }
        return true;
    }

    public static bool Submit(CommandBuffer cmd,ref Packet p){
        var ptr=Native.queue(ref p);
        if(ptr==IntPtr.Zero)return false;
        try{cmd.IssuePluginEventAndData(Native.render,1,ptr);return true;}
        catch{Native.cancel(ptr);throw;}
    }
}
}
