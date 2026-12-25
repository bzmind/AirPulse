using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
namespace AirPulse;

internal sealed partial class Panel
{
    internal void GlassSettings(){
        if(surface==null)throw new Exception(GlassError);
        Settings(true);
        Get<Slider>("Alpha").Value=46;
        Get<Slider>("Grain").Value=0;
    }
    internal void TestTint(int value)=>Get<Slider>("Grain").Value=value;
    internal void TestBlur(int value)=>Get<Slider>("Blur").Value=value;
    internal void FinishTest(){exiting=true;surface?.Dispose();Close();}
}

static class GlassTest
{
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
    const string log=".build/glass.txt";
    [STAThread] static void Main(){
        File.WriteAllText(log,"Start\n");
        try{
            var app=new Application();
            var bars=new Canvas{Background=Brushes.White};
            bars.Children.Add(new Rectangle{Width=236,Height=615,Fill=Brushes.Black});
            Window Make()=>new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Width=472,Height=615,Top=40,Left=100,Topmost=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=false};
            var pattern=Make();pattern.Content=bars;pattern.Show();
            var w=new Panel(true){Owner=pattern,Top=40,Left=100,Topmost=true,ShowActivated=false};
            w.Show();w.GlassSettings();
            var pos=WindowLayout.Rect(w);
            WindowLayout.Move(pattern,pos.Left,pos.Top);
            async void Sweep(){
                try{
                    await Task.Delay(260);
                    File.AppendAllText(log,$"pattern={WindowLayout.Rect(pattern)} window={WindowLayout.Rect(w)}\n");
                    foreach(int n in new[]{0,1,2,5,10,15,20,25,30,35,50,75,100,0,-1,-25,-50,-75,-100}){
                        w.TestBlur(n<0?55:n);w.TestTint(n<0?-n:0);await Task.Delay(320);
                        double sum=0,square=0;
                        var dc=GetDC(IntPtr.Zero);
                        int Read(int x,int y,int shift=0){
                            var p=w.PointToScreen(new Point(x,y));
                            return (int)(GetPixel(dc,(int)p.X,(int)p.Y)>>shift)&255;
                        }
                        double width=0;
                        for(int x=75;x<363;x+=6){
                            int v=Read(x+20,60);sum+=v;square+=v*v;
                            if(v>31&&v<102)width+=6;
                        }
                        ReleaseDC(IntPtr.Zero,dc);
                        sum/=48;
                        File.AppendAllText(log,$"blur={(n<0?55:n)}% acrylic={(n<0?-n:0)}% avg={sum:F2} edge20to80={width}dip contrast={Math.Sqrt(square/48-sum*sum):F2}\n");
                    }
                    w.FinishTest();
                }catch(Exception e){File.AppendAllText(log,e.ToString());}
                app.Shutdown();
            }
            app.Dispatcher.BeginInvoke(new Action(Sweep));app.Run();
        }catch(Exception e){File.AppendAllText(log,e.ToString());}
    }
}
