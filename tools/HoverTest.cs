using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using RectI=System.Drawing.Rectangle;
namespace AirPulse;
static class HoverTest {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string? title);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Bounds b);
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int x,y,r,b;}
    [STAThread] static int Main(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var opt=(int[])Preferences.Defaults.Clone();
        var model=new Model(new Grid());model.Identify("AirPulse",false);
        var card=new HoverCard(model,opt);
        card.Prewarm();
        var sample=new Sample(0x2027,new Cell(82,false),new Cell(82,false),new Cell(30,false));
        using var tray=new Tray(()=>{},()=>{},r=>{
            Console.WriteLine("Hover "+r);
            if(r.HasValue)card.Present(r.Value,sample,default,false);else card.Dismiss();
        });
        tray.Update(82);
        var seen=new System.Collections.Generic.HashSet<string>();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        var start=DateTime.UtcNow;
        timer.Tick+=(_,_)=>{
            if((DateTime.UtcNow-start).TotalSeconds>160){app.Shutdown();return;}
            if(!card.Displayed)return;
            var area=WindowLayout.Rect(card);
            foreach(string cls in new[]{"Xaml_WindowedPopupClass","tooltips_class32"}){
                IntPtr h=IntPtr.Zero;
                while((h=FindWindowEx(IntPtr.Zero,h,cls,null))!=IntPtr.Zero){
                    if(!IsWindowVisible(h)||!GetWindowRect(h,out var b))continue;
                    var r=RectI.FromLTRB(b.x,b.y,b.r,b.b);
                    if(!area.IntersectsWith(r)||r.Width>220||r.Height>180||!seen.Add(cls+r))continue;
                    Console.WriteLine($"{cls} rectangle {r} card {area}");
                    var handle=h;
                    System.Threading.Tasks.Task.Run(()=>{
                        try{
                            var el=AutomationElement.FromHandle(handle);
                            var tip=el.FindFirst(TreeScope.Subtree,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolTip));
                            if(tip!=null)Console.WriteLine($"Tooltip empty={string.IsNullOrEmpty(tip.Current.Name)} at {tip.Current.BoundingRectangle}");
                        }catch{}
                    });
                }
            }
        };
        Console.WriteLine("Test icon "+tray.IconRect());timer.Start();return app.Run();
    }
}
