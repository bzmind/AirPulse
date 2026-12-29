using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Point=System.Windows.Point;

namespace AirPulse;

// Desktop reads (including tiny CopyFromScreen patches) can briefly suppress
// the live host backdrop. Inspect only our controls HWND, never the desktop.
// All UI geometry is resolved on the dispatcher. The worker receives values
// only and returns two health indicators, never an image.
internal readonly record struct FrameCheck(IntPtr Child,int Width,int Height,
                                            Rectangle Mark,Rectangle Left,Rectangle Right)
{
    [StructLayout(LayoutKind.Sequential)]struct Bounds { public int L,T,R,B; }
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Bounds area);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref System.Drawing.Point origin);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);

    internal static FrameCheck For(HwndSource child,FrameworkElement? mark,FrameworkElement? left,FrameworkElement? right){
        if(child.IsDisposed||child.RootVisual==null)return default;
        var h=child.Handle;
        var origin=new System.Drawing.Point();
        if(!GetClientRect(h,out var area)||!ClientToScreen(h,ref origin))return default;
        int width=area.R,height=area.B;
        if(width<=0||height<=0||(long)width*height>16000000)return default;
        Rectangle Locate(FrameworkElement? element,bool logo=false){
            if(element==null||!element.IsVisible||PresentationSource.FromVisual(element)!=child)return default;
            var a=element.PointToScreen(new Point());
            var b=element.PointToScreen(new Point(element.ActualWidth,element.ActualHeight));
            var rect=Rectangle.FromLTRB((int)Math.Floor(a.X)-origin.X,(int)Math.Floor(a.Y)-origin.Y,
                                        (int)Math.Ceiling(b.X)-origin.X,(int)Math.Ceiling(b.Y)-origin.Y);
            if(rect.Width<12||rect.Height<(logo?12:7)||rect.Width>300||rect.Height>200||
               rect.Left<0||rect.Top<0||rect.Right>width||rect.Bottom>height)return default;
            if(!logo)return rect;
            return new Rectangle(rect.Left+rect.Width/2-5,rect.Top+rect.Height/2-2,10,5);
        }
        return new FrameCheck(h,width,height,Locate(mark,true),Locate(left),Locate(right));
    }
    internal bool Empty=>Mark.IsEmpty&&Left.IsEmpty&&Right.IsEmpty;
    internal (bool? Black,bool? Battery) Read(){
        if(Empty||GetWindowThreadProcessId(Child,out var pid)==0||pid!=GetCurrentProcessId())return default;
        try{
            using var image=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using(var graphics=Graphics.FromImage(image)){
                var dc=graphics.GetHdc();
                try{
                    const uint clientOnly=1,renderFullContent=2;
                    if(!PrintWindow(Child,dc,clientOnly|renderFullContent))return default;
                }finally{graphics.ReleaseHdc(dc);}
            }
            bool HasInk(Rectangle r,bool logo){
                int color=0;
                for(int y=r.Top;y<r.Bottom;y++)for(int x=r.Left;x<r.Right;x++){
                    var p=image.GetPixel(x,y);
                    if(logo){
                        if(Math.Max(p.R,Math.Max(p.G,p.B))>35)return true;
                    }else if(Math.Max(p.R,p.G)-Math.Min(p.B,Math.Min(p.R,p.G))>44&&++color>=3)return true;
                }
                return false;
            }
            bool? black=Mark.IsEmpty?null:!HasInk(Mark,true);
            // Each expected meter must be present, even when the other is healthy.
            bool? battery=Left.IsEmpty&&Right.IsEmpty?null:
                (Left.IsEmpty||HasInk(Left,false))&&(Right.IsEmpty||HasInk(Right,false));
            return (black,battery);
        }catch(Exception e)when(e is ArgumentException or ExternalException or InvalidOperationException or OutOfMemoryException){
            // A failed inspection isn't evidence of a lost frame.
            RenderTrace.Error("controls check",e);
            return default;
        }
    }
}
