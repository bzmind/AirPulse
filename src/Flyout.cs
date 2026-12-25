using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Forms=System.Windows.Forms;
using Area=System.Drawing.Rectangle;

namespace AirPulse;

internal abstract class Flyout : Window
{
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Bounds rect);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]static extern int GetWindowLongW(IntPtr window,int index);
    [DllImport("user32.dll")]static extern int SetWindowLongW(IntPtr window,int index,int value);
    readonly bool interactive;
    readonly FirstFrame first;
    protected double designHeight;
    protected double DesignWidth;
    protected virtual double Zoom=>1;
    protected virtual Area WorkArea=>Forms.Screen.PrimaryScreen.WorkingArea;
    internal bool Displayed=>first.Open;
    protected bool IsOpen=>first.Open;
    readonly int[] preferences;
    readonly int slot;
    readonly Border outline=new(){IsHitTestVisible=false};
    readonly Grid layout=new();
    protected void SetBody(UIElement body)=>layout.Children.Add(body);
    protected void Warm()=>first.Warm(Place);
    protected readonly Border frame;
    readonly Grid root=new();
    Surface? surface;
    protected virtual bool PassThrough=>false;
    IntPtr HitTest(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message!=0x84||!PassThrough)return IntPtr.Zero;
        handled=true;return new IntPtr(-1);
    }
    protected bool Motion;
    internal Grid Visual()=>root;
    internal bool HasGlass=>surface!=null;
    protected Flyout(double width,double height,bool menu,int[] preferences,int slot,bool preview=false){
        this.preferences=preferences;this.slot=slot;
        first=new FirstFrame(this,root,()=>surface);
        DesignWidth=width;designHeight=height;
        interactive=menu&&!preview;
        Width=width;Height=height;WindowStyle=WindowStyle.None;
        // Warming even an interactive menu must never take focus.
        ResizeMode=ResizeMode.NoResize;Topmost=true;ShowActivated=false;ShowInTaskbar=false;
        Background=Brushes.Transparent;UseLayoutRounding=true;
        Typefaces.Configure(root);
        TextElementStyle(root);
        // Keep the content's design size stable while reserving space for thick outlines.
        frame=new Border{Background=Ink(menu?"#CA131313":"#CC0C0C0C"),
            Child=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=layout}};
        root.Children.Add(frame);
        // Keep texture below the text on every flyout, including alerts.
        layout.Children.Add(new Border{Background=Glass.Grain(),Opacity=.016,IsHitTestVisible=false});
        root.Children.Add(outline);
        Content=root;
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            // Forcing DWM non-client rendering makes the blurred surface ignore
            // the HWND region on borderless flyouts. Use the same policy as Panel.
            SetWindowLongW(h,-20,GetWindowLongW(h,-20)|0x80|(interactive?0:0x08000000));
            HwndSource.FromHwnd(h).AddHook(HitTest);
            try{surface=new Surface(this,root);surface.AddHook(HitTest);surface.Set(46,57);}
            catch{frame.Background=Ink("#FF181818");if(Content==null&&PresentationSource.FromVisual(root)==null)Content=root;}
        };
        Closed+=(_,_)=>surface?.Dispose();
    }
    static void TextElementStyle(Grid root){
        System.Windows.Documents.TextElement.SetFontFamily(root,new FontFamily("Segoe UI Variable Text, Segoe UI"));
        System.Windows.Documents.TextElement.SetForeground(root,Brushes.White);
    }
    protected static SolidColorBrush Ink(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
    internal static (int x,int y) ByIcon(Area icon,int w,int h){
        var a=Forms.Screen.FromRectangle(icon).WorkingArea;
        int x=icon.Left+(icon.Width-w)/2,y=icon.Top-h-9;
        if(y<a.Top)y=icon.Bottom+9;
        if(y+h>a.Bottom){
            x=icon.Left-w-9>=a.Left?icon.Left-w-9:icon.Right+9;
            y=icon.Top+(icon.Height-h)/2;
        }
        return (Math.Max(a.Left,Math.Min(a.Right-w,x)),Math.Max(a.Top,Math.Min(a.Bottom-h,y)));
    }
    protected abstract (int x,int y) Location(int width,int height);
    internal (int x,int y,int width,int height) Geometry(){
        GetWindowRect(new WindowInteropHelper(this).Handle,out var r);
        return (r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top);
    }
    protected void Place(){
        var h=new WindowInteropHelper(this).Handle;
        for(int pass=0;pass<2;pass++){
            var radius=WindowCorners.Radius(preferences[Preferences.MainRound+slot],designHeight);
            layout.Width=DesignWidth-2;layout.Height=designHeight-2;
            frame.Padding=new Thickness(Math.Max(1,preferences[Preferences.BorderWidth+slot]));
            WindowCorners.Paint(outline,preferences,slot,radius);
            WindowLayout.Size(this,root,DesignWidth,designHeight,Zoom,WorkArea);
            frame.CornerRadius=new CornerRadius(radius);
            WindowCorners.Apply(this,root,radius,surface);
            var rect=Geometry();
            var pos=Location(rect.width,rect.height);
            SetWindowPos(h,new IntPtr(-1),pos.x,pos.y,0,0,0x11);
        }
    }
    protected void Reveal(bool animate){
        Motion=animate&&SystemParameters.ClientAreaAnimation;
        first.Reveal(frame.Child,Place,Motion,Shown);
        if(interactive){SetForegroundWindow(new WindowInteropHelper(this).Handle);Activate();}
    }
    protected virtual void Shown(){}
    protected virtual void Stopping(){}
    protected virtual void Stopped(){}
    internal void ParkPreview(){
        if(first.Parked||!IsVisible)return;
        Stopping();first.Park();Stopped();
    }
    internal void Dismiss(Action? after=null){
        if(!Displayed)return;
        Stopping();
        first.Dismiss(Motion,()=>{Stopped();after?.Invoke();});
    }
    internal static (int,int) Anchor(Area area,int w,int h,int pos,int dx,int dy){
        int right=area.Right-w,bottom=area.Bottom-h;
        int x=pos==0||pos==4?area.Left+16:pos==2||pos==6?right-16:area.Left+(area.Width-w)/2;
        int y=pos<3?area.Top+16:pos>3?bottom-16:area.Top+(area.Height-h)/2;
        return (Math.Max(area.Left,Math.Min(right,x+dx)),Math.Max(area.Top,Math.Min(bottom,y+dy)));
    }
}
