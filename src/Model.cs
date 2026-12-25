using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace AirPulse;

internal sealed partial class Model
{
    internal static Stream Resource(string name)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
    readonly AxisAngleRotation3D yaw=new(new Vector3D(0,1,0),-32);
    readonly AxisAngleRotation3D pitch=new(new Vector3D(1,0,0),-17);
    readonly TranslateTransform3D center=new(0,-CenterY,0);
    readonly OrthographicCamera camera=new(new Point3D(0,0,24),new Vector3D(0,0,-1),new Vector3D(0,1,0),11.75);
    readonly ModelVisual3D product=new();
    readonly Model3DGroup earbuds=new();
    readonly Model3DGroup headset=Headset.Build();
    internal bool Single { get; private set; }
    internal string Title { get; private set; }=Devices.Title(null,0);
    internal bool Disconnected {get;set;}
    internal string DisplayTitle=>Disconnected?"Disconnected":Title;
    internal void Identify(string title,bool single){
        Title=title;
        if(Single==single)return;
        Single=single;
        product.Content=single?headset:earbuds;
        active=false;Settled=false;
    }
    readonly Point3D[] anchors=new Point3D[3];
    readonly Grid host;
    readonly Viewport3D viewport;
    double density=1.5;
    // Keep a label's dirty rectangle from cutting through the multisampled
    // case. Only the live 3D viewport gets its own surface, never the text.
    internal void Resolution(double scale){
        density=Math.Min(4,Math.Max(1.5,Math.Ceiling(scale*6)/4));
        if(active&&focused)Isolate(true);
    }
    void Isolate(bool enabled){
        if(!enabled){viewport.CacheMode=null;return;}
        if(viewport.CacheMode is BitmapCache layer&&layer.RenderAtScale==density)return;
        viewport.CacheMode=new BitmapCache(density);
    }
    readonly System.Collections.Generic.List<Low> pairSides=new();
    readonly Model3DGroup light=new(),shell=new(),pair=new();
    const double CenterY=.40;
    bool active,animated,focused;
    int generation;
    internal bool Settled { get; private set; }
    internal double Angle=>yaw.Angle;
    internal event Action? Arrived;

    internal Model(Grid host)
    {
        this.host=host;
        camera.NearPlaneDistance=10;camera.FarPlaneDistance=40;
        viewport=new Viewport3D {IsHitTestVisible=false,Camera=camera};
        
        light.Children.Add(new AmbientLight(Color.FromRgb(90,90,90)));
        light.Children.Add(new DirectionalLight(Color.FromRgb(144,144,144),new Vector3D(.85,-1.2,-1.45)));
        light.Children.Add(new DirectionalLight(Color.FromRgb(60,60,60),new Vector3D(-1,.35,-.32)));
        light.Children.Add(new DirectionalLight(Color.FromRgb(120,120,120),new Vector3D(.4,-.9,1)));
        light.Children.Add(new DirectionalLight(Color.FromRgb(54,54,54),new Vector3D(-.6,.6,1)));
        light.Freeze();
        viewport.Children.Add(new ModelVisual3D{Content=light});
        var scene=earbuds;
        var targets=new[]{new Point3D(-2.31,3.55,1.05),new Point3D(2.31,3.55,1.05),new Point3D(0,-1.62,1.42)};
        double[] nearest={double.MaxValue,double.MaxValue,double.MaxValue};
        using var r=new BinaryReader(new GZipStream(Resource("Pods.mesh"),CompressionMode.Decompress));
        int Int()=> (int)r.ReadSingle();
        if(Int()!=3)throw new InvalidDataException("Unknown 3D asset format.");
        int n=Int();
        for(int i=0;i<n;i++){
            int part=Int();
            var color=Color.FromRgb((byte)Int(),(byte)Int(),(byte)Int());
            int count=Int(),size=Int(),normals=Int();
            var mesh=new MeshGeometry3D();
            var verts=new Point3DCollection(count);
            var triangles=new Int32Collection(size);
            var vectors=new Vector3DCollection(normals);
            int k=part==0?2:part-1;
            for(int j=0;j<count;j++){
                var vertex=new Point3D(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                verts.Add(vertex);
                double distance=(vertex-targets[k]).LengthSquared;
                if(distance<nearest[k]){anchors[k]=vertex;nearest[k]=distance;}
            }
            for(int j=0;j<normals;j++)vectors.Add(new Vector3D(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()));
            for(int j=0;j<size;j++)triangles.Add(Int());
            mesh.Positions=verts;mesh.TriangleIndices=triangles;
            if(normals!=0)mesh.Normals=vectors;
            mesh.Freeze();
            var mat=new MaterialGroup();
            var spec=color.R<50?Color.FromRgb(30,30,30):color.R==248?Color.FromRgb(40,40,40):Color.FromRgb(114,114,114);
            mat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(color.G,color.G,color.G))));
            mat.Children.Add(new SpecularMaterial(new SolidColorBrush(spec),color.R==248?23:65));
            if(part==0&&color.G>color.R*2)continue;
            mat.Freeze();
            var item=new GeometryModel3D(mesh,mat);
            item.Transform=part switch{1=>leftPod.Transform,2=>rightPod.Transform,3=>lid,_=>Transform3D.Identity};
            if(part==1||part==2)(part==1?leftPod:rightPod).Prepare(item,mesh);
            scene.Children.Add(item);
            if(part is 0 or 3)shell.Children.Add(item);
            else {pair.Children.Add(new GeometryModel3D(mesh,mat));pairSides.Add(part==1?Low.Left:Low.Right);}
        }
        pair.Freeze();
        scene.Transform=center;
        product.Content=scene;
        viewport.Children.Add(product);
        var orbit=new Transform3DGroup();
        orbit.Children.Add(new RotateTransform3D(pitch));
        orbit.Children.Add(new RotateTransform3D(yaw));
        camera.Transform=orbit;
        host.Children.Add(viewport);
    }

    internal Viewport3D Miniature(bool isCase,AxisAngleRotation3D spin,bool single=false,AlertTint? tint=null){
        var parts=single?headset:isCase?shell:pair;
        if(tint!=null){
            var local=new Model3DGroup();
            for(int i=0;i<parts.Children.Count;i++)
                local.Children.Add(tint.Copy(parts.Children[i],single?Low.Headphones:isCase?Low.Case:pairSides[i]));
            parts=local;
        }
        var b=parts.Bounds;
        double span=isCase?8.18:Math.Max(Math.Sqrt(b.SizeX*b.SizeX+b.SizeZ*b.SizeZ),b.SizeY*1.35);
        var cam=new OrthographicCamera(new Point3D(0,0,24),new Vector3D(0,0,-1),new Vector3D(0,1,0),span*1.09);
        var tilt=new AxisAngleRotation3D(new Vector3D(1,0,0),-12);
        var orbit=new Transform3DGroup();
        orbit.Children.Add(new RotateTransform3D(tilt));
        orbit.Children.Add(new RotateTransform3D(spin));
        cam.Transform=orbit;
        var viewport=new Viewport3D{Camera=cam,Width=132,Height=106,IsHitTestVisible=false};
        viewport.Children.Add(new ModelVisual3D{Content=light});
        viewport.Children.Add(new ModelVisual3D{Content=parts,Transform=isCase?caseCenter:new TranslateTransform3D(-b.X-b.SizeX/2,-b.Y-b.SizeY/2,-b.Z-b.SizeZ/2)});
        return viewport;
    }

    // Project the same mesh vertices used for rendering through the active camera.
    internal Point Anchor(int index){
        var p=anchors[index];
        if(index!=2)p=(index==0?leftPod:rightPod).Transform.Transform(p);
        p=center.Transform(p);
        return product.TransformToAncestor(host).Transform(p);
    }

    static void FreezeClock(Animatable obj,DependencyProperty key){
        double current=(double)obj.GetValue(key);
        obj.BeginAnimation(key,null);obj.SetValue(key,current);
    }
    static DoubleAnimation Move(double from,double to,double seconds)=>new(from,to,TimeSpan.FromSeconds(seconds)){
        EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}
    };
    internal void Update(bool visible,bool front,bool motion){
        if(active==visible && focused==front && animated==motion)return;
        active=visible;focused=front;animated=motion;
        Isolate(visible&&front);
        int transition=++generation;
        FreezeClock(yaw,AxisAngleRotation3D.AngleProperty);
        FreezeClock(pitch,AxisAngleRotation3D.AngleProperty);
        FreezeClock(camera,OrthographicCamera.WidthProperty);
        yaw.Angle=Math.IEEERemainder(yaw.Angle,360);
        Settled=false;
        if(!visible)return;
        double targetPitch=front?-10:-17, width=(front&&!Single?11.55:front?10.86:11.75)*430/390;
        if(!motion||front&&Math.Abs(yaw.Angle)<.01&&Math.Abs(camera.Width-width)<.01){
            yaw.Angle=front?0:-32;pitch.Angle=targetPitch;camera.Width=width;
            Settled=front;
            if(front)Arrived?.Invoke();
            return;
        }
        double duration=front?.31+.43*Math.Abs(yaw.Angle)/180:.46;
        pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty,Move(pitch.Angle,targetPitch,duration));
        camera.BeginAnimation(OrthographicCamera.WidthProperty,Move(camera.Width,width,duration));
        if(!front){
            // Ramp angular speed from zero into the existing constant-speed orbit.
            double start=yaw.Angle;
            void Orbit(){
                if(transition!=generation)return;
                double from=yaw.Angle;
                yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty,new DoubleAnimation(from,from+360,TimeSpan.FromSeconds(13.5)){RepeatBehavior=RepeatBehavior.Forever});
            }
            if(Math.Abs(start)>.05)Orbit();
            else{
                var ramp=new DoubleAnimation(start,start+6,TimeSpan.FromSeconds(.45)){
                    EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn}};
                ramp.Completed+=(_,_)=>Orbit();
                yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty,ramp);
            }
            return;
        }
        var finish=Move(yaw.Angle,0,duration);
        finish.Completed+=(_,_)=>{
            if(transition!=generation)return;
            Settled=true;Arrived?.Invoke();
        };
        yaw.BeginAnimation(AxisAngleRotation3D.AngleProperty,finish);
    }
}
