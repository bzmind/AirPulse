using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using static System.Math;

namespace AirPulse;

// Independent drift in a volume larger than the viewport. Screen-facing squares
// keep the radial texture circular under tilt, perspective and expansion.
internal sealed class ParticleFlow
{
    readonly StreamLayer[] layers=new StreamLayer[10];
    bool running;
    TimeSpan lastFrame=TimeSpan.MinValue;
    double phase,speed=1,target=1,pulse=2;
    readonly Viewport3D scene;
    readonly ModelVisual3D[] original=new ModelVisual3D[10];
    readonly FlatField projected;
    sealed class FlatField:FrameworkElement {
        readonly ParticleFlow owner;
        internal FlatField(ParticleFlow flow){owner=flow;ClipToBounds=true;IsHitTestVisible=false;}
        protected override void OnRender(DrawingContext dc){
            foreach(var layer in owner.layers)layer.Paint(dc,ActualWidth,ActualHeight);
        }
    }
    internal void Projected(bool on){
        if(on==(projected.Visibility==Visibility.Visible))return;
        projected.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(on)scene.Children.Clear();
        else foreach(var item in original)scene.Children.Add(item);
    }
    internal ParticleFlow(Grid host){
        var viewport=new Viewport3D{Camera=new PerspectiveCamera(new Point3D(0,0,555),
            new Vector3D(0,0,-1),new Vector3D(0,1,0),38.72),IsHitTestVisible=false};
        var fade=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
        foreach(var stop in new[]{(0d,0),(.10,70),(.32,178),(.44,255),(.71,255),(.9,10),(1d,0)})
            fade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)stop.Item2,255,255,255),stop.Item1));
        fade.Freeze();viewport.OpacityMask=fade;
        var random=new Random(2731);
        for(int i=0;i<layers.Length;i++)layers[i]=new StreamLayer(viewport,random,i);
        scene=viewport;
        for(int i=0;i<10;i++)original[i]=(ModelVisual3D)scene.Children[i];
        host.Children.Add(viewport);
        projected=new FlatField(this){Visibility=Visibility.Collapsed};
        projected.SetBinding(UIElement.OpacityProperty,new System.Windows.Data.Binding("Opacity"){Source=viewport});
        projected.OpacityMask=fade;
        host.Children.Add(projected);
        host.Unloaded+=(_,_)=>Listen(false);
    }
    void Listen(bool active){
        if(active==running)return;
        running=active;lastFrame=TimeSpan.MinValue;
        if(active)CompositionTarget.Rendering+=Render;
        else CompositionTarget.Rendering-=Render;
    }
    void Render(object? sender,EventArgs args){
        var time=((RenderingEventArgs)args).RenderingTime;
        if(time==lastFrame)return;
        double dt=lastFrame==TimeSpan.MinValue?0:Min(.08,(time-lastFrame).TotalSeconds);
        lastFrame=time;
        speed+=(target-speed)*(1-Exp(-dt*3));
        phase+=dt*speed;pulse+=dt;
        foreach(var layer in layers)layer.Project(phase,pulse);
        if(projected.IsVisible)projected.InvalidateVisual();
    }
    internal void Update(bool searching,bool run,bool burst){
        target=searching?2.45:1;
        if(!running)speed=target;
        if(!run)pulse=2;
        else if(burst)pulse=0;
        Listen(run);
        foreach(var layer in layers){
            layer.Set(searching,run);
            layer.Project(phase,pulse);
        }
    }
    sealed class StreamLayer
    {
        readonly MeshGeometry3D mesh=new();
        readonly Point3DCollection positions;
        readonly (Point3D center,double radius,double phase,double rate)[] dots;
        readonly ImageBrush light;
        readonly double depth,weight;
        static ImageBrush Disc(double depth){
            const int w=64,h=64;
            var pixels=new byte[w*h*4];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                double dx=(x+.5)/w-.5,dy=(y+.5)/h-.5;
                double d=dx*dx+dy*dy;
                double core=Max(0,Min(1,(.205-Sqrt(d))/.085));
                double halo=Exp(-d*19)*(.05+depth*.095);
                byte a=(byte)(255*Min(1,.89*core+halo));
                int p=4*(y*w+x);pixels[p]=pixels[p+1]=pixels[p+2]=pixels[p+3]=a;
            }
            var stamp=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
            stamp.Freeze();return new ImageBrush(stamp);
        }
        internal StreamLayer(Viewport3D scene,Random random,int i){
            depth=i/9d;
            weight=.29+depth*.39;
            light=Disc(depth);
            int amount=55-4*i;
            dots=new (Point3D,double,double,double)[amount];
            positions=new Point3DCollection(amount*4);
            for(int n=0;n<amount;n++){
                double x=(random.NextDouble()-.5)*562;
                double y=(random.NextDouble()-.5)*492;
                double z=-88+depth*158+random.NextDouble()*16;
                double size=(1.68+depth*1.52)*(.76+random.NextDouble()*.55);
                dots[n]=(new Point3D(x,y,z),size,2*PI*random.NextDouble(),.12+.17*random.NextDouble());
                for(int j=0;j<4;j++)positions.Add(default);
                mesh.TextureCoordinates.Add(new Point(0,0));
                mesh.TextureCoordinates.Add(new Point(0,1));
                mesh.TextureCoordinates.Add(new Point(1,1));
                mesh.TextureCoordinates.Add(new Point(1,0));
                foreach(int k in new[]{0,1,2,0,2,3})mesh.TriangleIndices.Add(n*4+k);
            }
            mesh.TriangleIndices.Freeze();mesh.TextureCoordinates.Freeze();
            var mat=new EmissiveMaterial(light);
            Project(0,2);
            scene.Children.Add(new ModelVisual3D{Content=new GeometryModel3D(mesh,mat)});
        }
        internal void Project(double phase,double pulse){
            // Detach while updating. The renderer receives one batched mesh
            // update per stream and no per-particle transform or change event.
            double time=phase*(.62+depth*.87);
            double swell=pulse<1.6?1+(.04+depth*.04)*Pow(Sin(PI*pulse/1.6),2):1;
            mesh.Positions=null;
            int k=0;
            foreach(var dot in dots){
                var p=dot.center;
                double t=time*dot.rate,a=dot.phase;
                p.X=(p.X+18*Sin(t+a)+7*Cos(1.7*t+p.Y*.02))*swell;
                p.Y=(p.Y+20*Sin(.79*t+2*a)+9*Sin(1.3*t+p.X*.017))*swell;
                p.Z+=11*Cos(.61*t+a);
                double r=dot.radius;
                positions[k++]=new Point3D(p.X-r,p.Y+r,p.Z);
                positions[k++]=new Point3D(p.X-r,p.Y-r,p.Z);
                positions[k++]=new Point3D(p.X+r,p.Y-r,p.Z);
                positions[k++]=new Point3D(p.X+r,p.Y+r,p.Z);
            }
            mesh.Positions=positions;
        }
        internal void Paint(DrawingContext dc,double width,double height){
            double focal=width/(2*Tan(38.72*PI/360));
            for(int i=0;i<positions.Count;i+=4){
                var p=positions[i];double f=focal/(555-p.Z);
                double d=(positions[i+2].X-p.X)*f;
                dc.DrawRectangle(light,null,new Rect(width/2+p.X*f,height/2-p.Y*f,d,d));
            }
        }
        internal void Set(bool searching,bool run){
            double alpha=weight*(searching?.93:.76);
            double from=light.Opacity;
            light.BeginAnimation(Brush.OpacityProperty,null);
            light.Opacity=alpha;
            if(run)light.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(from,alpha,TimeSpan.FromSeconds(.85)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
        }
    }
}
