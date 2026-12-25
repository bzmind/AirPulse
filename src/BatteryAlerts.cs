using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace AirPulse;

[Flags]
internal enum Low { None=0, Left=1, Right=2, Case=4, Headphones=8 }

internal sealed class BatteryAlerts
{
    Low notified;
    ushort model;
    int limit;
    internal void Reset(){model=0;notified=Low.None;}
    internal static Low Below(Sample report,int threshold){
        Low low=Low.None;
        if(!report.Pose.HideLeft&&!report.Left.Cached&&report.Left.Level<threshold)low|=Low.Left;
        if(!report.Pose.HideRight&&!report.Right.Cached&&report.Right.Level<threshold)low|=Low.Right;
        if(!report.Case.Cached&&report.Case.Level<threshold)low|=Low.Case;
        if(!report.Unit.Cached&&report.Unit.Level<threshold)low|=Low.Headphones;
        return low;
    }
    // Called only for accepted broadcasts. Missing components neither raise
    // an alert nor clear the latch. A reading at/above the threshold rearms it.
    internal Low Observe(Sample report,int threshold){
        if(limit!=threshold||model!=report.Model){Reset();limit=threshold;model=report.Model;}
        var current=Below(report,threshold);
        Low fresh=current&~notified;
        if(!report.Left.Cached&&report.Left.Level>=threshold)notified&=~Low.Left;
        if(!report.Right.Cached&&report.Right.Level>=threshold)notified&=~Low.Right;
        if(!report.Case.Cached&&report.Case.Level>=threshold)notified&=~Low.Case;
        if(!report.Unit.Cached&&report.Unit.Level>=threshold)notified&=~Low.Headphones;
        notified|=current;
        return fresh==Low.None?Low.None:current;
    }
}

// Reuse the frozen mesh data. A popup owns its own brushes, so an alert
// never changes the materials in the main window or the hover card.
internal sealed class AlertTint
{
    readonly Dictionary<(Low,Color),SolidColorBrush> colors=new();
    Low active;
    bool animated;
    SolidColorBrush Brush(Low part,Color color){
        var key=(part,color);
        if(!colors.TryGetValue(key,out var brush))colors[key]=brush=new SolidColorBrush(color);
        return brush;
    }
    internal Model3D Copy(Model3D source,Low part){
        if(source is Model3DGroup group){
            var copy=new Model3DGroup{Transform=group.Transform};
            foreach(var item in group.Children)copy.Children.Add(Copy(item,part));
            return copy;
        }
        var model=(GeometryModel3D)source;
        Material Paint(Material material){
            if(material is MaterialGroup stack){
                var replacement=new MaterialGroup();
                foreach(var layer in stack.Children)replacement.Children.Add(Paint(layer));
                return replacement;
            }
            if(material is DiffuseMaterial d&&d.Brush is SolidColorBrush c)
                return new DiffuseMaterial(Brush(part,c.Color));
            return material;
        }
        return new GeometryModel3D(model.Geometry,Paint(model.Material)){Transform=model.Transform,
            BackMaterial=model.BackMaterial==null?null:Paint(model.BackMaterial)};
    }
    internal void Set(Low low,bool motion){
        if(low==active&&animated==motion)return;
        active=low;animated=motion;
        foreach(var entry in colors){
            var (part,normal)=entry.Key;
            var brush=entry.Value;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,null);
            brush.Color=normal;
            if((part&low)==0||normal.R<75)continue;
            var red=Color.FromRgb(normal.R,(byte)(normal.G*.22),(byte)(normal.B*.25));
            if(!motion){brush.Color=red;continue;}
            brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(normal,red,TimeSpan.FromSeconds(.69)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
                AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        }
    }
}
