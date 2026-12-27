using System;
using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;

namespace ArthaixGlass {
// CS2 owns shortcut persistence and conflicts. The visual preferences keep
// their original independent INI location across local and workshop builds.
[FileLocation("DynamicReflections")]
[SettingsUIKeyboardAction("Panel",ActionType.Button,canBeEmpty:false,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
[SettingsUIKeyboardAction("Effects",ActionType.Button,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
[SettingsUIKeyboardAction("Verticals",ActionType.Button,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
[SettingsUIKeyboardAction("Capture",ActionType.Button,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
[SettingsUIKeyboardAction("DebugView",ActionType.Button,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
[SettingsUIKeyboardAction("Photo",ActionType.Button,usages:new[]{Usages.kDefaultUsage,Usages.kToolUsage,Usages.kEditorUsage,Usages.kPhotoModeUsage})]
public sealed class KeyBindings : ModSetting {
    internal const string Section="Shortcuts";
    internal static readonly string[] Names={nameof(Panel),nameof(Effects),nameof(Verticals),nameof(Capture),nameof(DebugView),nameof(Photo)};
    internal static readonly Key[] Labels={Key.PanelName,Key.Active,Key.Verticals,Key.Capture,Key.Mask,Key.Shot};
    public KeyBindings(IMod mod):base(mod){}
    public override void SetDefaults(){}
    [SettingsUIKeyboardBinding(BindingKeyboard.X,nameof(Panel),ctrl:true,shift:true)]
    [SettingsUISection(Section,Section)]
    public ProxyBinding Panel {get;set;}
    [SettingsUIKeyboardBinding(BindingKeyboard.C,nameof(Effects),ctrl:true,shift:true)]
    [SettingsUISection(Section,Section)]
    public ProxyBinding Effects {get;set;}
    [SettingsUIKeyboardBinding(BindingKeyboard.N,nameof(Verticals))]
    [SettingsUISection(Section,Section)]
    public ProxyBinding Verticals {get;set;}
    [SettingsUIKeyboardBinding(BindingKeyboard.F8,nameof(Capture),alt:true)]
    [SettingsUISection(Section,Section)]
    public ProxyBinding Capture {get;set;}
    [SettingsUIKeyboardBinding(BindingKeyboard.F10,nameof(DebugView),alt:true)]
    [SettingsUISection(Section,Section)]
    public ProxyBinding DebugView {get;set;}
    [SettingsUIKeyboardBinding(BindingKeyboard.F11,nameof(Photo),alt:true)]
    [SettingsUISection(Section,Section)]
    public ProxyBinding Photo {get;set;}
}

internal sealed class BindingText : IDictionarySource {
    readonly KeyBindings settings;
    readonly Locale locale=new Locale();
    public BindingText(KeyBindings settings,string code){
        this.settings=settings;
        locale.Select(code);
    }
    public IEnumerable<KeyValuePair<string,string>> ReadEntries(IList<IDictionaryEntryError> errors,Dictionary<string,int> counts){
        try{return BuildEntries();}
        catch(Exception e){
            Mod.Log.Failure("Shortcut localization",e);
            return Array.Empty<KeyValuePair<string,string>>();
        }
    }
    Dictionary<string,string> BuildEntries(){
        var entries=new Dictionary<string,string>{
            [settings.GetSettingsLocaleID()]=ModInfo.Name,
            [settings.GetBindingMapLocaleID()]=ModInfo.Name,
            [settings.GetOptionTabLocaleID(KeyBindings.Section)]=locale[Key.Shortcuts],
            [settings.GetOptionGroupLocaleID(KeyBindings.Section)]=locale[Key.Shortcuts]
        };
        for(int i=0;i<KeyBindings.Names.Length;i++){
            string id=KeyBindings.Names[i],title=locale[KeyBindings.Labels[i]];
            entries[settings.GetOptionLabelLocaleID(id)]=title;
            entries[settings.GetOptionDescLocaleID(id)]=ModInfo.Name+" / "+title;
            entries[settings.GetBindingKeyLocaleID(id)]=title;
        }
        return entries;
    }
    public void Unload(){}
}

internal sealed class Shortcuts : IDisposable {
    readonly ProxyAction[] actions=new ProxyAction[KeyBindings.Names.Length];
    readonly Dictionary<string,BindingText> translations=new Dictionary<string,BindingText>();
    KeyBindings settings;
    public void Register(IMod mod){
        var defaults=new KeyBindings(mod);
        settings=new KeyBindings(mod);
        settings.RegisterInOptionsUI();
        var manager=GameManager.instance.localizationManager;
        foreach(string code in Locale.Codes){
            var text=new BindingText(settings,code);
            translations.Add(code,text);
            manager.AddSource(code,text);
        }
        settings.RegisterKeyBindings();
        AssetDatabase.global.LoadSettings("DynamicReflections",settings,defaults);
        for(int i=0;i<actions.Length;i++){
            var action=settings.GetAction(KeyBindings.Names[i]);
            if(action==null)throw new InvalidOperationException("Missing action "+KeyBindings.Names[i]);
            actions[i]=action;
            action.shouldBeEnabled=true;
        }
    }
    public bool Pressed(Shortcut id)=>actions[(int)id]?.WasPressedThisFrame()==true;
    static string KeyName(string path){
        if(string.IsNullOrEmpty(path))return "";
        string name=path.Substring(path.LastIndexOf('/')+1);
        switch(name.ToLowerInvariant()){
            case "ctrl":case "leftctrl":case "rightctrl":return "Ctrl";
            case "shift":case "leftshift":case "rightshift":return "Shift";
            case "alt":case "leftalt":case "rightalt":return "Alt";
            default:return name.ToUpperInvariant();
        }
    }
    public void UpdateHints(SuitePanel panel){
        for(int i=0;i<actions.Length;i++){
            string hint="—";
            foreach(var binding in actions[i].bindings){
                if(!binding.isKeyboard || string.IsNullOrEmpty(binding.path))continue;
                hint="";
                if(binding.modifiers!=null)foreach(var modifier in binding.modifiers){
                    string key=KeyName(modifier.m_Path);
                    if(key.Length>0)hint+=key+"+";
                }
                hint+=KeyName(binding.path);
                break;
            }
            panel.Keys[i]=hint;
        }
    }
    public void Dispose(){
        var current=settings;
        settings=null;
        for(int i=0;i<actions.Length;i++){
            var action=actions[i];
            actions[i]=null;
            try{if(action!=null)action.shouldBeEnabled=false;}
            catch(Exception e){Mod.Log.Failure("Shortcut deactivation",e);}
        }
        try{current?.UnregisterInOptionsUI();}
        catch(Exception e){Mod.Log.Failure("Settings cleanup",e);}
        foreach(var entry in translations){
            try{
                var gm=GameManager.instance;
                if(gm)gm.localizationManager?.RemoveSource(entry.Key,entry.Value);
            }catch(Exception e){Mod.Log.Failure("Translation cleanup",e);}
        }
        translations.Clear();
    }
}
}
