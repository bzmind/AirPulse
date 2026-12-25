using System;
using System.Windows;
using System.Windows.Media;

namespace AirPulse;

internal sealed class BatteryMeter : FrameworkElement
{
    int? level;
    bool charging;
    static readonly Geometry Bolt=CreateBolt();
    static Geometry CreateBolt(){
        // Optical centre of the battery body, excluding the terminal.
        var shape=Geometry.Parse("M 11.6,1.35 L 6.85,6.6 L 9.55,6.6 L 8.2,10.65 L 12.95,5.4 L 10.25,5.4 Z");
        shape.Freeze();return shape;
    }
    internal BatteryMeter(){
        Width=22;Height=12;Margin=new Thickness(0,2,5,0);
        VerticalAlignment=VerticalAlignment.Center;
    }
    internal void Resize(double factor){
        if(LayoutTransform.Value.M11!=factor)LayoutTransform=new ScaleTransform(factor,factor);
        Margin=new Thickness(0,2*factor,5*factor,0);
    }
    internal void Update(int? percent,bool isCharging=false){
        if(level==percent&&charging==isCharging)return;
        charging=isCharging;
        level=percent;InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc){
        var c=Tray.ChargeColor(level switch{null=>null,<=20=>10,<65=>50,_=>100});
        var ink=new SolidColorBrush(Color.FromRgb(c.R,c.G,c.B));
        dc.DrawRoundedRectangle(null,new Pen(ink,1.25),new Rect(.75,.75,18.3,10.5),3,3);
        dc.DrawRoundedRectangle(ink,null,new Rect(20.3,4,1.7,4),.8,.8);
        if(level is not int n)return;
        var bounds=new Rect(2.4,2.4,15,7.2);
        dc.PushClip(new RectangleGeometry(bounds,1.55,1.55));
        dc.DrawRectangle(ink,null,new Rect(bounds.X,bounds.Y,bounds.Width*n/100,bounds.Height));
        dc.Pop();
        if(charging){
            var dark=new SolidColorBrush(Color.FromRgb(14,14,14));
            dc.DrawGeometry(Brushes.White,new Pen(dark,1.65){LineJoin=PenLineJoin.Round},Bolt);
            dc.DrawGeometry(Brushes.White,null,Bolt);
        }
    }
}
