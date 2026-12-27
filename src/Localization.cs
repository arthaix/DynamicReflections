using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using System.Text;

namespace ArthaixGlass {
internal enum Key {
    SaveError, Active, Counts, Shot, On, Paused, Off, Water, Unavailable,
    Waiting, TabGlass, TabOptics, Reset, Close, Polarizer,
    Rotation, Strength, RotateHint, FilterOff, VehicleCoat, Materials, Threshold, Softness, Reflectivity,
    Sharpness, Fresnel, Sky, MaskDisabled, HideMask, ShowMask, EnableCoat, Disabled, NoMaterials,
    Gold, RaiseThreshold, Shared, Glass, GlassOff, GlassRays, PaintRays, Beauty, Mask,
    Sources, Scope, AllGlass, WindowsOnly, GlsOnly, Clarity, GlsGain, WindowGain, Bow,
    OtherGlass, MaxQuality, Verticals, Thirds, Range, Unlimited, Steps, FrontSky, AutoViews,
    Views, Idle, Accumulation, Capture, Clear, Manual, Yes, No, MaskLegend,
    SourceLegend, HidePanel, NoLens, Horizon, InvalidRange, Metres, Quality, Transport, Confirm,
    Composition, OnlyShot, Scale, Defaults, Auto, Filter,
    Sun, SunManual, SunAzimuth, SunElevation, SunHint, BelowHorizon, Shortcuts, PanelName
}

// Text is embedded so the local build still installs as a single DLL and renderer.
internal sealed class Locale {
    public static readonly string[] Codes={"ru-RU","en-US","de-DE","es-ES","fr-FR","it-IT","pl-PL","pt-BR","ja-JP","ko-KR","zh-HANS","zh-HANT"};
    static readonly string[,] text=Read();
    public int Index {get; private set;}=-1;
    public CultureInfo Culture {get; private set;}
    public string this[Key key]=>text[(int)key,Index];
    public string Format(Key key,params object[] values)=>string.Format(Culture,this[key],values);
    public string Number(float n,string format="0.####")=>n.ToString(format,Culture);
    public static int Find(string code){
        if(string.IsNullOrEmpty(code))return -1;
        code=code.Trim().Replace('_','-');
        for(int i=0;i<Codes.Length;i++)if(string.Equals(Codes[i],code,StringComparison.OrdinalIgnoreCase))return i;
        string lang=code.Split('-')[0].ToLowerInvariant();
        if(lang=="zh"){
            string country=code.ToUpperInvariant();
            return Array.IndexOf(Codes,country.Contains("HANT") || country.EndsWith("-TW") ||
                country.EndsWith("-HK") || country.EndsWith("-MO")?"zh-HANT":"zh-HANS");
        }
        for(int i=0;i<Codes.Length;i++)if(Codes[i].StartsWith(lang+"-",StringComparison.OrdinalIgnoreCase))return i;
        return -1;
    }
    public void Select(string game){
        int next=Array.IndexOf(Codes,game);
        if(next<0)next=Find(game);
        if(next<0)next=Array.IndexOf(Codes,"en-US");
        if(Index==next)return;
        Index=next;
        try{Culture=CultureInfo.GetCultureInfo(Codes[next]);}
        catch(CultureNotFoundException){Culture=CultureInfo.InvariantCulture;}
    }
    static string[,] Read(){
        int n=Enum.GetNames(typeof(Key)).Length;
        var entries=new string[n,Codes.Length];
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.tsv"),Encoding.UTF8)){
            if(reader.ReadLine()!="Key\t"+string.Join("\t",Codes))throw new InvalidDataException("Locale header");
            string line;
            while((line=reader.ReadLine())!=null){
                if(line=="")continue;
                string[] cells=line.Split('\t');
                int k=(int)(Key)Enum.Parse(typeof(Key),cells[0]);
                if(cells.Length!=Codes.Length+1 || entries[k,0]!=null)throw new InvalidDataException(cells[0]);
                for(int i=0;i<Codes.Length;i++){
                    if(string.IsNullOrWhiteSpace(cells[i+1]))throw new InvalidDataException(cells[0]);
                    entries[k,i]=cells[i+1];
                }
            }
        }
        for(int k=0;k<n;k++)if(entries[k,0]==null)throw new InvalidDataException(((Key)k).ToString());
        return entries;
    }
}
}
