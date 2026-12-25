using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Area=System.Drawing.Rectangle;

namespace AirPulse;

internal sealed class HoverCard : PodsFlyout
{
    Area icon;
    readonly TrayTooltip tooltip;
    internal bool Preview{get;private set;}
    protected override bool PassThrough=>true;
    protected override double Zoom=>settings[Preferences.HoverScale]/1000d;
    protected override Area WorkArea=>Forms.Screen.FromRectangle(icon).WorkingArea;
    internal HoverCard(Model model,int[] options):base(model,options,true){
        tooltip=new TrayTooltip(this);
        Closed+=(_,_)=>tooltip.Stop();
    }
    internal void CheckTooltip()=>tooltip.Probe();
    protected override void Stopping()=>tooltip.Stop();
    internal void Prewarm(){
        icon=new Area(Forms.Cursor.Position,new System.Drawing.Size(1,1));
        Warm();
    }
    protected override (int x,int y) Location(int w,int h)=>ByIcon(icon,w,h);
    internal void Present(Area rect,Sample now,Sample recent,bool preview){
        icon=rect;Preview=preview;
        Update(now,recent);Start();
        if(preview)tooltip.Stop();else tooltip.Start(rect);
    }
    internal void Update(Sample current,Sample recent)=>Bind(current,recent);
}
