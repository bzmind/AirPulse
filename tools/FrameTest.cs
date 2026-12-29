using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
namespace AirPulse;
// Optional Windows integration test. Compile with .\compile.ps1 -FrameTest
// then run .\.build\AirPulse.FrameTest.exe 40 hover resume
// A stationary desktop is important. GDI screen reads can themselves
// suppress host blur. The test-only DXGI helper observes the composed output.

internal sealed partial class Panel {
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("AirPulse.FrameProbe.dll")]static extern int BeginProbe(int x,int y,int b,out IntPtr p);
    [DllImport("AirPulse.FrameProbe.dll")]static extern int FrameProbe(IntPtr p,out long q,[Out]int[] v);
    [DllImport("AirPulse.FrameProbe.dll")]static extern void EndProbe(IntPtr p);
    internal async Task CheckReveals(string[] args){
        int cycles=args.Length==0?40:int.Parse(args[0]);
        if(cycles<1||cycles>500)throw new ArgumentOutOfRangeException(nameof(cycles));
        bool connectedMode=!args.Contains("search");
        options[Preferences.Particles]=options[Preferences.Lighting]=0;
        options[Preferences.MainScale]=800;
        options[Preferences.MainRound]=100;
        options[0]=100;options[1]=41;options[2]=0;
        Get<Slider>("Blur").Value=41;
        Topmost=false;
        Apply();SetAnchor();first.Warm(Place);
        var r=WindowLayout.Rect(this);
        var bars=new StackPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<200;i++)bars.Children.Add(new Border{Width=8, Background=i%2==0?Brushes.Gainsboro:Brushes.DimGray});
        var behind=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowInTaskbar=false,Content=bars,Topmost=true,Width=600,Height=560,Background=Brushes.Gray,ShowActivated=true};
        behind.Show();
        var background=WindowLayout.Rect(behind);
        WindowLayout.Move(behind,r.Right-background.Width,r.Bottom-background.Height);
        behind.Activate();Topmost=true;
        await Task.Delay(450);
        var mark=Get<Border>("BrandMark");
        var logo=mark.PointToScreen(new Point(mark.ActualWidth/2,mark.ActualHeight/2));
        int lx=(int)logo.X,ly=(int)logo.Y;
        var icon=new System.Drawing.Rectangle(r.Right-580,r.Bottom+12,40,60);
        (hover??=new HoverCard(model,options)).Prewarm();ContextFlyout.Prewarm();
        if(connectedMode){
            connected=true;
            track.Accept(new Sample(0x2027,new Cell(78,false),new Cell(87,false),new Cell(46,true)),1,-52,DateTime.UtcNow);
            Render();
        }
        Console.WriteLine($"bounds={r} mark={lx},{ly} behind={WindowLayout.Rect(behind)} connected={connectedMode}");
        var samples=new List<(long t,int low,int high,int l,int h,int mean,int n)>();
        using var source=new CancellationTokenSource();
        var ready=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=Task.Run(()=>{
            IntPtr p;
            try{
                int error=BeginProbe(lx,ly,r.Left+r.Width/2,out p);
                ready.SetResult(error);
                if(error<0)return;
            }catch(Exception e){ready.SetException(e);return;}
            try{
                var v=new int[6];
                while(!source.IsCancellationRequested){
                    var hr=FrameProbe(p,out var t,v);
                    if(hr<0)throw new Exception($"FrameProbe={hr:X8}");
                    if(hr==0)samples.Add((t,v[0],v[1],v[2],v[3],v[4],v[5]));
                }
            }finally{EndProbe(p);}
        });
        int result=await ready.Task;
        if(result<0)throw new Exception($"BeginProbe={result:X8}");
        var intervals=new List<(long start,long end)>();
        await Task.Delay(200);
        try{
            // Reproduce fast tray toggles while leaving the desktop still.
            int[] gaps={63,96,55,64,80,93,103};
            for(int i=0;i<cycles;i++){
                if(args.Contains("resume")&&i==cycles/2)ResumeDisplay();
                if(args.Contains("hover")&&i%2==0){
                    TrayHover(icon);await Task.Delay(200);TrayHover(null);await Task.Delay(32);
                }
                if(args.Contains("activate")){behind.Activate();await Task.Delay(30);}
                if(WindowFromPoint(new System.Drawing.Point(lx,ly))!=new WindowInteropHelper(behind).Handle)
                    throw new Exception($"Test pattern not exposed at click {i}");
                long begin=Stopwatch.GetTimestamp();
                Toggle(false);
                await Task.Delay(i%7==0?540:441);
                long end=Stopwatch.GetTimestamp();
                if(first.Waiting||!Showing)throw new Exception($"Failed reveal at click {i}");
                intervals.Add((begin,end));
                Toggle(false);
                if(Showing)throw new Exception("Unresponsive close");
                await Task.Delay(gaps[i%gaps.Length]);
            }
        }finally{
            source.Cancel();
            await worker;
            behind.Close();
        }
        int failed=0,glassOnly=0,missing=0,skipped=0,frames=0;
        double toMS=1000d/Stopwatch.Frequency;
        foreach(var (a,b) in intervals){
            var all=samples.Where(s=>s.t>a&&s.t<b).ToList();
            // The mark has black and white ink. The bars underneath it
            // have neither. A high contrast center sample after this point
            // means the glass disappeared while the UI was still visible.
            var shown=all.Where(s=>s.low<48&&s.high>220).ToList();
            int bad=shown.Count(s=>s.h-s.l>24||s.mean<130||s.mean>192);
            bool once=false;int blanks=0;
            foreach(var s in all){
                if(s.low<48&&s.high>220)once=true;
                else if(once||s.h-s.l<24)blanks++;
            }
            frames+=shown.Count;
            skipped+=all.Count(s=>s.n>1);
            glassOnly+=blanks;
            if(bad>0||shown.Count==0||blanks>0)failed++;
            missing+=bad;
            var start=shown.Count==0?-1:(shown[0].t-a)*toMS;
            Console.WriteLine($"frame={start:F1} bad={bad} blank={blanks} samples={shown.Count}");
            if(bad!=0||blanks!=0)Console.WriteLine(string.Join(" ",all.Select(s=>
                $"{(s.t-a)*toMS:F1}ms logo={s.low}-{s.high} mean={s.mean} contrast={s.h-s.l}")));
        }
        Console.WriteLine($"trials={cycles} failed={failed} visible={frames} missing={missing} glassOnly={glassOnly} coalesced={skipped}");
        if(failed!=0)throw new Exception("Incorrect frame");
    }
}
static class FrameTest {
    [STAThread] static int Main(string[] args){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var w=new Panel(true);
        app.Dispatcher.BeginInvoke(new Action(async()=>{
            try{ await w.CheckReveals(args);app.Shutdown(0);}
            catch(Exception e){Console.WriteLine(e);app.Shutdown(1);}
        }));
        return app.Run();
    }
}
