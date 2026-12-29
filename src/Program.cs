using System;
using System.IO;
using System.Threading;

using System.Windows;

[assembly:System.Reflection.AssemblyTitle("AirPulse")]
[assembly:System.Reflection.AssemblyProduct("AirPulse")]
[assembly:System.Reflection.AssemblyVersion("1.24.0.0")]

namespace AirPulse;
static class Program
{
    [STAThread] static int Main(string[] args)
    {
        try {
            using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\AirPulse.Request",out bool first);
            if(!first){signal.Set();return 0;}
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            RenderTrace.Start();
            app.DispatcherUnhandledException+=(_,e)=>RenderTrace.Error("dispatcher",e.Exception);
            var panel=new Panel();
            var waiter=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>app.Dispatcher.BeginInvoke(new Action(panel.Present)),null,-1,false);
            panel.Begin(Array.IndexOf(args,"--startup")>=0);
            int exit=app.Run();
            waiter.Unregister(null);return exit;
        }catch(Exception e){
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirPulse");
            try{Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"error.log"),e.ToString());}catch{}
            MessageBox.Show("AirPulse could not start. Please try again.","AirPulse",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
}
