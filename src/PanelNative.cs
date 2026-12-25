using System;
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
        var last=track.Recent(now);
        Cell Show(Cell value,Cell old,Cell ble,bool unavailable){
            if(value.Level==null)value=(old.Level!=null?old:ble).LastKnown;
            return unavailable?value.LastKnown:value;
        }
        remembered=s with{Model=ProductId,Pose=pose,
            Left=Show(s.Left,remembered.Left,last.Left,pose.HideLeft),
            Right=Show(s.Right,remembered.Right,last.Right,pose.HideRight),
            Case=Show(s.Case,remembered.Case,last.Case,pose.Open==false)};
        return remembered;
    }
    Sample Reading(DateTime now,bool recent=false){
        var fallback=recent?track.Recent(now):failure==null&&track.Live(now)?track.CurrentAt(now):default;
        var pose=aap.Position(track.Pose,now);
        return aap.Merge(fallback with{Pose=pose},ProductId,pose);
    }
    void OnNative(NativeMessage m){
        if(exiting)return;
        var now=DateTime.UtcNow;
        if(m.Kind=="status"){
            if(aap.Status(m))Render();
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
