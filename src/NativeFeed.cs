using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AirPulse;

// The service owns the radio. Only request notifications, never claim the
// connection, change device settings or cycle the Bluetooth adapter.
[DataContract]
internal sealed class NativeMessage
{
    [DataMember(Name="type")] public string? Kind{get;set;}
    [DataMember(Name="hex")] public string? Hex{get;set;}
    [DataMember(Name="aap_connected")] public bool Connected{get;set;}
    [DataMember(Name="safe_mode")] public bool Safe{get;set;}
    [DataMember(Name="acl_handle")] public int? Handle{get;set;}
    [DataMember(Name="last_disconnect_reason")] public int? Reason{get;set;}
    [DataMember(Name="rssi")] public int? Signal{get;set;}
    internal byte[]? Bytes(){
        if(Hex==null||Hex.Length>4096)return null;
        var clean=Hex.Replace(" ","");
        if(clean.Length%2!=0)return null;
        var b=new byte[clean.Length/2];
        for(int i=0;i<b.Length;i++)
            if(!byte.TryParse(clean.Substring(i*2,2),System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture,out b[i]))return null;
        return b;
    }
}
internal sealed class NativeFeed : IDisposable
{
    readonly CancellationTokenSource stop=new();
    readonly string name;
    static readonly byte[] Subscribe=Encoding.ASCII.GetBytes("{\"type\":\"send_aap\",\"hex\":\"040004000F00FFFFFFFF\"}\n");
    internal NativeFeed(string name="airpods-aap-v1"){this.name=name;}
    internal void Start(Action<NativeMessage> receive)=>Task.Run(()=>Listen(receive));
    async Task Listen(Action<NativeMessage> receive){
        var json=new DataContractJsonSerializer(typeof(NativeMessage));
        var token=stop.Token;
        int failures=0;
        while(!token.IsCancellationRequested){
            bool online=false,safe=false;
            try{
                using var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous);
                pipe.Connect(250);
                bool initial=true,requested=false,hasLevels=false;
                int? handle=null;
                using var cancel=token.Register(pipe.Dispose);
                // The first battery/role frame can precede the connected status.
                var early=new System.Collections.Generic.Queue<NativeMessage>();
                DateTime began=default;
                var buf=new byte[4096];var line=new MemoryStream();
                int n;
                while((n=await pipe.ReadAsync(buf,0,buf.Length,token).ConfigureAwait(false))>0){
                    for(int i=0;i<n;i++){
                        if(buf[i]!=10){
                            if(line.Length>=65536)throw new InvalidDataException();
                            line.WriteByte(buf[i]);continue;
                        }
                        if(line.Length==0)continue;
                        line.Position=0;
                        var msg=(NativeMessage)json.ReadObject(line)!;
                        line.SetLength(0);line.Position=0;
                        bool ask=false;
                        if(msg.Kind=="status"){
                            failures=0;
                            bool changed=handle!=msg.Handle;
                            if(changed||!msg.Connected||msg.Safe)requested=hasLevels=false;
                            if(msg.Safe||changed&&handle.HasValue)early.Clear();
                            handle=msg.Handle;
                            safe=msg.Safe;online=msg.Connected&&!safe;
                            receive(msg);
                            if(online){
                                if((DateTime.UtcNow-began).TotalSeconds<2)
                                    foreach(var queued in early){
                                        receive(queued);
                                        ask|=Observe(queued,ref hasLevels);
                                    }
                                early.Clear();
                                // AirPods Native replays settings only on pipe attach.
                                ask|=initial;
                            }
                            initial=false;
                        }else if(msg.Kind=="aap_frame"&&!online&&!safe){
                            if((DateTime.UtcNow-began).TotalSeconds>=2){early.Clear();began=DateTime.UtcNow;}
                            if(early.Count==16)early.Dequeue();
                            early.Enqueue(msg);
                        }else if(!safe&&msg.Kind=="ble_proximity"||online&&msg.Kind=="aap_frame"){
                            receive(msg);
                            if(msg.Kind=="aap_frame")ask=Observe(msg,ref hasLevels);
                        }
                        if(online&&ask&&!requested&&!hasLevels){
                            requested=true;
                            await pipe.WriteAsync(Subscribe,0,Subscribe.Length,token).ConfigureAwait(false);
                        }
                    }
                }
            }catch(Exception e)when(e is IOException or InvalidDataException or TimeoutException or UnauthorizedAccessException or
                ObjectDisposedException or OperationCanceledException or SerializationException or System.Xml.XmlException){}
            finally{if(online&&!token.IsCancellationRequested)receive(new NativeMessage{Kind="status"});}
            if(!token.IsCancellationRequested){
                if(++failures==3)receive(new NativeMessage{Kind="offline"});
                await Task.Delay(failures<4?50:250,token).ConfigureAwait(false);
            }
        }
    }
    // On a fresh channel the service subscribes itself. If wear arrives before
    // any live earbud level, request one refresh per session, never per packet.
    static bool Observe(NativeMessage m,ref bool levels){
        if(levels||m.Bytes() is not byte[] b||b.Length<8||b[0]!=4||b[1]!=0||b[2]!=4||b[3]!=0||b[5]!=0)return false;
        if(b[4]==6)return b[6]<2||b[7]<2;
        if(b[4]==4&&b.Length>=7+5*b[6])
            for(int i=7;i<7+5*b[6];i+=5)
                if(b[i] is 1 or 2 or 4 && b[i+2]<=100&&b[i+3]!=4)levels=true;
        return false;
    }
    public void Dispose()=>stop.Cancel();
}
