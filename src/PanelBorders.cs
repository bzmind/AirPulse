using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace AirPulse;

internal sealed partial class Panel
{
    int borderTarget;
    bool updatingColor;
    int BorderArgb=>options[Preferences.BorderColor+borderTarget];
    sealed class DialogHost : Forms.IWin32Window
    {
        public IntPtr Handle {get;}
        internal DialogHost(Window owner)=>Handle=new WindowInteropHelper(owner).Handle;
    }
    void InitBorders(){
        BindValue("Round",()=>Preferences.MainRound+borderTarget,RefreshBorder);
        BindValue("StrokeSize",()=>Preferences.BorderWidth+borderTarget,RefreshBorder);
        Get<Border>("DefaultChip").Background=new SolidColorBrush(WindowCorners.ColorOf(Preferences.DefaultColor));
        Text("DefaultHex").Text=$"#{Preferences.DefaultColor:X8}";
        Btn("DefaultBorder").Click+=(_,_)=>SetBorderColor(Preferences.DefaultColor);
        Btn("ChooseBorder").Click+=(_,_)=>{
            EndPreview();
            using var picker=new Forms.ColorDialog{FullOpen=true,AnyColor=true,
                Color=System.Drawing.Color.FromArgb(BorderArgb)};
            if(picker.ShowDialog(new DialogHost(this))==Forms.DialogResult.OK)SetBorderColor(picker.Color.ToArgb());
        };
        var hex=Get<TextBox>("ColorHex");
        hex.GotKeyboardFocus+=(_,_)=>hex.SelectAll();
        hex.LostKeyboardFocus+=(_,_)=>CommitColor();
        hex.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;CommitColor();hex.SelectAll();}
            if(e.Key==Key.Escape){e.Handled=true;ShowColor();hex.SelectAll();}
        };
        void CommitColor(){
            if(syncing||updatingColor)return;
            string code=hex.Text.Trim();
            if(code.StartsWith("#"))code=code.Substring(1);
            if(code.Length==6)code="FF"+code;
            if(code.Length==8&&int.TryParse(code,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int value)&&value!=BorderArgb)
                SetBorderColor(value);
            else ShowColor();
        }
    }
    void ShowColor(){
        updatingColor=true;
        Get<TextBox>("ColorHex").Text=$"#{BorderArgb:X8}";
        Get<Border>("ColorChip").Background=new SolidColorBrush(WindowCorners.ColorOf(BorderArgb));
        updatingColor=false;
    }
    void SetBorderColor(int value){
        options[Preferences.BorderColor+borderTarget]=value;
        ShowColor();RefreshBorder();Save();
    }
    void SelectBorder(int index,bool show){
        bool wasSyncing=syncing;
        syncing=true;
        try{
            borderTarget=index;
            for(int i=0;i<4;i++)Btn("Target"+i).Background=i==index?Selected:Brushes.Transparent;
            Get<Slider>("Round").Value=options[Preferences.MainRound+index];
            Get<Slider>("StrokeSize").Value=options[Preferences.BorderWidth+index];
            ShowColor();
        }finally{syncing=wasSyncing;}
        RefreshBorder(show);
    }
    void RefreshBorder()=>RefreshBorder(true);
    void RefreshBorder(bool show){
        Text("RoundValue").Text=options[Preferences.MainRound+borderTarget].ToString();
        Text("WidthValue").Text=options[Preferences.BorderWidth+borderTarget].ToString();
        if(!show)return;
        if(borderTarget==0)Apply();
        if(Showing)ShowSize(borderTarget);
    }
}
