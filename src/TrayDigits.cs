using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AirPulse;

// Rasterize outlines at 8x, then average premultiplied samples per physical
// shell pixel. Neither the taskbar nor a color key has to rescale the glyphs.
internal static class TrayDigits
{
    const int Samples=8;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowW(string cls,string? title);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern int GetSystemMetricsForDpi(int metric,uint dpi);
    internal static int Size(){
        var taskbar=FindWindowW("Shell_TrayWnd",null);
        uint dpi=taskbar==IntPtr.Zero?0:GetDpiForWindow(taskbar);
        int n=dpi==0?0:GetSystemMetricsForDpi(49,dpi); // SM_CXSMICON
        return n is >=16 and <=128?n:Math.Max(16,System.Windows.Forms.SystemInformation.SmallIconSize.Width);
    }
    internal static Bitmap Draw(int? value,int size,int font=0,int scale=100){
        int hi=size*Samples;
        using var coverage=new Bitmap(hi,hi,PixelFormat.Format32bppPArgb);
        string text=value?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"—";
        using(var path=new GraphicsPath())
        using(var family=Resolve(font))
        using(var g=Graphics.FromImage(coverage)){
            var style=family.IsStyleAvailable(FontStyle.Bold)?FontStyle.Bold:FontStyle.Regular;
            path.AddString(text,family,(int)style,128,new PointF(0,0),StringFormat.GenericTypographic);
            var b=path.GetBounds();
            if(b.Width<=0||b.Height<=0)return Draw(value,size,0,scale);
            float w=size-1.5f;
            float maxHeight=value.HasValue?size*.84f:size*.13f;
            // Keep the top and baseline on whole pixels. A little extra
            // vertical room makes the counters in 100 readable at 16px.
            float height=Math.Min(maxHeight,w*b.Height/b.Width*(text.Length==3?1.38f:1.10f));
            height=Math.Max(2,2*(float)Math.Round(height/2));
            float factor=scale/100f;
            float sx=Math.Min((size-1f)/b.Width,Math.Min(w/b.Width,height/b.Height)*factor)*Samples;
            float sy=Math.Min(size-1f,height*factor)/b.Height*Samples;
            using var m=new Matrix(sx,0,0,sy,hi/2f-sx*(b.Left+b.Width/2),hi/2f-sy*(b.Top+b.Height/2));
            path.Transform(m);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;
            using var pen=new Pen(Color.FromArgb(160,10,10,10),Samples*1.1f){LineJoin=LineJoin.Round};
            using var fill=new SolidBrush(Tray.ChargeColor(value));
            g.DrawPath(pen,path);g.FillPath(fill,path);
        }
        var pixels=new byte[hi*hi*4];
        var bits=coverage.LockBits(new Rectangle(0,0,hi,hi),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);}finally{coverage.UnlockBits(bits);}
        var icon=new Bitmap(size,size,PixelFormat.Format32bppArgb);
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            int b=0,g=0,r=0,a=0;
            for(int j=0;j<Samples;j++){
                int pos=((y*Samples+j)*hi+x*Samples)*4;
                for(int i=0;i<Samples;i++){
                    b+=pixels[pos++];g+=pixels[pos++];r+=pixels[pos++];a+=pixels[pos++];
                }
            }
            if(a==0)continue;
            int Channel(int v)=>Math.Min(255,(v*255+a/2)/a);
            icon.SetPixel(x,y,Color.FromArgb((a+Samples*Samples/2)/(Samples*Samples),Channel(r),Channel(g),Channel(b)));
        }
        return icon;
    }
    static FontFamily Resolve(int font){
        if(font>0)try{
            var f=new FontFamily(Typefaces.Name(font));
            if(f.IsStyleAvailable(FontStyle.Bold)||f.IsStyleAvailable(FontStyle.Regular))return f;
            f.Dispose();
        }catch(ArgumentException){}
        return new FontFamily("Segoe UI");
    }
}
