using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AirPulse;

internal static class Preferences
{
    internal const int Startup=5, Popup=6, Anchor=7, X=8, Y=9;
    // Persist scale in tenths of a percent to avoid floating-point drift.
    internal const int MainScale=10,PopupScale=11,MenuScale=12,HoverScale=13;
    internal const int TrayVisible=14,HiddenStartup=15,PopupSeconds=16;
    internal const int MainRound=17,PopupRound=18,MenuRound=19,HoverRound=20;
    internal const int BorderWidth=21,BorderColor=25,DefaultColor=0x36FFFFFF;
    internal const int Particles=29,Lighting=30,TextSize=31,NumberSize=35,TextFont=39,NumberFont=43;
    internal const int Alerts=47,Threshold=48,AutoDismiss=49,AlertSeconds=50,MinFont=40,MaxFont=250;
    internal const int TrayFont=51,TraySize=52;
    internal static readonly int[][] Sections={
        new[]{0,1,2}.Concat(Enumerable.Range(MainRound,12)).ToArray(),
        new[]{Popup,Anchor,X,Y,PopupSeconds,Alerts,Threshold,AutoDismiss,AlertSeconds},
        new[]{3,4,Startup,TrayVisible,HiddenStartup,Particles,Lighting},
        new[]{MainScale,PopupScale,MenuScale,HoverScale},
        Enumerable.Range(TextSize,16).Concat(new[]{TrayFont,TraySize}).ToArray()
    };
    internal static readonly int[] Defaults={46,45,38,0,1,0,1,6,0,0,1000,1000,1000,1000,1,1,6,48,50,42,50,1,1,1,1,DefaultColor,DefaultColor,DefaultColor,DefaultColor,1,1,100,100,100,100,100,100,100,100,0,0,0,0,0,0,0,0,1,20,0,8,0,100};
    static readonly int[] Max={100,100,100,3,1,1,1,6,32767,32767,2000,2000,2000,2000,1,1,60,100,100,100,100,10,10,10,10};
    static readonly string[] Fields={"transparency","blur","acrylic","trayMode","animations","runAtStartup","connectionPopup","position","xOffset","yOffset","windowScaleTenths","popupScaleTenths","menuScaleTenths","hoverScaleTenths","trayVisible","startHidden","popupSeconds","windowRoundness","popupRoundness","menuRoundness","hoverRoundness",
        "windowBorderWidth","popupBorderWidth","menuBorderWidth","hoverBorderWidth",
        "windowBorderColor","popupBorderColor","menuBorderColor","hoverBorderColor","particles","lighting",
        "mainTextSize","popupTextSize","menuTextSize","hoverTextSize","mainNumberSize","popupNumberSize","menuNumberSize","hoverNumberSize",
        "mainTextFont","popupTextFont","menuTextFont","hoverTextFont","mainNumberFont","popupNumberFont","menuNumberFont","hoverNumberFont","lowBatteryAlerts","alertBelow","autoDismissAlerts","alertSeconds","trayFont","traySize"};
    static bool Boolean(int i)=>i is >=4 and <=6 or TrayVisible or HiddenStartup or Particles or Lighting or Alerts or AutoDismiss;
    static bool Valid(int i,int n)=>i==TraySize?n>=40&&n<=130:i==AlertSeconds?n>=1&&n<=60:i==Threshold?n>=1&&n<=100:i>=TextSize?n>=MinFont&&n<=MaxFont:n>=(i is >=MainScale and <=HoverScale?10:i==PopupSeconds?1:i is X or Y?-32767:0)&&n<=Max[i];
    internal static string Encode(int[] values){
        string Value(int i)=>(i>=TextFont&&i<Alerts||i==TrayFont)?$"\"{Typefaces.Name(values[i])}\"":i>=BorderColor&&i<Particles?$"\"#{values[i]:X8}\"":Boolean(i)?(values[i]==1?"true":"false"):values[i].ToString(CultureInfo.InvariantCulture);
        return "{\n  \"version\": 8,\n"+string.Join(",\n",Fields.Select((key,i)=>$"  \"{key}\": {Value(i)}"))+"\n}\n";
    }
    // Closed, flat schema. Reject duplicate keys, trailing content, coercions and unknown versions.
    internal static int[] Decode(string text){
        var invalid=new InvalidDataException("Invalid AirPulse settings file.");
        if(text.Length>8192)throw invalid;
        var result=(int[])Defaults.Clone();
        var seen=new bool[result.Length+1];
        string body=text.Trim(' ','\r','\n','\t');
        if(!body.StartsWith("{")||!body.EndsWith("}"))throw invalid;
        var entries=body.Substring(1,body.Length-2).Split(',');
        int count=entries.Length-1;
        string schema=count==MainScale?"1":count==TrayVisible?"2":count==22?"3":count==Particles?"4":count==Alerts?"5":count==AutoDismiss?"6":count==TrayFont?"7":count==result.Length?"8":throw invalid;
        bool obsolete=false;
        if(schema=="3")count--;
        foreach(string entry in entries){
            var m=Regex.Match(entry,@"\A[ \r\n\t]*""([A-Za-z]+)""[ \r\n\t]*:[ \r\n\t]*(true|false|""[^""\\,\x00-\x1f]{1,128}""|-?(?:0|[1-9][0-9]*))[ \r\n\t]*\z");
            if(!m.Success)throw invalid;
            string key=m.Groups[1].Value,value=m.Groups[2].Value;
            if(schema=="3"&&key=="terminalAcrylic"){
                if(obsolete||value!="true"&&value!="false")throw invalid;
                obsolete=true;continue;
            }
            int i=key=="version"?result.Length:Array.IndexOf(Fields,key);
            if(i<0||seen[i]||i>=count&&i<result.Length)throw invalid;
            seen[i]=true;
            if(i==result.Length){if(value!=schema)throw invalid;continue;}
            if((i>=TextFont&&i<Alerts||i==TrayFont)){
                if(value[0]!='"')throw invalid;
                result[i]=Typefaces.Index(value.Substring(1,value.Length-2));
            }else if(i>=BorderColor&&i<Particles){
                if(value.Length!=11||value[1]!='#'||!int.TryParse(value.Substring(2,8),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out result[i]))throw invalid;
            }else if(Boolean(i)){
                if(value!="true"&&value!="false")throw invalid;
                result[i]=value=="true"?1:0;
            }else if(!int.TryParse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out result[i])||!Valid(i,result[i]))throw invalid;
        }
        return result;
    }
    internal static int[] Read(string path){
        using var f=File.OpenRead(path);
        if(f.Length>8192)throw new InvalidDataException("Settings file too large.");
        using var reader=new StreamReader(f,new UTF8Encoding(false,true));
        return Decode(reader.ReadToEnd());
    }
    internal static void Legacy(string path,int[] values){
        var fields=File.ReadAllText(path).Split(',');
        for(int i=0;i<Math.Min(5,fields.Length);i++)
            if(int.TryParse(fields[i],out int n)&&Valid(i,n))values[i]=n;
        if(fields.Length==6&&fields[5]!="v3")values[1]=values[1] switch{0=>0,1=>36,_=>65};
    }
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command=>"\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --startup";
    internal static bool Enabled(){
        using var run=Registry.CurrentUser.OpenSubKey(Key);
        return string.Equals(run?.GetValue("AirPulse") as string,Command,StringComparison.OrdinalIgnoreCase);
    }
    internal static void Register(bool enable){
        if(enable==Enabled())return;
        using var run=Registry.CurrentUser.CreateSubKey(Key);
        if(enable)run.SetValue("AirPulse",Command,RegistryValueKind.String);
        else run.DeleteValue("AirPulse",false);
    }
}
