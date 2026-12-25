using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using static System.Math;

namespace AirPulse;

// Shared over-ear preview. All surfaces use model coordinates and the same
// camera and light rig as the earbud mesh, including the two miniatures.
internal static class Headset
{
    static Material Finish(byte color,byte glint,double exponent){
        SolidColorBrush Gray(byte n)=>new(Color.FromRgb(n,n,n));
        var mat=new MaterialGroup();
        mat.Children.Add(new DiffuseMaterial(Gray(color)));
        mat.Children.Add(new SpecularMaterial(Gray(glint),exponent));
        mat.Freeze();return mat;
    }
    static double Curve(double x,double p)=>Sign(x)*Pow(Abs(x),p);
    static void Patch(Model3DGroup parent,Material mat,int nu,int nv,Func<double,double,Point3D> point){
        var mesh=new MeshGeometry3D();
        for(int i=0;i<=nu;i++)for(int j=0;j<=nv;j++){
            double u=(double)i/nu,v=(double)j/nv;
            mesh.Positions.Add(point(u,v));
            var a=point(u+.0001,v)-point(u-.0001,v);
            var b=point(u,v+.0001)-point(u,v-.0001);
            var normal=Vector3D.CrossProduct(a,b);
            if(normal.LengthSquared<1e-25)normal=new Vector3D(0,1,0);
            else normal.Normalize();
            mesh.Normals.Add(normal);
            if(i==0||j==0)continue;
            int k=mesh.Positions.Count-1,l=k-nv-1;
            foreach(int index in new[]{l-1,k-1,k,l-1,k,l})mesh.TriangleIndices.Add(index);
        }
        mesh.Freeze();
        parent.Children.Add(new GeometryModel3D(mesh,mat){BackMaterial=mat});
    }
    static void Shell(Model3DGroup g,Material m,double x,double y,double z,double rx,double ry,double rz,double power){
        Patch(g,m,56,36,(u,v)=>{
            double a=2*PI*u,b=PI*(v-.5)*.99999;
            double ring=Curve(Cos(b),power);
            return new Point3D(x+rx*Curve(Cos(a),power)*ring,y+ry*Curve(Sin(b),power),z+rz*Curve(Sin(a),power)*ring);
        });
    }
    internal static Model3DGroup Build(){
        var g=new Model3DGroup();
        var alloy=Finish(202,145,35);
        var chrome=Finish(174,245,65);
        var knit=Finish(94,16,12);
        var edge=Finish(177,26,28);
        var shadow=Finish(32,14,30);
        const double radius=3.12;
        foreach(int s in new[]{-1,1}){
            var cup=new Model3DGroup();
            Shell(cup,alloy,s*.23,0,0,.65,1.77,1.41,.63);
            Shell(cup,shadow,-s*.235,0,0,.16,1.70,1.35,.61);
            Shell(cup,knit,-s*.44,0,0,.26,1.67,1.32,.64);
            Patch(cup,edge,80,22,(u,v)=>{
                double t=u*2*PI,q=v*2*PI;
                return new Point3D(-s*.65+.37*Sin(q),Curve(Cos(t),.78)*(1.36+.36*Cos(q)),Curve(Sin(t),.78)*(1.02+.35*Cos(q)));
            });
            Shell(cup,shadow,-s*.74,0,0,.055,1.045,.72,.72);
            Shell(cup,shadow,s*.794,.72,.59,.041,.092,.032,.8);
            Shell(cup,shadow,s*.794,-.72,.59,.041,.092,.032,.8);
            if(s==1){
                Shell(cup,chrome,.27,1.81,-.55,.18,.1,.18,.48);
                Shell(cup,edge,.24,1.76,.57,.11,.07,.29,.61);
            }
            var pose=new Transform3DGroup();
            pose.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,1,0),-s*31)));
            pose.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),-s*11)));
            pose.Children.Add(new TranslateTransform3D(s*2.59,-1.47,0));
            cup.Transform=pose;g.Children.Add(cup);
            Shell(g,chrome,s*3.09,.45,0,.112,.73,.11,.88);
            Shell(g,edge,s*radius,1.12,0,.166,.64,.17,.81);
        }
        Point3D Band(double t,double depth,double delta){
            double a=(t-.5)*PI;
            return new Point3D((radius+delta)*Sin(a),1.01+(2.52+delta)*Cos(a),depth*Cos(a));
        }
        Patch(g,knit,96,24,(u,v)=>Band(u,(v-.5)*1.8,-.25*Sin(PI*v)));
        foreach(int s in new[]{-1,1})Patch(g,edge,96,20,(u,v)=>{
            var p=Band(u,s*.9,.12*Cos(2*PI*v));
            p.Z+=.124*Sin(2*PI*v);return p;
        });
        g.Freeze();return g;
    }
}
