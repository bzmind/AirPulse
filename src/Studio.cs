using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AirPulse;

internal enum LightState { Searching, Nearby, Connected, Disconnected }

// A restrained softbox behind the moving particle field and a contact shadow.
internal sealed class Studio
{
    readonly Grid wash=new(){RenderTransformOrigin=new Point(.5,.52)};
    readonly ScaleTransform spread=new(1,1);
    readonly ParticleFlow particles;
    readonly Border halo;
    readonly Grid floor=new();
    readonly UIElement field;
    bool shown,dust=true,lights=true,live;
    internal void Live(bool value){live=value;particles.Projected(value&&dust);}
    internal bool Running {get;private set;}
    internal LightState State {get;private set;}

    static Border Pool(byte shade,byte strength,double w,double h,double bottom){
        var brush=new RadialGradientBrush();
        foreach(var stop in new[]{(0d,1d),(.43,.58),(.76,.14),(1d,0d)})
            brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(strength*stop.Item2),shade,shade,shade),stop.Item1));
        brush.Freeze();
        return new Border{Width=w,Height=h,Background=brush,VerticalAlignment=VerticalAlignment.Bottom,
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,bottom)};
    }
    internal Studio(Grid host){
        wash.RenderTransform=spread;
        halo=Pool(245,106,354,337,44);
        wash.Children.Add(halo);host.Children.Add(wash);
        particles=new ParticleFlow(host);
        field=host.Children[1];
        host.Children.Add(floor);
        floor.Children.Add(Pool(205,55,326,49,28));
        floor.Children.Add(Pool(0,239,258,26,35));
        floor.Children.Add(Pool(0,229,169,13,42));
    }
    static void EaseTo(DependencyObject target,DependencyProperty key,double value,bool run,double seconds=1.15){
        double start=(double)target.GetValue(key);
        var anim=(IAnimatable)target;
        anim.BeginAnimation(key,null);
        target.SetValue(key,value);
        if(run&&Math.Abs(value-start)>.001)anim.BeginAnimation(key,new DoubleAnimation(start,value,TimeSpan.FromSeconds(seconds)){
            FillBehavior=FillBehavior.Stop,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
    }
    internal void Update(bool visible,LightState state,bool animate,bool showParticles,bool showLights){
        bool motion=visible&&animate;
        bool run=motion&&showLights;
        bool busy=motion&&(showLights||showParticles);
        if(shown==visible&&State==state&&Running==busy&&dust==showParticles&&lights==showLights)return;
        bool start=run&&(!Running||!lights);
        dust=showParticles;lights=showLights;
        particles.Projected(live&&dust);
        field.Visibility=dust?Visibility.Visible:Visibility.Collapsed;
        wash.Visibility=floor.Visibility=lights?Visibility.Visible:Visibility.Collapsed;
        bool hit=shown&&motion&&State!=state&&state==LightState.Connected;
        shown=visible;Running=busy;State=state;
        double size=state switch{LightState.Connected=>1.14,LightState.Disconnected=>.89,LightState.Nearby=>1,_=>.89};
        double energy=state switch{LightState.Connected=>.92,LightState.Disconnected=>.63,LightState.Nearby=>.81,_=>.63};
        EaseTo(spread,ScaleTransform.ScaleXProperty,size,run);
        EaseTo(spread,ScaleTransform.ScaleYProperty,size,run);
        EaseTo(wash,UIElement.OpacityProperty,energy,run);
        particles.Update(state==LightState.Disconnected||state==LightState.Searching,motion&&dust,hit&&dust);
        if(hit&&run)wash.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimationUsingKeyFrames{
            FillBehavior=FillBehavior.Stop,KeyFrames={
                new LinearDoubleKeyFrame(wash.Opacity,KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.57)),new SineEase()),
                new EasingDoubleKeyFrame(energy,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.7)),new SineEase())}});
        if(!run){
            EaseTo(halo,UIElement.OpacityProperty,.84,false);
        }else if(start){
            DoubleAnimation Breathe(double a,double b,double seconds)=>new(a,b,TimeSpan.FromSeconds(seconds)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
            halo.BeginAnimation(UIElement.OpacityProperty,Breathe(.71,1,4.6));
        }
    }
}
