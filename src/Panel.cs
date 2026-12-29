using System;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Path=System.IO.Path;
using Forms=System.Windows.Forms;
using Microsoft.Win32;

namespace AirPulse;
internal sealed partial class Panel : Window
{
    readonly Grid view;
    readonly Radio radio=new();
    readonly Tracker track=new();
    readonly BatteryAlerts alerts=new();
    readonly Callout[] labels={new(0,"Left"),new(1,"Right"),new(2,"Case"),new(3,"Battery")};
    const int CompactHeight=466;
    int sideSpace,headerExtra,titleExtra,settingsWidth=472;
    bool Editing=>Get<StackPanel>("Settings").Visibility==Visibility.Visible;
    int DesignWidth=>view!=null&&Editing?settingsWidth:472+sideSpace*2;
    int DesignHeight=>Editing?EditorHeight():CompactHeight+headerExtra+titleExtra;
    int EditorHeight(){
        var frame=Get<Grid>("PageFrame");
        // Flush changes in nested tab controls before measuring the entire
        // settings page, including its header and bottom action row.
        frame.UpdateLayout();
        frame.Measure(new Size(settingsWidth,double.PositiveInfinity));
        return (int)Math.Ceiling(frame.DesiredSize.Height+2);
    }
    PairedDevice? paired;
    string? lastDevice,lastName;
    ushort lastProduct;
    PairedDevice[]? inventory;
    string? DeviceName(ushort product){
        if(paired is PairedDevice current&&!string.IsNullOrWhiteSpace(current.Name))return current.Name;
        if(!string.IsNullOrWhiteSpace(lastName)&&(product==0||product==lastProduct))return lastName;
        if(inventory==null)return null;
        string? match=null;
        foreach(var device in inventory){
            if(product!=0&&device.Product!=product||paired.HasValue&&device.Id!=paired.Value.Id)continue;
            if(match!=null)return null; // No reliable mapping among identical pairs.
            match=device.Name;
        }
        return match;
    }
    readonly Studio studio;
    bool lost;
    internal WindowCorners FrameRegion {get;}=new();
    bool Showing=>first.Open;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirPulse","preferences.txt");
    readonly string[] modes={"Lower earbud","Left earbud","Right earbud","Case"};
    readonly FirstFrame first;
    HoverCard? hover;
    TrayMenu? previewMenu;
    Popup? popup,notification;
    TrayMenu? menu;
    bool linking;
    readonly ConnectedPods connection=new();
    Surface? surface;
    bool refreshSurface;
    int repairStage;
    bool desktopChanged,repairing;
    int verifyFrames;
    bool connected;
    long recover;
    readonly ScanHealth health=new();
    DateTime sessionBoundary;
    static long Now=>Stopwatch.GetTimestamp();
    static long After(int seconds)=>Now+Stopwatch.Frequency*seconds;
    internal string? GlassError;
    readonly Grid scene;
    readonly bool preview;
    bool listening,initiallyHidden,trayReady;
    bool AllowPopup=>!initiallyHidden&&options[Preferences.Popup]==1;
    Tray? tray;
    readonly Model model;
    string? failure;
    bool exiting;
    bool Animates=>options[4]==1&&SystemParameters.ClientAreaAnimation&&Showing;
    T Get<T>(string name) where T:class =>(T)view.FindName(name);
    Button Btn(string name)=>Get<Button>(name);
    TextBlock Text(string name)=>Get<TextBlock>(name);

    internal Panel(bool testing=false)
    {
        preview=testing;
        Title="AirPulse";ShowActivated=false;
        using(var icon=Model.Resource("App.ico"))Icon=System.Windows.Media.Imaging.BitmapFrame.Create(icon,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;
        Topmost=!testing;
        Background=Brushes.Transparent;
        Width=472;Height=CompactHeight;
        UseLayoutRounding=true;
        using(var stream=Model.Resource("Panel.xaml")) view=(Grid)XamlReader.Load(stream);
        Typefaces.Configure(view);
        Typefaces.Configure((ToolTip)view.Resources["CaseHint"]);
        Content=view;
        first=new FirstFrame(this,view,()=>surface);
        first.Revealed+=()=>{
            if(needsLive)StartSync();
            verifyFrames=2;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(CheckSurface));
        };
        studio=new Studio(Get<Grid>("Studio"));
        labels[2].Info.ToolTip=view.Resources["CaseHint"];
        scene=Get<Grid>("Scene");
        model=new Model(scene);
        foreach(var badge in labels)Get<Canvas>("Labels").Children.Add(badge);
        model.Arrived+=PlaceLabels;
        scene.SizeChanged+=(_,_)=>PlaceLabels();
        Get<Border>("Noise").Background=Glass.Grain();
        Get<Grid>("Header").MouseLeftButtonDown+=(_,e)=>{
            if(e.ButtonState==MouseButtonState.Pressed){e.Handled=true;DragMove();RememberPosition();}
        };
        Btn("Close").Click+=(_,_)=>Conceal();
        Btn("Gear").Click+=(_,_)=>Settings(Get<Grid>("Home").IsVisible);
        Btn("Done").Click+=(_,_)=>Settings(false);
        Btn("TrayMode").Click+=(_,_)=>{options[3]=(options[3]+1)%4;Apply();Render();Save();};
        InitSettings();
        Get<StackPanel>("Settings").SizeChanged+=(_,_)=>{
            if(!Editing||!Showing)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if(!exiting&&Showing&&Editing&&Math.Abs(view.Height-EditorHeight())>.5)Place();
            }));
        };
        BindValue("Alpha",0,Apply);BindValue("Blur",1,Apply);BindValue("Grain",2,Apply);
        void Escape(object sender,KeyEventArgs e){
            if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&(e.Key==Key.D0||e.Key==Key.NumPad0)){e.Handled=true;ResetSizes();return;}
            if(e.Key==Key.Escape){e.Handled=true;if(Get<StackPanel>("Settings").IsVisible)Settings(false);else Conceal();}}
        PreviewKeyDown+=Escape;view.PreviewKeyDown+=Escape;
        SourceInitialized+=(_,_)=>{
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(DisplayMessage);
            ResetSurface(true);
            Get<Border>("Noise").Background=Glass.Grain(VisualTreeHelper.GetDpi(this).DpiScaleX);
            Apply();
        };
        DpiChanged+=(_,e)=>{
            refreshSurface=true;
            Get<Border>("Noise").Background=Glass.Grain(e.NewDpi.DpiScaleX);
            Dispatcher.BeginInvoke(new Action(()=>{if(Showing&&!exiting){RememberPosition();Place();}}));
        };
        Closing+=(_,e)=>{if(!exiting){e.Cancel=true;Conceal();}};
        timer.Tick+=(_,_)=>{
            CheckSurface();
            CheckPlayback();
            long tick=Now;
            bool stalled=health.Check(tick,radio.Count,(connected||Showing)&&radio.Status=="Started"&&!radio.Starting);
            if(!radio.Starting&&tick>=recover&&(stalled||radio.Status=="Aborted"||radio.Status=="Stopped")){
                recover=After(3);radio.Start(true);
            }

            Render();
        };
        radio.Reading+=(s,id,rssi,received)=>Dispatcher.BeginInvoke(new Action(()=>{
            var now=DateTime.UtcNow;
            var old=track.CurrentAt(now);var pose=track.Pose;
            if(exiting||received<sessionBoundary)return;
            // A seated transmitter often has a different address from the audio bud.
            // Route the lid independently of the battery address hand-off.
            bool edge=(aap.Active||aap.FreshLid(now)||aap.FreshEvidence(now))&&s.Model==ProductId&&aap.Lid(s,received);
            if(!track.Accept(s,id,rssi,received)){
                if(edge)Render();
                return;
            }
            bool changed=failure!=null||old!=track.CurrentAt(now)||pose!=track.Pose;
            failure=null;
            if(edge||changed)Render();
        }));
        connection.Inventory+=devices=>Dispatcher.BeginInvoke(new Action(()=>{
            if(exiting)return;
            inventory=devices;Render();
        }));
        connection.Enumerated+=()=>Dispatcher.BeginInvoke(new Action(()=>initiallyHidden=false));
        connection.Changed+=device=>Dispatcher.BeginInvoke(new Action(()=>DeviceChanged(device)));
        radio.Error+=reason=>Dispatcher.BeginInvoke(new Action(()=>{
            if(exiting)return;
            if(radio.Status!="Started")failure=reason;
            Render();
        }));
        radio.ScanStarted+=(id,ms,ok)=>Dispatcher.BeginInvoke(new Action(()=>{
            if(exiting)return;
            if(ok&&failure!=null){failure=null;Render();}
        }));
        Render();
    }
    Sample ForPopup(){
        var now=DateTime.UtcNow;
        return ForDisplay(now);
    }
    Popup BatteryPopup=>popup??=new Popup(model,options,()=>{
        if(Get<StackPanel>("Settings").Visibility==Visibility.Visible)Settings(false);
        Present();
    },point=>Showing&&Get<StackPanel>("Settings").IsVisible&&WindowLayout.Rect(this).Contains(point));
    void PreviewPosition()=>BatteryPopup.Present(ForPopup(),true);
    void DeviceChanged(PairedDevice? next){
        if(exiting||paired==next)return;
        bool switching=next.HasValue&&lastDevice!=null&&next.Value.Id!=lastDevice;
        if(switching){remembered=default;aap.Reset();notification?.Dismiss();alerts.Reset();sessionBoundary=DateTime.UtcNow;popup?.Dismiss();}
        paired=next;
        if(next is PairedDevice device){
            track.Select(device.Product,switching);
            if(switching||!string.IsNullOrWhiteSpace(device.Name))lastName=device.Name;
            lastDevice=device.Id;
            lastProduct=device.Product!=0?device.Product:track.Product;
        }
        if(connected!=next.HasValue)ConnectionChanged(next.HasValue);
        else{
            Render();
            if(switching&&AllowPopup)BatteryPopup.Present(ForPopup(),false);
        }
    }
    void ConnectionChanged(bool on){
        RenderTrace.Log($"bluetooth={on}");
        if(exiting||connected==on)return;
        connected=on;lost=!on;
        nextPlaybackCheck=After(4);missingPlayback=0;
        Btn("AudioStatus").Visibility=Visibility.Collapsed;
        if(on){
            if(listening){
                if(radio.Status!="Started"&&!radio.Starting)Scan();
            }
            Render();
            if(AllowPopup&&notification?.WarningActive!=true)BatteryPopup.Present(ForPopup(),false);
        }else{
            sessionBoundary=DateTime.UtcNow;
            track.EndSession();popup?.Dismiss();
        }
        Render();
    }
    long nextPlaybackCheck;
    int missingPlayback;
    bool checkingPlayback;
    async void CheckPlayback(){
        var button=Btn("AudioStatus");
        if(!connected||string.IsNullOrWhiteSpace(lastName)){
            missingPlayback=0;button.Visibility=Visibility.Collapsed;return;
        }
        if(checkingPlayback||Now<nextPlaybackCheck)return;
        var current=paired;
        var target=lastName!;
        checkingPlayback=true;
        try{
            var active=await System.Threading.Tasks.Task.Run(()=>AudioLink.PlaybackReady(target));
            if(exiting||!connected||current!=paired||target!=lastName)return;
            missingPlayback=active==false?Math.Min(2,missingPlayback+1):0;
            nextPlaybackCheck=After(missingPlayback>0?3:8);
            button.Visibility=missingPlayback==2?
                Visibility.Visible:Visibility.Collapsed;
        }finally{checkingPlayback=false;}
    }
    async void Link(bool desired){
        if(linking||connected==desired||exiting)return;
        linking=true;Render();
        try{
            if(await System.Threading.Tasks.Task.Run(()=>AudioLink.Request(desired,lastName))){
                for(int i=0;i<32&&!exiting&&connected!=desired;i++)await System.Threading.Tasks.Task.Delay(250);
            }
            if(!exiting&&connected!=desired){
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:bluetooth"){UseShellExecute=true});
            }
        }catch(Exception e){if(!exiting)Error(e);}
        finally{linking=false;if(!exiting)Render();}
    }
    TrayMenu ContextFlyout=>menu??=new TrayMenu(Link,()=>{Settings(true);Present();},Quit,options);
    void OpenMenu(){
        EndPreview();hover?.ParkPreview();
        ContextFlyout.DeviceName=connected?model.Title:DeviceName(track.Product);
        ContextFlyout.Present(connected,linking,options[4]==1,TrayBounds());
    }
    void SyncTray(){
        if(!trayReady)return;
        if(options[Preferences.TrayVisible]==1)tray??=new Tray(Toggle,OpenMenu,TrayHover){
            ShellPopup=()=>hover?.CheckTooltip(),PowerChanged=QueuePower};
        else{
            hover?.ParkPreview();menu?.Dismiss();
            tray?.Dispose();tray=null;
        }
    }
    long ignoreResumeUntil;
    internal void Begin(bool startup)
    {
        initiallyHidden=startup&&options[Preferences.HiddenStartup]==1;
        trayReady=true;
        SyncTray();
        SystemEvents.PowerModeChanged+=Power;
        Btn("AudioStatus").Click+=(_,_)=>{
            try{Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true});}
            catch(System.ComponentModel.Win32Exception e){Error(e);}
        };
        native.Start(msg=>Dispatcher.BeginInvoke(new Action(()=>OnNative(msg))));
        Listen();
        if(!initiallyHidden)Present();
        else{SetAnchor();first.Warm(Place);}
        (hover??=new HoverCard(model,options)).Prewarm();
        ContextFlyout.Prewarm();
    }
    void Listen(){
        listening=true;timer.Start();connection.Start();Scan();
    }
    void Power(object sender,PowerModeChangedEventArgs args){
        if(args.Mode==PowerModes.Suspend||args.Mode==PowerModes.Resume)QueuePower(args.Mode==PowerModes.Suspend);
    }
    void QueuePower(bool suspend){
        RenderTrace.Log($"power suspend={suspend}");
        Dispatcher.BeginInvoke(new Action(()=>{
            if(exiting)return;
            if(suspend){ignoreResumeUntil=0;return;}
            if(Now<ignoreResumeUntil)return;
            ignoreResumeUntil=After(30);
            ResumeDisplay();
            connection.Start();Scan();
        }));
    }
    void ResumeDisplay(){
        RenderTrace.Log($"resume showing={Showing}");
        StopDirect();needsLive=true;meshUnavailable=false;
        nextPlaybackCheck=After(4);missingPlayback=0;
        tray?.Resume();
        bool reopen=Showing;
        first.Park();
        repairStage=0;
        // A wake can invalidate both the composition target and the child.
        desktopChanged=true;
        refreshSurface=true;
        if(reopen){
            RenewControls();
            SetAnchor();
            TraceOpening();
            first.Reveal(Get<Grid>("Body"),()=>{Place();Render();},false);
        }else Product();
    }
    static bool GraphicsFailure(Exception e)=>e is InvalidOperationException or System.ComponentModel.Win32Exception
        or System.Runtime.InteropServices.COMException or ArgumentException;
    void RenewControls(){
        refreshSurface=false;repairStage=0;
        bool replace=desktopChanged;desktopChanged=false;
        if(!replace&&surface?.Glass==true){
            try{surface.Rebuild(view);return;}
            catch(Exception e)when(GraphicsFailure(e)){RenderTrace.Error("surface",e);}
        }
        ResetSurface(true);
    }
    void ResetSurface(bool glass){
        RenderTrace.Log($"reset glass={glass}");
        var old=surface;surface=null;
        try{old?.Dispose();}catch(Exception e)when(GraphicsFailure(e)){RenderTrace.Error("surface",e);}
        if(glass){
            try{surface=new Surface(this,view);Background=Brushes.Transparent;GlassError=null;Apply();return;}
            catch(Exception e)when(GraphicsFailure(e)){RenderTrace.Error("surface",e);
                surface?.Dispose();surface=null;
            }
        }
        GlassError="Layered surface unavailable";
        // Keep an independently sized and verifiable controls HWND even when
        // Composition is unavailable. A transparent glass host alone can be invisible.
        try{surface=new Surface(this,view,false);Apply();return;}
        catch(Exception e)when(GraphicsFailure(e)){RenderTrace.Error("surface",e);surface?.Dispose();surface=null;}
        Background=Brushes.Black;
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
        Content=view;Apply();
    }
    internal void Quit(){
        RenderTrace.Log($"quit");
        if(exiting)return;
        StopDirect();
        CompositionTarget.Rendering-=CountFrame;
        exiting=true;native.Dispose();
        Save();
        SystemEvents.PowerModeChanged-=Power;
        listening=false;previewTimer.Stop();hover?.Close();previewMenu?.Close();popup?.Close();notification?.Close();menu?.Close();connection.Dispose();radio.Dispose();timer.Stop();tray?.Dispose();surface?.Dispose();
        Close();Application.Current.Shutdown();
    }
    IntPtr DisplayMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message is 0x007e or 0x031e){
            surface?.RestoreFrame(hwnd);
            refreshSurface=true;RenderTrace.Log($"display {message:X}");
        } // display or DWM reset
        return IntPtr.Zero;
    }
    // Recovery must never start a new reveal. Revealed schedules CheckSurface,
    // so re-entering the animation here previously generated an unbounded loop.
    bool directFailed,needsLive,meshUnavailable;
    int missedMeters,syncCount;
    long nextMeterCheck;
    DirectFrame? direct;
    bool presenting=>direct!=null;
    void StopDirect(){
        CompositionTarget.Rendering-=SynchronizeFrame;
        model.EndLive();studio.Live(false);
        direct?.Dispose();direct=null;
        missedMeters=0;
    }
    void SynchronizeFrame(object? sender,EventArgs args){
        if(!Showing||surface?.Glass!=true||exiting){StopDirect();return;}
        if(first.Waiting||direct==null)return;
        try{
            if(!Editing&&!meshUnavailable){
                try{model.DrawLive();}
                catch(Exception meshError)when(GraphicsFailure(meshError)||meshError is NotSupportedException){
                    RenderTrace.Error("mesh fallback",meshError);
                    meshUnavailable=true;model.EndLive();
                }
            }
            view.UpdateLayout();
            surface.Publish(direct,view);
            syncCount++;
        }catch(Exception e)when(GraphicsFailure(e)||e is NotSupportedException){
            RenderTrace.Error("live frame",e);directFailed=true;StopDirect();
        }
    }
    void StartSync(){
        if(presenting||surface?.Glass!=true||directFailed)return;
        RenderTrace.Log("live rendering enabled");
        direct=new DirectFrame();needsLive=true;studio.Live(true);
        CompositionTarget.Rendering+=SynchronizeFrame;
    }
    Task inspection=Task.CompletedTask;
    FrameCheck FrameToCheck(Surface current,bool logo,bool meters){
        FrameworkElement? left=null,right=null;
        if(meters&&current.Glass&&!Editing&&model.Settled&&!directFailed){
            var data=ForDisplay(DateTime.UtcNow);
            if(labels[0].Shown&&labels[0].Opacity>=.999&&data.Left.Level.HasValue)left=labels[0].Meter;
            if(labels[1].Shown&&labels[1].Opacity>=.999&&data.Right.Level.HasValue)right=labels[1].Meter;
        }
        return current.Check(logo?Get<Border>("BrandMark"):null,left,right);
    }
    void QueueInspection(bool meters){
        if(!inspection.IsCompleted||!Showing||first.Waiting||surface==null||repairStage>=2||exiting)return;
        var check=FrameToCheck(surface,verifyFrames>0,meters);
        if(!check.Empty)inspection=InspectAsync(surface,first.Presentations,check);
    }
    async Task InspectAsync(Surface current,int opening,FrameCheck check){
        try{
            var result=await Task.Run(check.Read);
            // PrintWindow may finish after a tray click, a resize, a wake or
            // an animation. Never repair a different surface with that result.
            if(exiting||!Showing||first.Waiting||first.Presentations!=opening||surface!=current||
               repairStage>=2||refreshSurface||check!=FrameToCheck(current,!check.Mark.IsEmpty,
                                                               !check.Left.IsEmpty||!check.Right.IsEmpty))return;
            RenderTrace.Log($"controls opening={opening} black={result.Black} batteries={result.Battery} sync={presenting}");
            if(!check.Mark.IsEmpty)verifyFrames=result.Black.HasValue?0:Math.Max(0,verifyFrames-1);
            if(result.Black==true){RecoverFrame(repairStage!=0||!current.Glass);return;}
            if(!result.Battery.HasValue)return;
            if(result.Battery.Value){missedMeters=0;nextMeterCheck=0;return;}
            if(++missedMeters==2)StartSync();
            if(missedMeters>5)nextMeterCheck=0;
        }catch(Exception e)when(GraphicsFailure(e)||e is NotSupportedException){
            RenderTrace.Error("controls inspection",e);
        }
    }
    int renderCount,traceTicks;
    void CountFrame(object? sender,EventArgs args){
        renderCount++;
        if(nextMeterCheck==0||Now<nextMeterCheck||first.Waiting||!Showing)return;
        nextMeterCheck=Now+Stopwatch.Frequency/8;
        QueueInspection(true);
    }
    void TraceOpening(){
        CompositionTarget.Rendering-=CountFrame;
        directFailed=false;missedMeters=0;renderCount=syncCount=0;traceTicks=10;nextMeterCheck=Now;
        CompositionTarget.Rendering+=CountFrame;
    }
    void CheckSurface(){
        if(exiting||repairing)return;
        if(traceTicks>0){
            if(!Showing||--traceTicks==0){
                CompositionTarget.Rendering-=CountFrame;
                traceTicks=0;
            }
            RenderTrace.Log($"frames={renderCount} sync={syncCount} settled={model.Settled} labels={labels[0].Shown}/{labels[1].Shown} aap={aap.Active} waiting={first.Waiting} shown={Showing} cloak={first.Cloaked} opacity={view.Opacity} header={Get<Grid>("Header").IsVisible} glass={surface?.Glass} tier={RenderCapability.Tier>>16}");
        }
        if(first.Stalled){
            RenderTrace.Log($"stalled waiting={first.Waiting} entering={first.Entering}");
            if(first.Leaving){first.Park();Product();return;}
            RecoverFrame(true);return;
        }
        if(!Showing||first.Waiting||first.Entering)return;
        if(repairStage>=2)return;
        if(first.Cloaked||view.Opacity<.99){RecoverFrame(true);return;}
        if(refreshSurface||surface==null||surface.Missing(Get<Grid>("Header"))){
            RecoverFrame(repairStage!=0||surface?.Glass!=true);return;
        }
        if(verifyFrames>0||traceTicks==1||missedMeters==1&&Now>=nextMeterCheck)
            QueueInspection(nextMeterCheck!=0);
    }
    void RecoverFrame(bool software){
        RenderTrace.Log($"recover software={software}");
        if(repairing||exiting)return;
        repairing=true;
        try{
            refreshSurface=false;
            repairStage=software?2:1;
            ResetSurface(!software);
            if(surface?.Glass!=true)repairStage=2;
            verifyFrames=2;
            // Keep the host at its current position, visible and enabled.
            // No cloak, fade or callback. Only the next timer tick may verify.
            first.RevealPlain(()=>{Place();Render();});
        }finally{repairing=false;}
    }
    internal void Present(){
        RenderTrace.Log($"present showing={Showing} refresh={refreshSurface}");
        if(exiting)return;
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        if(first.Stalled)CheckSurface();
        if(!Showing){
            repairStage=0;
            hover?.ParkPreview();
            // Age alone does not invalidate a parked window. Preserve the
            // composited controls unless display or surface state actually changed.
            if(first.Parked&&(refreshSurface||surface?.Glass!=true))RenewControls();
            SetAnchor();
            TraceOpening();
            first.Reveal(Get<Grid>("Body"),()=>{Place();Render();},false,()=>Activate());
        }else if(!first.Waiting){CheckSurface();if(!first.Waiting){Place();Activate();}}

    }
    void Conceal(){
        RenderTrace.Log($"conceal");
        if(!Showing)return;
        StopDirect();
        first.Dismiss(Animates,Product);
        Get<Grid>("Home").BeginAnimation(OpacityProperty,null);
        Get<StackPanel>("Settings").BeginAnimation(OpacityProperty,null);
        Save();EndPreview();
    }
    void FadeIn(UIElement element){
        if(!Animates)return;
        element.BeginAnimation(OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(225)){
            FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
    }
    void Toggle()=>Toggle((Keyboard.Modifiers&ModifierKeys.Control)!=0);
    void Toggle(bool resetSizes){
        RenderTrace.Log($"tray click showing={Showing} waiting={first.Waiting}");
        hover?.ParkPreview();
        if(resetSizes){ResetSizes();Present();return;}
        if(Showing&&repairStage>=2&&!first.Stalled){Conceal();return;}
        if(Showing&&surface==null){
            first.Park();Present();return;
        }
        if(first.Stalled||WindowState==WindowState.Minimized||Showing&&
           (refreshSurface||first.Waiting||first.Cloaked||surface?.Missing(Get<Grid>("Header"))==true)){
            Present();return;
        }
        if(Showing)Conceal();else Present();
    }
    void Settings(bool open)
    {
        Get<StackPanel>("Settings").Visibility=open?Visibility.Visible:Visibility.Collapsed;
        Get<Grid>("Studio").Visibility=open?Visibility.Collapsed:Visibility.Visible;
        Get<Grid>("Home").Visibility=open?Visibility.Collapsed:Visibility.Visible;
        if(Showing)Place();
        Btn("Gear").Content=open?"\uE72B":"\uE713";
        Btn("Gear").ToolTip=open?"Back":"Settings";
        FadeIn(open?Get<StackPanel>("Settings"):Get<Grid>("Home"));
        if(!open){DeviceList(false);Save();EndPreview();}
        Product();
    }
    void PlaceLabels(){
        if(!model.Settled||scene.ActualWidth<1||scene.ActualHeight<1)return;
        for(int i=0;i<labels.Length;i++){
            if((i==3)!=model.Single){labels[i].Display(false,false);continue;}
            var anchor=i==3?new Point(scene.ActualWidth/2,scene.ActualHeight-40):model.Anchor(i);
            anchor.X+=sideSpace;
            labels[i].Position(anchor,scene.ActualWidth+2*sideSpace,scene.ActualHeight);
            labels[i].Display(true,Animates);
        }
    }
    void Product(){
        bool visible=(Showing||preview&&!IsLoaded)&&Get<Grid>("Home").Visibility==Visibility.Visible;
        bool live=aap.Active||failure==null&&track.Live(DateTime.UtcNow);
        // A closed case with both pods seated goes idle on this very packet.
        // Classic audio may remain connected and the percentages are still valid.
        bool stored=!model.Single&&DisplayPose is {Open:false,LeftInside:true,RightInside:true};
        bool front=!stored&&(connected||live||track.HasPosition(DateTime.UtcNow)||aap.FreshLid(DateTime.UtcNow)||aap.FreshEvidence(DateTime.UtcNow));
        model.Pose(visible,front,Animates,front?DisplayPose:default);
        if(!front||!visible)foreach(var badge in labels)badge.Display(false,visible&&Animates);
        var state=stored?LightState.Searching:connected||aap.Active?LightState.Connected:
                  failure!=null||lost&&!live?LightState.Disconnected:
                  front?LightState.Nearby:LightState.Searching;
        studio.Update(visible,state,Animates,options[Preferences.Particles]==1,options[Preferences.Lighting]==1);
        model.Update(visible,front,Animates);
    }
    void Apply(){
        double blur=Get<Slider>("Blur").Value;
        surface?.Set(blur,options[2]);
        // Below the native blur floor only part of the window gets the
        // composition tint. Keep the remaining sharp layer dark on bright desktops.
        double lowTint=Math.Max(0,1-blur/36)*options[2]*.0038;
        // Preserve the original range and taper its extra tint to zero at 100%.
        lowTint*=Math.Min(1,(100-options[0])/16d);
        double alpha=GlassError!=null||options[0]==0?1:1-options[0]*.01*(1-lowTint);
        double radius=WindowCorners.Radius(options[Preferences.MainRound],CompactHeight);
        WindowCorners.Paint(Get<Border>("Outline"),options,0,radius);
        Get<Border>("Tint").CornerRadius=Get<Border>("Noise").CornerRadius=new CornerRadius(radius);
        Get<Border>("Tint").Background=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*alpha),10,10,10));
        Get<Border>("Noise").Opacity=options[2]*.0002;
        Text("AlphaLabel").Text=options[0]+"%";
        Text("BlurLabel").Text=GlassError==null?options[1]+"%":"Off";
        Text("GrainLabel").Text=options[2]+"%";
        Btn("TrayMode").Content=modes[options[3]];
    }
    void Scan(){
        if(exiting)return;
        recover=After(3);health.Reset(Now,radio.Count);
        if(listening){
            radio.Start(true);
        }
        Render();
    }
    void Render()
    {
        var now=DateTime.UtcNow;
        var s=Reading(now);
        var status=Text("BatteryStatus");
        status.Visibility=connected&&batteryOffline.HasValue&&!s.HasBattery&&Btn("AudioStatus").Visibility!=Visibility.Visible
            ?Visibility.Visible:Visibility.Collapsed;
        if(status.Visibility==Visibility.Visible)
            status.Text=now-batteryOffline.GetValueOrDefault()>TimeSpan.FromSeconds(90)?"Waiting for battery readings":"Connecting…";
        var cached=ForDisplay(now);
        ushort id=ProductId;
        string? friendly=DeviceName(id);
        // Wait for the paired-name lookup before falling back to the BLE catalogue.
        string title=Devices.Title(friendly,inventory!=null||preview?id:(ushort)0);
        model.Disconnected=!connected&&!aap.Active&&(!preview||inventory!=null||lost);
        bool single=Devices.Lookup(id).Single;
        if(single!=model.Single)foreach(var badge in labels)badge.Display(false,false);
        model.Identify(title,single);
        Lettering.Read(options,0).Mixed(Text("Product"),model.DisplayTitle,22);
        Text("Product").ToolTip=title;
        if(popup?.Displayed==true)popup.Update(cached);
        if(menu?.Displayed==true){
            menu.DeviceName=connected?model.Title:friendly;
            menu.Update(connected,linking);
        }
        if(hover?.Displayed==true)hover.Update(cached,cached);
        if(Showing||preview&&!IsLoaded){
            var p=DisplayPose;
            labels[0].Set(cached.Left,p.Open==true&&p.LeftInside&&s.Left.Charging);
            labels[1].Set(cached.Right,p.Open==true&&p.RightInside&&s.Right.Charging);
            labels[2].Set(cached.Case);labels[3].Set(cached.Unit);
        }
        if(traceTicks>0)RenderTrace.Log($"data L={cached.Left.Level.HasValue} R={cached.Right.Level.HasValue} case={cached.Case.Level.HasValue} pose={DisplayPose}");
        Product();
        if(model.Settled&&Showing&&!Editing)PlaceLabels();
        int mode=options[3];
        var levels=s.VisibleLevels;
        int? level=levels.Unit.Level??(mode switch{1=>levels.Left.Level,2=>levels.Right.Level,3=>levels.Case.Level,_=>levels.Minimum});
        tray?.Update(level,options[Preferences.TrayFont],options[Preferences.TraySize]);
    }
}
