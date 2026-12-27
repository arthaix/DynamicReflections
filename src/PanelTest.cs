// Exercise the same controls as the Unity window without loading Unity or writing screenshots.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
namespace ArthaixGlass {
internal sealed class PanelTest:CanvasUI {
    readonly List<Rectangle> controls=new List<Rectangle>();
    string sunStatus;
    int width,height,bodyWidth,bodyHeight,offsetX,offsetY;
    int x=-1,y=-1,pages,scroll,headings;
    bool twice,body;
    static void Check(bool good,string message){
        if(!good)throw new InvalidOperationException(message);
    }
    bool Region(int a,int b,int w,int h,string name){
        var r=new Rectangle(a,b,w,h);
        Check(a>=0 && b>=0 && w>0 && h>0 && r.Right<=(body?bodyWidth:width) &&
              r.Bottom<=(body?bodyHeight:height),"Outside panel "+name+" "+r);
        foreach(var old in controls)if(old.IntersectsWith(r))throw new InvalidOperationException("Overlap "+name+" "+r+" "+old);
        controls.Add(r);
        return r.Contains(x-offsetX,y-offsetY);
    }
    public override void BeginBody(int a,int b,int w,int h,int content){
        Region(a,b,w,h,"viewport");
        scroll=Math.Min(scroll,Math.Max(0,content-h));
        body=true;offsetX=a;offsetY=b-scroll;headings=0;
        bodyWidth=w-(h<content?24:0);bodyHeight=content;controls.Clear();
    }
    public override void EndBody(){
        Check(headings==5,"All five sections in one scroll view");
        body=false;offsetX=offsetY=0;controls.Clear();
        Region(0,0,width,height-PanelLayout.Footer,"panel above footer");
        Region(width-34,height-40,32,36,"resize");
    }
    public override void Label(string s,int a,int b,int w,int h,int align=0){Region(a,b,w,h,s);}
    public override bool Button(string s,int a,int b,int w,int h,bool selected=false)=>
        Region(a,b,w,h,s);
    public override bool Toggle(string s,int a,int b,int w,bool value)=>Region(a,b,w,34,s)?!value:value;
    public override void Heading(string title,int top,int w,string status){
        if(top==PanelLayout.Sun)sunStatus=status;
        headings++;Region(0,top,w,34,title);
    }
    public override bool DoubleClick(int a,int b,int w,int h)=>twice && new Rectangle(a,b,w,h).Contains(x-offsetX,y-offsetY);
    public override float Track(int a,int b,int w,float t)=>Region(a,b,w,34,"track")?(x-offsetX-a)/(float)w:t;
    public override string Edit(int a,int b,int w,string s){Region(a,b,w,32,"range");return s;}
    void Draw(SuitePanel ui,int w,int h,string game="ko-KR"){
        width=w;height=h;controls.Clear();ui.Draw(this,game,w,h);
    }
    void Test(){
        var o=new Options{vehicles=true,cpl=true};
        var ui=new SuitePanel(o);
        ui.State=new Live{GlassPaused=false,Windows=30,Gls=5,Others=4,Vehicles=23,Running=true,Views=6,Water=1,Status=1,Rays=128};
        var seen=new HashSet<string>();
        foreach(string code in Locale.Codes){
            Check(seen.Add(code),"Duplicate code");
            ui.T.Select(code);
            Check(Locale.Codes[ui.T.Index]==code,"Auto selection");
            foreach(Key k in Enum.GetValues(typeof(Key))){
                string line=ui.T[k];
                Check(line.Length>0 && !line.Contains("\ufffd"),"Translation "+code+" "+k);
                string.Format(ui.T.Culture,line,1,2,3);
            }
            Check(ui.T[Key.Disabled].Contains("Ctrl+Shift+C"),"Toggle shortcut "+code);
            for(int i=0;i<5;i++){
                scroll=i*475;
                o.manualSun=o.sunSet=i%2==1;o.sunElevation=i==1?-18:50;
                for(int state=0;state<4;state++){
                    o.screenshot=state==1;o.debug=state%3;o.unlimited=state!=2;
                    o.cpl=state!=3;o.mask=state;o.vehicles=state!=3;o.active=state!=3;
                    o.verticals=o.thirds=o.screenshot;ui.State.LensActive=o.screenshot;
                    ui.State.Manual=state==2;ui.State.Error=state==3;ui.State.Lens=1;ui.State.Failed=state==3;
                    ui.State.GlassPaused=state==1;
                    ui.Confirm=state==2;
                    foreach(int w in new[]{PanelLayout.MinWidth,600,905})
                    foreach(int h in new[]{PanelLayout.MinHeight,480,646,900,3000}){
                        Draw(ui,w,h,code);Check(Locale.Codes[ui.T.Index]==code,"Game locale");pages++;
                    }
                }
            }
        }
        foreach(int sw in new[]{800,1280,1920,2560,3840})
        foreach(float requested in new[]{.8f,1f,1.25f,1.75f,2f,3f}){
            int sh=sw*9/16;
            float scale=PanelLayout.Fit(requested,sw,sh);
            int w=PanelLayout.Size(830,PanelLayout.MinWidth,sw/scale);
            int h=PanelLayout.Size(880,PanelLayout.MinHeight,sh/scale);
            Check(w*scale<=sw+.01f && h*scale<=sh+.01f && w>=PanelLayout.MinWidth &&
                  h>=PanelLayout.MinHeight,"Window off screen");
        }
        scroll=0;
        o=new Options();ui=new SuitePanel(o);
        ui.State=new Live{CurrentSun=new SunAngles(120,25)};
        o.InitLayout(2160);Check(o.panelScale==1.75f,"4K size");
        o.panelWidth=735;o.panelHeight=535;
        Action<int,int> click=(a,b)=>{x=a;y=b;Draw(ui,600,646);x=y=-1;};
        Draw(ui,600,646,"en-US");Check(ui.T.Index==1,"English on first draw");
        click(85,125);Check(o.manualSun && o.sunSet && o.sunAzimuth==120 && o.sunElevation==25,"Seed from city sun");
        click(70,42);Check(!o.active && o.manualSun && sunStatus==ui.T[Key.On],"Sun stays on with effects off");
        click(539,225);Check(Math.Abs(o.sunAzimuth-120.1f)<.001f,"Azimuth fine step with effects off");
        click(70,42);Check(o.active && o.manualSun && o.sunElevation==25 &&
            Math.Abs(o.sunAzimuth-120.1f)<.001f,"Keep direction when effects resume");
        click(288,325);Check(o.sunElevation==0,"Set horizon");
        click(180,325);Check(o.sunElevation<0 && o.sunElevation>=-90,"Below horizon");
        click(85,125);Check(!o.manualSun,"Return to game clock");
        float saved=o.sunElevation;
        click(85,125);Check(o.manualSun && o.sunElevation==saved,"Retain preferred direction");
        Draw(ui,600,646,"ru-RU");Check(ui.T.Index==0,"Live Russian locale");
        Draw(ui,600,646,"zh-HANT");Check(ui.T.Index==11,"Live traditional Chinese locale");
        Draw(ui,600,646,null);Check(ui.T.Index==1,"Fallback when the game locale is unavailable");
        scroll=PanelLayout.Camera;
        click(70,42);
        click(80,360);Check(!o.active && o.verticals && !o.screenshot && !o.thirds,"Straighten with effects off");
        click(70,42);Check(o.active && o.verticals && o.manualSun,"Keep verticals and sun on resume");
        o.ToggleScreenshot();Check(o.verticals,"Keep verticals in screenshot mode");
        click(80,360);Check(!o.verticals && o.screenshot && !o.thirds,"Disable only verticals");
        o.ToggleScreenshot();
        scroll=PanelLayout.Glass;
        click(365,170);Check(o.clarity<.3f,"Slider");
        twice=true;click(288,170);twice=false;Check(o.clarity==new Options().clarity,"Restore value");
        click(320,537);Check(o.screenshot,"Photo enabled");click(320,537);Check(!o.screenshot,"Photo disabled");
        click(565,572);Check(o.panelScale==1.85f,"Zoom in");
        click(423,572);Check(o.panelScale==1.75f,"Zoom out");
        click(485,572);Check(o.panelScale==1,"Reset zoom");
        for(int i=0;i<35;i++)click(565,572);
        Check(o.panelScale==3,"Upper limit");
        for(int i=0;i<35;i++)click(423,572);
        Check(o.panelScale==.8f,"Lower limit");
        o.InitLayout(2160);Check(o.panelScale==.8f,"Migration only once");
        click(35,612);Check(ui.Confirm,"Confirm visual reset");
        click(357,612);Check(ui.T.Index==9 && !ui.Confirm && o.panelScale==.8f &&
            o.panelWidth==735 && o.panelHeight==535,"Follow game locale and keep, zoom and size on reset");
        Check(!o.manualSun && !o.sunSet,"Reset returns control to game");
        scroll=PanelLayout.Quality;click(95,289);Check(!o.surround,"Offscreen camera toggle");
        Check(Locale.Find("zh_TW")==11 && Locale.Find("zh-CN")==10 && Locale.Find("pt")==7,"Aliases");
        for(int yaw=0;yaw<=360;yaw+=5)for(int pitch=-90;pitch<=90;pitch+=5){
            new SunAngles(yaw,pitch).Direction(out float dx,out float dy,out float dz);
            Check(Math.Abs(dx*dx+dy*dy+dz*dz-1)<.00001 && dx*dx+dz*dz>0,"Unit vector and stable up");
            var angles=SunAngles.From(dx,dy,dz);
            float delta=Math.Abs(angles.yaw-yaw);
            Check(Math.Min(delta,360-delta)<.002 && Math.Abs(angles.elevation-pitch)<.002,"Sun orientation");
        }
        new SunAngles(90,0).Direction(out float east,out float up,out float north);
        Check(east>.9999 && up==0 && Math.Abs(north)<.00001,"World +X at 90 degrees");
        Console.WriteLine("PASS 2701 sun directions, coarse and fine controls, enable, restore, reset");
        Console.WriteLine("PASS "+pages+" single-window states, 12 locales, bounds, scrolling, sliders, live game language, zoom, reset, offscreen camera");
    }
    static void TestSettings(){
        var original=new Options{vehicles=true,manualSun=true,sunSet=true,sunAzimuth=122.5f};
        string[] full=original.Encode().TrimEnd().Split('\n');
        Check(Options.Parse(full)?.Encode()==original.Encode(),"INI round-trip");
        for(int i=0;i<full.Length;i++)Check(Options.Parse(new List<string>(full).GetRange(0,i).ToArray())==null,"Incomplete INI "+i);
        var legacy=new List<string>(full);
        legacy[0]="# Dynamic Reflections 0.8.4";
        legacy.Insert(1,"language=ru-RU");
        Check(Options.Parse(legacy.ToArray())?.Encode()==original.Encode(),"Ignore old language preference");
        legacy.RemoveAt(legacy.Count-1);
        legacy[0]="# Dynamic Reflections 0.8.3";
        Check(Options.Parse(legacy.ToArray())?.sunAzimuth==122.5f,"0.8.3 migration");
        legacy.RemoveAll(v=>v.StartsWith("manualSun=")||v.StartsWith("sun"));
        legacy[0]="# C:S2 Graphics Suite 0.7.1";
        Check(Options.Parse(legacy.ToArray())?.vehicles==true,"0.7.1 migration");
        Check(Options.Parse(new[]{"active=False","manualSun=tr"})==null,"Partial INI");
        bool blocked=false;
        try{Options.Parse(new[]{"# Dynamic Reflections 99.0.0","active=True"});}
        catch(System.IO.InvalidDataException){blocked=true;}
        Check(blocked,"Preserve settings from future releases");
        Console.WriteLine("PASS settings, truncation at every line, 0.8.3 and 0.7.1 migration");
    }
    static void Main(){
        try{Console.OutputEncoding=Encoding.UTF8;TestSettings();new PanelTest().Test();}
        catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
    }
}
}
