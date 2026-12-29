using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AirPulse;

internal sealed class Callout : Canvas
{
    readonly int index;
    readonly StackPanel reading;
    readonly Brush accent=Brushes.White;
    internal const string ChargingCaption="(Charging)",CachedCaption="(Cached)";
    internal static readonly Brush CaptionInk=new SolidColorBrush(Color.FromRgb(193,193,193));
    readonly TextBlock docked=new(){Text=ChargingCaption,FontSize=11,Foreground=CaptionInk,
        Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Center};
    readonly Border badge;
    readonly Grid card=new();
    readonly Border shadow=new(){
        Background=Brushes.Black,IsHitTestVisible=false,
        Effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=4,BlurRadius=15,Opacity=.24,Direction=270}
    };
    readonly Border info=new(){
        Width=17,Height=17,CornerRadius=new CornerRadius(8.5),BorderThickness=new Thickness(1.25),
        Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.Help,
        Child=new TextBlock{Text="i",FontFamily=new FontFamily("Segoe UI"),FontWeight=FontWeights.Bold,
            FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}
    };
    internal FrameworkElement Info=>info;
    readonly BatteryMeter meter=new();
    readonly TextBlock number=new(){FontSize=18,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center};
    readonly TextBlock title;
    readonly string label;
    bool shown;
    internal Point Attached {get;private set;}
    internal bool Shown=>shown;
    internal FrameworkElement Meter=>meter;
    internal Callout(int index,string name){
        this.index=index;label=name;
        title=new TextBlock{Text=name,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=accent,HorizontalAlignment=HorizontalAlignment.Center};
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        reading=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        info.BorderBrush=accent;
        ((TextBlock)info.Child).Foreground=accent;
        info.Visibility=Visibility.Collapsed;
        ToolTipService.SetInitialShowDelay(info,180);
        ToolTipService.SetShowDuration(info,12000);
        reading.Children.Add(meter);reading.Children.Add(number);reading.Children.Add(info);
        if(index!=2)stack.Children.Add(title);
        stack.Children.Add(new Viewbox{StretchDirection=StretchDirection.DownOnly,Child=reading});
        if(index<=2)stack.Children.Add(docked);
        badge=new Border{
            Child=stack,Width=index==2?96:84,Padding=new Thickness(3,6,3,7),
            Background=new SolidColorBrush(Color.FromRgb(17,17,17)),
            BorderBrush=new SolidColorBrush(Color.FromArgb(47,255,255,255)),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(index==2?22:14)
        };
        badge.SizeChanged+=(_,_)=>{if(Width>0)Position(Attached,Width,Height);};
        // WPF rasterizes an effect's entire subtree. Only the backing plate
        // casts a shadow; the text remains a separate native glyph layer.
        card.Children.Add(shadow);card.Children.Add(badge);Children.Add(card);
        IsHitTestVisible=false;Opacity=0;
    }
    double boxWidth=96;
    internal double SideWidth=>badge.Width;
    internal bool IsCharging=>docked.Visibility==Visibility.Visible&&docked.Text==ChargingCaption;
    internal bool IsCached=>docked.Visibility==Visibility.Visible&&docked.Text==CachedCaption;
    internal void SetType(Lettering type){
        type.Style(title,12);type.Style(number,18,true);type.Style(docked,11);
        double n=type.DigitPercent/100d,t=type.TextPercent/100d;
        meter.Resize(n);
        // Reserve the widest reading to keep both badges aligned as digits change.
        var probe=new TextBlock{Text="100%",FontFamily=number.FontFamily,FontSize=number.FontSize,FontWeight=number.FontWeight};
        var size=new Size(double.PositiveInfinity,double.PositiveInfinity);
        probe.Measure(size);title.Measure(size);
        var status=new TextBlock{Text=ChargingCaption,FontFamily=docked.FontFamily,FontSize=docked.FontSize};
        status.Measure(size);
        double readingWidth=probe.DesiredSize.Width+27*n;
        boxWidth=Math.Min(198,Math.Ceiling(Math.Max(status.DesiredSize.Width+10,Math.Max(96*n,readingWidth+18))));
        if(index!=2)badge.Width=Math.Ceiling(Math.Max(Math.Max(title.DesiredSize.Width,status.DesiredSize.Width)+16,
            Math.Max(84*n,readingWidth+10)));
        else if(info.Visibility!=Visibility.Visible)badge.Width=boxWidth;
        double pad=Math.Max(.65,Math.Sqrt(index==2?n:Math.Max(t,n)));
        badge.Padding=new Thickness(4,6*pad,4,7*pad);
        shadow.CornerRadius=badge.CornerRadius=new CornerRadius((index==2?22:14)*pad);
    }
    internal void Position(Point point,double width,double height){
        Attached=point;
        Width=width;Height=height;
        double pad=Math.Max(14,103+(width-430)/2-badge.Width);
        double x=index==0?pad:index==1?width-pad-badge.Width:point.X-badge.Width/2;
        double y=point.Y+(index<2?7:0)-badge.ActualHeight/2;
        SetLeft(card,Math.Max(9,Math.Min(width-badge.Width-9,x)));
        SetTop(card,Math.Max(3,Math.Min(height-badge.ActualHeight-3,y)));
    }
    internal void Display(bool show,bool animate){
        if(shown==show)return;
        shown=show;IsHitTestVisible=show;
        double from=Opacity;
        BeginAnimation(OpacityProperty,null);
        Opacity=show?1:0;
        if(!animate)return;
        var delay=TimeSpan.FromMilliseconds(show&&index==2?55:0);
        var duration=TimeSpan.FromMilliseconds(show?205:95);
        if(show){
            var scale=new ScaleTransform();
            card.RenderTransformOrigin=new Point(.5,.5);card.RenderTransform=scale;
            var grow=new DoubleAnimation(.91,1,TimeSpan.FromMilliseconds(230)){
                BeginTime=delay,FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,grow);
        }
        // Keep the label hidden throughout its stagger delay.
        var sequence=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        sequence.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        sequence.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,KeyTime.FromTimeSpan(delay)));
        sequence.KeyFrames.Add(new EasingDoubleKeyFrame(Opacity,KeyTime.FromTimeSpan(delay+duration),new QuadraticEase{EasingMode=EasingMode.EaseOut}));
        BeginAnimation(OpacityProperty,sequence);
    }
    internal void Set(Cell cell,bool charging=false){
        string value=cell.Level.HasValue?cell.Label:"—";
        charging=charging&&cell.Level.HasValue&&!cell.Cached;
        docked.Text=cell.Cached?CachedCaption:ChargingCaption;
        docked.Visibility=charging||cell.Cached?Visibility.Visible:Visibility.Collapsed;
        meter.Update(cell.Level,charging);number.Text=value;
        bool help=index==2&&cell.Level==null;
        if(index==2)badge.Width=help?36:boxWidth;
        meter.Visibility=number.Visibility=help?Visibility.Collapsed:Visibility.Visible;
        info.Visibility=help?Visibility.Visible:Visibility.Collapsed;
        info.Margin=help?new Thickness(0,2,0,2):new Thickness();
        number.Foreground=Brushes.White;
        System.Windows.Automation.AutomationProperties.SetName(this,label+" "+value+(cell.Cached?" Cached":charging?" Charging":""));
    }
}
