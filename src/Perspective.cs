using System;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ArthaixGlass {
// Post-process only the main scene, after temporal reconstruction. Never
// change the camera transform, input, culling or auxiliary reflections.
[Serializable]
internal sealed class PerspectivePass : CustomPass {
    bool warned;
    protected override void Execute(CustomPassContext ctx){
        try{
            var c=ctx.hdCamera;
            var color=ctx.cameraColorBuffer?.rt;
            if(!color || c.camera.orthographic || color.antiAliasing!=1)return;
            var v=c.mainViewConstants;
            Vector3 f=c.camera.transform.forward;
            var p=new Packet{
                command=30,color=color.GetNativeTexturePtr(),vp=v.nonJitteredViewProjMatrix,
                eye=new Vector4(f.x,f.y,f.z,0),
                size=new Vector4(c.camera.pixelWidth,c.camera.pixelHeight,0,0),
                optics=new Vector4(v.projMatrix.m00,v.projMatrix.m11,0,0)
            };
            FrameBuilder.Submit(ctx.cmd,ref p);
        }catch(Exception e){
            if(!warned)Mod.Log.Warn("Perspective pass: "+e.Message);
            warned=true;
        }
    }
}
}
