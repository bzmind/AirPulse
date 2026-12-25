using System;
using System.Diagnostics;

namespace AirPulse;

// A started watcher can go quiet after sleep. Only rotate it if the entire
// radio is silent. Missing battery reports alone are not evidence of failure.
internal sealed class ScanHealth
{
    int count,delay;
    long due;
    internal void Reset(long now,int total){
        count=total;delay=5;
        due=now+delay*Stopwatch.Frequency;
    }
    internal bool Check(long now,int total,bool enabled){
        if(!enabled||count!=total||due==0){Reset(now,total);return false;}
        if(now<due)return false;
        delay=Math.Min(90,delay*2);
        due=now+delay*Stopwatch.Frequency;
        return true;
    }
}
