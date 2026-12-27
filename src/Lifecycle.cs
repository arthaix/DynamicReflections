using System;
using System.Runtime.CompilerServices;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ArthaixGlass {
// CS2 bypasses IMod constructors. Keep this entry point free of initializers
// and defer the renderer, input, settings and ECS work past InitializeMods.
public sealed class Mod : IMod {
    Session session;

    public void OnLoad(UpdateSystem updates){
        try{
            if(session!=null)return;
            session=new Session();
            session.Schedule(this,updates);
        }catch(Exception e){
            OnDispose();
            Log.Failure("Scheduling",e);
        }
    }

    public void OnDispose(){
        try{
            var previous=session;
            session=null;
            previous?.Dispose();
        }catch(Exception e){Log.Failure("Shutdown",e);}
    }

    sealed class Session {
        GameObject root;
        Shortcuts shortcuts;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Schedule(Mod owner,UpdateSystem updates){
            root=new GameObject(ModInfo.Name);
            Object.DontDestroyOnLoad(root);
            root.AddComponent<DeferredStart>().begin=()=>Begin(owner,updates);
        }

        void Begin(Mod owner,UpdateSystem updates){
            // Destroy is deferred by Unity. Ignore callbacks left by an old playset.
            if(owner.session!=this)return;
            try{
                if(!GameManager.instance.modManager.isInitialized)
                    throw new InvalidOperationException("Mod manager is not ready");
                Activate(owner,updates);
            }catch(Exception e){
                if(owner.session==this)owner.OnDispose();
                Log.Failure("Startup",e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Activate(Mod owner,UpdateSystem updates){
            Driver.LoadRenderer(owner);
            shortcuts=new Shortcuts();
            shortcuts.Register(owner);
            if(owner.session!=this)return;
            root.AddComponent<Driver>().Initialize(shortcuts);
            if(owner.session!=this)return;
            SunControl.Register(updates);
            Log.Info("Loaded "+ModInfo.Name+" "+ModInfo.Version);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Dispose(){
            var current=root;
            var bindings=shortcuts;
            root=null;
            shortcuts=null;
            if(!ReferenceEquals(current,null)){
                try{if(current)current.SetActive(false);}
                catch(Exception e){Log.Failure("Driver deactivation",e);}
                try{if(current)Object.Destroy(current);}
                catch(Exception e){Log.Failure("Driver destruction",e);}
            }
            try{bindings?.Dispose();}
            catch(Exception e){Log.Failure("Shortcut cleanup",e);}
        }
    }

    // Never initialize the game logger during type loading. A broken logger
    // or a throwing Exception.ToString must not escape into the game.
    internal static class Log {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Write(string message,bool warning){
            var logger=LogManager.GetLogger("DynamicReflections").SetShowsErrorsInUI(false);
            if(warning)logger.Warn(message);
            else logger.Info(message);
        }
        public static void Failure(string stage,Exception error){
            try{Write(stage+" failed: "+error,true);}catch{}
        }
        public static void Info(string message){
            try{Write(message,false);}catch{}
        }
        public static void Warn(string message){
            try{Write(message,true);}catch{}
        }
    }
}

internal sealed class DeferredStart : MonoBehaviour {
    internal Action begin;
    void Start(){
        var run=begin;
        begin=null;
        try{run?.Invoke();}
        catch(Exception e){Mod.Log.Failure("Deferred startup",e);}
    }
}
}
