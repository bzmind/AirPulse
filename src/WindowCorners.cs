using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AirPulse;

// Clip the actual HWND (including the backdrop and hit area), not just the WPF border.
internal sealed class WindowCorners
{
    [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int x,int y,int right,int bottom,int width,int height);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int x,int y,int right,int bottom);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool repaint);
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    internal static double Radius(int round,double height)=>Math.Min(40,height*.175)*round/100;
    internal static Color ColorOf(int argb)=>Color.FromArgb((byte)(argb>>24),(byte)(argb>>16),(byte)(argb>>8),(byte)argb);
    internal static void Paint(System.Windows.Controls.Border outline,int[] options,int index,double radius){
        int width=options[Preferences.BorderWidth+index];
        var color=ColorOf(options[Preferences.BorderColor+index]);
        outline.BorderThickness=new Thickness(width);
        outline.CornerRadius=new CornerRadius(Math.Max(0,radius-width*.5));
        if(outline.BorderBrush is not SolidColorBrush brush||brush.Color!=color){
            var fill=new SolidColorBrush(color);fill.Freeze();
            outline.BorderBrush=fill;
        }
    }
    // Keep the main HWND registered and fully opaque. An empty window
    // region excludes both the glass and controls from display and hit tests
    // without suspending either composition target via DWMWA_CLOAK.
    internal bool Masked {get;private set;}
    int width,height,diameter;
    static bool Assign(IntPtr hwnd,IntPtr region){
        if(SetWindowRgn(hwnd,region,true)!=0)return true; // Windows owns it
        if(region!=IntPtr.Zero)DeleteObject(region);
        return false;
    }
    internal bool Mask(IntPtr hwnd){
        if(Masked)return true;
        var empty=CreateRectRgn(0,0,0,0);
        return Masked=empty!=IntPtr.Zero&&Assign(hwnd,empty);
    }
    internal bool Reveal(IntPtr hwnd){
        if(!Masked)return true;
        if(!Shape(hwnd,width,height,diameter))return false;
        Masked=false;
        return true;
    }
    static bool Shape(IntPtr hwnd,int w,int h,int d){
        if(d<=1)return Assign(hwnd,IntPtr.Zero);
        var region=CreateRoundRectRgn(0,0,w+1,h+1,d,d);
        return region!=IntPtr.Zero&&Assign(hwnd,region);
    }
    internal static void Apply(Window host,FrameworkElement root,double radius,Surface? surface){
        var hwnd=new WindowInteropHelper(host).Handle;
        double scale=root.LayoutTransform.Value.M11;
        if(hwnd==IntPtr.Zero||double.IsNaN(root.Width)||double.IsNaN(root.Height))return;
        var dpi=VisualTreeHelper.GetDpi(host);
        int w=(int)Math.Round(host.Width*dpi.DpiScaleX),h=(int)Math.Round(host.Height*dpi.DpiScaleY);
        double pixels=scale*dpi.DpiScaleX;
        // The system region is binary. Keep it outside the fractional edge
        // so Composition and WPF can blend all partially covered pixels.
        int d=(int)Math.Max(0,Math.Floor(2*radius*pixels)-(surface?.Glass==true?12:0));
        // A new compositor needs its own clip even at identical window bounds.
        var key=(w,h,pixels,radius,root.Width,root.Height,surface);
        if(Equals(root.GetValue(ShapeKey),key))return;
        surface?.Clip((float)(root.Width*pixels),(float)(root.Height*pixels),(float)(radius*pixels));
        int square=1,none=-2;
        DwmSetWindowAttribute(hwnd,33,ref square,4);
        DwmSetWindowAttribute(hwnd,34,ref none,4);
        var mask=(host as Panel)?.FrameRegion;
        if(mask!=null){mask.width=w;mask.height=h;mask.diameter=d;}
        if(mask?.Masked!=true&&!Shape(hwnd,w,h,d))return;
        root.SetValue(ShapeKey,key);
        var clip=new RectangleGeometry(new Rect(0,0,root.Width,root.Height),radius,radius);
        clip.Freeze();root.Clip=clip;
    }
    static readonly DependencyProperty ShapeKey=DependencyProperty.RegisterAttached("ShapeKey",typeof(object),typeof(WindowCorners));
}
