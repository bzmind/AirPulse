using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Area=System.Drawing.Rectangle;

namespace AirPulse;

internal sealed partial class Panel
{
    readonly DispatcherTimer previewTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    Area area;
    bool right=true,bottom=true;
    int insetX,insetY;
    void SetAnchor(){
        area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        right=bottom=true;insetX=insetY=12;
    }
    void RememberPosition(){
        var r=WindowLayout.Rect(this);
        area=Forms.Screen.FromRectangle(r).WorkingArea;
        right=area.Right-r.Right<r.Left-area.Left;
        bottom=area.Bottom-r.Bottom<r.Top-area.Top;
        insetX=Math.Max(0,right?area.Right-r.Right:r.Left-area.Left);
        insetY=Math.Max(0,bottom?area.Bottom-r.Bottom:r.Top-area.Top);
    }
    void Place(){
        if(area.IsEmpty)SetAnchor();
        double requested=options[Preferences.MainScale]/1000d;
        bool safety=Get<StackPanel>("Settings").Visibility==Visibility.Visible&&requested<.55;
        if(safety)requested=.55;
        for(int pass=0;pass<2;pass++){
            var fit=WindowLayout.Size(this,view,DesignWidth,DesignHeight,requested,area,12);
            model.Resolution(fit*VisualTreeHelper.GetDpi(this).DpiScaleX);
            var r=WindowLayout.Rect(this);
            int x=right?area.Right-r.Width-insetX:area.Left+insetX;
            int y=bottom?area.Bottom-r.Height-insetY:area.Top+insetY;
            WindowCorners.Apply(this,view,WindowCorners.Radius(options[Preferences.MainRound],CompactHeight),surface);
            x=Math.Max(area.Left,Math.Min(area.Right-r.Width,x));
            y=Math.Max(area.Top,Math.Min(area.Bottom-r.Height,y));
            if(r.Left!=x||r.Top!=y)WindowLayout.Move(this,x,y);
            Text("FitNote").Text=safety?"Settings stays at 55% for access.":fit+.0001<requested?$"Fitted to screen at {fit*100:0.#}%":"Ctrl+0 resets all sizes.";
        }
    }
    static string SizeText(int value)=>(value/10d).ToString("0.#",CultureInfo.InvariantCulture);
    void SyncSizes(){
        for(int i=0;i<4;i++){
            int n=options[Preferences.MainScale+i];
            Get<Slider>("Scale"+i).Value=n/10d;
            Get<TextBox>("ScaleText"+i).Text=SizeText(n);
        }
        if(Showing)Place();
    }
    void ResetSizes(){
        EndPreview();
        for(int i=0;i<4;i++)options[Preferences.MainScale+i]=1000;
        syncing=true;
        try{SyncSizes();}finally{syncing=false;}
        if(popup?.Displayed==true&&!popup.IsPreview)popup.Refit();
        Save();
    }
    void InitSizes(){
        previewTimer.Tick+=(_,_)=>EndPreview();
        for(int i=0;i<4;i++)BindSize(i);
    }
    void BindSize(int i){
        var slider=Get<Slider>("Scale"+i);
        var field=Get<TextBox>("ScaleText"+i);
        int index=Preferences.MainScale+i;
        bool changing=false;
        void Set(double percent,bool typing){
            if(syncing||changing)return;
            changing=true;
            try{
                int exact=(int)Math.Round(Math.Min(200,Math.Max(slider.Minimum,percent))*10,MidpointRounding.AwayFromZero);
                options[index]=exact;
                slider.Value=exact/10d;
                if(!typing)field.Text=SizeText(exact);
                if(Showing)ShowSize(i);
            }finally{changing=false;}
        }
        void Commit(){
            if(syncing||changing)return;
            changing=true;field.Text=SizeText(options[index]);changing=false;Save();
        }
        field.GotKeyboardFocus+=(_,_)=>field.SelectAll();
        field.PreviewMouseLeftButtonDown+=(_,e)=>{if(!field.IsKeyboardFocusWithin){e.Handled=true;field.Focus();}};
        field.TextChanged+=(_,_)=>{
            if(syncing||changing)return;
            string raw=field.Text.Trim().Replace(',','.').Replace('٫','.');
            for(int j=0;j<10;j++)raw=raw.Replace((char)('۰'+j),(char)('0'+j)).Replace((char)('٠'+j),(char)('0'+j));
            if(double.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n)&&n>=slider.Minimum&&n<=200)
                Set(n,true);
        };
        field.LostKeyboardFocus+=(_,_)=>Commit();
        field.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Up||e.Key==Key.Down)Set(slider.Value+(e.Key==Key.Up?.1:-.1),false);
            else if(e.Key!=Key.Enter)return;
            Commit();field.SelectAll();e.Handled=true;
        };
        slider.ValueChanged+=(_,e)=>Set(e.NewValue,false);
        slider.KeyUp+=(_,_)=>Save();
        double origin=0,span=1;
        void Drag(){
            double ratio=(Forms.Cursor.Position.X-origin)/span;
            slider.Value=slider.Minimum+Math.Max(0,Math.Min(1,ratio))*(slider.Maximum-slider.Minimum);
        }
        // Capture the track in physical pixels once. The main window itself
        // changes size under the pointer during a drag.
        slider.PreviewMouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;slider.Focus();
            origin=slider.PointToScreen(new Point(9,0)).X;
            span=Math.Max(1,slider.PointToScreen(new Point(slider.ActualWidth-9,0)).X-origin);
            slider.CaptureMouse();Drag();
        };
        slider.PreviewMouseMove+=(_,_)=>{if(slider.IsMouseCaptured)Drag();};
        slider.PreviewMouseLeftButtonUp+=(_,e)=>{if(slider.IsMouseCaptured){e.Handled=true;slider.ReleaseMouseCapture();Save();}};
    }
    void EndPreview(int keep=-1){
        previewTimer.Stop();
        if(keep!=1&&popup?.IsPreview==true)popup.Dismiss();
        if(keep!=2)previewMenu?.Dismiss();
        if(keep!=3&&hover?.Preview==true)hover.Dismiss();
    }
    Area lastIcon;
    Area TrayBounds(){
        var rect=tray?.IconRect()??Area.Empty;
        if(!rect.IsEmpty)return lastIcon=rect;
        if(!lastIcon.IsEmpty)return lastIcon;
        var a=Forms.Screen.PrimaryScreen.WorkingArea;
        int side=Math.Max(16,Forms.SystemInformation.SmallIconSize.Width);
        return new Area(a.Right-6*side,a.Bottom,side,side);
    }
    void ShowSize(int i){
        EndPreview(i);
        if(i==0){Place();return;}
        if(i==1){PreviewPosition();previewTimer.Start();return;}
        var icon=TrayBounds();
        if(i==2){
            previewMenu??=new TrayMenu(_=>{},()=>{},()=>{},options,true);
            previewMenu.DeviceName=connected?model.Title:DeviceName(track.Product);
            previewMenu.Present(connected,linking,options[4]==1,icon);
        }
        if(i==3){
            hover??=new HoverCard(model,options);
            hover.Present(icon,ForPopup(),Reading(DateTime.UtcNow),true);
        }
        previewTimer.Start();
    }
    void TrayHover(Area? rect){
        if(exiting)return;
        if(!rect.HasValue){if(hover?.Preview==false)hover.Dismiss();return;}
        if(menu?.Displayed==true)return;
        EndPreview();
        hover??=new HoverCard(model,options);
        hover.Present(rect.Value,ForPopup(),Reading(DateTime.UtcNow),false);
    }
}
