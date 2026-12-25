using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Point=System.Drawing.Point;

namespace AirPulse;

// Listen only during popup visibility. RIDEV_INPUTSINK works without
// activation and preserves the original click for the application underneath.
internal sealed class PopupClicks : IDisposable
{
    const uint InputSink=0x100,Remove=1,ReadInput=0x10000003;
    const int WM_INPUT=0xFF;
    const ushort ButtonDowns=0x155; // Left, right, middle, X1, X2 down.
    [StructLayout(LayoutKind.Sequential)]struct Registration{
        public ushort Page,Usage;
        public uint Flags;
        public IntPtr Target;
    }
    [StructLayout(LayoutKind.Sequential)]struct Header{
        public uint Type,Length;
        public IntPtr Device,Param;
    }
    [StructLayout(LayoutKind.Sequential)]struct Packet{
        public Header Head;
        public ushort Flags,Padding,ButtonFlags,Data;
        public uint Buttons;
        public int X,Y;
        public uint Extra;
    }
    [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(ref Registration device,uint count,uint size);
    [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr raw,uint command,out Packet result,ref uint bytes,uint headerSize);
    [DllImport("user32.dll")]static extern uint GetMessagePos();
    readonly Action<Point> pressed;
    HwndSource? source;
    internal bool Listening=>source!=null;
    internal PopupClicks(Action<Point> pressed)=>this.pressed=pressed;
    static bool Register(IntPtr hwnd,uint flags){
        var r=new Registration{Page=1,Usage=2,Flags=flags,Target=hwnd};
        return RegisterRawInputDevices(ref r,1,(uint)Marshal.SizeOf<Registration>());
    }
    internal void Start(IntPtr hwnd){
        if(source!=null)return;
        var target=HwndSource.FromHwnd(hwnd);
        if(target==null||!Register(hwnd,InputSink))return;
        source=target;source.AddHook(Receive);
    }
    IntPtr Receive(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message!=WM_INPUT||source==null)return IntPtr.Zero;
        uint length=(uint)Marshal.SizeOf<Packet>();
        if(GetRawInputData(lp,ReadInput,out var packet,ref length,(uint)Marshal.SizeOf<Header>())==length&&
            packet.Head.Type==0&&(packet.ButtonFlags&ButtonDowns)!=0){
            uint pos=GetMessagePos();
            pressed(new Point(unchecked((short)pos),unchecked((short)(pos>>16))));
        }
        // Keep the message unhandled so DefWindowProc can do its cleanup.
        return IntPtr.Zero;
    }
    public void Dispose(){
        if(source==null)return;
        Register(IntPtr.Zero,Remove);
        if(!source.IsDisposed)source.RemoveHook(Receive);
        source=null;
    }
}
