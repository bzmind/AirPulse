using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace AirPulse;

// Resolve a single AirPods audio adapter through Core Audio. Never toggle the radio or unpair.
internal static class AudioLink
{
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices{
        void List(int flow,uint mask,out ICollection list);
        void Default();
        void Device([MarshalAs(UnmanagedType.LPWStr)]string id,out IDevice device);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection{void Count(out uint count);void At(uint i,out IDevice endpoint);}
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice{
        void Activate(ref Guid iid,int cls,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        void Store(uint mode,out IStore store);
        void Id();void State(out uint state);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore{void Count();void At();void Get(ref Key key,out Variant value);}
    [ComImport,Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITopology{void Count(out uint count);void At(uint i,out IConnector connector);}
    [ComImport,Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IConnector{
        void Type();void Flow();void Connect();void Disconnect();void Connected();void Peer();void PeerId();
        void AdapterId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [ComImport,Guid("28F54685-06FD-11D2-B27A-00A0C9223196"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl{[PreserveSig]int Property(ref Property p,uint size,IntPtr data,uint length,out uint bytes);}
    [StructLayout(LayoutKind.Sequential)]struct Property{public Guid Set;public uint Id,Flags;}
    [StructLayout(LayoutKind.Sequential)]struct Key{public Guid Set;public uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct Variant{[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public IntPtr Ptr;}
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref Variant value);
    static T Open<T>(IDevice d){
        var iid=typeof(T).GUID;d.Activate(ref iid,23,IntPtr.Zero,out var o);return (T)o;
    }
    static string Name(IDevice d){
        var key=new Key{Set=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),Id=14};
        d.Store(0,out var store);store.Get(ref key,out var v);
        try{return v.Type==31?Marshal.PtrToStringUni(v.Ptr)??"":"";}
        finally{PropVariantClear(ref v);}
    }
    internal static bool Matches(string name,string friendly){
        if(string.IsNullOrWhiteSpace(friendly))return false;
        if(name.Equals(friendly,StringComparison.OrdinalIgnoreCase))return true;
        int start=name.IndexOf('(');
        if(start<0||!name.EndsWith(")",StringComparison.Ordinal))return false;
        var label=name.Substring(start+1,name.Length-start-2);
        int dash=label.IndexOf("- ",StringComparison.Ordinal);
        if(dash>0&&uint.TryParse(label.Substring(0,dash),out _))label=label.Substring(dash+2);
        return label.Equals(friendly,StringComparison.OrdinalIgnoreCase)||
            label.Equals(friendly+" Stereo",StringComparison.OrdinalIgnoreCase);
    }
    // Enumerate only active render endpoints. Never activate a topology or write
    // a Bluetooth control property during a health check.
    internal static bool? PlaybackReady(string friendly){
        try{
            var devices=(IDevices)new Enumerator();
            devices.List(0,1,out var list);list.Count(out uint count);
            for(uint i=0;i<count;i++){
                list.At(i,out var endpoint);
                if(Matches(Name(endpoint),friendly))return true;
            }
            return false;
        }catch(COMException){return null;}
    }
    // A null operation only probes support, without making a connection change.
    internal static bool Request(bool? connect,string? friendly=null){
        try{
            var devices=(IDevices)new Enumerator();
            devices.List(0,9,out var list);list.Count(out uint count);
            var adapters=new Dictionary<string,IControl>(StringComparer.OrdinalIgnoreCase);
            for(uint i=0;i<count;i++){
                try{
                    list.At(i,out var endpoint);
                    string name=Name(endpoint);
                    if(string.IsNullOrWhiteSpace(friendly)){
                        if(name.IndexOf("AirPods",StringComparison.OrdinalIgnoreCase)<0)continue;
                    }else if(!name.Equals(friendly,StringComparison.OrdinalIgnoreCase)&&
                        name.IndexOf("("+friendly+")",StringComparison.OrdinalIgnoreCase)<0&&
                        name.IndexOf("("+friendly+" Stereo)",StringComparison.OrdinalIgnoreCase)<0)continue;
                    endpoint.State(out uint state);
                    if(connect.HasValue&&connect.Value==(state==1))continue;
                    var topology=Open<ITopology>(endpoint);topology.Count(out uint n);
                    for(uint j=0;j<n;j++){
                        topology.At(j,out var pin);pin.AdapterId(out var id);
                        devices.Device(id,out var adapter);
                        adapters[id]=Open<IControl>(adapter);
                    }
                }catch(COMException){}
            }
            if(adapters.Count!=1)return false;
            foreach(var ks in adapters.Values){
                var p=new Property{Set=new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),Id=connect==false?1u:0u,Flags=connect==null?512u:1u};
                if(connect.HasValue)return ks.Property(ref p,24,IntPtr.Zero,0,out _)>=0;
                var ptr=Marshal.AllocHGlobal(64);
                try{return ks.Property(ref p,24,ptr,64,out _)>=0;}
                finally{Marshal.FreeHGlobal(ptr);}
            }
        }catch(Exception){}
        return false;
    }
}
