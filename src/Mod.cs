using System;
using System.IO;
using System.Collections.Generic;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Rendering;
using Unity.Entities;
using UnityEngine;
using Colossal.Logging;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object=UnityEngine.Object;

[assembly: System.Reflection.AssemblyVersion(ArthaixGlass.ModInfo.Version+".0")]
[assembly: System.Reflection.AssemblyFileVersion(ArthaixGlass.ModInfo.Version+".0")]
[assembly: System.Reflection.AssemblyTitle(ArthaixGlass.ModInfo.Name)]
[assembly: System.Reflection.AssemblyProduct(ArthaixGlass.ModInfo.Name)]
[assembly: System.Reflection.AssemblyInformationalVersion(ArthaixGlass.ModInfo.Version)]

namespace ArthaixGlass {
public sealed class Mod : IMod {
    internal static readonly ILog Log=LogManager.GetLogger("DynamicReflections").SetShowsErrorsInUI(false);
    GameObject root;
    Shortcuts shortcuts;
    public void OnLoad(UpdateSystem updateSystem) {
        try {
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11 || IntPtr.Size!=8)
                throw new NotSupportedException("Windows x64 and D3D11 required");
            if(!GameManager.instance.modManager.TryGetExecutableAsset(this,out var asset))
                throw new IOException("Cannot resolve local mod path");
            Native.Load(Path.Combine(Path.GetDirectoryName(asset.path),"GlassD3D11.bin"));
            // The game creates IMod instances without running their constructors.
            shortcuts=new Shortcuts();
            shortcuts.Register(this);
            root=new GameObject(ModInfo.Name);
            Object.DontDestroyOnLoad(root);
            root.AddComponent<Driver>().shortcuts=shortcuts;
            SunControl.Register(updateSystem);
            Log.Info("Loaded "+ModInfo.Name+" "+ModInfo.Version);
        }catch(Exception e){
            Log.Warn("Startup failed: "+e);
            OnDispose();
        }
    }
    public void OnDispose(){
        var current=root;
        var bindings=shortcuts;
        root=null;
        shortcuts=null;
        try{
            if(!ReferenceEquals(current,null) && current){current.SetActive(false);Object.Destroy(current);}
        }catch(Exception e){Log.Warn("Driver cleanup failed: "+e);}
        try{bindings?.Dispose();}
        catch(Exception e){Log.Warn("Shortcut cleanup failed: "+e);}
    }
}
internal sealed partial class Driver : MonoBehaviour {
    internal Shortcuts shortcuts;
    public Options prefs=new Options();
    public int command;
    public readonly SurroundCamera surround=new SurroundCamera();
    readonly SunControl sun=new SunControl();
    bool accumulating;
    string settingsFile,lastSaved;
    float nextSave;
    bool saveBlocked,saveFailed;
    public int transparentCount,vehicleCount;
    bool scannedVehicles,scannedGlass;
    CustomPassVolume volume,opaqueVolume,surfaceVolume,lensVolume;
    public OpaquePass opaquePass;
    public SurfacePass surfacePass;
    public bool NeedBackground=>!glassPaused && prefs.glass && gls.Count>0 && TargetClarity>0;
    bool panel,wasPlaying,lensActive,effectsActive;
    internal bool glassPaused;
    bool MaterialsActive=>prefs.NeedsMaterials && !glassPaused;
    float nextScan;
    int lastStatus;
    Rect box;
    static readonly string[] keys={"_StencilRefDepth","_StencilWriteMaskDepth"};
    internal sealed class Original {
        const string trans="Color_b691fc2629c043449a5a20d568cfa7bb";
        static readonly string[] props={"_Thickness","_Smoothness","_Metallic","_NormalStrength"};
        static readonly float[] clear={.006f,.997f,0f,.03f};
        public readonly int[] stencil=new int[keys.Length];
        public readonly int bits;
        readonly float[] values,applied;
        readonly Vector4 tint;
        Vector4 appliedTint;
        float amount=-1;
        public Original(Material m,int code){
            bits=code;
            if(bits!=192)return;
            values=new float[props.Length];applied=new float[props.Length];
            for(int i=0;i<props.Length;i++)if(m.HasProperty(props[i]))
                applied[i]=values[i]=m.GetFloat(props[i]);
            if(m.HasProperty(trans))appliedTint=tint=m.GetVector(trans);
        }
        public void SetClarity(Material m,float factor){
            if(bits!=192 || amount==factor || !m)return;
            amount=factor;
            for(int i=0;i<props.Length;i++){
                if(!m.HasProperty(props[i]) || !Mathf.Approximately(m.GetFloat(props[i]),applied[i]))continue;
                applied[i]=Mathf.Lerp(values[i],clear[i],factor);
                m.SetFloat(props[i],applied[i]);
            }
            if(m.HasProperty(trans) && m.GetVector(trans)==appliedTint){
                appliedTint=Vector4.Lerp(tint,new Vector4(.995f,.999f,1,tint.w),factor);
                m.SetVector(trans,appliedTint);
            }
        }
        public int Value(int i){
            return stencil[i]|(i==1?192:bits);
        }
    }
    readonly Dictionary<Material,Original> originals=new Dictionary<Material,Original>();
    readonly List<Material> gls=new List<Material>();
    float appliedClarity=-1;
    float TargetClarity=>prefs.glass && (prefs.mask==0 || prefs.mask==2)?prefs.clarity:0;
    public int WindowCount=>originals.Count-transparentCount-vehicleCount;
    void SaveNow(){
        if(saveBlocked || string.IsNullOrEmpty(settingsFile))return;
        try{
            string encoded=prefs.Encode();
            if(lastSaved==encoded)return;
            Options.Save(settingsFile,encoded);
            lastSaved=encoded;saveFailed=false;
        }catch(Exception e){
            if(!saveFailed)Mod.Log.Warn("Settings write failed: "+e.Message);
            saveFailed=true;
        }
    }
    void OnApplicationQuit()=>SaveNow();
    void OnApplicationFocus(bool focused){if(!focused)SaveNow();}
    void Awake(){
        settingsFile=Path.Combine(Application.persistentDataPath,"ModsData","ArthaixGlass","settings.ini");
        try{
            prefs=Options.Load(settingsFile,out bool recovered);
            // Do not rotate backups just because the mod was loaded.
            if(recovered){
                Mod.Log.Warn("Recovered preferences from backup.");
                SaveNow();
            }else lastSaved=prefs.Encode();
        }
        catch(Exception e){saveBlocked=true;Mod.Log.Warn(e.Message);}
        ui=new SuitePanel(prefs);
        opaquePass=new OpaquePass();
        surfacePass=new SurfacePass{owner=this};
        opaqueVolume=CreateVolume("Opaque depth and colour",CustomPassInjectionPoint.AfterOpaqueAndSky,opaquePass);
        surfaceVolume=CreateVolume("Water and Gls background",CustomPassInjectionPoint.BeforeTransparent,surfacePass);
        lensVolume=CreateVolume("Architectural perspective",CustomPassInjectionPoint.AfterPostProcess,new PerspectivePass());
        volume=CreateVolume("Glass",CustomPassInjectionPoint.BeforePostProcess,new WindowPass{owner=this});
    }
    CustomPassVolume CreateVolume(string label,CustomPassInjectionPoint point,CustomPass pass){
        var child=new GameObject("Arthaix "+label);
        child.transform.SetParent(transform,false);
        var v=child.AddComponent<CustomPassVolume>();
        v.enabled=false;v.isGlobal=true;v.injectionPoint=point;
        pass.name=child.name;
        pass.targetColorBuffer=pass.targetDepthBuffer=CustomPass.TargetBuffer.None;
        v.customPasses.Add(pass);
        return v;
    }
    static void Target(CustomPassVolume v,Camera cam,bool active){
        if(!v)return;
        if(v.targetCamera!=cam)v.targetCamera=cam;
        v.enabled=active && cam!=null;
    }
    void Configure(Camera cam){
        bool perspective=cam && !cam.orthographic;
        bool active=prefs.active && perspective;
        if(!active || !prefs.NeedsMaterials)glassPaused=false;
        if(!active && effectsActive){
            Native.Reset(7);
            command=0;
        }
        effectsActive=active;
        Target(opaqueVolume,cam,active && prefs.water);
        Target(surfaceVolume,cam,active && (prefs.water || NeedBackground));
        Target(volume,cam,active && MaterialsActive);
        bool straighten=perspective && prefs.verticals;
        Target(lensVolume,cam,straighten);
        if(lensActive && !straighten)Native.Reset(5);
        lensActive=straighten;
        bool useHistory=active && !glassPaused && prefs.glass && prefs.screenshot && prefs.progressive;
        if(accumulating && !useHistory)Native.Reset(4);
        accumulating=useHistory;
        bool views=active && prefs.surround && (prefs.water || (MaterialsActive && originals.Count>0));
        surround.Step(transform,views?cam:null,prefs.screenshot);
    }
    // SG_DefaultShader is shared by roads, buildings and moving objects.
    // Accept an exact vehicle layer only, never mixed or unspecified layers.
    public static bool IsBody(string shader,int layer,int queue)=>
        layer==(int)DecalLayers.Vehicles && shader=="BH/SG_DefaultShader" && queue>=0 && queue<=2500;
    void Scan(ManagedBatchSystem batches) {
        if(batches==null || batches.materials==null)return;
        int previous=originals.Count;
        foreach(var pair in batches.materials){
            var m=pair.Value;
            if(!m || !m.shader || originals.ContainsKey(m))continue;
            var shader=m.shader.name;
            bool transparent=shader=="BH/GlsShader" || shader=="BH/GlfShader" ||
                             shader=="BH/GlmShader" || shader=="BH/WimShader";
            bool body=prefs.vehicles && IsBody(shader,pair.Key.decalLayerMask,m.renderQueue);
            if(!transparent && !body && !(prefs.glass && shader=="BH/SG_WinShader"))continue;
            // Opaque and transparent IDs use separate targets whenever bodies are tagged.
            int bit=shader=="BH/GlsShader"?192:(transparent || body)?128:64;
            var old=new Original(m,bit);
            if(bit==192){gls.Add(m);old.SetClarity(m,TargetClarity);}
            bool free=true;
            for(int i=0;i<keys.Length;i++){
                if(!m.HasProperty(keys[i])){free=false;break;}
                old.stencil[i]=m.GetInt(keys[i]);
                if((old.stencil[i]&192)!=0)free=false;
            }
            if(!free){if(bit==192){gls.Remove(m);old.SetClarity(m,0);}continue;}
            originals.Add(m,old);
            if(transparent)transparentCount++;
            if(body)vehicleCount++;
            for(int i=0;i<keys.Length;i++){
                if(old.Value(i)!=old.stencil[i])m.SetInt(keys[i],old.Value(i));
            }
        }
        if(previous!=originals.Count)Mod.Log.Info("Windows: "+WindowCount+", vehicle materials: "+vehicleCount+", transparent: "+transparentCount+", Gls: "+gls.Count);
    }
    void Restore(){
        foreach(var pair in originals) if(pair.Key && pair.Key.shader){
            pair.Value.SetClarity(pair.Key,0);
            for(int i=0;i<keys.Length;i++){
                if(pair.Value.Value(i)!=pair.Value.stencil[i] && pair.Key.GetInt(keys[i])==pair.Value.Value(i))
                    pair.Key.SetInt(keys[i],pair.Value.stencil[i]);
            }
        }
        vehicleCount=transparentCount=0;originals.Clear();gls.Clear();nextScan=0;
    }
    void OnDestroy(){
        sun.Release();Configure(null);SaveNow();
        ReleaseInput();
        skin.Dispose();
        Restore();
        Native.Reset();
    }
    void LateUpdate(){
        try{
            var gm=GameManager.instance;
            var world=World.DefaultGameObjectInjectionWorld;
            bool playing=gm && (gm.gameMode==GameMode.Game || gm.gameMode==GameMode.Editor) && !gm.isGameLoading && world!=null && world.IsCreated;
            if(Time.unscaledTime>=nextSave){
                nextSave=Time.unscaledTime+(saveFailed?5:.4f);
                if(saveFailed || (playing && panel))SaveNow();
            }
            if(!playing){
                sun.Release();
                ReleaseInput();
                if(wasPlaying){SaveNow();Configure(null);Restore();Native.Reset();command=0;lastStatus=0;}
                wasPlaying=false;return;
            }
            wasPlaying=true;
            if(Application.isFocused && !(panel && editingRange) &&
                Game.Input.InputManager.instance?.hasInputFieldFocus!=true){
                if(shortcuts.Pressed(Shortcut.Panel)){panel=!panel;if(!panel)SaveNow();}
                if(shortcuts.Pressed(Shortcut.Effects)){prefs.active=!prefs.active;SaveNow();}
                if(shortcuts.Pressed(Shortcut.Verticals)){prefs.verticals=!prefs.verticals;SaveNow();}
                if(shortcuts.Pressed(Shortcut.Capture))command=1;
                if(shortcuts.Pressed(Shortcut.DebugView) && !prefs.screenshot){prefs.debug=(prefs.debug+1)%3;SaveNow();}
                if(shortcuts.Pressed(Shortcut.Photo))ToggleScreenshot();
            }
            GuardInput();
            if(sun.Step(world,prefs,panel)){
                Native.Reset(6);
                surround.RefreshLighting();
            }
            var cam=world.GetExistingSystemManaged<CameraUpdateSystem>()?.activeCamera;
            if(!cam)cam=Camera.main;
            Configure(cam);
            if(!prefs.active || !MaterialsActive){if(originals.Count>0)Restore();return;}
            if(scannedVehicles!=prefs.vehicles || scannedGlass!=prefs.glass){
                Restore();scannedVehicles=prefs.vehicles;scannedGlass=prefs.glass;
            }
            if(appliedClarity!=TargetClarity){
                appliedClarity=TargetClarity;
                foreach(var m in gls)if(m)originals[m].SetClarity(m,appliedClarity);
            }
            if(Time.unscaledTime>=nextScan){
                nextScan=Time.unscaledTime+2;
                Scan(world.GetExistingSystemManaged<ManagedBatchSystem>());
                int code=Native.status();
                if(code!=lastStatus){
                    Mod.Log.Info("D3D11 result "+code);
                    lastStatus=code;
                }
            }
        }catch(Exception e){
            Mod.Log.Warn("Stopped: "+e);enabled=false;Configure(null);Restore();Native.Reset();
        }
    }
}
}
