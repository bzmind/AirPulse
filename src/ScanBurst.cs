using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace AirPulse;

// Temporary extra scan request, scoped to this process's radio handle. The
// supported WinRT watcher stays alive even if the vendor declines this request.
internal sealed class ScanBurst : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct ScanRequest {
        public uint OverridePhy, Active, Phy;
        public ushort Window,Interval;
    }
    [DllImport("bthprops.cpl", SetLastError=true)]
    static extern IntPtr BluetoothFindFirstRadio(ref int size,out SafeFileHandle radio);
    [DllImport("bthprops.cpl")] static extern bool BluetoothFindRadioClose(IntPtr search);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle h,IntPtr request);
    readonly object gate=new();
    SafeFileHandle? handle;
    Timer? expiry;
    bool closed,running,cancelling;
    long deadline;
    static long Now=>System.Diagnostics.Stopwatch.GetTimestamp();
    internal volatile string Status="Idle";
    internal void Request(int seconds)
    {
        lock(gate){
            if(closed)return;
            deadline=Math.Max(deadline,Now+seconds*System.Diagnostics.Stopwatch.Frequency);
            if(running)return;
            Begin();
        }
    }
    void Begin(){
        cancelling=false;
        running=true;
        new Thread(Run){IsBackground=true,Name="AirPulse scan window"}.Start();
    }
    void Run()
    {
        try{
            int size=4;
            var search=BluetoothFindFirstRadio(ref size,out var radio);
            if(search==IntPtr.Zero){Status="No radio";return;}
            BluetoothFindRadioClose(search);
            using(radio){
                lock(gate){
                    if(closed)return;
                    handle=radio;
                    expiry=new Timer(Expire,null,100,100);
                }
                var req=new ScanRequest{Active=1,Window=32,Interval=32};
                var version=Environment.OSVersion.Version.Build;
                // Older Windows 11 radio stacks include two reserved DWORDs.
                int bytes=version>=26100?16:24;
                var native=Marshal.AllocHGlobal(32);
                try{
                    for(int i=0;i<32;i+=8)Marshal.WriteInt64(native,i,0);
                    using var done=new EventWaitHandle(false,EventResetMode.ManualReset);
                    Marshal.WriteIntPtr(native,24,done.SafeWaitHandle.DangerousGetHandle());
                    Status="Requested";
                    var padded=new Extended{Request=req};
                    bool ok=Submit(radio,0x41118c,ref padded,bytes,IntPtr.Zero,0,out _,native);
                    int error=ok?0:Marshal.GetLastWin32Error();
                    if(error==997){
                        Status="Fast";
                        done.WaitOne();
                        GetOverlappedResult(radio,native,out _,true);
                        Status="Idle";
                    }else Status=error==0||error==995?"Idle":"Standard ("+error+")";
                }finally{Marshal.FreeHGlobal(native);}
            }
        }catch(Exception e){Status=e.GetType().Name;}
        finally{lock(gate){expiry?.Dispose();expiry=null;handle=null;running=false;if(!closed&&cancelling&&Now<deadline)Begin();}}
    }
    [StructLayout(LayoutKind.Sequential)] struct Extended{public ScanRequest Request;public long Reserved;}
    [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",SetLastError=true)]
    static extern bool Submit(SafeFileHandle radio,uint code,ref Extended req,int size,IntPtr data,int length,out uint bytes,IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool GetOverlappedResult(SafeFileHandle h,IntPtr o,out int n,bool wait);
    void Expire(object? state){
        lock(gate){
            if((closed||Now>=deadline)&&handle is {IsClosed:false}){
                cancelling=true;try{CancelIoEx(handle,IntPtr.Zero);}catch(ObjectDisposedException){}
            }
        }
    }
    public void Dispose(){lock(gate){closed=true;Expire(null);}}
}
