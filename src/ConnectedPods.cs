using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace AirPulse;

// The connected-only selector emits Added/Removed as the connection changes.
// Names sometimes arrive in Updated, after initial enumeration.
internal sealed class ConnectedPods : IDisposable
{
    readonly Dictionary<string,DeviceInformation> devices=new();
    readonly Dictionary<string,PairedDevice> matching=new();
    Dictionary<string,ushort> products=new();
    PairedDevice? reported;
    const string Address="System.Devices.Aep.DeviceAddress";
    const string Classic="System.DeviceInterface.Bluetooth.DeviceAddress";
    const string Instance="System.Devices.DeviceInstanceId";
    readonly object gate=new();
    DeviceWatcher? listener;
    bool closed;
    int generation;
    internal event Action<PairedDevice?>? Changed;
    internal event Action? Enumerated;
    internal event Action<PairedDevice[]>? Inventory;
    internal volatile string Status="Idle";
    internal void Start(){
        int attempt=Interlocked.Increment(ref generation);
        Task.Run(()=>Open(attempt));
    }
    void Open(int attempt){
        DeviceWatcher? replacement=null;
        try{
            var known=BluetoothProducts.Read();
            replacement=DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                new[]{Address,Classic,Instance});
            replacement.Added+=Added;replacement.Removed+=Removed;replacement.Updated+=Updated;
            replacement.EnumerationCompleted+=Completed;replacement.Stopped+=Stopped;
            DeviceWatcher? previous;
            lock(gate){
                if(closed||generation!=attempt){Release(replacement);return;}
                previous=listener;listener=replacement;
                products=known;devices.Clear();matching.Clear();Status="Starting";
            }
            Release(previous);
            replacement.Start();
            ReadPaired(attempt,known);
        }catch(Exception){Retry(attempt);}
    }
    // The connected-only watcher deliberately drops a device on disconnect.
    // Ask Windows separately for the names of paired devices, even on a
    // cold start with both buds in the case. Never signal connection here.
    void ReadPaired(int attempt,Dictionary<string,ushort> ids){
        void Publish(PairedDevice[] found){
            lock(gate)if(!closed&&attempt==generation)Inventory?.Invoke(found);
        }
        try{
            var query=DeviceInformation.FindAllAsync(
                BluetoothDevice.GetDeviceSelectorFromPairingState(true),new[]{Address,Classic,Instance});
            query.Completed=(op,status)=>{
                var result=new List<PairedDevice>();
                try{
                    if(status==Windows.Foundation.AsyncStatus.Completed)
                        foreach(var device in op.GetResults()){
                            ushort product=BluetoothProducts.Find(ids,Key(device));
                            string name=device.Name?.Trim()??"";
                            if(product!=0&&name.Length>0)result.Add(new PairedDevice(device.Id,name,product));
                        }
                }catch(Exception){result.Clear();}
                Publish(result.ToArray());
            };
        }catch(Exception){Publish(Array.Empty<PairedDevice>());}
    }
    void Retry(int attempt){
        lock(gate){
            if(closed||attempt!=generation)return;
            Status="Retrying";
        }
        Task.Delay(1500).ContinueWith(_=>Open(attempt),TaskScheduler.Default);
    }
    void Stopped(DeviceWatcher sender,object args){
        lock(gate)if(listener==sender)Retry(generation);
    }
    void Report(){
        PairedDevice? current=null;
        if(reported is PairedDevice prior&&matching.TryGetValue(prior.Id,out var same))current=same;
        else foreach(var entry in matching.Values){current=entry;break;}
        if(current==reported)return;
        reported=current;Changed?.Invoke(current);
    }
    void Completed(DeviceWatcher sender,object args){
        lock(gate)if(listener==sender){Status="Watching";Report();Enumerated?.Invoke();}
    }
    readonly HashSet<string> devicesSeen=new();
    static string Key(DeviceInformation device){
        string key=device.Id;
        foreach(var property in new[]{Address,Classic,Instance})
            if(device.Properties.TryGetValue(property,out var value)&&value!=null)
                key+=" "+(value is ulong mac?mac.ToString("X12"):value.ToString());
        return key;
    }
    void Match(DeviceInformation device){
        string key=Key(device);
        ushort id=BluetoothProducts.Find(products,key);
        if(id==0&&!devicesSeen.Contains(device.Id)){
            products=BluetoothProducts.Read();
            id=BluetoothProducts.Find(products,key);
        }
        devicesSeen.Add(device.Id);
        string name=device.Name?.Trim()??"";
        if(id!=0||name.IndexOf("AirPods",StringComparison.OrdinalIgnoreCase)>=0){
            matching[device.Id]=new PairedDevice(device.Id,name,id);Report();
        }else if(matching.Remove(device.Id))Report();
    }
    void Added(DeviceWatcher sender,DeviceInformation device){
        lock(gate){
            if(listener!=sender)return;
            devices[device.Id]=device;Match(device);
        }
    }
    void Updated(DeviceWatcher sender,DeviceInformationUpdate update){
        lock(gate){
            if(listener!=sender||!devices.TryGetValue(update.Id,out var device))return;
            device.Update(update);Match(device);
        }
    }
    void Removed(DeviceWatcher sender,DeviceInformationUpdate device){
        lock(gate){
            if(listener!=sender)return;
            devices.Remove(device.Id);devicesSeen.Remove(device.Id);
            if(matching.Remove(device.Id))Report();
        }
    }
    void Release(DeviceWatcher? w){
        if(w==null)return;
        w.Added-=Added;w.Removed-=Removed;w.Updated-=Updated;
        w.EnumerationCompleted-=Completed;w.Stopped-=Stopped;
        try{w.Stop();}catch(Exception){}
    }
    public void Dispose(){
        DeviceWatcher? previous;
        lock(gate){closed=true;previous=listener;listener=null;}
        Release(previous);
    }
}
