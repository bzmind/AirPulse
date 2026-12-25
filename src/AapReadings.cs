using System;

namespace AirPulse;

// Port of the battery, primary role and wear event handling in AirPods Native.
/*
AirPods Native for Windows - protocol adapter and state handling
https://github.com/Gumko/airpods-native-win/tree/1a69ec62ef98a2ab40e793f1ddfb5fb7ef384599

MIT License

Copyright (c) 2026 AirPods Native for Windows Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.


AirPods Pro 3 earbuds and case geometry
Copyright Apple Inc. Converted from Apple's AirPods Pro 3 AR model.
https://www.apple.com/105/media/us/airpods-pro/2025/7acffb13-4adb-40b1-9393-8f1c99bc6c90/ar/airpods-pro.usdz
AirPods is a trademark of Apple Inc. AirPulse is independent of Apple.
*/
// All state belongs to a single live service channel.
internal sealed class AapReadings
{
    internal bool Active{get;private set;}
    int? handle;
    bool? primaryLeft;
    byte? first,second;
    Cell? left,right,box,unit;
    bool? caseOpen;
    DateTime dropped;
    DateTime sensorAt,closedAt;
    CasePose sensor;
    int cycle=-1,retired=-1;
    DateTime cycleAt;
    bool lostDockedPrimary,secondaryDropped;
    internal bool FreshLid(DateTime now)=>sensor.Open.HasValue&&(now-sensorAt).TotalSeconds<28;
    // Side-specific evidence received after the last wear notification. A
    // missing battery slot never stands for "outside", and the two radios may
    // report their slots separately. Keep the primary/secondary mapping intact.
    bool? newerLeft,newerRight;
    DateTime evidenceAt;
    Sample lastSingle;
    DateTime bothSince;
    internal bool FreshEvidence(DateTime now)=>(now-evidenceAt).TotalSeconds<28;
    internal CasePose Position(CasePose fallback,DateTime now){
        var pose=FreshLid(now)?sensor:fallback;
        if(!FreshEvidence(now))return pose;
        bool l=newerLeft??pose.LeftInside,r=newerRight??pose.RightInside;
        return pose.Release(!l,!r) with{LeftInside=l,RightInside=r};
    }
    bool ObservePlacement(bool? l,bool? r,DateTime now){
        if(now<evidenceAt||l==null&&r==null)return false;
        bool changed=!FreshEvidence(now)||l.HasValue&&l!=newerLeft||r.HasValue&&r!=newerRight;
        evidenceAt=now;
        if(l.HasValue)newerLeft=l;
        if(r.HasValue)newerRight=r;
        if(l==false||r==false){
            var prior=sensor;
            sensor=sensor.Release(l==false,r==false);
            if(l==false&&left?.Charging==true)left=left.Value with{Charging=false};
            if(r==false&&right?.Charging==true)right=right.Value with{Charging=false};
            if(newerLeft==false&&newerRight==false&&!sensor.Open.HasValue){
                caseOpen=null;lostDockedPrimary=secondaryDropped=false;
                cycle=retired=-1;
            }
            changed|=sensor!=prior;
        }
        return changed;
    }
    void SetLid(bool open,DateTime now){
        if(!open){
            if(caseOpen!=false)closedAt=now;
            box=box?.LastKnown;
        }
        caseOpen=open;
        if(sensor.Open.HasValue)sensor=sensor with{Open=open};
    }
    // A seat report is independent of the audio bud's battery/address stream.
    // The outside transmitter repeats an old lid counter even after closure.
    internal bool Lid(Sample s,DateTime now){
        if(now<sensorAt||now<evidenceAt)return false;
        // The ACL can move off the docked primary on close. Require a second
        // signal from the surviving bud before treating a link drop as a close.
        if(!Active&&lostDockedPrimary&&FreshLid(now)&&!s.HasSeat&&s.Case.Level==null&&
           (sensor.LeftInside?s.Left.Level==null&&s.Right.Level!=null:s.Right.Level==null&&s.Left.Level!=null)){
            lostDockedPrimary=false;SetLid(false,now);sensorAt=now;return true;
        }
        // A bud can be on the desk. A fresh live, non-charging, undocked
        // slot is enough even if neither in-ear sensor is triggered.
        bool emptyLid=s.BothOutside&&s.Case.Level.HasValue&&s.Pose.Open.HasValue;
        if(!s.HasSeat&&!emptyLid){
            return ObservePlacement(s.LeftOut?false:null,s.RightOut?false:null,now);
        }
        if(!s.FromSeat&&!emptyLid)return false;
        // Two transmitters briefly overlap. Reject only a replay of the exact
        // previous single-bud packet immediately after the second bud seats.
        if(s.Pose.LeftInside!=s.Pose.RightInside){
            if(sensor.LeftInside&&sensor.RightInside&&s==lastSingle&&
               (now-bothSince).TotalMilliseconds<150)return false;
            lastSingle=s;
        }else if(!emptyLid&&(!sensor.LeftInside||!sensor.RightInside))bothSince=now;
        if(s.Pose.Open==null||s.Case.Level==null)
            return ObservePlacement(s.Pose.LeftInside?true:s.LeftOut?false:null,
                                    s.Pose.RightInside?true:s.RightOut?false:null,now);
        bool open=s.Pose.Open.Value;
        bool same=sensor.LeftInside==s.Pose.LeftInside&&sensor.RightInside==s.Pose.RightInside;
        if(!same||!FreshLid(now))cycle=retired=-1;
        if(s.LidCycle!=cycle){
            if(s.LidCycle==retired&&(now-cycleAt).TotalSeconds<2)return false;
            retired=cycle;cycle=s.LidCycle;cycleAt=now;
        }else if(open&&caseOpen==false&&(now-closedAt).TotalMilliseconds<150)return false;
        bool changed=caseOpen!=open||!same||!FreshLid(now);
        sensor=s.Pose;sensorAt=now;lostDockedPrimary=false;
        changed|=ObservePlacement(s.Pose.LeftInside?true:s.LeftOut?false:null,
                                  s.Pose.RightInside?true:s.RightOut?false:null,now);
        SetLid(open,now);
        if(!open){
            if(sensor.LeftInside)left=left?.LastKnown;
            if(sensor.RightInside)right=right?.LastKnown;
        }
        return changed;
    }
    internal void Reset(){
        newerLeft=newerRight=null;evidenceAt=bothSince=default;lastSingle=default;
        Active=false;handle=null;primaryLeft=caseOpen=null;first=second=null;
        left=right=box=unit=null;dropped=closedAt=sensorAt=cycleAt=default;
        sensor=default;cycle=retired=-1;lostDockedPrimary=secondaryDropped=false;
    }
    internal bool Status(NativeMessage m){
        bool on=m.Connected&&!m.Safe;
        if(on==Active&&(!on||m.Handle==handle))return false;
        var now=DateTime.UtcNow;
        // AAP disconnects briefly during a role change. Keep only the recent
        // physical pose across that gap, never battery data or the old ACL.
        bool bridge=on!=Active&&!m.Safe&&FreshLid(now);
        var prior=sensor;var at=sensorAt;
        bool lostPrimary=Active&&first==2&&second is 0 or 1&&prior.LeftInside!=prior.RightInside;
        Reset();Active=on;handle=m.Handle;
        if(bridge){sensor=prior;sensorAt=at;caseOpen=prior.Open;lostDockedPrimary=lostPrimary;}
        return true;
    }
    internal bool Apply(byte[] b,DateTime now){
        if(!Active||b.Length<7||b[0]!=4||b[1]!=0||b[2]!=4||b[3]!=0||b[5]!=0)return false;
        switch(b[4]){
            case 8:
                if(b[6]!=1&&b[6]!=2)return false;
                primaryLeft=b[6]==1;
                // Extended role notifications include the secondary link bit.
                // Only interpret that bit when the secondary was actually seated.
                if(b.Length>=10&&b[7]==0&&b[9]==0&&first is 0 or 1&&second is 2 or 3){
                    if(b[8]==1&&(second==3||secondaryDropped))SetLid(true,now);
                    secondaryDropped=b[8]==0;
                    if(b[8]==0&&second==2){
                        SetLid(false,now);
                        if(primaryLeft==true)right=right?.LastKnown;else left=left?.LastKnown;
                    }
                }
                return true;
            case 6:
                if(b.Length<8||b[6]>3&&b[7]>3)return false;
                byte? a=b[6]<=3?b[6]:first,z=b[7]<=3?b[7]:second;
                // 02/03 during an ACL handoff means a seated, reporting primary
                // and an unavailable peer. It does not imply a stored pair.
                if(a==2&&z==3&&second!=2&&!(sensor.LeftInside&&sensor.RightInside))z=1;
                if(z==2&&a==3&&first!=2&&!(sensor.LeftInside&&sensor.RightInside))a=1;
                bool changed=first!=a||second!=z;
                // Only reported sides supersede a newer charging/removal observation.
                if(primaryLeft.HasValue){
                    if((primaryLeft.Value?b[6]:b[7])<=3)newerLeft=null;
                    if((primaryLeft.Value?b[7]:b[6])<=3)newerRight=null;
                }else if(a==z)newerLeft=newerRight=null;
                first=a;second=z;
                if(!changed)return true; // A duplicate position cannot cancel a newer lid edge.
                if(first<2&&second<2){
                    if(sensor.LeftInside||sensor.RightInside||!sensor.Open.HasValue){
                        sensor=default;caseOpen=null;cycle=retired=-1;
                    }
                    secondaryDropped=false;
                }else if(first==3||second==3){
                    SetLid(false,now);dropped=now;
                    if(primaryLeft.HasValue||first==second){
                        if((primaryLeft==true?first:second)==3)left=left?.LastKnown;
                        if((primaryLeft==true?second:first)==3)right=right?.LastKnown;
                    }
                }else if(first==2||second==2)SetLid(true,now);
                return true;
            case 4:
                int count=b[6];
                if(count==0||b.Length<7+5*count)return false;
                bool any=false;
                bool? incomingLeft=null,incomingRight=null;
                bool lostL=false,lostR=false,lostCase=false,caseReturned=false;
                bool seatedL=left?.Charging==true,seatedR=right?.Charging==true;
                for(int i=7;i<7+5*count;i+=5){
                    int id=b[i],percent=b[i+2],status=b[i+3];
                    if(id is not (1 or 2 or 4 or 8))continue;
                    if(percent>100&&percent!=255&&status!=4)continue;
                    if(i==7&&id is 2 or 4)primaryLeft=id==4;
                    bool lost=status==4||percent==255;
                    Cell value=lost?default:new Cell(percent,status==1);
                    // AAP 01=charging, 02=discharging. 04/FF and absent slots
                    // carry no removal evidence. Never inspect a merged cache.
                    if(!lost&&status is 1 or 2){
                        if(id==4)incomingLeft=status==1;
                        if(id==2)incomingRight=status==1;
                    }
                    any=true;
                    switch(id){
                        case 1:unit=value;break;
                        case 2:lostR=lost;right=lost?right.GetValueOrDefault().LastKnown:value;break;
                        case 4:lostL=lost;left=lost?left.GetValueOrDefault().LastKnown:value;break;
                        case 8:
                            lostCase=lost;
                            caseReturned=!lost&&(box?.Level==null||box.Value.Cached&&(now-closedAt).TotalMilliseconds>=150);
                            box=lost?box.GetValueOrDefault().LastKnown:value;
                            break;
                    }
                }
                // A fully charged bud can remain seated. In an open, reporting
                // case, trust its explicit dock flags over the absence of a zap.
                if(!lostCase&&box is {Level:not null,Cached:false}){
                    if(incomingLeft==false&&left?.Level==100)incomingLeft=null;
                    if(incomingRight==false&&right?.Level==100)incomingRight=null;
                }
                ObservePlacement(incomingLeft,incomingRight,now);
                if((incomingLeft==true||incomingRight==true)&&caseOpen==false&&
                   (now-closedAt).TotalMilliseconds>=150)SetLid(true,now);
                // A fresh case plus a live seated bud can precede wear/role.
                // A missing case by itself also occurs on insertion.
                if(caseReturned&&(left?.Charging==true||right?.Charging==true||caseOpen==null)&&
                   !(left?.Charging==true&&right?.Charging==true&&(now-dropped).TotalMilliseconds<1500))
                    SetLid(true,now);
                // If the wear event was missed, require simultaneous loss of the case
                // and an already docked bud, with its partner still reporting live.
                if(lostCase&&lostL!=lostR&&primaryLeft is bool pl){
                    bool primaryLost=pl?lostL:lostR;
                    var prior=primaryLost?first:second;
                    var other=lostL?right:left;
                    if((prior==2||prior==null&&(lostL?seatedL:seatedR))&&
                       other is {Level:not null,Cached:false,Charging:false}){
                        if(primaryLost)first=3;else second=3;
                        SetLid(false,now);dropped=now;
                    }
                }
                return any;
            default:return false;
        }
    }
    // Proximity observations supply geometry only. Every live percentage
    // comes from a battery frame on the current AirPodsHci channel.
    internal Sample Read(ushort model,CasePose ble){
        if(!Active)return new Sample(model,default,default,default,Pose:ble);
        byte? l=null,r=null;
        if(primaryLeft.HasValue||first==second){
            l=primaryLeft==true?first:second;r=primaryLeft==true?second:first;
        }
        bool Seated(byte? state,Cell? charge,bool known)=>state switch{
            0 or 1=>false,2 or 3=>true,_=>charge?.Charging==true||known
        };
        bool inL=newerLeft??Seated(l,left,ble.LeftInside),inR=newerRight??Seated(r,right,ble.RightInside);
        bool? open=caseOpen??ble.Open;
        // A wear notification locates the buds, not the lid. Carry only a
        // separately reported empty lid, never a previous occupied pose.
        if(!inL&&!inR)open=!sensor.LeftInside&&!sensor.RightInside&&sensor.Open.HasValue
            ?sensor.Open:!ble.LeftInside&&!ble.RightInside?ble.Open:null;
        // Use the last verified edge. A past "03" must not veto an opening.
        var pose=new CasePose(open,inL,inR);
        Cell Pod(Cell c,bool inside)=>inside&&open==false?c.LastKnown:
            inside?c:c with{Charging=false};
        var cbox=box.GetValueOrDefault();
        if(open==false)cbox=cbox.LastKnown;
        return new Sample(model,Pod(left.GetValueOrDefault(),inL),Pod(right.GetValueOrDefault(),inR),cbox,
            unit.GetValueOrDefault(),pose,LeftWorn:l==0,RightWorn:r==0);
    }
}
