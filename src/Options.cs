using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.Reflection;
namespace ArthaixGlass {
internal static class ModInfo {
    public const string Name="Dynamic Reflections";
    public const string Version="0.8.6";
}
internal sealed class Options {
    public float panelScale=1f;
    public float panelWidth=PanelLayout.Width,panelHeight=PanelLayout.Height;
    public bool classicLayout=false;
    public void InitLayout(int screenHeight){
        if(classicLayout || screenHeight<=0)return;
        // The previous panel stored its position in scaled coordinates.
        x*=panelScale;y*=panelScale;
        if(panelScale==1f)panelScale=PanelLayout.InitialScale(screenHeight);
        classicLayout=true;
    }
    public bool active=true, water=true, glass=true, unlimited=true, screenshot=false;
    public bool surround=true,progressive=true;
    public bool verticals=false,thirds=false;
    public bool manualSun=false,sunSet=false;
    public float sunAzimuth=180f,sunElevation=45f;
    // New effects are opt-in. The panel and INI both express CPL strength in percent.
    public bool cpl=false,vehicles=false;
    public float cplAngle=45,cplStrength=65;
    public float coatThreshold=.60f,coatGain=1.35f,coatSharpness=.75f,coatEdge=1,coatSoftness=.08f,coatSky=.70f;
    public bool NeedsMaterials=>glass || vehicles;
    public float frontalSky=.33f;
    // Computed values are never written back to the ordinary quality settings.
    public const int MaxSteps=500;
    public float RenderRange=>screenshot || unlimited ? 0f : range;
    public float RenderSteps=>screenshot ? MaxSteps : steps;
    public int RenderDebug=>screenshot ? 0 : debug;
    public void ToggleScreenshot(){screenshot=!screenshot;}
    public int debug=0, mask=0, tab=0;
    public float x=24,y=84,range=1200,steps=500;
    public float strength=.7218f,bow=.0018f,otherGlass=1.521f,clarity=.5115f,glsReflection=3.8f;
    // Retain legacy entries for users who switch back to 0.4. They are never applied.
    public float waves=.58f,nearSmooth=.971f,farSmooth=.905f,visibility=1.3f,refraction=.82f,ripples=.86f,foam=1.1f,tint=.24f;
    static readonly CultureInfo inv=CultureInfo.InvariantCulture;
    static readonly FieldInfo[] fields=typeof(Options).GetFields(BindingFlags.Instance|BindingFlags.Public);
    static float Limit(float v,float a,float b)=>Math.Max(a,Math.Min(b,v));
    public static bool Number(string raw,out float value){
        return float.TryParse(raw.Trim().Replace(',','.'),NumberStyles.Float,inv,out value)
            && !float.IsNaN(value) && !float.IsInfinity(value);
    }
    void Validate(){
        cplAngle=Limit(cplAngle,0,180);cplStrength=Limit(cplStrength,0,100);
        coatThreshold=Limit(coatThreshold,0,1);coatGain=Limit(coatGain,0,4);
        coatSharpness=Limit(coatSharpness,0,1);coatEdge=Limit(coatEdge,0,2);
        coatSoftness=Limit(coatSoftness,0,.4f);coatSky=Limit(coatSky,0,1);
        frontalSky=Limit(frontalSky,0,1);waves=Limit(waves,0,2);
        mask=Math.Max(0,Math.Min(3,mask));debug=Math.Max(0,Math.Min(2,debug));tab=Math.Max(0,Math.Min(4,tab));
        sunAzimuth=Limit(sunAzimuth,0,360);sunElevation=Limit(sunElevation,-90,90);
        if(manualSun)sunSet=true;
        panelWidth=Limit(panelWidth,PanelLayout.MinWidth,16384);
        panelHeight=Limit(panelHeight,PanelLayout.MinHeight,16384);
        panelScale=Limit(panelScale,.8f,3f);
        steps=(float)Math.Round(Limit(steps,16,MaxSteps));if(range<=0)range=1200;
        strength=Limit(strength,0,3.8f);bow=Limit(bow,0,.009f);otherGlass=Limit(otherGlass,0,3.8f);
        clarity=Limit(clarity,0,1);glsReflection=Limit(glsReflection,0,3.8f);
        nearSmooth=Limit(nearSmooth,.65f,.999f);farSmooth=Limit(farSmooth,.55f,.999f);
        visibility=Limit(visibility,.3f,3);refraction=Limit(refraction,0,2);
        ripples=Limit(ripples,.1f,2);foam=Limit(foam,0,2);tint=Limit(tint,0,1);
    }
    public string Encode(){
        var text=new StringBuilder("# "+ModInfo.Name+" "+ModInfo.Version+"\n");
        foreach(var f in fields){
            var v=f.GetValue(this);
            text.Append(f.Name).Append('=').Append(v is float n?n.ToString("R",inv):Convert.ToString(v,inv)).Append('\n');
        }
        return text.Append("# end\n").ToString();
    }

    // Fields introduced in each release. Older full files can be migrated without
    // accepting a truncated prefix of a more recent file as a complete profile.
    static int Introduced(string name){
        switch(name){
            case "manualSun":case "sunSet":case "sunAzimuth":case "sunElevation":return 80;
            case "panelWidth":case "panelHeight":case "classicLayout":return 71;
            case "panelScale":return 70;
            case "vehicles":case "cpl":case "cplAngle":case "cplStrength":
            case "coatThreshold":case "coatGain":case "coatSharpness":case "coatEdge":
            case "coatSoftness":case "coatSky":return 60;
            case "verticals":case "thirds":return 50;
            case "surround":case "progressive":case "frontalSky":case "waves":return 40;
            case "screenshot":return 30;
            default:return 20;
        }
    }
    internal static Options Parse(string[] lines){
        if(lines.Length==0)return null;
        string header=lines[0].Trim();
        if(!header.StartsWith("# Dynamic Reflections ") && !header.StartsWith("# C:S2 Graphics Suite ")
            && !header.StartsWith("# Arthaix Glass "))return null;
        if(!Version.TryParse(header.Substring(header.LastIndexOf(' ')+1),out var version))return null;
        if(version>new Version(ModInfo.Version))
            throw new InvalidDataException("Preferences belong to a newer version. Preserving both files.");
        if(version.Minor<2)return null;
        int format=version.Minor*10+Math.Max(0,version.Build);
        if(format>=84 && lines[lines.Length-1]!="# end")return null;
        var seen=new HashSet<string>();
        var result=new Options();
        for(int j=1;j<lines.Length;j++){
            string line=lines[j];
            if(line.Length==0 || line[0]=='#')continue;
            int i=line.IndexOf('=');if(i<=0)return null;
            var f=typeof(Options).GetField(line.Substring(0,i),BindingFlags.Instance|BindingFlags.Public);
            if(f==null)continue;
            if(!seen.Add(f.Name))return null;
            string val=line.Substring(i+1);
            if(f.FieldType==typeof(float) && Number(val,out float n))f.SetValue(result,n);
            else if(f.FieldType==typeof(int) && int.TryParse(val,out int number))f.SetValue(result,number);
            else if(f.FieldType==typeof(bool) && bool.TryParse(val,out bool b))f.SetValue(result,b);
            else return null;
        }
        foreach(var f in fields)if(Introduced(f.Name)<=format && !seen.Contains(f.Name))return null;
        result.Validate();
        return result;
    }
    static Options Read(string path)=>File.Exists(path)?Parse(File.ReadAllLines(path)):null;
    public static Options Load(string path)=>Load(path,out _);
    internal static Options Load(string path,out bool recovered){
        recovered=false;
        if(!File.Exists(path) && !File.Exists(path+".bak"))return new Options();
        var primary=Read(path);
        if(primary!=null)return primary;
        recovered=true;
        return Read(path+".bak")??throw new InvalidDataException("Preferences could not be read. Preserving both files.");
    }
    public static void Save(string path,string text){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+".tmp", backup=path+".bak";
        File.WriteAllText(temp,text,new UTF8Encoding(false));
        if(Read(temp)==null || File.ReadAllText(temp)!=text)throw new InvalidDataException("Incomplete settings write");
        if(File.Exists(path)){
            // Never rotate a broken primary over the last usable backup.
            bool valid=Read(path)!=null;
            if(!valid && Read(backup)==null)throw new InvalidDataException("Preserving damaged preferences");
            File.Replace(temp,path,valid?backup:null);
        }else File.Move(temp,path);
    }
}
}
