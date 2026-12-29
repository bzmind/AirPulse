using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.System;
namespace AirPulse;

[ComVisible(true),Guid("2FC57384-A068-44D7-A331-30982FCF7177"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEffectInterop
{
    void GetEffectId(out Guid id);
    void GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name,out uint index,out uint mapping);
    void GetPropertyCount(out uint count);
    void GetProperty(uint index,out IntPtr value);
    void GetSource(uint index,out IntPtr source);
    void GetSourceCount(out uint count);
}

[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class FrostEffect : IGraphicsEffect, IEffectInterop
{
    public string Name { get; set; }="Frost";
    readonly uint mode;
    readonly IGraphicsEffectSource[] inputs;
    public FrostEffect(){
        inputs=new IGraphicsEffectSource[]{new CompositionEffectSourceParameter("Behind")};
    }
    public FrostEffect(IGraphicsEffectSource below,string parameter,uint blend){
        Name=parameter+"Blend";mode=blend;
        inputs=new IGraphicsEffectSource[]{below,new CompositionEffectSourceParameter(parameter)};
    }
    public void GetEffectId(out Guid id)=>id=new Guid(mode==0?"1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5":"81C5B77B-13F8-4CDD-AD20-C890547AC65D");
    public void GetNamedPropertyMapping(string name,out uint index,out uint mapping){
        if(!name.Equals("StandardDeviation",StringComparison.OrdinalIgnoreCase))throw new ArgumentException();
        index=0;mapping=1;
    }
    public void GetPropertyCount(out uint count)=>count=mode==0?3u:1u;
    [ComImport,Guid("629bdbc8-d932-4ff4-96b9-8d96c5c1e858"),InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IValues{
        void Empty();void UInt8();void Int16();void UInt16();void Int32();
        void UInt32(uint n,out IntPtr value);
        void Int64();void UInt64();
        void Single(float n,out IntPtr value);
    }
    [DllImport("combase.dll",PreserveSig=false)]
    static extern void RoGetActivationFactory([MarshalAs(UnmanagedType.HString)]string name,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IValues factory);
    public void GetProperty(uint index,out IntPtr value){
        var iid=typeof(IValues).GUID;
        RoGetActivationFactory("Windows.Foundation.PropertyValue",ref iid,out var factory);
        if(mode!=0)factory.UInt32(mode,out value);
        else if(index==0)factory.Single(5,out value);
        else if(index<=2)factory.UInt32(1,out value);
        else throw new ArgumentException();
    }
    public void GetSource(uint index,out IntPtr source){
        if(index>=inputs.Length) throw new ArgumentException();
        source=Marshal.GetComInterfaceForObject(inputs[index],typeof(IGraphicsEffectSource));
    }
    public void GetSourceCount(out uint count)=>count=(uint)inputs.Length;
}

internal sealed class Backdrop : IDisposable
{
    [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktop { void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)] bool top,out IntPtr result); }
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions {public int Size,Thread,Apartment;}
    [DllImport("CoreMessaging.dll")]static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    static object? controller;
    readonly Compositor compositor;
    readonly DesktopWindowTarget target;
    readonly CompositionEffectBrush effect;
    readonly SpriteVisual layer;
    readonly CompositionRoundedRectangleGeometry shape;
    readonly CompositionGeometricClip mask;
    readonly CompositionColorBrush tint,luminosity;
    readonly CompositionBackdropBrush source;
    internal Backdrop(IntPtr hwnd)
    {
        if(DispatcherQueue.GetForCurrentThread()==null){
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions{Size=12,Thread=2,Apartment=2},out var p));
            try{controller=Marshal.GetObjectForIUnknown(p);}finally{Marshal.Release(p);}
        }
        int yes=1,corner=1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd,17,ref yes,4));
        DwmSetWindowAttribute(hwnd,20,ref yes,4);
        DwmSetWindowAttribute(hwnd,33,ref corner,4);
        compositor=new Compositor();
        ((IDesktop)(object)compositor).CreateDesktopWindowTarget(hwnd,false,out var ptr);
        try{target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);}finally{Marshal.Release(ptr);}
        layer=compositor.CreateSpriteVisual();
        layer.RelativeSizeAdjustment=System.Numerics.Vector2.One;
        shape=compositor.CreateRoundedRectangleGeometry();
        mask=compositor.CreateGeometricClip(shape);
        source=compositor.CreateHostBackdropBrush();
        // Same two Direct2D blend modes, in the order used by WinUI AcrylicBrush.
        var lum=new FrostEffect(new FrostEffect(),"Luminosity",22);
        var acrylic=new FrostEffect(lum,"Tint",23);
        using var factory=compositor.CreateEffectFactory(acrylic,new[]{"Frost.StandardDeviation"});
        effect=factory.CreateBrush();
        effect.SetSourceParameter("Behind",source);
        tint=compositor.CreateColorBrush();luminosity=compositor.CreateColorBrush();
        effect.SetSourceParameter("Tint",tint);
        effect.SetSourceParameter("Luminosity",luminosity);
        layer.Brush=effect;
        target.Root=layer;
    }
    internal void Clip(float width,float height,float radius){
        if(radius<=0){layer.Clip=null;return;}
        shape.Size=new System.Numerics.Vector2(width,height);
        shape.CornerRadius=new System.Numerics.Vector2(radius,radius);
        layer.Clip=mask;
    }
    internal System.Threading.Tasks.Task CommitAsync(){
        var committed=new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        var request=compositor.RequestCommitAsync();
        request.Completed=(action,status)=>{
            try{action.GetResults();committed.TrySetResult(true);}
            catch(Exception e){committed.TrySetException(e);}
        };
        return committed.Task;
    }
    internal void Park()=>layer.IsVisible=false;
    internal void Prepare()=>layer.IsVisible=layer.Opacity>0;
    internal void Set(double percent,double strength){
        // HostBackdrop is already diffused. Ramp its contribution from zero,
        // then add independent Gaussian variance as its weight approaches one.
        double t=Math.Max(0,Math.Min(1,percent/100));
        double weight=Math.Min(1,t/.36);
        layer.IsVisible=t>0;
        layer.Opacity=(float)weight;
        double sigma=75*Math.Pow(t,1.33);
        effect.Properties.InsertScalar("Frost.StandardDeviation",(float)Math.Max(.01,sigma));
        double a=strength/100;
        luminosity.Color=Windows.UI.Color.FromArgb((byte)(a*140),23,23,23);
        tint.Color=Windows.UI.Color.FromArgb((byte)(a*174),16,16,16);
    }
    public void Dispose(){
        target.Root=null;layer.Dispose();mask.Dispose();shape.Dispose();tint.Dispose();luminosity.Dispose();effect.Dispose();source.Dispose();target.Dispose();compositor.Dispose();
    }
}
