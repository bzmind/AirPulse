using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AirPulse;

internal static class Glass
{
    // One texel per physical pixel. A high-pass grain avoids visible clumps
    // and a large repeat keeps the surface even at high monitor scales.
    internal static Brush Grain(double dpi=1){
        const int n=256;
        var raw=new byte[n*n];var fine=new byte[raw.Length];
        new Random(23).NextBytes(raw);
        for(int i=0;i<raw.Length;i++){
            int mean=(raw[(i+1)&65535]+raw[(i-1)&65535]+raw[(i+n)&65535]+raw[(i-n)&65535])/4;
            fine[i]=(byte)(128+(raw[i]-mean)/2);
        }
        var image=BitmapSource.Create(n,n,96,96,PixelFormats.Gray8,null,fine,n);
        image.Freeze();
        var brush=new ImageBrush(image){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,n/dpi,n/dpi)};
        brush.Freeze();
        return brush;
    }
}
