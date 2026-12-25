using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

namespace AirPulse;

internal sealed class TrayMenu : Flyout
{
    readonly StackPanel menu;
    readonly Button device;
    readonly TextBlock caption;
    bool connected;
    internal string? DeviceName {get;set;}
    System.Drawing.Rectangle icon;
    readonly int[] options;
    readonly bool preview;
    protected override bool PassThrough=>preview;
    protected override double Zoom=>options[Preferences.MenuScale]/1000d;
    protected override System.Drawing.Rectangle WorkArea=>Forms.Screen.FromRectangle(icon).WorkingArea;
    internal TrayMenu(Action<bool> link,Action settings,Action quit,int[] options,bool preview=false):base(238,138,true,options,2,preview){
        this.options=options;this.preview=preview;
        using var stream=Model.Resource("Menu.xaml");
        menu=(StackPanel)XamlReader.Load(stream);
        SetBody(menu);
        device=(Button)menu.FindName("Link");
        caption=(TextBlock)menu.FindName("Caption");
        caption.MaxWidth=162;caption.TextTrimming=TextTrimming.CharacterEllipsis;
        device.Click+=(_,_)=>{bool request=!connected;Dismiss(()=>link(request));};
        ((Button)menu.FindName("Settings")).Click+=(_,_)=>Dismiss(settings);
        ((Button)menu.FindName("Exit")).Click+=(_,_)=>Dismiss(quit);
        if(!preview)Deactivated+=(_,_)=>Dismiss();
        void KeyHandler(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape){e.Handled=true;Dismiss();}
            if(e.Key==Key.Up||e.Key==Key.Down){
                e.Handled=true;
                (Keyboard.FocusedElement as UIElement??device).MoveFocus(new TraversalRequest(e.Key==Key.Down?FocusNavigationDirection.Next:FocusNavigationDirection.Previous));
            }
        }
        PreviewKeyDown+=KeyHandler;menu.PreviewKeyDown+=KeyHandler;
    }
    internal void Prewarm(){
        icon=new System.Drawing.Rectangle(Forms.Cursor.Position,new System.Drawing.Size(1,1));
        Warm();
    }
    protected override (int x,int y) Location(int w,int h)=>ByIcon(icon,w,h);
    internal static CornerRadius HighlightRadius(int round,int border,double height=138,double row=39){
        double outer=WindowCorners.Radius(round,height);
        double inset=5+Math.Max(1,border);
        return new CornerRadius(Math.Min(row/2,Math.Max(outer*.45,outer-inset)));
    }
    internal void Update(bool on,bool busy){
        connected=on;device.IsEnabled=!busy;
        string target=string.IsNullOrWhiteSpace(DeviceName)?"device":DeviceName!;
        var type=Lettering.Read(options,2);
        type.Mixed(caption,busy?"Waiting for Windows…":on?"Disconnect "+target:"Disconnected · Connect",14);
        device.ToolTip=on?null:"Connect "+target;
        type.Style((TextBlock)menu.FindName("SettingsLabel"),14);
        type.Style((TextBlock)menu.FindName("ExitLabel"),14);
        double k=Math.Max(type.TextPercent,type.DigitPercent)/100d;
        double row=Math.Ceiling(39*Math.Max(.79,.48+.52*k));
        double w=238+Math.Ceiling(180*Math.Max(-.17,k-1));
        double h=21+3*row;
        bool resize=DesignWidth!=w||designHeight!=h;
        DesignWidth=w;designHeight=h;caption.MaxWidth=w-76;
        var radius=HighlightRadius(options[Preferences.MenuRound],options[Preferences.BorderWidth+2],h,row);
        foreach(var child in menu.Children)if(child is Button b){b.Tag=radius;b.Height=row;}
        if(resize&&Displayed)Place();
        ((Ellipse)menu.FindName("State")).Fill=Ink(on?"#FFFFFF":"#838383");
    }
    internal void Present(bool on,bool busy,bool motion,System.Drawing.Rectangle anchor){
        Update(on,busy);icon=anchor;Reveal(motion);
        if(preview)return;
        Dispatcher.BeginInvoke(new Action(()=>{if(IsOpen&&IsActive)Keyboard.Focus(device);}));
    }
}
