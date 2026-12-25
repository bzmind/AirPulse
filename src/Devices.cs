using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AirPulse;

internal enum BatteryLayout { Pair, Single }
internal readonly record struct DeviceSpec(ushort Id,BatteryLayout Layout,string Name,bool HasDeviceSample){
    internal bool Single=>Layout==BatteryLayout.Single;
}

internal static class Devices
{
    internal static readonly List<DeviceSpec> Supported=new();
    static readonly Dictionary<ushort,DeviceSpec> byId=new();
    static Devices(){
        using var rows=new StreamReader(Model.Resource("Devices.tsv"));
        while(rows.ReadLine() is string line){
            var parts=line.Split('\t');
            var spec=new DeviceSpec(ushort.Parse(parts[0],NumberStyles.HexNumber),
                (BatteryLayout)Enum.Parse(typeof(BatteryLayout),parts[1]),parts[2],parts.Length>3&&parts[3]=="DeviceSample");
            byId.Add(spec.Id,spec);
            Supported.Add(spec);
        }
    }
    internal static DeviceSpec Lookup(ushort id)=>byId.TryGetValue(id,out var spec)?spec:default;
    internal static string Title(string? friendly,ushort id)=>
        !string.IsNullOrWhiteSpace(friendly)?friendly!.Replace('\r',' ').Replace('\n',' ').Trim():
        Lookup(id).Name??"Searching…";
}

internal readonly record struct PairedDevice(string Id,string Name,ushort Product);

// Classic Bluetooth exposes vendor/product on the service child nodes, even
// when the owner has renamed the headset. Match only the Classic address here.
// A private BLE advertisement address cannot be treated as a Classic address.
internal static class BluetoothProducts
{
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_ID_List_SizeW(out uint size,string filter,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_ID_ListW(string filter,[Out] char[] buffer,uint length,uint flags);
    static readonly Regex service=new(@"_VID&0001004C_PID&([0-9A-F]{4})(?![0-9A-F]).*?&([0-9A-F]{12})_",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static Dictionary<string,ushort> Index(IEnumerable<string> services){
        var result=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in services){
            var m=service.Match(entry);
            if(!m.Success)continue;
            var id=ushort.Parse(m.Groups[1].Value,NumberStyles.HexNumber);
            if(Devices.Lookup(id).Id!=0)result[m.Groups[2].Value]=id;
        }
        return result;
    }
    internal static Dictionary<string,ushort> Read(){
        const uint Enumerator=1;
        for(int i=0;i<2;i++){
            if(CM_Get_Device_ID_List_SizeW(out uint size,"BTHENUM",Enumerator)!=0||size<2)break;
            var buffer=new char[size];
            if(CM_Get_Device_ID_ListW("BTHENUM",buffer,size,Enumerator)==0)
                return Index(new string(buffer).Split('\0'));
        }
        return new();
    }
    internal static ushort Find(Dictionary<string,ushort> ids,string key){
        string compact=key.Replace(":","").Replace("-","");
        foreach(var item in ids)
            if(compact.IndexOf(item.Key,StringComparison.OrdinalIgnoreCase)>=0)return item.Value;
        return 0;
    }
}
