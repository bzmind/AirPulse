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
    readonly Window host;
    internal Surface(Window host,FrameworkElement content,bool glass=true){
        this.host=host;
        var hwnd=new WindowInteropHelper(host).Handle;
        var m=new Margin{L=glass?-1:0};
        DwmExtendFrameIntoClientArea(hwnd,ref m);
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
    // Hit testing alone cannot distinguish a valid child from an opaque black
    // bitmap. Sample only the interior of the fixed white-on-black app mark.
    // Skip covered, moving, tiny and off-screen marks. Never retain the pixels.
    internal bool BlackMark(FrameworkElement mark){
        if(child.IsDisposed||!mark.IsVisible||mark.ActualWidth<1)return false;
        var a=mark.PointToScreen(new Point(0,0));
        var b=mark.PointToScreen(new Point(mark.ActualWidth,mark.ActualHeight));
        if(b.X-a.X<12||b.Y-a.Y<12)return false;
        int x=(int)Math.Round((a.X+b.X)*.5)-5,y=(int)Math.Round((a.Y+b.Y)*.5)-2;
        foreach(int dx in new[]{0,5,9})
            if(WindowFromPoint(new System.Drawing.Point(x+dx,y+2))!=child.Handle)return false;
        try{
            using var patch=new System.Drawing.Bitmap(10,5);
            using(var g=System.Drawing.Graphics.FromImage(patch))
                g.CopyFromScreen(x,y,0,0,patch.Size,System.Drawing.CopyPixelOperation.SourceCopy);
            for(int j=0;j<5;j++)for(int i=0;i<10;i++){
                var p=patch.GetPixel(i,j);
                if(p.R>35||p.G>35||p.B>35)return false;
            }
            return true;
        }catch(System.ComponentModel.Win32Exception){return false;}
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
        child=fresh;
        old.Dispose();
        Resize(null,null);
    }
    void Dpi(object sender,DpiChangedEventArgs e)=>host.Dispatcher.BeginInvoke(new Action(()=>Resize(null,null)));
    void Resize(object? sender,SizeChangedEventArgs? e){
        if(child.IsDisposed)return;
        var dpi=VisualTreeHelper.GetDpi(host);
        SetWindowPos(child.Handle,IntPtr.Zero,0,0,(int)Math.Round(host.Width*dpi.DpiScaleX),(int)Math.Round(host.Height*dpi.DpiScaleY),20);
    }
    internal void Clip(float width,float height,float radius)=>backdrop?.Clip(width,height,radius);
    internal void AddHook(HwndSourceHook hook)=>child.AddHook(hook);
    internal System.Threading.Tasks.Task CommitAsync()=>backdrop?.CommitAsync()??System.Threading.Tasks.Task.CompletedTask;
    internal void Set(double blur,double acrylic)=>backdrop?.Set(blur,acrylic);
    public void Dispose(){
        host.SizeChanged-=Resize;host.DpiChanged-=Dpi;
        if(!child.IsDisposed)child.RootVisual=null;
        child.Dispose();backdrop?.Dispose();
    }
}
