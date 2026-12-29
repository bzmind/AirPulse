using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AirPulse;

internal sealed class Tray : IDisposable
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    const int Callback=0x8001, PopupOpen=0x406,PopupClose=0x407,Select=0x400,KeySelect=0x401;
    const uint Id=1,Add=0,Modify=1,Delete=2,SetVersion=4;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct IconData {
        public int Size;
        public IntPtr Window;
        public uint Id,Flags,Message;
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Tip;
        public uint State,StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr Balloon;
    }
    [StructLayout(LayoutKind.Sequential)]struct Identifier{public int Size;public IntPtr Window;public uint Id;public Guid Guid;}
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern bool Shell_NotifyIconW(uint action,ref IconData data);
    [DllImport("shell32.dll")]static extern int Shell_NotifyIconGetRect(ref Identifier id,out Bounds rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessageW(string message);
    readonly int created=RegisterWindowMessageW("TaskbarCreated");
    readonly HwndSource source;
    readonly Action toggle,menu;
    internal Action? ShellPopup;
    internal Action<bool>? PowerChanged;
    readonly Action<Rectangle?> hover;
    readonly DispatcherTimer watch=new(){Interval=TimeSpan.FromMilliseconds(85)};
    readonly DispatcherTimer retry=new(){Interval=TimeSpan.FromSeconds(2)};
    bool registered,blocked,modern,disposed;
    Rectangle lastRect;
    bool useAnchor;
    IntPtr anchorWindow;
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
    int previousAction,previousTime;
    Icon? current;
    string? last;
    int pixelSize,measuredAt;
    internal static Color ChargeColor(int? level){
        if(!level.HasValue)return Color.Silver;
        var red=Color.FromArgb(255,81,87);
        var yellow=Color.FromArgb(255,219,66);
        var green=Color.FromArgb(61,239,130);
        int n=Math.Max(0,Math.Min(100,level.Value));
        if(n<=20)return red;
        var a=n<50?red:yellow;
        var b=n<50?yellow:green;
        double t=n<50?(n-20)/30d:(n-50)/50d;
        int Mix(int x,int y)=>(int)Math.Round(x+(y-x)*t);
        return Color.FromArgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B));
    }
    internal Tray(Action toggle,Action menu,Action<Rectangle?> hover)
    {
        this.toggle=toggle;this.menu=menu;this.hover=hover;
        source=new HwndSource(new HwndSourceParameters("AirPulse notifications"){
            WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x80,Width=1,Height=1});
        source.AddHook(Receive);
        retry.Tick+=(_,_)=>Publish();
        watch.Tick+=(_,_)=>{
            CheckPointer(Cursor.Position,false);
            // Explorer may reuse a popup without another NIN_POPUPOPEN.
            if(!blocked&&!lastRect.IsEmpty)ShellPopup?.Invoke();
        };
        Update(null);
    }
    // NIF_TIP with an empty szTip can still create an empty XAML flyout in Explorer.
    internal const uint NotifyFlags=0x1|0x2; // NIF_MESSAGE | NIF_ICON only
    IconData Data()=>new(){
        Size=Marshal.SizeOf<IconData>(),Window=source.Handle,Id=Id,Message=Callback,Flags=NotifyFlags,
        Handle=current?.Handle??IntPtr.Zero,Tip="",Info="",Title="",Version=4
    };
    void Publish(){
        if(disposed)return;
        var data=Data();
        if(registered&&Shell_NotifyIconW(Modify,ref data)&&modern)return;
        registered=Shell_NotifyIconW(Add,ref data)||Shell_NotifyIconW(Modify,ref data);
        modern=registered&&Shell_NotifyIconW(SetVersion,ref data);
        if(registered&&modern)retry.Stop();else retry.Start();
    }
    internal void Resume(){
        StopHover();previousAction=0;pixelSize=0;
        modern=false;registered=false;
        Publish();
    }
    internal Rectangle IconRect(){
        var key=new Identifier{Size=Marshal.SizeOf<Identifier>(),Window=source.Handle,Id=Id};
        if(Shell_NotifyIconGetRect(ref key,out var r)!=0||r.Right<=r.Left||r.Bottom<=r.Top)return Rectangle.Empty;
        return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    void StopHover(){
        watch.Stop();blocked=false;useAnchor=false;anchorWindow=IntPtr.Zero;
        if(!lastRect.IsEmpty)hover(null);
        lastRect=Rectangle.Empty;
    }
    void CheckPointer(Point cursor,bool fromShell){
        var rect=IconRect();
        // When the overflow flyout owns the icon Explorer may return the
        // chevron rectangle. Only trust a fallback on an actual shell callback.
        if(!rect.Contains(cursor)){
            if(fromShell&&!blocked){
                if(useAnchor&&lastRect.Contains(cursor))return;
                int pad=Math.Max(10,SystemInformation.SmallIconSize.Width);
                rect=new Rectangle(cursor.X-pad,cursor.Y-pad,pad*2,pad*2);
                useAnchor=true;
                anchorWindow=WindowFromPoint(cursor);
            }else if(useAnchor&&lastRect.Contains(cursor)&&anchorWindow==WindowFromPoint(cursor))return;
            else{StopHover();return;}
        }else useAnchor=false;
        if(!watch.IsEnabled)watch.Start();
        if(blocked||lastRect==rect)return;
        lastRect=rect;hover(rect);
    }
    void Click(bool right,int message){
        StopHover();blocked=true;watch.Start();
        // Explorer can send WM_LBUTTONUP and NIN_SELECT for one gesture.
        // Mouse-down always starts a new gesture. Never pair a lone callback
        // with a different gesture after Explorer was idle or resumed.
        int now=Environment.TickCount;
        if(unchecked((uint)(now-previousTime))<350&&
            ((message==0x202&&previousAction==Select)||(message==Select&&previousAction==0x202))){
            previousAction=0;return;
        }
        previousAction=message;previousTime=now;
        if(right)menu();else toggle();
    }
    IntPtr Receive(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(disposed)return IntPtr.Zero;
        if(message==0x218){ // WM_POWERBROADCAST, including automatic resume
            long code=wp.ToInt64();
            if(code==4||code==7||code==18)PowerChanged?.Invoke(code==4);
        }
        if(message==created){StopHover();pixelSize=0;registered=false;Publish();return IntPtr.Zero;}
        if(message==0x7e||message==0x2e0||message==0x1a)pixelSize=0;
        if(message!=Callback)return IntPtr.Zero;
        handled=true;
        Dispatch((int)(lp.ToInt64()&0xffff),Cursor.Position);
        return IntPtr.Zero;
    }
    internal void Dispatch(int code,Point cursor){
        switch(code){
            case PopupOpen:
                CheckPointer(cursor,true);
                if(!blocked&&!lastRect.IsEmpty)ShellPopup?.Invoke();
                break;
            case 0x200:if(!watch.IsEnabled||useAnchor)CheckPointer(cursor,true);break;
            case PopupClose:if(!blocked)StopHover();break;
            case 0x201:case 0x204:previousAction=0;StopHover();blocked=true;watch.Start();break;
            case 0x202:case Select:case KeySelect:Click(false,code);break;
            case 0x7b:Click(true,code);break;
            case 0x205:if(!modern)Click(true,code);break;
        }
    }
    internal void Update(int? value,int family=0,int scale=100)
    {
        int tick=Environment.TickCount;
        if(pixelSize==0||unchecked((uint)(tick-measuredAt))>=1500){
            pixelSize=TrayDigits.Size();measuredAt=tick;
        }
        string key=$"{value}/{pixelSize}/{family}/{scale}";
        if(key==last)return;
        using var img=TrayDigits.Draw(value,pixelSize,family,scale);
        var h=img.GetHicon();
        try{
            using var raw=Icon.FromHandle(h);
            var icon=(Icon)raw.Clone();
            var old=current;current=icon;last=key;Publish();old?.Dispose();
        }finally{DestroyIcon(h);}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;retry.Stop();watch.Stop();
        var data=Data();Shell_NotifyIconW(Delete,ref data);
        source.RemoveHook(Receive);source.Dispose();current?.Dispose();
    }
}
