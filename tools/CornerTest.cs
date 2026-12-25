using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;
namespace AirPulse;

internal sealed partial class Panel {
    internal void CornerSample(int cx,int cy,int scale,int stroke){
        options[Preferences.MainRound]=100;
        options[Preferences.MainScale]=scale;
        options[Preferences.BorderWidth]=stroke;
        options[Preferences.BorderColor]=stroke==10?unchecked((int)0xFFEB4021):Preferences.DefaultColor;
        Apply();
        if(!Showing)Present();else Place();
        var r=WindowLayout.Rect(this);
        WindowLayout.Move(this,cx-r.Width/2,cy-r.Height/2);
    }
    internal void FinishSample(){exiting=true;surface?.Dispose();Close();}
}

static class CornerTest {
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
    [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int x,int y,int r,int b);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr r);
    [DllImport("gdi32.dll")]static extern bool PtInRegion(IntPtr r,int x,int y);
    static void Log(string text)=>File.AppendAllText(".build/corners.txt",text+"\n");
    [STAThread] static int Main(){
        File.WriteAllText(".build/corners.txt","");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var a=Forms.Screen.PrimaryScreen.WorkingArea;
        int cx=a.Left+a.Width/2,cy=a.Top+a.Height/2;
        var anchor=new System.Drawing.Rectangle(cx-12,cy+110,24,24);
        var bg=new Window{Topmost=true,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
            Width=650,Height=540,ResizeMode=ResizeMode.NoResize,Background=Brushes.White};
        bg.Show();
        var area=WindowLayout.Rect(bg);
        WindowLayout.Move(bg,cx-area.Width/2,cy-area.Height/2);
        async void Probe(){
            try{
                var o=(int[])Preferences.Defaults.Clone();
                o[Preferences.Anchor]=3;
                var model=new Model(new Grid());
                var popup=new Popup(model,o,()=>{},_=>false);
                var card=new HoverCard(model,o);
                var menu=new TrayMenu(_=>{},()=>{},()=>{},o,true);
                menu.Prewarm();card.Prewarm();
                var sample=new Sample(0x2027,new Cell(90,false),new Cell(90,false),new Cell(30,true));
                int errors=0;
                foreach(var f in new Flyout[]{popup,card,menu}){
                    foreach(var (round,stroke,zoom) in new[]{(100,1,1000),(0,0,1000),(50,1,1000),(100,10,763),(100,0,1200)}){
                        for(int j=0;j<4;j++){
                            o[Preferences.MainRound+j]=round;
                            o[Preferences.MainScale+j]=zoom;
                            o[Preferences.BorderWidth+j]=stroke;
                            o[Preferences.BorderColor+j]=stroke==10?unchecked((int)0xFFEB4021):Preferences.DefaultColor;
                        }
                        if(f==popup)popup.Present(sample,true);
                        if(f==card)card.Present(anchor,sample,default,true);
                        if(f==menu)menu.Present(true,false,true,anchor);
                        await Task.Delay(420);
                        var b=WindowLayout.Rect(f);
                        var region=CreateRectRgn(0,0,0,0);
                        int type=GetWindowRgn(new WindowInteropHelper(f).Handle,region);
                        bool inside=PtInRegion(region,2,2);
                        DeleteObject(region);
                        var dc=GetDC(IntPtr.Zero);
                        int Read(int x,int y)=>(int)(GetPixel(dc,x,y)&255);
                        int[] values={Read(b.Left+2,b.Top+2),Read(b.Right-3,b.Top+2),Read(b.Left+2,b.Bottom-3),Read(b.Right-3,b.Bottom-3)};
                        int mid=Read(b.Left+b.Width/2,b.Top+4),outside=Read(b.Left-3,b.Top+2);
                        ReleaseDC(IntPtr.Zero,dc);
                        if(round==100){
                            // Inspect only the test window's first 55x55 device pixels.
                            using var patch=new System.Drawing.Bitmap(55,55);
                            using(var g=System.Drawing.Graphics.FromImage(patch))
                                g.CopyFromScreen(b.Left,b.Top,0,0,patch.Size);
                            using var enlarged=new System.Drawing.Bitmap(330,330);
                            int soft=0;
                            for(int y=0;y<55;y++)for(int x=0;x<55;x++){
                                var c=patch.GetPixel(x,y);
                                if(c.G>95&&c.G<245)soft++;
                                for(int j=0;j<6;j++)for(int i=0;i<6;i++)enlarged.SetPixel(x*6+i,y*6+j,c);
                            }
                            enlarged.Save($".build/{f.GetType().Name}-{stroke}.png",System.Drawing.Imaging.ImageFormat.Png);
                            if(soft<15)errors++;
                            Log($"Intermediate coverage: {soft}");
                        }
                        Log($"{f.GetType().Name} {round} width={stroke} zoom={zoom}: region={type} inside={inside} corners={string.Join(",",values)} middle={mid} outside={outside}");
                        if((stroke==10?Math.Abs(mid-235)>8:mid>175)||Array.Exists(values,x=>round==0?x>175:x<190))errors++;
                        if(round==50){f.Dismiss();await Task.Delay(180);}
                    }
                    f.Dismiss();await Task.Delay(190);f.Close();
                }
                var panel=new Panel(true){Topmost=true};
                foreach(var (zoom,width) in new[]{(700,0),(763,10),(1000,1)}){
                    panel.CornerSample(cx,cy,zoom,width);await Task.Delay(475);
                    var b=WindowLayout.Rect(panel);
                    using var patch=new System.Drawing.Bitmap(55,55);
                    using(var g=System.Drawing.Graphics.FromImage(patch))
                        g.CopyFromScreen(b.Left,b.Top,0,0,patch.Size);
                    int soft=0;
                    for(int y=0;y<40;y++)for(int x=0;x<40;x++){
                        int level=patch.GetPixel(x,y).G;
                        if(level>145&&level<246)soft++;
                    }
                    Log($"Main zoom={zoom} width={width} corner={patch.GetPixel(2,2)} intermediate={soft}");
                    if(patch.GetPixel(2,2).G<245||soft<8)errors++;
                }
                panel.FinishSample();
                Log("Errors: "+errors);app.Shutdown(errors==0?0:1);
            }catch(Exception e){Log(e.ToString());app.Shutdown(2);}
        }
        app.Dispatcher.BeginInvoke(new Action(Probe));return app.Run();
    }
}
