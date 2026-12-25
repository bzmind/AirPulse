using System;

namespace AirPulse;

// A seated transmitter repeats the same opening count while the lid closes.
// The peer's public packet can lack both the docked bud and the case. Treat
// these streams separately: don't turn lost fields into a new opening.
internal sealed class LidHistory
{
    int cycle=-1,previous=-1;
    DateTime changed,firstRetry,removing;
    bool directClose;
    CasePose released;
    DateTime releasedAt;
    internal void Clear(){
        previous=cycle=-1;released=default;releasedAt=default;
        changed=firstRetry=removing=default;directClose=false;
    }
    internal CasePose Filter(CasePose prior,CasePose proposed,Sample raw,DateTime now){
        if(!proposed.LeftInside&&!proposed.RightInside&&proposed.Open==null){
            // A standalone battery repeat has no say over a known empty lid.
            if(!prior.LeftInside&&!prior.RightInside&&prior.Open.HasValue)return prior;
            if(raw.BothOutside){
                // Clear the pose now, but retain the originating lid cycle so
                // its last close cannot undo a new opening after reinsertion.
                if(prior.Open.HasValue){released=prior;releasedAt=now;}
                firstRetry=removing=default;directClose=false;return default;
            }
            // During a handoff, the last two levels may be repeated without
            // any dock bits. Don't lift a seated model on a single such frame.
            bool worn=prior.LeftInside&&raw.LeftWorn||prior.RightInside&&raw.RightWorn;
            if(prior.Open==false&&prior.LeftInside!=prior.RightInside&&proposed.Open==null&&
               !worn&&raw.Left.Level!=null&&raw.Right.Level!=null){
                if(removing==default)removing=now;
                if((now-removing).TotalMilliseconds<350)return prior;
            }
            Clear();return proposed;
        }
        removing=default;
        bool sameSlots=prior.LeftInside==proposed.LeftInside&&prior.RightInside==proposed.RightInside;
        bool reinserted=prior==default&&released.Open.HasValue&&(now-releasedAt).TotalSeconds<2&&
            released.LeftInside==proposed.LeftInside&&released.RightInside==proposed.RightInside;
        if(!sameSlots&&!reinserted)Clear();
        released=default;
        bool direct=raw.Pose.Open.HasValue&&(raw.HasSeat||raw.Case.Level.HasValue);
        int incoming=raw.LidCycle;
        if(direct&&incoming>=0){
            if(incoming!=cycle){
                // Counts wrap from 7 to 0. Only reject a replay of the
                // preceding count, never compare these as ordered integers.
                if(incoming==previous&&(now-changed).TotalSeconds<8)return prior;
                previous=cycle;cycle=incoming;changed=now;
                firstRetry=default;
            }else if(prior.Open==false&&proposed.Open==true){
                // A new count is decisive. Some models don't increment it,
                // so permit consistent fresh reports after a quiet interval.
                if(firstRetry==default)firstRetry=now;
                if((now-firstRetry).TotalSeconds<(directClose?1.2:.55))return prior;
            }
        }
        if(proposed.Open==false){
            if(prior.Open!=false)directClose=false;
            directClose|=direct;
            firstRetry=default;
        }else if(proposed.Open==true&&direct){
            firstRetry=default;directClose=false;
        }
        return proposed;
    }
}
