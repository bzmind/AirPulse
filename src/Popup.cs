using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace AirPulse;

internal abstract class PodsFlyout : Flyout
{
    sealed class Level : StackPanel
    {
        readonly TextBlock number=new(){FontWeight=FontWeights.SemiBold,FontSize=15,VerticalAlignment=VerticalAlignment.Center};
        readonly BatteryMeter icon=new();
        readonly StackPanel row=new(){Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        readonly TextBlock side=new(){Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,6,0)};
        internal Level(string name){
            HorizontalAlignment=HorizontalAlignment.Center;Margin=new Thickness(5,0,5,0);
            side.Text=name;number.Foreground=Brushes.White;
            row.Children.Add(side);row.Children.Add(icon);row.Children.Add(number);
            Children.Add(row);
        }
        Lettering? applied;
        bool charging;
        internal void Set(Lettering style,Cell c){ 
            if(applied==style&&number.Text==c.Label&&charging==c.Charging)return;
            charging=c.Charging;
            applied=style;
            style.Style(side,12);
            style.Style(number,15,true);
            icon.Resize(style.DigitPercent/100d);
            icon.Update(c.Level,c.Charging);number.Text=c.Label;
            row.InvalidateMeasure();InvalidateMeasure();
        }
    }
    readonly Level left,right,battery,unit;
    readonly StackPanel pair=new(),headphones=new(),box=new(),meters=new(){Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
    readonly Model product;
    readonly Border divider=new(){Width=1,Height=88,Margin=new Thickness(4,0,4,0),Background=Ink("#24FFFFFF")};
    readonly AxisAngleRotation3D spin=new(new Vector3D(0,1,0),-12);
    protected readonly int[] settings;
    readonly bool compact;
    readonly AnimationClock clock;
    readonly AlertTint? tint;
    readonly TextBlock title=new(){FontWeight=FontWeights.SemiBold,FontSize=15,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,13,0,0)};
    static TextBlock AlertLabel()=>new(){
        Text="Low battery",HorizontalAlignment=HorizontalAlignment.Center,
        Foreground=Ink("#FF575A"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,0,1)
    };
    readonly TextBlock pairWarning=AlertLabel(),caseWarning=AlertLabel(),unitWarning=AlertLabel();
    readonly Border dismiss=new(){
        Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Ink("#20FFFFFF"),
        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,11,14,0),
        ToolTip="Dismiss",Child=new System.Windows.Shapes.Path{
            Data=System.Windows.Media.Geometry.Parse("M 0 0 L 9 9 M 9 0 L 0 9"),Stroke=Brushes.White,StrokeThickness=1.4,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round}
    };
    internal bool HasCase=>box.Visibility==Visibility.Visible;
    internal double Angle=>spin.Angle;
    internal Low Highlighted{get;private set;}
    protected bool IsNotification;
    internal bool WarningActive=>Displayed&&IsNotification;
    internal void Refit()=>Place();
    protected PodsFlyout(Model model,int[] options,bool compact):base(compact?296:361,compact?148:184,false,options,compact?3:1){
        this.compact=compact;product=model;
        if(!compact)tint=new AlertTint();
        left=new Level("L");right=new Level("R");
        unit=new Level("Battery");battery=new Level("Case");
        clock=new DoubleAnimation(-12,348,TimeSpan.FromSeconds(6)){RepeatBehavior=RepeatBehavior.Forever}.CreateClock();
        spin.ApplyAnimationClock(AxisAngleRotation3D.AngleProperty,clock);
        clock.Controller.Pause();
        settings=options;
        var body=new StackPanel();
        if(compact){
            body.LayoutTransform=new ScaleTransform(.82,.82);
            title.Margin=new Thickness(0,10,0,0);
        }
        title.Text=model.Title;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var header=new Grid();
        header.Children.Add(title);header.Children.Add(dismiss);
        body.Children.Add(header);
        pair.Children.Add(pairWarning);box.Children.Add(caseWarning);headphones.Children.Add(unitWarning);
        dismiss.Visibility=pairWarning.Visibility=caseWarning.Visibility=unitWarning.Visibility=Visibility.Collapsed;
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,3,0,0)};
        box.Children.Add(model.Miniature(true,spin,false,tint));box.Children.Add(battery);
        headphones.Visibility=Visibility.Collapsed;
        headphones.Children.Add(model.Miniature(false,spin,true,tint));headphones.Children.Add(unit);
        row.Children.Add(headphones);
        pair.Children.Add(model.Miniature(false,spin,false,tint));
        meters.Children.Add(left);meters.Children.Add(right);pair.Children.Add(meters);
        row.Children.Add(pair);row.Children.Add(divider);row.Children.Add(box);body.Children.Add(row);
        SetBody(body);
    }
    protected void Start(){
        Reveal(settings[4]==1);
        if(IsNotification){
            clock.Controller.Pause();
            spin.ApplyAnimationClock(AxisAngleRotation3D.AngleProperty,null);
            spin.Angle=0;
        }else{
            spin.ApplyAnimationClock(AxisAngleRotation3D.AngleProperty,clock);
            if(Motion)clock.Controller.Resume();else clock.Controller.Pause();
        }
    }
    protected void Bind(Sample s,Sample recent,Low low=Low.None){
        bool single=product.Single;
        bool show=!single&&s.Case is {Level:not null,Cached:false}&&s.Pose.Open!=false;
        pair.Visibility=single?Visibility.Collapsed:Visibility.Visible;
        headphones.Visibility=single?Visibility.Visible:Visibility.Collapsed;
        box.Visibility=divider.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        var type=Lettering.Read(settings,compact?3:1);
        type.Mixed(title,product.DisplayTitle,15);
        left.Set(type,s.Left.Level==null?recent.Left.LastKnown:s.Left);
        right.Set(type,s.Right.Level==null?recent.Right.LastKnown:s.Right);
        battery.Set(type,s.Case);
        unit.Set(type,s.Unit.Level==null?recent.Unit:s.Unit);
        Highlighted=low;
        tint?.Set(low,settings[4]==1&&SystemParameters.ClientAreaAnimation);
        var unlimited=new Size(double.PositiveInfinity,double.PositiveInfinity);
        bool alert=low!=Low.None;
        dismiss.Visibility=IsNotification?Visibility.Visible:Visibility.Collapsed;
        var buds=low&(Low.Left|Low.Right);
        void Caption(TextBlock block,bool active,double offset=0){
            block.Visibility=!alert?Visibility.Collapsed:active?Visibility.Visible:Visibility.Hidden;
            type.Style(block,13);
            block.RenderTransform=new TranslateTransform(offset,0);
            block.Measure(unlimited);
        }
        // Miniature projects the two earbud heads about 32 DIPs to either
        // side of its centre. Both low buds share a single centred caption.
        Caption(pairWarning,buds!=Low.None,buds==Low.Left?-32:buds==Low.Right?32:0);
        Caption(caseWarning,(low&Low.Case)!=0);
        Caption(unitWarning,(low&Low.Headphones)!=0);
        var levels=single?(FrameworkElement)unit:meters;
        // WPF normally bubbles invalidations on the next layout pass. Measure
        // now so a reused notification never inherits the prior font's bounds.
        if(!left.IsMeasureValid||!right.IsMeasureValid)meters.InvalidateMeasure();
        levels.Measure(unlimited);battery.Measure(unlimited);
        double k=Math.Max(type.TextPercent,type.DigitPercent)/100d;
        double pairWidth=Math.Ceiling(Math.Max(194+Math.Max(-36,(k-1)*160),levels.DesiredSize.Width+4));
        double caseWidth=Math.Ceiling(Math.Max(136,battery.DesiredSize.Width+12));
        if(alert){
            pairWidth=Math.Max(pairWidth,Math.Ceiling(pairWarning.DesiredSize.Width+80));
            caseWidth=Math.Max(caseWidth,Math.Ceiling(caseWarning.DesiredSize.Width+16));
        }
        pair.Width=headphones.Width=pairWidth;box.Width=caseWidth;
        double width=pairWidth+22+(show?caseWidth+9:0);
        title.MaxWidth=width-(IsNotification?80:24);
        title.Measure(unlimited);
        double height=184+Math.Max(0,title.DesiredSize.Height-(compact?31:34))+
            Math.Max(0,Math.Max(levels.DesiredSize.Height,show?battery.DesiredSize.Height:0)-21)+pairWarning.DesiredSize.Height;
        if(compact){
            width=Math.Max(show?270:156,Math.Round(width*.82)+(show?0:3));
            height=148+Math.Ceiling((height-184)*.82);
        }
        width=Math.Ceiling(width);height=Math.Ceiling(height);
        if(DesignWidth!=width||designHeight!=height){
            DesignWidth=width;designHeight=height;
            if(Displayed)Place();
        }
    }
    protected override void Stopped(){
        clock.Controller.Pause();tint?.Set(Low.None,false);Highlighted=Low.None;
    }
}

internal sealed class Popup : PodsFlyout
{
    readonly DispatcherTimer timer=new();
    internal bool IsPreview{get;private set;}
    readonly PopupClicks clicks;
    readonly Action openMain;
    readonly Func<System.Drawing.Point,bool> overSettings;
    internal bool Listening=>clicks.Listening;
    protected override bool PassThrough=>IsPreview&&overSettings(Forms.Cursor.Position);
    internal Popup(Model model,int[] options,Action openMain,Func<System.Drawing.Point,bool> overSettings):base(model,options,false){
        this.openMain=openMain;this.overSettings=overSettings;
        clicks=new PopupClicks(OutsidePress);
        Visual().Cursor=Cursors.Hand;Visual().ForceCursor=true;
        Visual().Background=Brushes.Transparent;
        Visual().PreviewMouseDown+=(_,e)=>{e.Handled=true;OpenProduct();};
        timer.Tick+=(_,_)=>Dismiss();
        Closed+=(_,_)=>clicks.Dispose();
    }
    internal void OutsidePress(System.Drawing.Point cursor){
        if(WarningActive)return;
        if(!Displayed||WindowLayout.Rect(this).Contains(cursor)||IsPreview&&overSettings(cursor))return;
        Dismiss();
    }
    internal void OpenProduct(){
        if(!Displayed)return;
        bool alert=WarningActive;
        Dismiss();if(!alert)openMain();
    }
    protected override double Zoom=>settings[Preferences.PopupScale]/1000d;
    protected override (int x,int y) Location(int w,int h)=>IsNotification
        ?Anchor(WorkArea,w,h,6,0,0)
        :Anchor(WorkArea,w,h,settings[Preferences.Anchor],settings[Preferences.X],settings[Preferences.Y]);
    internal void Present(Sample sample,bool preview,Low warning=Low.None){
        clicks.Dispose();timer.Stop();
        IsNotification=warning!=Low.None;IsPreview=preview;
        Bind(sample,default,warning);
        Start();
        if(warning==Low.None)clicks.Start(new WindowInteropHelper(this).Handle);
    }
    protected override void Shown()=>RestartTimeout();
    internal void RestartTimeout(){
        timer.Stop();
        if(!Displayed||WarningActive&&settings[Preferences.AutoDismiss]==0)return;
        timer.Interval=TimeSpan.FromSeconds(settings[WarningActive?Preferences.AlertSeconds:Preferences.PopupSeconds]);
        timer.Start();
    }
    internal void Update(Sample s){
        // The lifetime of an alert belongs to the user or the timer. A
        // new reading can clear its red accent without closing the window.
        if(IsNotification&&!s.HasBattery&&!s.HasSeat)return;
        var low=IsNotification?BatteryAlerts.Below(s,settings[Preferences.Threshold]):Low.None;
        Bind(s,default,low);
    }
    protected override void Stopping(){clicks.Dispose();timer.Stop();}
}
