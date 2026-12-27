using System;
using Game.SceneFlow;
using UnityEngine;
using InputManager=Game.Input.InputManager;
using InputBarrier=Game.Input.InputBarrier;

namespace ArthaixGlass {
internal sealed partial class Driver {
    SuitePanel ui;
    readonly PanelSkin skin=new PanelSkin();
    InputBarrier mouseGuard;
    float scale,nextHints;
    bool resizing,editingRange;
    int resizeControl;
    Vector2 resizeStart,initialSize;

    void ReleaseInput(){
        mouseGuard?.Dispose();mouseGuard=null;
        resizing=false;
    }
    void ReleaseControls(){
        try{sun.Release();}catch(Exception e){Mod.Log.Failure("Sun cleanup",e);}
        try{ReleaseInput();}catch(Exception e){Mod.Log.Failure("Input cleanup",e);}
    }
    void OnDisable()=>ReleaseControls();
    void GuardInput(){
        if(!panel || !Application.isFocused){ReleaseInput();return;}
        var manager=InputManager.instance;
        if(manager==null)return;
        if(mouseGuard==null){
            mouseGuard=new InputBarrier(ModInfo.Name+" panel",new[]{
                manager.FindActionMap(InputManager.kToolMap),manager.FindActionMap(InputManager.kCameraMap)
            },InputManager.DeviceType.Mouse);
        }
        var p=manager.mousePosition;
        mouseGuard.blocked=resizing || (scale>0 && box.Contains(new Vector2(p.x/scale,(Screen.height-p.y)/scale)));
    }
    static void DrawThirds(){
        Color saved=GUI.color;
        for(int i=1;i<=2;i++){
            int x=Screen.width*i/3,y=Screen.height*i/3;
            GUI.color=new Color(0,0,0,.35f);
            GUI.DrawTexture(new Rect(x-1,0,3,Screen.height),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0,y-1,Screen.width,3),Texture2D.whiteTexture);
            GUI.color=new Color(1,1,1,.75f);
            GUI.DrawTexture(new Rect(x,0,1,Screen.height),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0,y,Screen.width,1),Texture2D.whiteTexture);
        }
        GUI.color=saved;
    }
    void ToggleScreenshot(){prefs.ToggleScreenshot();SaveNow();}
    void OnGUI(){
        if(!panel || !wasPlaying || ui==null || Screen.width<8 || Screen.height<8)return;
        if(prefs.active && prefs.screenshot && prefs.thirds && Event.current.type==EventType.Repaint)DrawThirds();
        if(Event.current.type==EventType.Layout && Time.unscaledTime>=nextHints){
            nextHints=Time.unscaledTime+.5f;
            shortcuts.UpdateHints(ui);
        }
        prefs.InitLayout(Screen.height);
        scale=PanelLayout.Fit(prefs.panelScale,Screen.width,Screen.height);
        float sw=Screen.width/scale,sh=Screen.height/scale;
        int w=PanelLayout.Size(prefs.panelWidth,PanelLayout.MinWidth,sw);
        int h=PanelLayout.Size(prefs.panelHeight,PanelLayout.MinHeight,sh);
        box=new Rect(Mathf.Clamp(prefs.x/scale,0,sw-w),Mathf.Clamp(prefs.y/scale,0,sh-h),w,h);
        var gm=GameManager.instance;
        string game=gm?gm.localizationManager?.activeLocaleId:null;
        ui.T.Select(game);
        skin.Begin(ui.T.Index);
        Matrix4x4 oldMatrix=GUI.matrix;
        try{
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1))*oldMatrix;
            string title=saveFailed||saveBlocked?ui.T[Key.SaveError]:ModInfo.Name+"    /    "+ModInfo.Version;
            box=GUI.Window(17208645,box,Draw,title,skin.Window);
        }finally{GUI.matrix=oldMatrix;}
        prefs.x=box.x*scale;prefs.y=box.y*scale;
        if(Event.current.rawType==EventType.MouseUp || Event.current.rawType==EventType.KeyUp || ui.State.Changed || ui.State.Close)SaveNow();
    }
    void Resize(){
        var e=Event.current;
        var grip=new Rect(box.width-34,box.height-40,32,36);
        int id=GUIUtility.GetControlID(17208646,FocusType.Passive,grip);
        if(resizeControl!=0 && !resizing){
            if(GUIUtility.hotControl==resizeControl)GUIUtility.hotControl=0;
            resizeControl=0;
        }
        if(e.type==EventType.Repaint)GUI.Box(grip,"//",skin.Handle);
        var kind=e.GetTypeForControl(id);
        if(kind==EventType.MouseDown && e.button==0 && grip.Contains(e.mousePosition)){
            resizeControl=GUIUtility.hotControl=id;resizing=true;
            resizeStart=e.mousePosition;initialSize=box.size;e.Use();
        }else if(GUIUtility.hotControl==id && resizing){
            if(kind==EventType.MouseDrag){
                Vector2 next=initialSize+(e.mousePosition-resizeStart);
                prefs.panelWidth=PanelLayout.Size(next.x,PanelLayout.MinWidth,Screen.width/scale-box.x);
                prefs.panelHeight=PanelLayout.Size(next.y,PanelLayout.MinHeight,Screen.height/scale-box.y);
                e.Use();
            }else if(kind==EventType.MouseUp || kind==EventType.Ignore){
                resizing=false;resizeControl=GUIUtility.hotControl=0;
                if(kind==EventType.MouseUp)e.Use();
            }
        }
    }
    void Draw(int id){
        ui.State=new Live{
            CurrentSun=sun.Current,GlassPaused=glassPaused,
            Windows=WindowCount,Gls=gls.Count,Others=transparentCount-gls.Count,Vehicles=vehicleCount,
            LensActive=lensActive,Running=surround.Running,Failed=surround.Failed,Error=saveFailed||saveBlocked,
            Water=Native.water(),Lens=Native.lens(),Views=Native.views(),Rays=Native.rays(),
            Manual=Native.photo()!=0,Status=Native.status()
        };
        ui.Draw(skin,Locale.Codes[ui.T.Index],(int)box.width,(int)box.height);
        editingRange=GUI.GetNameOfFocusedControl()=="ArthaixGlass.Range";
        if(ui.State.Command!=0)command=ui.State.Command;
        if(ui.State.Close)panel=false;
        Resize();
        GUI.DragWindow(new Rect(0,0,box.width,28));
    }
}

// Use the original Unity controls. Clone their styles and leave the game's skin intact.
internal sealed class PanelSkin : CanvasUI {
    public GUIStyle Window,Handle;
    GUIStyle label,button,toggle,field,heading;
    readonly Font[] faces=new Font[5];
    readonly bool[] attempted=new bool[5];
    readonly GUIContent content=new GUIContent();
    Vector2 scroll;
    bool scrolling,insideBody;
    Font Face(int index){
        int n=index<8?0:index-7;
        if(!attempted[n]){
            attempted[n]=true;
            string name=new[]{"Segoe UI","Yu Gothic","Malgun Gothic","Microsoft YaHei","Microsoft JhengHei"}[n];
            try{
                var f=Font.CreateDynamicFontFromOSFont(new[]{name,"Segoe UI","Arial"},16);
                if(f && f.dynamic){faces[n]=f;f.hideFlags=HideFlags.HideAndDontSave;}
                else if(f)UnityEngine.Object.Destroy(f);
            }catch(Exception e){Mod.Log.Warn("Using built-in font: "+e.Message);}
        }
        return faces[n];
    }
    public void Dispose(){
        foreach(var f in faces)if(f)UnityEngine.Object.Destroy(f);
    }
    public void Begin(int index){
        if(Window==null){
            Window=new GUIStyle(GUI.skin.window){alignment=TextAnchor.UpperCenter};
            Handle=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter};
            label=new GUIStyle(GUI.skin.label){wordWrap=true,alignment=TextAnchor.MiddleLeft};
            button=new GUIStyle(GUI.skin.button){wordWrap=true};
            toggle=new GUIStyle(GUI.skin.toggle){alignment=TextAnchor.MiddleLeft};
            heading=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleLeft,padding=new RectOffset(8,8,2,2)};
            field=new GUIStyle(GUI.skin.textField){alignment=TextAnchor.MiddleCenter};
        }
        var f=Face(index);
        Window.font=Handle.font=field.font=toggle.font=label.font=button.font=heading.font=f;
        Window.fontSize=15;field.fontSize=16;Handle.fontSize=16;
    }
    void Fit(GUIStyle style,string s,int width,int height,int size,bool wrap){
        content.text=s;
        style.fontSize=size;
        if(wrap){
            while(style.fontSize>12 && style.CalcHeight(content,width)>height)style.fontSize--;
        }else{
            float need=style.CalcSize(content).x;
            if(need>width)style.fontSize=Math.Max(12,(int)(size*width/need));
        }
    }
    public override void Label(string s,int x,int y,int w,int h,int align=0){
        label.alignment=align==2?TextAnchor.MiddleRight:align==1?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        Fit(label,s,w,h,16,h>=40);
        GUI.Label(new Rect(x,y,w,h),s,label);
    }
    public override bool Button(string s,int x,int y,int w,int h,bool selected=false){
        Fit(button,s,w,h,16,false);
        var rect=new Rect(x,y,w,h);
        return selected?!GUI.Toggle(rect,true,s,button):GUI.Button(rect,s,button);
    }
    public override bool Toggle(string s,int x,int y,int w,bool value){
        Fit(toggle,s,w,34,16,false);
        return GUI.Toggle(new Rect(x,y+5,w,24),value,s,toggle);
    }
    public override void Heading(string title,int y,int w,string status){
        int space=string.IsNullOrEmpty(status)?w:w/2;
        Fit(heading,title,space,34,17,false);
        GUI.Box(new Rect(0,y,w,34),title,heading);
        if(space<w)Label(status,space,y,w-space-8,34,2);
    }
    public override float Track(int x,int y,int w,float value)=>
        GUI.HorizontalSlider(new Rect(x,y+10,w,20),value,0,1);
    public override bool DoubleClick(int x,int y,int w,int h){
        var e=Event.current;
        if(!insideBody || e.type!=EventType.MouseDown || e.button!=0 || e.clickCount!=2 ||
           !new Rect(x,y,w,h).Contains(e.mousePosition))return false;
        e.Use();return true;
    }
    public override string Edit(int x,int y,int w,string s){
        GUI.SetNextControlName("ArthaixGlass.Range");
        return GUI.TextField(new Rect(x,y,w,32),s,24,field);
    }
    public override void BeginBody(int x,int y,int w,int h,int contentHeight){
        scrolling=h<contentHeight;
        scroll.y=Mathf.Clamp(scroll.y,0,Math.Max(0,contentHeight-h));
        var rect=new Rect(x,y,w,h);
        insideBody=rect.Contains(Event.current.mousePosition);
        if(scrolling)scroll=GUI.BeginScrollView(rect,scroll,new Rect(0,0,w-24,contentHeight),false,true);
        else GUI.BeginGroup(rect);
    }
    public override void EndBody(){
        if(scrolling)GUI.EndScrollView();else GUI.EndGroup();
    }
}
}
