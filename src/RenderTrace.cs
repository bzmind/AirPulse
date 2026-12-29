using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace AirPulse;

// Keep disk I/O off the UI and render paths. No screenshots or packet data.
internal static class RenderTrace
{
    static readonly BlockingCollection<string> lines=new(2048);
    static int pid;
    internal static void Start(){
        using var current=Process.GetCurrentProcess();
        pid=current.Id;
        new Thread(Write){IsBackground=true,Name="Render diagnostics"}.Start();
        Log("start");
    }
    internal static void Log(string message){
        if(pid!=0)lines.TryAdd($"{DateTime.UtcNow:O} pid={pid} thread={Environment.CurrentManagedThreadId} {message}");
    }
    internal static void Error(string step,Exception e)=>Log($"{step} {e.GetType().Name} hr={e.HResult:X8}");
    static void Write(){
        try{
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirPulse");
            Directory.CreateDirectory(dir);
            var file=new FileInfo(Path.Combine(dir,"render.log"));
            foreach(var line in lines.GetConsumingEnumerable()){
                try{
                    file.Refresh();
                    if(file.Exists&&file.Length>2048*1024){
                        File.Copy(file.FullName,file.FullName+".old",true);
                        File.Delete(file.FullName);
                    }
                    File.AppendAllText(file.FullName,line+Environment.NewLine);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(Exception){}
    }
}
