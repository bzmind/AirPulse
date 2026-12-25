using System;
namespace AirPulse;

// A position report and a battery reading have independent lifetimes.
// Only retain history across a plausible handoff within the selected pair.
internal sealed class Tracker
{
    internal ushort Product {get;private set;}
    internal ushort Expected {get;private set;}
    internal DateTime Last, LastCase, LastLeft, LastRight, LastUnit;
    internal Cell Case, Left, Right, Unit;
    internal int Signal=127;
    internal ulong Address;
    DateTime radioAt,seatAt;
    ulong partner,seatSource;
    bool separateReport;
    readonly LidHistory lid=new();
    Sample broadcast,lastRaw;
    internal bool HasPosition(DateTime now)=>Fresh(radioAt,now)&&broadcast.HasSeat;
    internal bool RecentTraffic(DateTime now)=>(now-radioAt).TotalSeconds<60;
    internal CasePose Pose=>broadcast.Pose;
    static bool Fresh(DateTime at,DateTime now)=>(now-at).TotalSeconds<28;
    internal bool Live(DateTime now)=>Fresh(Last,now)&&CurrentAt(now)!=default;
    internal Sample CurrentAt(DateTime now){
        if(!Fresh(radioAt,now))return default;
        if(broadcast.Unit.Level.HasValue)return broadcast;
        var l=Fresh(LastLeft,now)?broadcast.Left:default;
        var r=Fresh(LastRight,now)?broadcast.Right:default;
        var c=Fresh(LastCase,now)?broadcast.Case:default;
        if(l.Level==null&&r.Level==null&&c.Level==null)return default;
        return broadcast with{Left=l,Right=r,Case=c};
    }
    internal void EndSession(){lid.Clear();radioAt=seatAt=default;partner=seatSource=0;separateReport=false;broadcast=lastRaw=default;Signal=127;Expected=0;}
    void Reset(){
        EndSession();
        Product=0;Address=0;
        Left=Right=Case=Unit=default;
        Last=LastLeft=LastRight=LastCase=LastUnit=default;
    }
    internal void Select(ushort product,bool changedDevice){
        if(changedDevice||product!=0&&Product!=0&&Product!=product)Reset();
        Expected=product;
    }
    bool Handoff(Sample next,ulong address,int db,DateTime now){
        if(Product!=next.Model||next.Unit.Level.HasValue||Expected==0)return false;
        if(address!=0&&address==partner)return true;
        if(!RecentTraffic(now)||Signal==127||db==127||Math.Abs(Signal-db)>18)return false;
        // A bud can take over advertising as its partner seats. Don't transfer
        // history solely because two nearby pairs share the same model.
        bool Match(Cell old,Cell current,DateTime at)=>old.Level.HasValue&&current.Level==old.Level&&
            (now-at).TotalSeconds<60;
        bool left=Match(Left,next.Left,LastLeft),right=Match(Right,next.Right,LastRight);
        if(next.Left.Level!=null&&Left.Level!=null&&!left||
           next.Right.Level!=null&&Right.Level!=null&&!right)return false;
        // Pro 3 can transmit two complementary single-slot records under
        // different addresses, one seated and the other being worn.
        bool complementary=Product==0x2027&&(now-radioAt).TotalSeconds<4&&
            ((lastRaw.LeftWorn&&next.Pose.RightInside||lastRaw.Pose.LeftInside&&next.RightWorn)&&
                lastRaw.Right.Level==null&&next.Left.Level==null||
             (lastRaw.RightWorn&&next.Pose.LeftInside||lastRaw.Pose.RightInside&&next.LeftWorn)&&
                lastRaw.Left.Level==null&&next.Right.Level==null);
        return complementary||left&&right||left&&(Pose.RightInside||next.HasSeat)||
               right&&(Pose.LeftInside||next.HasSeat);
    }
    CasePose Resolve(Sample next,ulong address,DateTime now){
        var pose=next.Pose;
        if(pose.Open.HasValue||next.Unit.Level.HasValue)return next.Pose;
        var prior=Pose;
        if(next.HasSeat){
            if(prior.LeftInside==pose.LeftInside&&prior.RightInside==pose.RightInside)
                return pose with{Open=prior.Open};
            return pose;
        }
        // Two live non-docked levels override an old address/seat immediately.
        if(next.BothOutside)return default;
        if(next.Minimum==null)return prior;
        if(prior.LeftInside&&prior.RightInside&&(next.LeftOut||next.RightOut))
            return prior.Release(next.LeftOut,next.RightOut);
        bool absentL=next.Left.Level==null&&!next.LeftWorn;
        bool absentR=next.Right.Level==null&&!next.RightWorn;
        if(!absentL&&!absentR){
            // A peer may still send the two old levels without speaking for
            // the docked side. Actual removal or wear beats that stale copy.
            if(prior.LeftInside!=prior.RightInside&&address!=seatSource&&
                !(prior.LeftInside?next.LeftWorn:next.RightWorn)&&RecentTraffic(now))return prior;
            return pose;
        }
        bool known=absentL?prior.LeftInside:prior.RightInside;
        bool worn=absentL?next.RightWorn:next.LeftWorn;
        // A missing percentage alone says nothing about placement. The
        // opposite bud can keep broadcasting after the case stops reporting.
        if(known&&prior.Open==false)return new(false,absentL,absentR);
        // A live report from the opposite emitter has no case fields of
        // its own. Never override a concurrent direct lid observation with it.
        bool split=known&&separateReport&&address!=seatSource;
        if(known&&prior.Open==true&&(now-seatAt).TotalSeconds<2.5&&
           (address!=seatSource||!next.ClosedHint))return prior;
        bool dropped=(absentL?broadcast.Left.Level:broadcast.Right.Level)!=null;
        bool lostCase=known&&RecentTraffic(now)&&(broadcast.Case.Level!=null||worn&&(split||dropped));
        if(next.Case.Level==null&&(next.ClosedHint&&(known||worn)||lostCase))
            return new(false,absentL,absentR);
        if(known&&RecentTraffic(now))return new(prior.Open,absentL,absentR);
        return pose;
    }
    internal bool Accept(Sample sample,ulong address,int db,DateTime now){
        if(Devices.Lookup(sample.Model).Id==0||Expected!=0&&sample.Model!=Expected||
           now<radioAt||!sample.HasBattery&&!sample.HasSeat)return false;
        if(now==radioAt&&address==Address&&sample==lastRaw)return false;
        bool switching=Address!=address||Product!=sample.Model;
        if(switching&&!Handoff(sample,address,db,now)){
            if((now-radioAt).TotalSeconds<1.2 && Signal!=127 && (db==127||db<Signal+9))return false;
            if(Product!=sample.Model&&Fresh(radioAt,now)&&Signal!=127&&(db==127||db<Signal+9))return false;
            ushort expected=Expected;
            Reset();Expected=expected;Product=sample.Model;
        }else if(switching)partner=Address;
        lastRaw=sample;
        var proposed=Resolve(sample,address,now);
        var accepted=lid.Filter(Pose,proposed,sample,now);
        sample=sample with{Pose=accepted};
        if(lastRaw.HasSeat&&accepted==lastRaw.Pose){
            seatAt=now;seatSource=address;
            separateReport=lastRaw.Pose.LeftInside!=lastRaw.Pose.RightInside&&
                (lastRaw.Pose.LeftInside?lastRaw.Right:lastRaw.Left).Level==null;
        }else if(!sample.HasSeat)separateReport=false;
        if(sample.Unit.Level!=null){LastUnit=now;Unit=sample.Unit;}
        if(sample.Left.Level!=null){LastLeft=now;Left=sample.Left;}
        if(sample.Right.Level!=null){LastRight=now;Right=sample.Right;}
        if(sample.Case.Level!=null){LastCase=now;Case=sample.Case;}
        if(sample.HasBattery)Last=now;
        // Merge short, interleaved reports without changing the saved
        // measurement times. Invalid and expired levels stay unavailable.
        if(partner!=0||sample.Minimum==null)
            sample=sample with{
                Left=sample.Left.Level.HasValue?sample.Left:broadcast.Left,
                Right=sample.Right.Level.HasValue?sample.Right:broadcast.Right
            };
        if(separateReport&&address!=seatSource&&sample.Pose.Open==true&&sample.Case.Level==null)
            sample=sample with{Case=broadcast.Case};
        Signal=db;Address=address;radioAt=now;broadcast=sample;
        return true;
    }
    internal int? Value(int mode,DateTime now){
        var s=CurrentAt(now).VisibleLevels;
        if(!Live(now))return null;
        if(s.Unit.Level!=null)return s.Unit.Level;
        return mode switch{1=>s.Left.Level,2=>s.Right.Level,3=>s.Case.Level,_=>s.Minimum};
    }
    internal Sample Recent(DateTime now){
        Cell Valid(Cell saved,DateTime at)=>(now-at).TotalMinutes<30?saved:default;
        return new(Product,Valid(Left,LastLeft),Valid(Right,LastRight),Valid(Case,LastCase),Valid(Unit,LastUnit),Pose);
    }
}
