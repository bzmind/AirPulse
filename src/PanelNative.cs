using System;
using System.IO;
using System.Windows;
namespace AirPulse;

internal sealed partial class Panel
{
    readonly NativeFeed native=new();
    readonly AapReadings aap=new();
    ushort ProductId=>track.Expected!=0?track.Expected:track.Product!=0?track.Product:lastProduct;
    CasePose DisplayPose=>Reading(DateTime.UtcNow).Pose;
    // Per-device display history. Never feed cached levels into the live tracker.
    Sample remembered;
    Sample ForDisplay(DateTime now){
        var s=Reading(now);
        var pose=s.Pose;
        if(remembered.Model!=0&&ProductId!=0&&remembered.Model!=ProductId)remembered=default;
        if(Devices.Lookup(ProductId).Single)return s;
        Cell Show(Cell value,Cell old,bool unavailable){
            if(value.Level==null)value=old.LastKnown;
            return unavailable?value.LastKnown:value;
        }
        remembered=s with{Model=ProductId,Pose=pose,
            Left=Show(s.Left,remembered.Left,pose.HideLeft),
            Right=Show(s.Right,remembered.Right,pose.HideRight),
            Case=Show(s.Case,remembered.Case,pose.Open==false)};
        return remembered;
    }
    partial void PreviewSample(DateTime now,ref Sample sample);
    Sample Reading(DateTime now){
        var pose=aap.Position(track.Pose,now);
        var sample=aap.Read(ProductId,pose);
        PreviewSample(now,ref sample);
        return sample;
    }
    DateTime? batteryOffline;
    int? lastReason;
    void OnNative(NativeMessage m){
        if(exiting)return;
        var now=DateTime.UtcNow;
        if(m.Kind=="offline"){
            batteryOffline??=now;
            RenderTrace.Log("waiting for battery feed");
            Render();
            return;
        }
        if(m.Kind=="status"){
            bool back=batteryOffline.HasValue;
            batteryOffline=null;
            if(back)RenderTrace.Log("battery feed restored");
            if(m.Reason!=lastReason){
                lastReason=m.Reason;
                // Only retain the last reported controller code, never addresses or packets.
                if(m.Reason is int reason && !preview)System.Threading.Tasks.Task.Run(()=>{
                    try{File.WriteAllText(Path.ChangeExtension(file,"disconnect.log"),$"{now:O} observed HCI reason 0x{reason:X2}");}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                });
            }
            if(aap.Status(m)||back){
                RenderTrace.Log($"AAP active={aap.Active}");
                if(!aap.Active)notification?.Dismiss();
                Render();
            }
            return;
        }
        if(m.Bytes() is not byte[] data)return;
        if(m.Kind=="ble_proximity"){
            if(Sample.Decode(data) is Sample s&&s.Model==ProductId&&aap.Lid(s,now))Render(); // independent of ACL status
            return;
        }
        if(!aap.Apply(data,now))return;
        Render();
        if(data[4]==4)CheckAlert(Reading(now),now);
    }
    void CheckAlert(Sample report,DateTime now){
        if(options[Preferences.Alerts]!=1)return;
        var low=report.HasBattery?alerts.Observe(report,options[Preferences.Threshold]):Low.None;
        var current=Reading(now);
        var active=BatteryAlerts.Below(current,options[Preferences.Threshold]);
        if(low!=Low.None&&active!=Low.None){
            popup?.Dismiss();
            (notification??=new Popup(model,options,()=>{},_=>false)).Present(current,false,active);
        }else if(notification?.WarningActive==true)notification.Update(current==default?report:current);
    }
}
