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

// Read-only client of AirPods Native's v1 service. The service owns the
// Bluetooth channel and subscription. No radio commands or settings writes.
[DataContract]
internal sealed class NativeMessage
{
    [DataMember(Name="type")] public string? Kind{get;set;}
    [DataMember(Name="hex")] public string? Hex{get;set;}
    [DataMember(Name="aap_connected")] public bool Connected{get;set;}
    [DataMember(Name="safe_mode")] public bool Safe{get;set;}
    [DataMember(Name="acl_handle")] public int? Handle{get;set;}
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
    internal NativeFeed(string name="airpods-aap-v1"){this.name=name;}
    internal void Start(Action<NativeMessage> receive)=>Task.Run(()=>Listen(receive));
    async Task Listen(Action<NativeMessage> receive){
        var json=new DataContractJsonSerializer(typeof(NativeMessage));
        var token=stop.Token;
        while(!token.IsCancellationRequested){
            bool online=false,safe=false;
            try{
                using var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous);
                pipe.Connect(200);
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
                        if(msg.Kind=="status"){
                            safe=msg.Safe;online=msg.Connected&&!safe;
                            receive(msg);
                            if(online&&(DateTime.UtcNow-began).TotalSeconds<2)
                                foreach(var queued in early)receive(queued);
                            early.Clear();
                        }else if(msg.Kind=="aap_frame"&&!online){
                            if((DateTime.UtcNow-began).TotalSeconds>=2){early.Clear();began=DateTime.UtcNow;}
                            if(early.Count==16)early.Dequeue();
                            early.Enqueue(msg);
                        }else if(!safe&&msg.Kind=="ble_proximity"||online&&msg.Kind=="aap_frame")receive(msg);
                    }
                }
            }catch(Exception e)when(e is IOException or TimeoutException or UnauthorizedAccessException or
                ObjectDisposedException or OperationCanceledException or SerializationException or System.Xml.XmlException){}
            finally{if(online&&!token.IsCancellationRequested)receive(new NativeMessage{Kind="status"});}
            if(!token.IsCancellationRequested)await Task.Delay(1300,token).ConfigureAwait(false);
        }
    }
    public void Dispose()=>stop.Cancel();
}
