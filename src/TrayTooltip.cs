using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using Cursor=System.Windows.Forms.Cursor;

namespace AirPulse;

// Some Explorer builds still create an empty XAML tooltip for a v4 tray
// icon without NIF_TIP. Never turn off tooltips globally or close a host.
internal sealed class TrayTooltip
{
    const string Host="Xaml_WindowedPopupClass";
    const uint ObjectShow=0x8002;
    delegate void Notify(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int x,y,r,b;}
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr mod,Notify callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string? title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int max);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    readonly HoverCard card;
    readonly Notify callback;
    IntPtr listener;
    uint explorer;
    Rectangle icon;
    int session;
    bool pending;
    internal TrayTooltip(HoverCard card){
        this.card=card;
        callback=(hook,evt,h,obj,child,thread,time)=>{
            if(hook!=listener||(obj!=0&&obj!=-4)||child!=0||h==IntPtr.Zero)return;
            int id=session;
            card.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(session==id)Check(h);}));
        };
    }
    internal void Stop(){
        session++;pending=false;
        if(listener!=IntPtr.Zero)UnhookWinEvent(listener);
        listener=IntPtr.Zero;explorer=0;
    }
    internal void Start(Rectangle anchor){
        Stop();icon=anchor;
        var taskbar=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_TrayWnd",null);
        if(taskbar==IntPtr.Zero||GetWindowThreadProcessId(taskbar,out explorer)==0||explorer==0)return;
        // Only observe Explorer's window-show events during a real hover.
        listener=SetWinEventHook(ObjectShow,ObjectShow,IntPtr.Zero,callback,explorer,0,0);
        // Explorer can create the popup before sending NIN_POPUPOPEN.
        Probe();
    }
    internal void Probe(){
        if(pending||explorer==0||!icon.Contains(Cursor.Position))return;
        IntPtr h=IntPtr.Zero;
        foreach(var cls in new[]{Host,"tooltips_class32"})
            while(!pending&&(h=FindWindowEx(IntPtr.Zero,h,cls,null))!=IntPtr.Zero)Check(h);
    }
    internal static bool Matches(Rectangle icon,Rectangle card,Rectangle tip,double dpi,string? name){
        if(!string.IsNullOrWhiteSpace(name)||!tip.IntersectsWith(card)||dpi<=0)return false;
        if(tip.Width<10*dpi||tip.Height<8*dpi||tip.Width>28*dpi||tip.Height>25*dpi)return false;
        int x=tip.Left+tip.Width/2,y=tip.Top+tip.Height/2;
        return x>=icon.Left&&x<icon.Right&&Math.Min(Math.Abs(y-icon.Top),Math.Abs(y-icon.Bottom))<=45*dpi;
    }
    bool Candidate(IntPtr h,out Rectangle bounds){
        bounds=Rectangle.Empty;
        if(explorer==0||!card.Displayed||card.Preview||!icon.Contains(Cursor.Position)||
           !IsWindowVisible(h)||GetWindowThreadProcessId(h,out var pid)==0||pid!=explorer||
           !GetWindowRect(h,out var b))return false;
        var cls=new StringBuilder(64);
        GetClassName(h,cls,cls.Capacity);
        if(cls.ToString() is not (Host or "tooltips_class32"))return false;
        bounds=Rectangle.FromLTRB(b.x,b.y,b.r,b.b);
        var area=WindowLayout.Rect(card);
        double dpi=GetDpiForWindow(h)/96d;
        return bounds.IntersectsWith(area)&&bounds.Width<=160*dpi&&bounds.Height<=140*dpi&&
               bounds.Right>=icon.Left&&bounds.Left<icon.Right;
    }
    internal static (Rectangle rect,string? name) Inspect(IntPtr handle){
        // Cross-process accessibility queries must stay off WPF's dispatcher.
        try{
            var element=AutomationElement.FromHandle(handle);
            var tip=element.FindFirst(TreeScope.Subtree,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolTip));
            if(tip!=null){
                var r=tip.Current.BoundingRectangle;
                if(!r.IsEmpty)return (new Rectangle((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height),tip.Current.Name);
            }
        }catch(Exception){/* The popup can disappear while inspected. */}
        return default;
    }
    async void Check(IntPtr h){
        if(pending||!Candidate(h,out var original))return;
        int id=session;
        pending=true;
        // Keep our own card above newly shown popups without taking focus.
        SetWindowPos(new WindowInteropHelper(card).Handle,new IntPtr(-1),0,0,0,0,0x13);
        try{
            for(int attempt=0;attempt<3;attempt++){
                var tip=await Task.Run(()=>Inspect(h));
                if(session!=id||!Candidate(h,out var current)||current!=original)return;
                if(!tip.rect.IsEmpty){
                    // The shell can be in a higher z-band. Only dismiss a confirmed
                    // blank tooltip at this icon, never a named popup or its owner.
                    if(original.IntersectsWith(tip.rect)&&Matches(icon,WindowLayout.Rect(card),tip.rect,GetDpiForWindow(h)/96d,tip.name))
                        ShowWindowAsync(h,0);
                    return;
                }
                await Task.Delay(45);
                if(session!=id)return;
            }
        }finally{if(session==id)pending=false;}
    }
}
