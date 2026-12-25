using System;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace AirPulse;

internal sealed partial class Model
{
    // One transition per joint. A changed target starts from the rendered pose.
    sealed class Joint
    {
        double origin,start,span;
        internal double Value {get;private set;}
        internal double Target {get;private set;}
        internal void Go(double target,double now,double delay,double duration,bool animate){
            if(!animate){Value=Target=target;span=0;return;}
            if(Target==target)return;
            origin=Value;Target=target;start=now+delay;
            span=duration*Math.Sqrt(Math.Abs(target-origin));
        }
        internal bool Tick(double now){
            if(span<=0||now>=start+span){Value=Target;span=0;return false;}
            double t=Math.Max(0,(now-start)/span);
            Value=origin+(Target-origin)*t*t*(3-2*t);
            return true;
        }
    }
    sealed class Pod
    {
        internal readonly Joint Dock=new();
        internal readonly MatrixTransform3D Transform=new();
        readonly int side;
        internal Pod(int side){this.side=side;}
        readonly System.Collections.Generic.List<(GeometryModel3D item,MeshGeometry3D full,MeshGeometry3D seated)> skins=new();
        bool seated;
        // Don't submit the stem under the opaque housing. Keep all triangles
        // crossing the cut, well below the rim even at the switching point.
        internal void Prepare(GeometryModel3D item,MeshGeometry3D full){
            var end=Placement(1,0);
            var positions=full.Positions;
            var hidden=new bool[positions.Count];
            for(int j=0;j<hidden.Length;j++)hidden[j]=end.Transform(positions[j]).Y<-.55;
            var original=full.TriangleIndices;
            var indices=new Int32Collection();
            for(int j=0;j<original.Count;j+=3){
                int a=original[j],b=original[j+1],c=original[j+2];
                if(hidden[a]&&hidden[b]&&hidden[c])continue;
                indices.Add(a);indices.Add(b);indices.Add(c);
            }
            if(indices.Count==original.Count)return;
            // An empty WPF index collection would draw an unindexed triangle list.
            var clipped=indices.Count==0?new MeshGeometry3D():new MeshGeometry3D{
                Positions=positions,Normals=full.Normals,TriangleIndices=indices};
            clipped.Freeze();
            skins.Add((item,full,clipped));
        }
        internal void Apply(double clearance){
            double t=Dock.Value;
            Transform.Matrix=Placement(t,clearance);
            if(seated==(t>=.97))return;
            seated=t>=.97;
            foreach(var skin in skins)skin.item.Geometry=seated?skin.seated:skin.full;
        }
        Matrix3D Placement(double t,double clearance){
            // Tilt the silicone tip toward the inner bowl before the stem seats.
            var pivot=new Point3D(-side*1.88,1.10,-.1);
            var matrix=Matrix3D.Identity;
            double turn=Math.Min(1,t*1.35);
            matrix.RotateAt(new Quaternion(new Vector3D(0,1,0),side*48*turn),pivot);
            matrix.RotateAt(new Quaternion(new Vector3D(1,0,0),-14*turn),pivot);
            matrix.RotateAt(new Quaternion(new Vector3D(0,0,1),side*10*turn),pivot);
            matrix.Translate(new Vector3D(-side*.09*t,.23-3.49*t+clearance*(1-t),.29*t+.16*Math.Sin(Math.PI*t)));
            return matrix;
        }
    }
    readonly Pod leftPod=new(1),rightPod=new(-1);
    readonly Joint shut=new(),recenter=new();
    readonly TranslateTransform3D caseCenter=new();
    // Original USD pivot and the inverse of its authored open rotation.
    readonly RotateTransform3D lid=new(new AxisAngleRotation3D(new Vector3D(1,0,0),115),0,.11512,-.99223);
    bool rigRunning,initialized;
    static double Clock=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
    internal void Pose(bool visible,bool front,bool motion,CasePose pose){
        // The hinge can close independently of either docking joint.
        bool closed=!front||pose.Open==false;
        bool left=!front||pose.LeftInside,right=!front||pose.RightInside;
        bool animate=visible&&active&&motion&&!Single;
        double now=Clock;
        var l=leftPod.Dock;var r=rightPod.Dock;
        if(initialized&&(animate||!rigRunning)&&l.Target==(left?1:0)&&r.Target==(right?1:0)&&shut.Target==(closed?1:0))return;
        initialized=true;
        double release=!closed?shut.Value*.19:0;
        double closeDelay=closed&&((left&&l.Value<.98)||(right&&r.Value<.98))?.245:0;
        l.Go(left?1:0,now,release,.34,animate);
        r.Go(right?1:0,now,release,.34,animate);
        shut.Go(closed?1:0,now,closeDelay,left&&right?.31:.235,animate);
        recenter.Go(left&&right?1:0,now,0,.43,animate);
        ApplyPose(now);
    }
    void AnimatePose(object? sender,EventArgs args)=>ApplyPose(Clock);
    void ApplyPose(double now){
        bool more=shut.Tick(now)|leftPod.Dock.Tick(now)|rightPod.Dock.Tick(now)|recenter.Tick(now);
        if(more!=rigRunning){
            rigRunning=more;
            if(more)CompositionTarget.Rendering+=AnimatePose;
            else CompositionTarget.Rendering-=AnimatePose;
        }
        ((AxisAngleRotation3D)lid.Rotation).Angle=115*shut.Value;
        // Give an undocked stem clearance over the moving front lip.
        double clearance=.43*shut.Value+.65*Math.Pow(Math.Sin(Math.PI*shut.Value),2);
        leftPod.Apply(clearance);rightPod.Apply(clearance);
        caseCenter.OffsetY=.67+.28*shut.Value;
        caseCenter.OffsetZ=.64*(1-shut.Value);
        center.OffsetY=-CenterY+recenter.Value*(1.02+.32*shut.Value);
        if(Settled&&active&&!Single)Arrived?.Invoke();
    }
}
