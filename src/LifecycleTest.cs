// Compile Lifecycle.cs unchanged against deterministic engine boundaries.
// This executable never ships in the mod. Unity Start is advanced explicitly.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using ArthaixGlass;
using Game.Modding;

static class LifecycleTest {
    static readonly List<string> calls=new List<string>();
    static string failAt;
    static bool badLog,badCleanup;
    static int checks;
    public static DeferredStart pending;
    sealed class BrokenError : Exception {
        public override string ToString(){throw new Exception("Formatting failed");}
    }
    public static void Step(string name){
        calls.Add(name);
        if(name==failAt || (badLog && name=="log") ||
           (badCleanup && (name=="disable" || name=="destroy" || name=="unbind")))
            throw badLog && name!="log" ? new BrokenError() : new Exception(name);
    }
    static void Check(bool success,string context){
        if(!success)throw new Exception(context+" / "+string.Join(", ",calls));
        checks++;
    }
    static int Count(string name)=>calls.FindAll(x=>x==name).Count;
    static IMod NewMod(string failure=null,bool log=false,bool cleanup=false){
        calls.Clear();
        failAt=failure;badLog=log;badCleanup=cleanup;
        pending=null;
        Game.SceneFlow.GameManager.instance.modManager.isInitialized=false;
        return (IMod)FormatterServices.GetUninitializedObject(typeof(Mod));
    }
    static void Start(DeferredStart start){
        typeof(DeferredStart).GetMethod("Start",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(start,null);
    }
    static void Load(IMod mod){
        mod.OnLoad(null);
        // The game's dispatch loop must reach the next mod before activation.
        Step("next mod");
        Check(Count("renderer")==0 && Count("bind")==0 && Count("sun")==0,"work inside mod loop");
        Game.SceneFlow.GameManager.instance.modManager.isInitialized=true;
    }
    static void DisposeTwice(IMod mod){
        mod.OnDispose();
        Step("next disposal");
        mod.OnDispose();
        Check(Count("next disposal")==1 && Count("destroy")<=1 && Count("unbind")<=1,"repeated cleanup");
    }
    static void Main(){
        DisposeTwice(NewMod());
        var mod=NewMod();
        Load(mod);
        mod.OnLoad(null);
        Check(Count("create")==1,"duplicate setup");
        var old=pending;
        mod.OnDispose();
        Load(mod);
        Start(old);
        Check(Count("renderer")==0,"stale callback");
        Start(pending);Start(pending);
        Check(Count("renderer")==1 && Count("initialize")==1 && Count("sun")==1,"single activation");
        mod.OnDispose();
        Check(Count("unbind")==1 && Count("destroy")==2,"playset change");

        mod=NewMod();
        mod.OnLoad(null);
        Start(pending);
        Check(Count("renderer")==0 && Count("destroy")==1,"manager not initialized");
        DisposeTwice(mod);

        foreach(string stage in new[]{"create","persist","schedule","renderer","bind","driver","initialize","sun"}){
            foreach(bool combined in new[]{false,true}){
                mod=NewMod(stage,combined,combined);
                Load(mod);
                if(pending!=null)Start(pending);
                Check(Count(stage)==1 && Count("next mod")==1,"failure at "+stage);
                Check(Count("destroy")== (stage=="create"?0:1),"startup rollback");
                Check(Count("unbind")==Count("bind"),"shortcut rollback");
                DisposeTwice(mod);
            }
        }
        foreach(string stage in new[]{"disable","destroy","unbind","log","log creation","log configuration"}){
            mod=NewMod(stage);
            Load(mod);Start(pending);
            Check(Count("sun")==1 && Count("destroy")==0,"logging interrupted activation");
            DisposeTwice(mod);
            Check(Count("disable")==1 && Count("destroy")==1 && Count("unbind")==1,"cleanup isolation");
        }
        mod=NewMod(null,true,true);
        Load(mod);Start(pending);DisposeTwice(mod);
        Check(Count("destroy")==1 && Count("unbind")==1,"simultaneous cleanup failures");
        Console.WriteLine("PASS lifecycle isolation ("+checks+" checks)");
    }
}

namespace Game {
    public class UpdateSystem {}
    namespace Modding {
        public interface IMod {void OnLoad(UpdateSystem updates);void OnDispose();}
    }
    namespace SceneFlow {
        public class GameManager {
            public static readonly GameManager instance=new GameManager();
            public GameManager modManager=>this;
            public bool isInitialized;
        }
    }
}
namespace UnityEngine {
    public class Object {
        public static implicit operator bool(Object obj)=>obj!=null;
        public static void DontDestroyOnLoad(Object obj)=>LifecycleTest.Step("persist");
        public static void Destroy(Object obj)=>LifecycleTest.Step("destroy");
    }
    public class MonoBehaviour : Object {}
    public class GameObject : Object {
        public GameObject(string name){LifecycleTest.Step("create");}
        public void SetActive(bool value)=>LifecycleTest.Step("disable");
        public T AddComponent<T>() where T:MonoBehaviour,new(){
            LifecycleTest.Step(typeof(T)==typeof(DeferredStart)?"schedule":"driver");
            var component=new T();
            if(component is DeferredStart start)LifecycleTest.pending=start;
            return component;
        }
    }
}
namespace Colossal.Logging {
    public class LogManager {
        public static LogManager GetLogger(string name){LifecycleTest.Step("log creation");return new LogManager();}
        public LogManager SetShowsErrorsInUI(bool value){LifecycleTest.Step("log configuration");return this;}
        public void Warn(string message)=>LifecycleTest.Step("log");
        public void Info(string message)=>LifecycleTest.Step("log");
    }
}
namespace ArthaixGlass {
    static class ModInfo {public const string Name="Dynamic Reflections", Version="test";}
    class Shortcuts {
        public void Register(IMod mod)=>LifecycleTest.Step("bind");
        public void Dispose()=>LifecycleTest.Step("unbind");
    }
    class Driver : UnityEngine.MonoBehaviour {
        public static void LoadRenderer(IMod mod)=>LifecycleTest.Step("renderer");
        public void Initialize(Shortcuts bindings)=>LifecycleTest.Step("initialize");
    }
    static class SunControl {
        public static void Register(Game.UpdateSystem updates)=>LifecycleTest.Step("sun");
    }
}
