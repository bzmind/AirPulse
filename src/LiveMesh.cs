using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace AirPulse;

internal sealed partial class Model
{
    LiveMesh? gpu;
    Image? live;
    (double,double,double,double,double,double,double) lastFrame;
    internal void EndLive(){
        if(live!=null)host.Children.Remove(live);
        if(live!=null)product.Content=Single?headset:earbuds;
        live=null;viewport.Visibility=Visibility.Visible;
        gpu?.Dispose();gpu=null;
    }
    internal void DrawLive(){
        if(Single){EndLive();return;}
        if(host.ActualWidth<1||host.ActualHeight<1||!host.IsVisible)return;
        var key=(yaw.Angle,pitch.Angle,camera.Width,leftPod.Dock.Value,rightPod.Dock.Value,shut.Value,recenter.Value);
        if(live!=null&&key.Equals(lastFrame))return;
        lastFrame=key;
        gpu??=new LiveMesh();
        var frame=gpu.Render(earbuds,camera,host.ActualHeight/host.ActualWidth);
        if(live==null){
            live=new Image{Stretch=Stretch.Fill,IsHitTestVisible=false};
            RenderOptions.SetBitmapScalingMode(live,BitmapScalingMode.Linear);
            host.Children.Add(live);
            product.Content=null;viewport.Visibility=Visibility.Hidden;
        }
        live.Source=frame;
    }
}

// Offscreen double-buffered GL context, owned by the UI dispatcher.
// Static triangle buffers are uploaded once. Only pose and projection change.
internal sealed class LiveMesh:IDisposable
{
    const string GL="opengl32.dll";
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr param);
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
    [DllImport("gdi32.dll")]static extern int ChoosePixelFormat(IntPtr dc,byte[] p);
    [DllImport("gdi32.dll")]static extern bool SetPixelFormat(IntPtr dc,int i,byte[] p);
    [DllImport(GL)]static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport(GL)]static extern bool wglDeleteContext(IntPtr ctx);
    [DllImport(GL)]static extern bool wglMakeCurrent(IntPtr dc,IntPtr ctx);
    [DllImport(GL)]static extern IntPtr wglGetCurrentContext();
    [DllImport(GL)]static extern IntPtr wglGetCurrentDC();
    [DllImport(GL)]static extern void glClear(int flags);
    [DllImport(GL)]static extern void glEnable(int cap);
    [DllImport(GL)]static extern void glViewport(int x,int y,int w,int h);
    [DllImport(GL)]static extern void glMatrixMode(int mode);
    [DllImport(GL)]static extern void glLoadIdentity();
    [DllImport(GL)]static extern void glOrtho(double l,double r,double b,double t,double near,double far);
    [DllImport(GL)]static extern void glLoadMatrixd(double[] m);
    [DllImport(GL)]static extern void glLightfv(int id,int key,float[] v);
    [DllImport(GL)]static extern void glLightModelfv(int key,float[] v);
    [DllImport(GL)]static extern void glMaterialfv(int face,int key,float[] v);
    [DllImport(GL)]static extern void glMaterialf(int face,int key,float value);
    [DllImport(GL)]static extern void glEnableClientState(int cap);
    [DllImport(GL)]static extern void glVertexPointer(int n,int type,int stride,IntPtr p);
    [DllImport(GL)]static extern void glNormalPointer(int type,int stride,IntPtr p);
    [DllImport(GL)]static extern void glDrawElements(int type,int count,int format,int[] indices);
    [DllImport(GL)]static extern void glNewList(int id,int mode);
    [DllImport(GL)]static extern void glEndList();
    [DllImport(GL)]static extern void glCallList(int id);
    [DllImport(GL)]static extern void glReadPixels(int x,int y,int w,int h,int format,int type,IntPtr data);
    [DllImport(GL)]static extern int glGetError();
    [DllImport(GL)]static extern IntPtr glGetString(int token);
    IntPtr window,dc,context;
    readonly Dictionary<MeshGeometry3D,int> lists=new();
    WriteableBitmap? image;
    readonly double[] m=new double[16];
    bool initialized;
    internal LiveMesh(){
        try{
            window=CreateWindowEx(0x80,"STATIC","",0x80000000,0,0,1024,1024,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(window==IntPtr.Zero)throw new InvalidOperationException("Offscreen drawable");
            dc=GetDC(window);
            var p=new byte[40];p[0]=40;p[2]=1;p[4]=0x25;p[9]=32;p[16]=8;p[23]=24;
            int format=ChoosePixelFormat(dc,p);
            if(format==0||!SetPixelFormat(dc,format,p)||(context=wglCreateContext(dc))==IntPtr.Zero)
                throw new InvalidOperationException("GL context");
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(context!=IntPtr.Zero)wglDeleteContext(context);
        if(dc!=IntPtr.Zero)ReleaseDC(window,dc);
        if(window!=IntPtr.Zero)DestroyWindow(window);
        window=dc=context=IntPtr.Zero;
    }
    static float[] Gray(float k)=>new[]{k,k,k,1f};
    void Init(){
        RenderTrace.Log("mesh renderer "+Marshal.PtrToStringAnsi(glGetString(0x1F01)));
        glEnable(0xB71);glEnable(0xB50);glEnable(0xBA1);
        glEnableClientState(0x8074);glEnableClientState(0x8075);
        glLightModelfv(0xB53,Gray(90f/255));
        void Light(int n,float x,float y,float z,float power){
            int id=0x4000+n;glEnable(id);
            glLightfv(id,0x1203,new[]{x,y,z,0f});
            glLightfv(id,0x1201,Gray(power/255));glLightfv(id,0x1202,Gray(power/255));
        }
        Light(0,-.85f,1.2f,1.45f,144);Light(1,1,-.35f,.32f,60);
        Light(2,-.4f,.9f,-1,120);Light(3,.6f,-.6f,-1,54);
        initialized=true;
    }
    int Upload(MeshGeometry3D mesh,MaterialGroup material){
        int id=lists.Count+1;
        var pos=mesh.Positions;var normals=mesh.Normals;
        var vertices=new float[pos.Count*6];
        for(int i=0;i<pos.Count;i++){
            var p=pos[i];var n=i<normals.Count?normals[i]:new Vector3D(0,0,1);
            int k=i*6;
            vertices[k]=(float)p.X;vertices[k+1]=(float)p.Y;vertices[k+2]=(float)p.Z;
            vertices[k+3]=(float)n.X;vertices[k+4]=(float)n.Y;vertices[k+5]=(float)n.Z;
        }
        var indices=new int[mesh.TriangleIndices.Count];mesh.TriangleIndices.CopyTo(indices,0);
        var pinned=GCHandle.Alloc(vertices,GCHandleType.Pinned);
        try{
            var ptr=pinned.AddrOfPinnedObject();
            glVertexPointer(3,0x1406,24,ptr);glNormalPointer(0x1406,24,ptr+12);
            var diffuse=(DiffuseMaterial)material.Children[0];var spec=(SpecularMaterial)material.Children[1];
            glNewList(id,0x1300);
            glMaterialfv(0x408,0x1602,Gray(((SolidColorBrush)diffuse.Brush).Color.R/255f));
            glMaterialfv(0x408,0x1202,Gray(((SolidColorBrush)spec.Brush).Color.R/255f));
            glMaterialf(0x408,0x1601,(float)spec.SpecularPower);
            glDrawElements(4,indices.Length,0x1405,indices);
            glEndList();
        }finally{pinned.Free();}
        lists.Add(mesh,id);return id;
    }
    internal WriteableBitmap Render(Model3DGroup group,OrthographicCamera camera,double aspect){
        var old=wglGetCurrentContext();var oldDC=wglGetCurrentDC();
        if(!wglMakeCurrent(dc,context))throw new InvalidOperationException("GL binding");
        try{
            if(!initialized)Init();
            const int w=640;int h=Math.Min(1024,Math.Max(1,(int)Math.Round(w*aspect)));
            if(image==null||image.PixelHeight!=h)image=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
            glViewport(0,0,w,h);glClear(0x4100);
            glMatrixMode(0x1701);glLoadIdentity();double r=camera.Width/2;
            glOrtho(-r,r,r*aspect,-r*aspect,-14,16);
            glMatrixMode(0x1700);
            var inv=camera.Transform.Value;inv.Invert();
            var view=group.Transform.Value*inv;
            foreach(GeometryModel3D part in group.Children){
                if(part.Geometry is not MeshGeometry3D mesh||mesh.Positions.Count==0)continue;
                if(!lists.TryGetValue(mesh,out int id))id=Upload(mesh,(MaterialGroup)part.Material);
                var t=part.Transform.Value*view;
                m[0]=t.M11;m[1]=t.M12;m[2]=t.M13;m[4]=t.M21;m[5]=t.M22;m[6]=t.M23;
                m[8]=t.M31;m[9]=t.M32;m[10]=t.M33;m[12]=t.OffsetX;m[13]=t.OffsetY;m[14]=t.OffsetZ;m[15]=1;
                glLoadMatrixd(m);glCallList(id);
            }
            image.Lock();
            try{
                glReadPixels(0,0,w,h,0x80E1,0x1401,image.BackBuffer);
                if(glGetError()!=0)throw new InvalidOperationException("GL drawing");
                image.AddDirtyRect(new Int32Rect(0,0,w,h));
            }finally{image.Unlock();}
            return image;
        }finally{wglMakeCurrent(oldDC,old);}
    }
}
