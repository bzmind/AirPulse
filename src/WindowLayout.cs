using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Reflection;
using System.Threading.Tasks;
using Rectangle=System.Drawing.Rectangle;

namespace AirPulse;

internal static class WindowLayout
{
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Bounds rect);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    internal static Rectangle Rect(Window host){
        GetWindowRect(new WindowInteropHelper(host).Handle,out var r);
        return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    internal static void Move(Window host,int x,int y)=>
        SetWindowPos(new WindowInteropHelper(host).Handle,IntPtr.Zero,x,y,0,0,0x15);

    // All layout is in the original design coordinates. Only the outer pixel
    // extent is rounded up. Screen offsets are intentionally never scaled.
    internal static double Size(Window host,FrameworkElement content,double width,double height,
                                double requested,Rectangle area,int margin=0){
        var dpi=VisualTreeHelper.GetDpi(host);
        double fit=Math.Min((area.Width-2*margin)/(width*dpi.DpiScaleX),(area.Height-2*margin)/(height*dpi.DpiScaleY));
        double factor=Math.Min(requested,fit);
        content.Width=width;content.Height=height;
        content.HorizontalAlignment=HorizontalAlignment.Left;
        content.VerticalAlignment=VerticalAlignment.Top;
        content.UseLayoutRounding=false;
        if(content.LayoutTransform is not ScaleTransform current||Math.Abs(current.ScaleX-factor)>.000001)
            content.LayoutTransform=new ScaleTransform(factor,factor);
        host.Width=Math.Ceiling(width*factor*dpi.DpiScaleX)/dpi.DpiScaleX;
        host.Height=Math.Ceiling(height*factor*dpi.DpiScaleY)/dpi.DpiScaleY;
        content.UpdateLayout();
        return factor;
    }
}

// WPF submits its child HWND and the acrylic compositor submits the parent.
// A rendering callback is a submission point, not a presentation fence.
internal sealed class FirstFrame
{
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    [DllImport("user32.dll")]static extern bool EnableWindow(IntPtr hwnd,bool enabled);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    readonly Window host;
    readonly FrameworkElement root;
    readonly Func<Surface?> surface;
    readonly Action? completeRender;
    IntPtr hwnd;
    int ticket;
    bool closed,parked;
    Action? ready;
    internal bool Waiting=>ready!=null;
    long started;
    internal bool Stalled=>(Waiting||Entering||Leaving)&&
        System.Diagnostics.Stopwatch.GetTimestamp()-started>2*System.Diagnostics.Stopwatch.Frequency;
    internal bool Parked=>parked;
    internal bool HasRenderFence=>completeRender!=null;
    internal int Presentations {get;private set;}
    internal int LastFlush {get;private set;}
    internal bool Cloaked=>hwnd!=IntPtr.Zero&&DwmGetWindowAttribute(hwnd,14,out var mask,4)==0&&(mask&1)!=0;
    internal FirstFrame(Window window,FrameworkElement content,Func<Surface?> surface){
        host=window;root=content;this.surface=surface;
        completeRender=FindRenderFence(host.Dispatcher);
        host.IsVisibleChanged+=(_,_)=>{if(!host.IsVisible)Cancel();};
        host.Closed+=(_,_)=>{closed=true;Cancel();};
    }
    // Framework 4.8 has no public WPF present callback. CompleteRender drains
    // pending interlocked presents and synchronizes the WPF render channel.
    static Action? FindRenderFence(Dispatcher dispatcher){
        try{
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public;
            var type=typeof(CompositionTarget).Assembly.GetType("System.Windows.Media.MediaContext");
            var context=type?.GetMethod("From",flags|BindingFlags.Static)?.Invoke(null,new object[]{dispatcher});
            var method=type?.GetMethod("CompleteRender",flags|BindingFlags.Instance);
            return context==null||method==null?null:(Action)Delegate.CreateDelegate(typeof(Action),context,method);
        }catch(Exception){return null;}
    }
    bool Cloak(int value)=>hwnd!=IntPtr.Zero&&DwmSetWindowAttribute(hwnd,13,ref value,4)==0;
    void Prepare(Action place,double opacity){
        Cancel();
        hwnd=new WindowInteropHelper(host).EnsureHandle();
        int yes=1;DwmSetWindowAttribute(hwnd,3,ref yes,4);
        bool covered=Cloak(1);
        EnableWindow(hwnd,true);
        root.BeginAnimation(UIElement.OpacityProperty,null);
        // Keep 3D geometry renderable while cloaked: WPF can skip a zero-alpha subtree.
        root.Opacity=covered?opacity:.01;
        place();
        if(!host.IsVisible){host.Show();place();}
        host.UpdateLayout();root.UpdateLayout();root.InvalidateVisual();
    }
    readonly TranslateTransform slide=new();
    int revision;
    internal bool Leaving {get;private set;}
    internal bool Entering {get;private set;}
    internal event Action? Revealed;
    internal bool Open=>host.IsVisible&&!Parked&&!Leaving;
    internal void Reveal(UIElement body,Action place,bool motion,Action? ready=null){
        body.RenderTransform=slide;
        bool resume=Leaving;
        Leaving=false;
        void Start(){
            Transition(true,motion,null);
            ready?.Invoke();
        }
        if(!host.IsVisible||parked)Show(place,Start,motion);
        else{
            place();
            if(resume)Start();
            else if(!Waiting)ready?.Invoke();
        }
    }
    void Transition(bool show,bool motion,Action? done){
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        int current=++revision;
        Entering=show;
        int ms=!motion?0:show?185:112;
        double y=slide.Y;
        slide.BeginAnimation(TranslateTransform.YProperty,null);
        if(motion)slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(show&&root.Opacity<.02?7:y,show?0:5,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=new CubicEase{EasingMode=show?EasingMode.EaseOut:EasingMode.EaseIn}});
        Fade(root,root.Opacity,show?1:0,ms,()=>{
            if(current!=revision)return;
            Entering=false;done?.Invoke();
            if(show)Revealed?.Invoke();
        });
    }
    internal void Dismiss(bool motion,Action stopped){
        if(!Open)return;
        Leaving=true;
        void Finish(){Park();stopped();}
        if(Waiting){Finish();return;}
        Transition(false,motion,Finish);
    }
    internal void Warm(Action place){
        if(closed||host.IsVisible)return;
        Prepare(place,1);
        Park();
    }
    internal void Park(){
        ++revision;Cancel();parked=true;Leaving=Entering=false;
        if(!Cloak(1)&&host.IsVisible)host.Hide();
        if(hwnd!=IntPtr.Zero)EnableWindow(hwnd,false);
        root.BeginAnimation(UIElement.OpacityProperty,null);
        slide.BeginAnimation(TranslateTransform.YProperty,null);
    }
    internal void Show(Action place,Action reveal,bool fade=false){
        if(closed)return;
        parked=false;
        Prepare(place,fade?.015:1);
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        ready=reveal;
        CompositionTarget.Rendering+=Rendered;
    }
    internal void RevealPlain(Action place){
        ++revision;Cancel();parked=Leaving=Entering=false;
        slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=0;
        root.BeginAnimation(UIElement.OpacityProperty,null);root.Opacity=1;
        EnableWindow(hwnd,true);
        if(!host.IsVisible)host.Show();
        place();host.UpdateLayout();root.UpdateLayout();root.InvalidateVisual();
        if(!Cloak(0)&&Cloaked){host.Hide();host.Show();Cloak(0);}
    }
    void Rendered(object? sender,EventArgs args){
        CompositionTarget.Rendering-=Rendered;
        int n=ticket;
        // Run after WPF has returned from the render pass and submitted changes.
        host.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>Commit(n)));
    }
    bool Active(int n)=>!closed&&!parked&&ticket==n&&ready!=null&&host.IsVisible;
    async void Commit(int n){
        if(!Active(n))return;
        try{
            completeRender?.Invoke();
            var glass=surface();
            if(glass!=null)await glass.CommitAsync();
        }catch(Exception e)when(e is COMException||e is InvalidOperationException||e is OperationCanceledException){
            if(Active(n))Retry();
            return;
        }
        if(!Active(n))return;
        // DwmFlush blocks up to the compositor's next Present. Keep input responsive.
        int result=await Task.Run(()=>DwmFlush());
        if(!Active(n))return;
        LastFlush=result;
        if(result<0||(!Cloak(0)&&Cloaked)){
            // Do not open on a failed present. Wait for a new rendering submission.
            Retry();return;
        }
        var callback=ready;
        ready=null;Presentations++;
        callback?.Invoke();
    }
    void Retry(){
        root.InvalidateVisual();CompositionTarget.Rendering+=Rendered;
    }
    internal void Cancel(){
        ++ticket;ready=null;
        CompositionTarget.Rendering-=Rendered;
    }
    internal static void Fade(UIElement content,double from,double to,int milliseconds,Action? finished=null){
        content.BeginAnimation(UIElement.OpacityProperty,null);
        content.Opacity=to;
        if(milliseconds==0){finished?.Invoke();return;}
        var a=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds)){
            FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=to>from?EasingMode.EaseOut:EasingMode.EaseIn}};
        if(finished!=null)a.Completed+=(_,_)=>finished();
        content.BeginAnimation(UIElement.OpacityProperty,a);
    }
}
