using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AirPulse;

internal readonly record struct Lettering(int Text,int Digits,int TextPercent,int DigitPercent)
{
    internal static Lettering Read(int[] options,int slot)=>new(
        options[Preferences.TextFont+slot],options[Preferences.NumberFont+slot],
        options[Preferences.TextSize+slot],options[Preferences.NumberSize+slot]);
    internal void Style(TextBlock block,double size,bool number=false){
        block.FontFamily=Typefaces.Family(number?Digits:Text);
        block.FontSize=size*(number?DigitPercent:TextPercent)/100;
    }
    // Preserve the name and its text trimming, including numbers in user-chosen device names.
    internal void Mixed(TextBlock block,string value,double size){
        var key=(this,value,size);
        if(Equals(block.Tag,key))return;
        block.Tag=key;Style(block,size);
        block.Inlines.Clear();
        if(Text==Digits&&TextPercent==DigitPercent){block.Text=value;return;}
        for(int start=0;start<value.Length;){
            bool digit=char.IsDigit(value[start]);
            int end=start+1;
            while(end<value.Length&&char.IsDigit(value[end])==digit)end++;
            var part=new Run(value.Substring(start,end-start));
            if(digit){part.FontFamily=Typefaces.Family(Digits);part.FontSize=size*DigitPercent/100;}
            block.Inlines.Add(part);start=end;
        }
    }
}

internal sealed partial class Panel
{
    int fontTarget;
    bool fontsLoaded;
    void InitFonts(){
        void Bind(string name,int family,int scale){
            var box=Get<ComboBox>(name+"Family");
            box.SelectionChanged+=(_,_)=>{
                if(syncing||box.SelectedIndex<0)return;
                options[family+fontTarget]=box.SelectedIndex;
                RefreshFonts(true);Save();
            };
            BindValue(name+"Size",()=>scale+fontTarget,()=>RefreshFonts(true));
        }
        var trayFamily=Get<ComboBox>("TrayFamily");
        trayFamily.SelectionChanged+=(_,_)=>{
            if(syncing||trayFamily.SelectedIndex<0)return;
            options[Preferences.TrayFont]=trayFamily.SelectedIndex;
            Render();Save();
        };
        BindValue("TraySize",Preferences.TraySize,()=>{
            Text("TraySizeValue").Text=options[Preferences.TraySize]+"%";
            Render();
        });
        Bind("Text",Preferences.TextFont,Preferences.TextSize);
        Bind("Number",Preferences.NumberFont,Preferences.NumberSize);
    }
    void SelectFonts(int slot,bool previewChanges){
        bool wasSyncing=syncing;
        syncing=true;
        try{
            fontTarget=slot;
            var text=Get<ComboBox>("TextFamily");
            var numbers=Get<ComboBox>("NumberFamily");
            if(!fontsLoaded){
                Get<ComboBox>("TrayFamily").ItemsSource=Typefaces.Names;
                text.ItemsSource=Typefaces.Names;numbers.ItemsSource=Typefaces.Names;
                fontsLoaded=true;
            }
            Get<ComboBox>("TrayFamily").SelectedIndex=options[Preferences.TrayFont];
            Get<Slider>("TraySize").Value=options[Preferences.TraySize];
            Text("TraySizeValue").Text=options[Preferences.TraySize]+"%";
            text.SelectedIndex=options[Preferences.TextFont+slot];
            numbers.SelectedIndex=options[Preferences.NumberFont+slot];
            Get<Slider>("TextSize").Value=options[Preferences.TextSize+slot];
            Get<Slider>("NumberSize").Value=options[Preferences.NumberSize+slot];
            for(int i=0;i<4;i++)Btn("FontTarget"+i).Background=i==slot?Selected:Brushes.Transparent;
        }finally{syncing=wasSyncing;}
        RefreshFonts(previewChanges);
    }
    void RefreshFonts(bool show){
        var type=Lettering.Read(options,fontTarget);
        Text("TextSizeValue").Text=type.TextPercent+"%";
        Text("NumberSizeValue").Text=type.DigitPercent+"%";
        type.Style(Text("SampleText"),20);
        type.Style(Text("SampleNumber"),20,true);
        if(!show)return;
        if(fontTarget==0)ApplyMainFonts();
        if(Showing)ShowSize(fontTarget);
    }
    void ApplyMainFonts(){
        var type=Lettering.Read(options,0);
        type.Style(Text("Brand"),18);
        type.Mixed(Text("Product"),model.DisplayTitle,22);
        foreach(var label in labels)label.SetType(type);
        ApplyEditorType(type);
    }
}
