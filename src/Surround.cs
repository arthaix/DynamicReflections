using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object=UnityEngine.Object;

namespace ArthaixGlass {
// One private, untagged HDRP camera. No nested Camera.Render or changes to
// CameraUpdateSystem. The pass reads the HDR and depth targets before post FX.
internal sealed class SurroundCamera {
    static readonly Vector3[] axes={Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
    static readonly int[] order={5,0,4,1,2,3};
    GameObject root;
    RenderTexture target;
    Camera camera,main;
    SurroundPass pass;
    float next;
    Vector3 anchor;
    int index,warmup,misses;
    bool fault;
    public bool Running=>camera && !fault;
    public bool Failed=>fault;
    static void Set(HDAdditionalCameraData data,FrameSettingsField field,bool on){
        data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field]=true;
        data.renderingPathCustomFrameSettings.SetEnabled(field,on);
    }
    void Create(Transform parent,Camera source,int resolution){
        root=new GameObject("Arthaix surround HDR"){hideFlags=HideFlags.HideAndDontSave};
        root.SetActive(false);root.transform.SetParent(parent,false);
        camera=root.AddComponent<Camera>();camera.enabled=false;
        target=new RenderTexture(resolution,resolution,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear){
            name="Arthaix offscreen view",hideFlags=HideFlags.HideAndDontSave};
        if(!target.Create())throw new InvalidOperationException("Offscreen target unavailable");
        camera.targetTexture=target;
        camera.allowHDR=true;camera.allowMSAA=false;camera.allowDynamicResolution=false;
        camera.useOcclusionCulling=false;camera.fieldOfView=100;camera.aspect=1;
        camera.clearFlags=CameraClearFlags.Skybox;
        var data=root.GetComponent<HDAdditionalCameraData>() ?? root.AddComponent<HDAdditionalCameraData>();
        var original=source.GetComponent<HDAdditionalCameraData>();
        if(original){
            data.volumeLayerMask=original.volumeLayerMask;
            data.volumeAnchorOverride=original.volumeAnchorOverride;
            data.clearColorMode=original.clearColorMode;
        }
        data.xrRendering=false;data.allowDynamicResolution=false;data.hasPersistentHistory=true;
        data.antialiasing=HDAdditionalCameraData.AntialiasingMode.None;
        data.customRenderingSettings=true;
        Set(data,FrameSettingsField.CustomPass,true);
        Set(data,FrameSettingsField.Postprocess,false);
        // Rotating the capture must not request new shadow cascades for each face.
        // Override only this camera, never the main view or the shared HDRP asset.
        Set(data,FrameSettingsField.ShadowMaps,false);
        Set(data,FrameSettingsField.ContactShadows,false);
        Set(data,FrameSettingsField.ScreenSpaceShadows,false);
        Set(data,FrameSettingsField.Shadowmask,false);
        Set(data,FrameSettingsField.SSR,false);
        Set(data,FrameSettingsField.SSGI,false);
        Set(data,FrameSettingsField.SSAO,false);
        Set(data,FrameSettingsField.MotionVectors,false);
        var volume=root.AddComponent<CustomPassVolume>();
        volume.isGlobal=true;volume.targetCamera=camera;
        volume.injectionPoint=CustomPassInjectionPoint.BeforePostProcess;
        pass=new SurroundPass{source=camera,name="Arthaix surround capture",
            targetColorBuffer=CustomPass.TargetBuffer.None,targetDepthBuffer=CustomPass.TargetBuffer.None};
        volume.customPasses.Add(pass);
        root.SetActive(true);
        main=source;anchor=source.transform.position;
        warmup=6;index=misses=0;next=0;
    }
    public void RefreshLighting(){
        if(Running){warmup=6;next=0;}
    }
    public void Stop(){
        if(camera){camera.enabled=false;camera.targetTexture=null;}
        if(root){root.SetActive(false);Object.Destroy(root);Native.Reset(3);}
        if(target){target.Release();Object.Destroy(target);}
        main=camera=null;target=null;root=null;pass=null;fault=false;
    }
    public void Step(Transform parent,Camera source,bool shot){
        if(!source || !source.isActiveAndEnabled || source.orthographic){Stop();return;}
        if(fault)return;
        try{
            int res=shot?1280:768;
            if(main!=source || !camera || !target || target.width!=res){
                Stop();Create(parent,source,res);
            }
            if(camera.enabled){
                camera.enabled=false;
                misses=pass.submitted?0:misses+1;
                if(misses>=4 || Native.views()<0)throw new InvalidOperationException("Missing HDRP capture or unsupported buffer");
            }
            var pos=source.transform.position;
            if((pos-anchor).sqrMagnitude>64*64){
                Native.Reset(3);warmup=6;anchor=pos;
            }
            if(warmup==0 && Time.unscaledTime<next)return;
            // HDRP reads terrain settings from the first camera in the list.
            camera.depth=source.depth+1;
            camera.cullingMask=source.cullingMask;
            camera.nearClipPlane=Mathf.Clamp(source.nearClipPlane,.1f,1);
            camera.farClipPlane=source.farClipPlane;
            int face=order[index];index=(index+1)%6;
            camera.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(axes[face],
                face==2 || face==3?Vector3.forward:Vector3.up));
            pass.face=face;pass.submitted=false;
            camera.enabled=true;
            if(warmup>0)warmup--;
            if(index==0)anchor=pos;
            next=Time.unscaledTime+(shot?.08f:.16f);
        }catch(Exception e){
            Stop();fault=true;
            Mod.Log.Warn("Automatic views paused: "+e.Message);
        }
    }
}
[Serializable]
internal sealed class SurroundPass : CustomPass {
    [NonSerialized]public Camera source;
    [NonSerialized]public int face;
    [NonSerialized]public bool submitted;
    readonly FrameBuilder builder=new FrameBuilder();
    bool warned;
    protected override void Execute(CustomPassContext ctx){
        var c=ctx.hdCamera;
        if(!source || source!=c.camera || submitted)return;
        try{
            if(!builder.TryBuild(ctx,out var p,true) || p.exposure==IntPtr.Zero)return;
            p.command=10+face;
            submitted=FrameBuilder.Submit(ctx.cmd,ref p);
        }catch(Exception e){
            if(!warned)Mod.Log.Warn("Offscreen pass: "+e);
            warned=true;
        }
    }
}
}
