using System;
using System.Reflection;
using Game;
using Game.Rendering;
using Game.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArthaixGlass {
// Enforce the manual direction at the points where the game consumes it.
// This system is inert outside the city/world that owns the manual override.
[DisableAutoCreation]
public sealed partial class SunPrioritySystem : GameSystemBase {
    protected override void OnUpdate()=>SunControl.Enforce(World);
}

internal sealed class SunControl {
    static SunControl locked;
    PlanetarySystem owner;
    Vector3 position;
    Quaternion rotation;

    public static void Register(UpdateSystem updates){
        updates.UpdateBefore<SunPrioritySystem,PlanetarySystem>(SystemUpdatePhase.PreCulling);
        updates.UpdateBefore<SunPrioritySystem,LightingSystem>(SystemUpdatePhase.PreCulling);
        updates.UpdateAfter<SunPrioritySystem>(SystemUpdatePhase.PreCulling);
        updates.UpdateAfter<SunPrioritySystem>(SystemUpdatePhase.Rendering);
    }
    void BeforeCamera(ScriptableRenderContext context,Camera camera){
        Enforce(World.DefaultGameObjectInjectionWorld);
    }
    public static void Enforce(World world){
        var control=locked;
        if(control==null)return;
        try{
            if(world==null || !world.IsCreated)return;
            var system=control.owner;
            if(system==null || system.World!=world)return;
            control.WriteOverride(system);
            // A mod may rotate the light directly, bypassing PlanetarySystem.
            var light=system.SunLight.transform;
            if(light && (light.position!=control.position || Mathf.Abs(Quaternion.Dot(light.rotation,control.rotation))<.9999999f))
                light.SetPositionAndRotation(control.position,control.rotation);
        }catch(Exception e){control.Warn(e);}
    }
    void WriteOverride(PlanetarySystem system){
        if(!system.sunDirectionOverride.Equals(applied))system.sunDirectionOverride=applied;
        if(!system.overrideSunDirection)system.overrideSunDirection=true;
    }

    float3 previous,applied;
    bool previousOverride,warned;
    public SunAngles Current { get; private set; }=new SunAngles(180,45);

    // The daylight transition filter assumes time always moves forward. Invalidate its
    // previous phase once per edit so dragging backward through dusk doesn't stick.
    static readonly FieldInfo lastPhase=typeof(LightingSystem).GetField("m_LastState",
        BindingFlags.NonPublic|BindingFlags.Instance);
    void Refresh(PlanetarySystem system){
        try{
            var lighting=system.World.GetExistingSystemManaged<LightingSystem>();
            if(lighting!=null && lastPhase?.FieldType==typeof(LightingSystem.State))
                lastPhase.SetValue(lighting,LightingSystem.State.Invalid);
            else if(lighting!=null)Warn(new MissingFieldException("LightingSystem.m_LastState"));
            var sun=system.SunLight.additionalData;
            if(sun)sun.RequestShadowMapRendering();
        }catch(Exception e){Warn(e);}
    }
    void Warn(Exception e){
        if(!warned)Mod.Log.Failure("Sun direction",e);
        warned=true;
    }
    public bool Release(){
        if(locked==this){
            locked=null;
            try{RenderPipelineManager.beginCameraRendering-=BeforeCamera;}
            catch(Exception e){Warn(e);}
        }
        var system=owner;owner=null;
        if(system==null)return false;
        try{
            if(system.World==null || !system.World.IsCreated)return false;
        }catch(ObjectDisposedException){return false;}
        // A later tool may have taken control since the previous frame.
        if(system.overrideSunDirection && system.sunDirectionOverride.Equals(applied)){
            system.sunDirectionOverride=previous;
            system.overrideSunDirection=previousOverride;
            Refresh(system);
        }
        return true;
    }
    public bool Step(World world,Options options,bool panel){
        try{
            bool active=options.manualSun;
            if(!active && (!panel || options.sunSet))return Release();
            var system=world.GetExistingSystemManaged<PlanetarySystem>();
            if(owner!=null && owner!=system)Release();
            if(system==null)return false;
            if(!active){
                bool changed=Release();
                var light=system.SunLight.transform;
                if(light){
                    var v=light.position;
                    if(v.sqrMagnitude>.0001f)Current=SunAngles.From(v.x,v.y,v.z);
                }
                return changed;
            }
            var angles=new SunAngles(options.sunAzimuth,options.sunElevation);
            angles.Direction(out float x,out float y,out float z);
            var next=new float3(x,y,z);
            if(owner==system && next.Equals(applied)){
                WriteOverride(system);
                return false;
            }
            // Capture once. A competing write is not a new baseline or a sun edit.
            if(owner!=system){
                locked?.Release();
                previousOverride=system.overrideSunDirection;
                previous=system.sunDirectionOverride;
                owner=system;
                locked=this;
                RenderPipelineManager.beginCameraRendering+=BeforeCamera;
            }
            applied=next;
            var direction=math.normalize(next);
            position=direction;
            rotation=new quaternion(float4x4.LookAt(direction,float3.zero,new float3(0,1,0)));
            WriteOverride(system);
            Refresh(system);
            return true;
        }catch(Exception e){
            Warn(e);
            return false;
        }
    }
}
}
