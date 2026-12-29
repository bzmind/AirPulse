using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
namespace AirPulse;

internal sealed class Surface : IDisposable
{
    [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margin margin);
    [StructLayout(LayoutKind.Sequential)]struct Margin{ public int L,R,T,B; }
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    HwndSource child;
    readonly Backdrop? backdrop;
    internal bool Glass=>backdrop!=null;
    int revision=1,committed;
    System.Drawing.Rectangle committedBounds;
    internal bool Prepared=>host is Panel&&Glass&&revision==committed&&WindowLayout.Rect(host)==committedBounds;
    readonly Window host;
    // The desktop brush supplies the blur. DWM must also honor the
    // transparent pixels of the entire WPF host, including at activation.
    static int ExtendFrame(IntPtr hwnd,bool glass){
        var margin=new Margin{L=glass?-1:0};
        return DwmExtendFrameIntoClientArea(hwnd,ref margin);
    }
    internal void RestoreFrame(IntPtr hwnd){
        if(!Glass)return;
        int hr=ExtendFrame(hwnd,true);
        RenderTrace.Log($"glass frame hr={hr:X8}");
    }
    internal Surface(Window host,FrameworkElement content,bool glass=true){
        this.host=host;
        var hwnd=new WindowInteropHelper(host).Handle;
        int hr=ExtendFrame(hwnd,glass);
        if(glass)Marshal.ThrowExceptionForHR(hr);
        HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor=glass?Colors.Transparent:Colors.Black;
        if(glass)backdrop=new Backdrop(hwnd);
        try{
            child=CreateChild(hwnd);
            host.Content=null;
            child.RootVisual=content;
        }catch{
            child?.Dispose();backdrop?.Dispose();throw;
        }
        host.SizeChanged+=Resize;
        host.DpiChanged+=Dpi;
        Resize(null,null);
    }
    HwndSource CreateChild(IntPtr hwnd){
        var source=new HwndSource(new HwndSourceParameters("AirPulse controls"){
            ParentWindow=hwnd,WindowStyle=0x50000000,UsesPerPixelTransparency=Glass,
            PositionX=0,PositionY=0,Width=(int)host.Width,Height=(int)host.Height});
        if(!Glass)source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
        source.CompositionTarget.BackgroundColor=Glass?Colors.Transparent:Colors.Black;
        if(host is Panel)RenderTrace.Log($"child={source.Handle} mode={source.CompositionTarget.RenderMode} glass={Glass}");
        return source;
    }
    // A lost layered bitmap can leave both HWNDs visible with correct bounds.
    // A hit on the host through the solid header proves the child is missing.
    // Ignore a different top-level window covering the app.
    internal bool Missing(FrameworkElement header){
        if(child.IsDisposed||child.RootVisual==null)return true;
        if(!header.IsVisible||header.ActualWidth<8||header.ActualHeight<4||
           PresentationSource.FromVisual(header)!=child)return true;
        var parent=new WindowInteropHelper(host).Handle;
        for(int i=1;i<=3;i++){
            var p=header.PointToScreen(new Point(header.ActualWidth*i/4,header.ActualHeight/2));
            if(WindowFromPoint(new System.Drawing.Point((int)p.X,(int)p.Y))!=parent)return false;
        }
        return true;
    }
    internal FrameCheck Check(FrameworkElement? mark,FrameworkElement? left,FrameworkElement? right)=>
        FrameCheck.For(child,mark,left,right);
    internal void Publish(DirectFrame frame,FrameworkElement visual){
        var dpi=VisualTreeHelper.GetDpi(host);
        frame.Present(child.Handle,visual,(int)Math.Round(host.Width*dpi.DpiScaleX),(int)Math.Round(host.Height*dpi.DpiScaleY),dpi);
    }
    internal void Rebuild(FrameworkElement content){
        var fresh=CreateChild(new WindowInteropHelper(host).Handle);
        var old=child;
        if(!old.IsDisposed)old.RootVisual=null;
        try{fresh.RootVisual=content;}
        catch{
            fresh.Dispose();
            if(!old.IsDisposed)old.RootVisual=content;
            throw;
        }
        revision++;
        child=fresh;
        old.Dispose();
        Resize(null,null);
    }
    void Dpi(object sender,DpiChangedEventArgs e)=>host.Dispatcher.BeginInvoke(new Action(()=>Resize(null,null)));
    void Resize(object? sender,SizeChangedEventArgs? e){
        if(child.IsDisposed)return;
        revision++;
        var dpi=VisualTreeHelper.GetDpi(host);
        SetWindowPos(child.Handle,IntPtr.Zero,0,0,(int)Math.Round(host.Width*dpi.DpiScaleX),(int)Math.Round(host.Height*dpi.DpiScaleY),20);
    }
    internal void Clip(float width,float height,float radius){revision++;backdrop?.Clip(width,height,radius);}
    internal void AddHook(HwndSourceHook hook)=>child.AddHook(hook);
    internal void ParkGlass()=>backdrop?.Park();
    internal async System.Threading.Tasks.Task CommitAsync(bool force=false){
        if(backdrop==null||(!force&&Prepared))return;
        if(force)backdrop.Prepare();
        int pending=revision;
        var bounds=WindowLayout.Rect(host);
        await backdrop.CommitAsync();
        if(revision==pending){committed=pending;committedBounds=bounds;}
    }
    internal void Set(double blur,double acrylic){revision++;backdrop?.Set(blur,acrylic);}
    public void Dispose(){
        host.SizeChanged-=Resize;host.DpiChanged-=Dpi;
        if(!child.IsDisposed)child.RootVisual=null;
        child.Dispose();backdrop?.Dispose();
    }
}
