using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AirPulse;

// Synchronous presentation for a layered child whose asynchronous WPF target
// stopped updating. The same visual tree continues to handle input and animation.
internal sealed class DirectFrame : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Info {
        public int Size,Width,Height;
        public short Planes,Bits;
        public int Compression,Bytes,X,Y,Used,Important;
    }
    [StructLayout(LayoutKind.Sequential)] struct Pair { public int X,Y; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Info info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr screen,IntPtr destination,ref Pair size,IntPtr source,ref Pair origin,uint key,ref uint blend,uint flags);
    IntPtr dc,dib,bits,previous;
    RenderTargetBitmap? image;
    internal void Snapshot(string path){
        var encode=new PngBitmapEncoder();
        encode.Frames.Add(BitmapFrame.Create(image!));
        using var file=System.IO.File.Create(path);
        encode.Save(file);
    }
    public void Dispose(){
        if(previous!=IntPtr.Zero)SelectObject(dc,previous);
        if(dib!=IntPtr.Zero)DeleteObject(dib);
        if(dc!=IntPtr.Zero)DeleteDC(dc);
        dc=dib=bits=previous=IntPtr.Zero;image=null;
    }
    internal void Present(IntPtr hwnd,FrameworkElement visual,int width,int height,DpiScale dpi){
        if(width<1||height<1||width*(long)height>16000000)return;
        if(image==null||image.PixelWidth!=width||image.PixelHeight!=height||Math.Abs(image.DpiX-dpi.PixelsPerInchX)>.01){
            Dispose();
            var info=new Info{Size=40,Width=width,Height=-height,Planes=1,Bits=32};
            dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)throw new InvalidOperationException();
            dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
            if(dib==IntPtr.Zero||bits==IntPtr.Zero)throw new InvalidOperationException();
            previous=SelectObject(dc,dib);
            if(previous==IntPtr.Zero)throw new InvalidOperationException();
            image=new RenderTargetBitmap(width,height,dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
        }
        image.Clear();
        image.Render(visual);
        image.CopyPixels(Int32Rect.Empty,bits,width*height*4,width*4);
        var size=new Pair{X=width,Y=height};var origin=new Pair();
        uint blend=0x01ff0000; // AC_SRC_OVER, constant alpha 255, AC_SRC_ALPHA
        if(!UpdateLayeredWindow(hwnd,IntPtr.Zero,IntPtr.Zero,ref size,dc,ref origin,0,ref blend,2))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
