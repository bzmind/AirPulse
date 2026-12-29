using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Diagnostics;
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
    internal bool Invisible=>!host.IsVisible||host is Panel p&&p.FrameRegion.Masked||Cloaked;
    bool Cover(){
        if(host is Panel p&&p.FrameRegion.Mask(hwnd))return true;
        return Cloak(1);
    }
    bool Uncover(){
        if(host is Panel p){
            if(!p.FrameRegion.Reveal(hwnd))return false;
            if(!Cloaked)return true;
        }
        return Cloak(0)||!Cloaked;
    }
    readonly Window host;
    readonly FrameworkElement root;
    readonly Func<Surface?> surface;
    readonly DispatcherTimer frameWatch;
    long lastFrame;
    int requests;
    bool submitted;
    IntPtr hwnd;
    int ticket;
    bool closed,parked;
    Action? ready;
    internal bool Waiting=>ready!=null;
    long started;
    internal bool Stalled=>(Waiting||Entering||Leaving)&&
        System.Diagnostics.Stopwatch.GetTimestamp()-started>2*System.Diagnostics.Stopwatch.Frequency;
    internal bool Parked=>parked;
    internal int Presentations {get;private set;}
    internal int LastFlush {get;private set;}
    internal bool Cloaked=>hwnd!=IntPtr.Zero&&DwmGetWindowAttribute(hwnd,14,out var mask,4)==0&&(mask&1)!=0;
    internal FirstFrame(Window window,FrameworkElement content,Func<Surface?> surface){
        host=window;root=content;this.surface=surface;
        frameWatch=new DispatcherTimer(DispatcherPriority.Background,host.Dispatcher);
        frameWatch.Tick+=Watch;
        host.IsVisibleChanged+=(_,_)=>{if(!host.IsVisible)Cancel();};
        host.Closed+=(_,_)=>{closed=true;Cancel();};
    }
    // Observe the actual WPF frame stream. When the dispatcher is alive but
    // vsync scheduling has stopped, request another pass via the public event.
    // Avoid MediaContext.CompleteRender: it drains the shared WPF render channel.
    void StartWatch(){
        StopWatch();
        lastFrame=Stopwatch.GetTimestamp();
        frameWatch.Interval=TimeSpan.FromMilliseconds(80);
        CompositionTarget.Rendering+=Frame;
        frameWatch.Start();
    }
    void StopWatch(){
        frameWatch.Stop();
        CompositionTarget.Rendering-=Frame;
        requests=0;
    }
    void Frame(object? sender,EventArgs args){
        lastFrame=Stopwatch.GetTimestamp();
    }
    void Watch(object? sender,EventArgs args){
        if(closed||parked||!host.IsVisible){StopWatch();return;}
        var elapsed=(Stopwatch.GetTimestamp()-lastFrame)*1000.0/Stopwatch.Frequency;
        if(elapsed<(requests==0?75:14)){
            if(requests!=0){
                Trace($"normal cadence restored after {requests} requests");
                requests=0;frameWatch.Interval=TimeSpan.FromMilliseconds(80);
            }
            return;
        }
        if(++requests==1){
            Trace($"frame gap {elapsed:F0}ms");
            frameWatch.Interval=TimeSpan.FromMilliseconds(16);
        }
        CompositionTarget.Rendering-=Frame;
        CompositionTarget.Rendering+=Frame;
        root.InvalidateVisual();
    }
    void Trace(string step){
        if(host is Panel)RenderTrace.Log($"frame={ticket} {step} opacity={root.Opacity} parked={parked}");
    }
    bool Cloak(int value){
        if(hwnd==IntPtr.Zero)return false;
        int hr=DwmSetWindowAttribute(hwnd,13,ref value,4);
        Trace($"cloak={value} hr={hr:X8}");
        return hr==0;
    }
    void Prepare(Action place,double opacity){
        Cancel();
        hwnd=new WindowInteropHelper(host).EnsureHandle();
        int yes=1;DwmSetWindowAttribute(hwnd,3,ref yes,4);
        bool covered=Cover();
        EnableWindow(hwnd,true);
        root.BeginAnimation(UIElement.OpacityProperty,null);
        // Keep 3D geometry renderable while covered: WPF can skip a zero-alpha subtree.
        // The main window must be complete on the first submitted frame.
        // Its visibility is controlled by the HWND, independent of the WPF animation clock.
        root.Opacity=host is Panel?1:covered?opacity:.01;
        Trace("prepare");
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
        if(host is Panel)motion=false;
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
        if(host is Panel||Waiting){Finish();return;}
        Transition(false,motion,Finish);
    }
    internal void Warm(Action place){
        if(closed||host.IsVisible)return;
        Prepare(place,1);
        Park();
        if(host is Panel&&surface() is Surface material)Prime(material);
    }
    async void Prime(Surface material){
        // Do the initial composition commit during hidden startup. This
        // never changes window visibility or reveals a stale first frame.
        try{await material.CommitAsync();}
        catch(Exception e)when(e is COMException or InvalidOperationException or OperationCanceledException){
            RenderTrace.Error("backdrop warmup",e);
        }
    }
    internal void Park(){
        ++revision;Cancel();parked=true;Leaving=Entering=false;
        if(!Cover()&&host.IsVisible)host.Hide();
        if(host is Panel)surface()?.ParkGlass();
        if(hwnd!=IntPtr.Zero)EnableWindow(hwnd,false);
        root.BeginAnimation(UIElement.OpacityProperty,null);
        slide.BeginAnimation(TranslateTransform.YProperty,null);
    }
    internal void Show(Action place,Action reveal,bool fade=false){
        if(closed)return;
        parked=false;
        Prepare(place,fade?.015:1);
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        StartWatch();
        // A previously committed backdrop at the same bounds is already
        // ready. Still submit fresh WPF content and wait for DWM on every open.
        submitted=surface()?.Prepared==true;
        ready=reveal;
        CompositionTarget.Rendering+=Rendered;
    }
    internal void RevealPlain(Action place){
        ++revision;Cancel();parked=Leaving=Entering=false;
        slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=0;
        root.BeginAnimation(UIElement.OpacityProperty,null);root.Opacity=1;
        EnableWindow(hwnd,true);
        if(!host.IsVisible)host.Show();
        StartWatch();
        place();host.UpdateLayout();root.UpdateLayout();root.InvalidateVisual();
        if(!Uncover())Trace("native reveal failed");
    }
    void Rendered(object? sender,EventArgs args){
        // Rendering fires before submission. Observe the next pass before
        // synchronizing the separate glass composition target with DWM.
        if(!submitted){
            submitted=true;
            Trace("first render pass");
            return;
        }
        CompositionTarget.Rendering-=Rendered;
        Trace("rendered");
        int n=ticket;
        // Run after WPF has returned from the render pass and submitted changes.
        host.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>Commit(n)));
    }
    bool Active(int n)=>!closed&&!parked&&ticket==n&&ready!=null&&host.IsVisible;
    async void Commit(int n){
        if(!Active(n))return;
        try{
            Trace("WPF submitted");
            var glass=surface();
            if(glass!=null)await glass.CommitAsync(host is Panel);
            Trace("composition committed");
        }catch(Exception e)when(e is COMException||e is InvalidOperationException||e is OperationCanceledException){
            RenderTrace.Error("commit",e);
            if(Active(n))Retry();
            return;
        }
        if(!Active(n))return;
        // DwmFlush blocks up to the compositor's next Present. Keep input responsive.
        int result=await Task.Run(()=>DwmFlush());
        if(!Active(n))return;
        LastFlush=result;Trace($"flush hr={result:X8}");
        if(result<0||!Uncover()){
            // Do not open on a failed present. Wait for a new rendering submission.
            Retry();return;
        }
        var callback=ready;
        ready=null;Presentations++;Trace("presented");
        callback?.Invoke();
    }
    void Retry(){
        root.InvalidateVisual();CompositionTarget.Rendering+=Rendered;
    }
    internal void Cancel(){
        StopWatch();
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
