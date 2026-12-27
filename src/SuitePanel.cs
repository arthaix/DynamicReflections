using System;

namespace ArthaixGlass {
// All layout coordinates are in logical units. The Unity adapter scales the entire window.
internal static class PanelLayout {
    public const int Width=600,Height=646,MinWidth=552,MinHeight=358;
    public const int Top=68,Footer=124;
    public const int Sun=0,Glass=Sun+344,Vehicles=Glass+446,Camera=Vehicles+446,
        Quality=Camera+418,Content=Quality+446;
    public static float InitialScale(int screenHeight)=>
        screenHeight>=1800?1.75f:screenHeight>=1300?1.5f:screenHeight>=900?1.25f:1f;
    public static float Fit(float requested,int sw,int sh)=>
        Math.Min(requested,Math.Min((sw-4f)/MinWidth,(sh-4f)/MinHeight));
    public static int Size(float requested,int minimum,float available)=>
        Math.Max(minimum,Math.Min((int)Math.Round(requested),(int)available));
    public static float Zoom(float scale,int direction)=>
        direction==0?1f:Math.Min(3f,Math.Max(.8f,(float)Math.Round(scale+direction*.1f,2)));
}
internal abstract class CanvasUI {
    public abstract void Label(string s,int x,int y,int w,int h,int align=0);
    public abstract bool Button(string s,int x,int y,int w,int h,bool selected=false);
    public abstract bool Toggle(string s,int x,int y,int w,bool value);
    public abstract void Heading(string title,int y,int w,string status);
    public abstract float Track(int x,int y,int w,float value);
    public abstract bool DoubleClick(int x,int y,int w,int h);
    public abstract string Edit(int x,int y,int w,string s);
    public abstract void BeginBody(int x,int y,int w,int h,int content);
    public abstract void EndBody();
}
internal struct Live {
    public int Windows,Gls,Others,Vehicles,Water,Lens,Views,Rays,Status,Command;
    public SunAngles CurrentSun;
    public bool GlassPaused,Manual,LensActive,Running,Failed,Error,Close,Changed;
}
internal enum Shortcut { Panel,Effects,Verticals,Capture,DebugView,Photo }
internal sealed class SuitePanel {
    public readonly string[] Keys={"Ctrl+Shift+X","Ctrl+Shift+C","N","Alt+F8","Alt+F10","Alt+F11"};
    int W,origin;
    int Row(int y)=>origin+y;
    static readonly Key[] modes={Key.Beauty,Key.Mask,Key.Sources};
    static readonly Key[] scope={Key.AllGlass,Key.WindowsOnly,Key.GlsOnly};
    static readonly Options defaults=new Options();
    public readonly Locale T=new Locale();
    public bool Confirm;
    public Live State;
    CanvasUI c;
    readonly Options o;
    string rangeText,lastLanguage,tip;
    public SuitePanel(Options options){o=options;}
    void Label(string s,int x,int y,int w,int align=0)=>c.Label(s,x,Row(y),w,30,align);
    bool Button(int x,int y,int w,string label,bool active=false)=>c.Button(label,x,Row(y),w,34,active);
    bool Switch(int x,int y,int w,string title,bool value)=>c.Toggle(title,x,Row(y),w,value);
    float Slider(Key key,int y,float val,float min,float max,float def,int precision=2,string unit=""){
        y=Row(y);
        int labelWidth=Math.Min(282,W*43/100);
        int start=labelWidth+86;
        c.Label(T[key],0,y,labelWidth,34);
        if(c.DoubleClick(labelWidth,y,80,34))val=def;
        float input=(val-min)/(max-min);
        float t=c.Track(start,y,W-start,input);
        if(t!=input)val=(float)Math.Round(min+t*(max-min),precision);
        string num=T.Number(val,precision==0?"0":precision==4?"0.0000":precision==3?"0.000":"0.00")+unit;
        c.Label(num,labelWidth,y,78,34,2);
        return val;
    }
    string ViewCount()=>State.Failed?T[Key.Unavailable]:State.Running?T.Format(Key.Views,State.Views):T[Key.Idle];
    void Header(int width){
        o.active=c.Toggle(T[Key.Active]+"   "+Keys[(int)Shortcut.Effects],14,29,width*44/100-20,o.active);
        string status=State.Error?T[Key.SaveError]:State.GlassPaused?T[Key.Glass]+" / "+T[Key.Paused]:T.Format(Key.Counts,State.Windows,State.Gls,State.Others);
        c.Label(status,width*44/100,29,width*56/100-14,34,2);
    }
    void Section(Key title,int top,string status=""){
        origin=top+40;tip=null;
        c.Heading(T[title],top,W,status);
    }
    void Hint(int top=350){
        if(!string.IsNullOrEmpty(tip))c.Label(tip.Replace("Ctrl+Shift+C",Keys[(int)Shortcut.Effects]).Replace("Ctrl+Shift+X",Keys[(int)Shortcut.Panel]),0,Row(top),W,48,1);
    }
    void Footer(int width,int height){
        int w=width-24,y=height-PanelLayout.Footer;
        bool paused=!(o.active && (o.NeedsMaterials || o.water));
        string state=T[o.screenshot?(paused?Key.Paused:Key.On):Key.Off];
        if(c.Button(T[Key.Shot]+"     "+state+"     "+Keys[(int)Shortcut.Photo],12,y,w,34,o.screenshot)){
            o.ToggleScreenshot();State.Changed=true;
        }
        y+=39;
        c.Label(T[Key.Scale],12,y,w-184,32);
        int right=width-12;
        if(c.Button("-",right-176,y,46,32))o.panelScale=PanelLayout.Zoom(o.panelScale,-1);
        if(c.Button(Math.Round(o.panelScale*100)+"%",right-126,y,76,32))o.panelScale=1;
        if(c.Button("+",right-46,y,46,32))o.panelScale=PanelLayout.Zoom(o.panelScale,1);
        y+=37;
        if(Confirm){
            c.Label(T[Key.Confirm],12,y,w-246,32);
            if(c.Button(T[Key.Yes],right-240,y,100,32)){Reset();Confirm=false;}
            if(c.Button(T[Key.No],right-134,y,100,32))Confirm=false;
        }else{
            int half=(w-40)/2;
            if(c.Button(T[Key.Reset],12,y,half,32))Confirm=true;
            if(c.Button(T[Key.Close]+"   "+Keys[(int)Shortcut.Panel],18+half,y,half,32))State.Close=true;
        }
    }
    void Glass(){
        o.glass=Switch(0,4,152,T[Key.Glass],o.glass);
        string filter=T[Key.Scope]+"  /  "+(o.mask==3?"Glf + Glm + Wim":T[scope[o.mask]]);
        if(Button(160,4,W-160,filter))o.mask=(o.mask+1)%4;
        o.clarity=Slider(Key.Clarity,49,o.clarity,0,1,defaults.clarity,4);
        o.glsReflection=Slider(Key.GlsGain,90,o.glsReflection,0,3.8f,defaults.glsReflection);
        o.strength=Slider(Key.WindowGain,131,o.strength,0,3.8f,defaults.strength,4);
        o.bow=Slider(Key.Bow,172,o.bow,0,.009f,defaults.bow,4);
        o.otherGlass=Slider(Key.OtherGlass,213,o.otherGlass,0,3.8f,defaults.otherGlass,3);
        o.frontalSky=Slider(Key.FrontSky,254,o.frontalSky,0,1,defaults.frontalSky);
        if(o.screenshot){
            string rays=!o.NeedsMaterials?T[Key.GlassOff]:o.glass?T.Format(Key.GlassRays,Math.Max(4,State.Rays)):T[Key.PaintRays];
            Label(rays,0,316,W,1);
        }else if(Button(0,311,W,T[modes[o.debug]]+"     /     "+Keys[(int)Shortcut.DebugView],o.debug>0))o.debug=(o.debug+1)%3;
        tip=tip??T[o.screenshot?Key.HidePanel:o.debug==1?Key.MaskLegend:o.debug==2?Key.SourceLegend:Key.Defaults];
    }
    void Vehicles(){
        o.vehicles=Switch(0,4,W,T[Key.VehicleCoat],o.vehicles);
        o.coatThreshold=Slider(Key.Threshold,48,o.coatThreshold,0,1,defaults.coatThreshold);
        o.coatSoftness=Slider(Key.Softness,89,o.coatSoftness,0,.4f,defaults.coatSoftness);
        o.coatGain=Slider(Key.Reflectivity,130,o.coatGain,0,4,defaults.coatGain);
        o.coatSharpness=Slider(Key.Sharpness,171,o.coatSharpness,0,1,defaults.coatSharpness);
        o.coatEdge=Slider(Key.Fresnel,212,o.coatEdge,0,2,defaults.coatEdge);
        o.coatSky=Slider(Key.Sky,253,o.coatSky,0,1,defaults.coatSky);
        if(o.screenshot)Label(T[Key.MaskDisabled],0,316,W,1);
        else if(Button(0,311,W,T[o.debug==1?Key.HideMask:Key.ShowMask],o.debug==1))o.debug=o.debug==1?0:1;
        tip=tip??T[!o.vehicles?Key.EnableCoat:!o.active?Key.Disabled:State.Vehicles==0?Key.NoMaterials:o.RenderDebug==1?Key.Gold:Key.RaiseThreshold];
    }

    void Camera(){
        o.cpl=Switch(0,4,W,T[Key.Filter],o.cpl);
        o.cplAngle=Slider(Key.Rotation,51,o.cplAngle,0,180,defaults.cplAngle,0,"°");
        o.cplStrength=Slider(Key.Strength,92,o.cplStrength,0,100,defaults.cplStrength,0,"%");
        Label(T[o.cpl?Key.RotateHint:Key.FilterOff],0,137,W);
        Label(T[Key.Composition],0,199,W);
        o.verticals=Switch(0,239,W,T[Key.Verticals]+"   "+Keys[(int)Shortcut.Verticals],o.verticals);
        o.thirds=Switch(0,287,W,T[Key.Thirds],o.thirds);
        tip=tip??T[State.LensActive && State.Lens<0?Key.NoLens:
                State.LensActive && State.Lens==2?Key.Horizon:o.screenshot?Key.HidePanel:Key.OnlyShot];
    }
    void Quality(){
        o.water=Switch(0,4,W-148,T[Key.Water],o.water);
        if(o.water && o.active)Label(T[State.Water<0?Key.Unavailable:State.Water==0?Key.Waiting:Key.On],W-146,6,146,2);
        if(o.screenshot){
            Label(T[Key.MaxQuality],0,68,W);
            Label(T[Key.Shared],0,103,W);
        }else{
            Label(T[Key.Range]+" ("+T[Key.Metres]+")",0,60,147);
            if(!o.unlimited){
                rangeText=c.Edit(150,Row(59),116,rangeText);
                if(Options.Number(rangeText,out float metres) && metres>0)o.range=metres;
                else tip=T.Format(Key.InvalidRange,T.Number(o.range));
            }else Label("∞",150,60,116,1);
            o.unlimited=Switch(278,58,W-278,T[Key.Unlimited],o.unlimited);
            o.steps=Slider(Key.Steps,102,o.steps,16,Options.MaxSteps,defaults.steps,0);
        }
        o.surround=Switch(0,162,W,T[Key.AutoViews],o.surround);
        o.progressive=Switch(0,204,W,T[Key.Accumulation],o.progressive);
        if(Button(0,259,W*56/100,T[Key.Capture]+"   "+Keys[(int)Shortcut.Capture]))State.Command=1;
        if(Button(W*56/100+6,259,W-W*56/100-6,T[Key.Clear]))State.Command=-1;
        Label(T[Key.Manual]+"   /   "+T[State.Manual?Key.Yes:Key.No],0,311,W,1);
        tip=tip??T[Key.Shared];
    }
    float Angle(Key key,int top,float value,float min,float max,float def){
        int y=Row(top);
        c.Label(T[key],0,y,W-100,34);
        if(c.DoubleClick(W-100,y,100,34))value=def;
        int line=Row(top+39);
        if(c.Button("−",0,line,50,34))value-=.1f;
        if(c.Button("+",W-50,line,50,34))value+=.1f;
        value=Math.Max(min,Math.Min(max,value));
        float t=(value-min)/(max-min);
        float input=c.Track(62,line,W-124,t);
        if(input!=t)value=(float)Math.Round(min+input*(max-min),1);
        c.Label(T.Number(value,"0.0")+"°",W-100,y,100,34,2);
        return value;
    }
    void Sun(){
        bool manual=Switch(0,4,W,T[Key.SunManual],o.manualSun);
        var original=o.sunSet?new SunAngles(o.sunAzimuth,o.sunElevation):State.CurrentSun;
        float yaw=Angle(Key.SunAzimuth,65,original.yaw,0,360,defaults.sunAzimuth);
        float pitch=Angle(Key.SunElevation,168,original.elevation,-90,90,defaults.sunElevation);
        bool moved=yaw!=original.yaw || pitch!=original.elevation;
        if(moved || (manual && !o.sunSet)){
            o.sunSet=true;o.sunAzimuth=yaw;o.sunElevation=pitch;
        }
        o.manualSun=manual || moved;
        tip=T[o.manualSun && pitch<=0?Key.BelowHorizon:Key.SunHint];
    }
    void Reset(){
        var d=defaults;
        o.manualSun=o.sunSet=false;o.sunAzimuth=d.sunAzimuth;o.sunElevation=d.sunElevation;
        o.cpl=d.cpl;o.cplAngle=d.cplAngle;o.cplStrength=d.cplStrength;
        o.vehicles=d.vehicles;o.coatThreshold=d.coatThreshold;o.coatGain=d.coatGain;
        o.coatEdge=d.coatEdge;o.coatSharpness=d.coatSharpness;o.coatSky=d.coatSky;o.coatSoftness=d.coatSoftness;
        o.water=d.water;o.verticals=d.verticals;o.thirds=d.thirds;
        o.glass=true;o.mask=o.debug=0;o.clarity=d.clarity;o.glsReflection=d.glsReflection;
        o.range=d.range;o.unlimited=true;rangeText="1200";o.steps=d.steps;
        o.strength=d.strength;o.bow=d.bow;o.otherGlass=d.otherGlass;
        o.surround=d.surround;o.progressive=d.progressive;o.frontalSky=d.frontalSky;
        State.Changed=true;
    }
    public void Draw(CanvasUI canvas,string game,int width,int height){
        c=canvas;T.Select(game);
        if(lastLanguage!=Locale.Codes[T.Index]){
            rangeText=T.Number(o.range,"R");
            lastLanguage=Locale.Codes[T.Index];
        }
        Header(width);
        int viewport=height-PanelLayout.Top-PanelLayout.Footer-6;
        W=width-28-(viewport<PanelLayout.Content?24:0);
        c.BeginBody(14,PanelLayout.Top,width-28,viewport,PanelLayout.Content);
        try{
            Section(Key.Sun,PanelLayout.Sun,T[o.manualSun?Key.On:Key.Auto]);
            Sun();Hint(247);
            Section(Key.TabGlass,PanelLayout.Glass);
            Glass();Hint();
            Section(Key.Transport,PanelLayout.Vehicles,T.Format(Key.Materials,State.Vehicles));
            Vehicles();Hint();
            Section(Key.TabOptics,PanelLayout.Camera);
            Camera();Hint(322);
            Section(Key.Quality,PanelLayout.Quality,ViewCount()+"   /   D3D11   "+State.Status);
            Quality();Hint();
        }finally{c.EndBody();}
        Footer(width,height);
    }
}
}
