using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

namespace AirPulse;

internal readonly record struct Cell(int? Level, bool Charging, bool Cached=false)
{
    internal Cell LastKnown=>Level.HasValue?new Cell(Level,false,true):default;
    internal string Label => Level is int n ? $"{n}%" : "--";
    internal static Cell From(int value, bool charging) =>
        value is >=0 and <=10 ? new(value*10,charging) : default;
}

internal readonly record struct CasePose(bool? Open,bool LeftInside,bool RightInside)
{
    internal CasePose Release(bool left,bool right){
        if(!LeftInside&&!RightInside)return this;
        bool l=LeftInside&&!left,r=RightInside&&!right;
        return l||r?new CasePose(Open,l,r):default;
    }
    internal bool HideLeft=>LeftInside&&Open==false;
    internal bool HideRight=>RightInside&&Open==false;
}
internal readonly record struct Sample(ushort Model, Cell Left, Cell Right, Cell Case, Cell Unit=default,CasePose Pose=default,
    bool ClosedHint=false,bool LeftWorn=false,bool RightWorn=false,int LidCycle=-1,bool FromSeat=false,bool ChargeUnknown=false)
{
    internal Sample VisibleLevels=>this with{Left=Pose.HideLeft?default:Left,Right=Pose.HideRight?default:Right};
    // Only evaluate these on raw reports, before merging missing levels.
    internal bool LeftOut=>!Pose.LeftInside&&(LeftWorn||!ChargeUnknown&&Left is {Level:not null,Charging:false,Cached:false});
    internal bool RightOut=>!Pose.RightInside&&(RightWorn||!ChargeUnknown&&Right is {Level:not null,Charging:false,Cached:false});
    internal bool BothOutside=>LeftOut&&RightOut;
    internal bool HasBattery=>Minimum.HasValue||Case.Level.HasValue;
    internal bool HasSeat=>Pose.LeftInside||Pose.RightInside;
    internal int? Minimum => Unit.Level ?? (Left.Level is int l && Right.Level is int r ? Math.Min(l,r) : Left.Level ?? Right.Level);
    internal const ushort Company=0x004C;
    internal static Sample? Decode(ushort company,byte[] data)=>company==Company?Decode(data):null;

    // Apple Continuity proximity pairing. Data starts after the Bluetooth company ID.
    internal static Sample? Decode(byte[] data)
    {
        for(int i=0;i+2<=data.Length;){
            int end=i+2+data[i+1];
            if(end>data.Length)return null;
            if(data[i]==0x07&&data[i+1]==0x19&&Proximity(data,i) is Sample sample)return sample;
            i=end;
        }
        return null;
    }
    static Sample? Proximity(byte[] data,int i){
        var spec=Devices.Lookup((ushort)(data[i+3]|data[i+4]<<8));
        if(spec.Id==0)return null;
        int levels=data[i+6],charge=data[i+7];
        // FF means unknown, not three charging flags.
        if(charge==0xff)charge=0x0f;
        var high=Cell.From(levels>>4,(charge&0x20)!=0);
        var low=Cell.From(levels&15,(charge&0x10)!=0);
        if(spec.Single){
            // A single headphone level can occupy either slot. No charging case.
            int level=Math.Max(high.Level??-1,low.Level??-1);
            return level<0?null:new Sample(spec.Id,default,default,default,new Cell(level,(charge&0x30)!=0));
        }
        int status=data[i+5], lid=data[i+8];
        bool leftPrimary=(status&0x20)!=0;
        var box=Cell.From(charge&15,(charge&0x40)!=0);
        if(status==0xff)return null;
        // A position-only report is useful even without a single valid level.
        if(high.Level==null&&low.Level==null&&box.Level==null&&
           (levels!=255||lid==255||(status&0x14)==0))return null;
        // Battery order follows primary. The case-context flag additionally
        // swaps the physical slots in the status byte, even at full charge.
        var left=leftPrimary?low:high;
        var right=leftPrimary?high:low;
        bool firstLeft=leftPrimary^((status&0x40)!=0);
        bool inL=(charge&(leftPrimary?0x10:0x20))!=0||(status&(firstLeft?4:16))!=0;
        bool inR=(charge&(leftPrimary?0x20:0x10))!=0||(status&(firstLeft?16:4))!=0;
        bool wornL=!inL&&(status&(firstLeft?2:8))!=0;
        bool wornR=!inR&&(status&(firstLeft?8:2))!=0;
        // Standalone buds echo a stale counter. Accept an empty lid only
        // alongside case telemetry and two positively undocked slots.
        bool closed=lid!=255&&(lid&8)!=0;
        bool empty=box.Level.HasValue&&(wornL||left.Level.HasValue)&&(wornR||right.Level.HasValue);
        bool? open=(inL||inR||empty)&&lid!=255?!closed:null;
        return new Sample(spec.Id,left,right,box,Pose:new CasePose(open,inL,inR),
            ClosedHint:closed&&open==null,LeftWorn:wornL,RightWorn:wornR,LidCycle:open.HasValue?lid&7:-1,
            FromSeat:leftPrimary?inL:inR,ChargeUnknown:data[i+7]==0xff);
    }
}
internal sealed class Radio : IDisposable
{
    volatile BluetoothLEAdvertisementWatcher? watcher,candidate;
    readonly object gate=new();

    Task tail=Task.CompletedTask;
    volatile bool closed;
    volatile string status="Inactive";
    int attempts;
    int outstanding;
    internal bool Starting=>Volatile.Read(ref outstanding)>0;
    internal event Action<Sample,ulong,int,DateTime>? Reading;
    internal event Action<string>? Error;
    internal event Action<int,double,bool>? ScanStarted;
    internal int Count;
    internal string Status=>status;


    // Every manual request creates an independent active scan. Keep the current
    // listener through handoff, even if Windows rejects the new one.
    internal void Start(bool force=false)
    {
        long issued=Stopwatch.GetTimestamp();
        lock(gate){
            if(closed)return;
            int request=++attempts;
            Interlocked.Increment(ref outstanding);
            tail=tail.ContinueWith(async _=>{
                try{await Open(force,request,issued).ConfigureAwait(false);}
                finally{Interlocked.Decrement(ref outstanding);}
            },CancellationToken.None,
                TaskContinuationOptions.None,TaskScheduler.Default).Unwrap();
        }
    }
    // Newer Windows builds expose this via WinRT. The app also targets
    // versions whose SDK and runtime predate the optional scan profiles.
    static bool LowLatency(BluetoothLEAdvertisementWatcher w){
        try{
            var prop=typeof(BluetoothLEAdvertisementWatcher).GetProperty("ScanParameters");
            var profile=prop?.PropertyType.GetMethod("LowLatency",Type.EmptyTypes)?.Invoke(null,null);
            if(profile==null||prop==null)return false;
            prop.SetValue(w,profile);
            return true;
        }catch(Exception){return false;}
    }
    bool useStandard;
    async Task Open(bool force,int request,long issued){
        if(closed)return;

        if(!force&&status=="Started")return;
        BluetoothLEAdvertisementWatcher? w=null;
        bool success=false,advanced=false;
        try{
            w=new BluetoothLEAdvertisementWatcher{ScanningMode=BluetoothLEScanningMode.Passive};
            advanced=!useStandard&&LowLatency(w);
            // Ask Windows for every observation, including unchanged charge values.
            w.SignalStrengthFilter.SamplingInterval=TimeSpan.Zero;
            w.SignalStrengthFilter.InRangeThresholdInDBm=-127;
            w.SignalStrengthFilter.OutOfRangeThresholdInDBm=-127;
            candidate=w;
            w.Received+=Receive;w.Stopped+=Stopped;
            w.Start();
            // WinRT may still report Created immediately after Start returns.
            // Observe activation on the worker without blocking input or the previous watcher.
            long deadline=Stopwatch.GetTimestamp()+2*Stopwatch.Frequency;
            for(int delay=1;!closed&&w.Status==BluetoothLEAdvertisementWatcherStatus.Created&&Stopwatch.GetTimestamp()<deadline;delay=Math.Min(delay*2,50))
                await Task.Delay(delay).ConfigureAwait(false);
            if(closed||w.Status!=BluetoothLEAdvertisementWatcherStatus.Started)
                throw new InvalidOperationException("Scanner "+w.Status);
            var prior=watcher;
            watcher=w;candidate=null;status="Started";
            success=w.Status==BluetoothLEAdvertisementWatcherStatus.Started;
            if(!success)status="Stopped";
            Detach(prior);
        }catch(Exception e){
            candidate=null;
            if(w!=watcher)Detach(w);
            if(advanced&&!closed){
                useStandard=true;
                await Open(true,request,issued).ConfigureAwait(false);
                return;
            }
            if(watcher==null||status!="Started")status="Aborted";
            if(!closed)Error?.Invoke(e.Message);
        }
        ScanStarted?.Invoke(request,(Stopwatch.GetTimestamp()-issued)*1000d/Stopwatch.Frequency,success);
    }
    void Stopped(BluetoothLEAdvertisementWatcher w,BluetoothLEAdvertisementWatcherStoppedEventArgs args){
        if(closed||w!=watcher)return;
        status="Stopped";
        Error?.Invoke(args.Error.ToString());
    }
    bool Active(BluetoothLEAdvertisementWatcher w)=>!closed&&(w==watcher||w==candidate);
    void Receive(BluetoothLEAdvertisementWatcher w,BluetoothLEAdvertisementReceivedEventArgs args)
    {
        if(!Active(w))return;
        Interlocked.Increment(ref Count);
        try{
            var at=args.Timestamp.UtcDateTime;
            if(at.Year<2000||at>DateTime.UtcNow)at=DateTime.UtcNow;
            foreach(var m in args.Advertisement.ManufacturerData){
                if(m.CompanyId!=Sample.Company||m.Data.Length<27)continue;
                using var reader=DataReader.FromBuffer(m.Data);
                byte[] data=new byte[m.Data.Length];
                reader.ReadBytes(data);
                if(Sample.Decode(m.CompanyId,data) is Sample s&&Active(w))
                    Reading?.Invoke(s,args.BluetoothAddress,args.RawSignalStrengthInDBm,at);
            }
        }catch(System.Runtime.InteropServices.COMException){}
    }
    public void Dispose(){
        lock(gate){
            if(closed)return;
            closed=true;
            tail=tail.ContinueWith(_=>{Detach(watcher);watcher=null;},TaskScheduler.Default);
        }
    }
    void Detach(BluetoothLEAdvertisementWatcher? w){
        if(w==null)return;
        try{w.Received-=Receive;w.Stopped-=Stopped;w.Stop();}catch(Exception){}
    }
    internal static void Check()
    {
        using var r=new Radio();
        using var writer=new StreamWriter("radio-check.txt",false){AutoFlush=true};
        var output=TextWriter.Synchronized(writer);
        Sample? last=null;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        int frames=0;
        r.ScanStarted+=(id,ms,ok)=>output.WriteLine($"Scan {id} ready={ok} after {ms:F1}ms");
        r.Reading+=(s,_,db,at)=>{
            int count=Interlocked.Increment(ref frames);
            if(count<=10||last!=s)output.WriteLine($"{clock.ElapsedMilliseconds}ms  event delay {(DateTime.UtcNow-at).TotalMilliseconds:F1}ms  {Devices.Lookup(s.Model).Name}  Unit {s.Unit.Label}  L {s.Left.Label}  R {s.Right.Label}  Case {s.Case.Label}  {db} dBm");
            last=s;
        };
        r.Error+=output.WriteLine;
        r.Start();
        for(int i=1;i<=20;i++){
            while(clock.ElapsedMilliseconds<2000*i){System.Windows.Forms.Application.DoEvents();Thread.Sleep(20);}
            output.WriteLine($"{r.Status}  packets {r.Count}  Accepted {frames}");
        }
        r.Dispose();
    }
}
