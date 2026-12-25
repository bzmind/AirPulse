using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace AirPulse;

internal sealed partial class Panel
{
    readonly int[] options=(int[])Preferences.Defaults.Clone();
    string Config=>Path.ChangeExtension(file,"json");
    static readonly string[] positions={"Top left","Top center","Top right","Center","Bottom left","Bottom center","Bottom right"};
    static readonly Brush Selected=new SolidColorBrush(Color.FromRgb(65,65,65));
    bool syncing;
    void DeviceList(bool open){
        EndPreview();
        Get<StackPanel>("SettingsBody").Visibility=open?Visibility.Collapsed:Visibility.Visible;
        Get<Grid>("Resets").Visibility=open?Visibility.Collapsed:Visibility.Visible;
        var list=Get<StackPanel>("DevicesPage");
        list.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        Text("Section").Text=open?"Supported Devices":"Settings";
        Btn("Supported").Content=open?"‹  Settings":"Supported Devices  ›";
        var type=Lettering.Read(options,0);
        Btn("Supported").Width=(open?100:150)*Math.Max(1,Math.Max(type.TextPercent,type.DigitPercent)/100d);
        if(Showing&&Editing)Place();
        if(open)FadeIn(list);
    }
    void InitSettings(){
        Btn("Supported").Click+=(_,_)=>DeviceList(Get<StackPanel>("DevicesPage").Visibility!=Visibility.Visible);
        var list=Get<StackPanel>("ListDevices");
        foreach(var spec in Devices.Supported){
            var row=new DockPanel{Height=23};
            bool physical=spec.HasDeviceSample;
            var status=new TextBlock{Text=physical?"Device sample":"Protocol",FontSize=11.5,
                Foreground=physical?Brushes.White:Brushes.DarkGray,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(status,Dock.Right);row.Children.Add(status);
            row.Children.Add(new TextBlock{Text=spec.Name,FontSize=13,VerticalAlignment=VerticalAlignment.Center});
            list.Children.Add(row);
        }
        if(!preview){
            try{
                if(File.Exists(Config))Preferences.Read(Config).CopyTo(options,0);
                else if(File.Exists(file))Preferences.Legacy(file,options);
            }catch(Exception){Text("Notice").Text="Could not restore your preferences.";}
            try{options[Preferences.Startup]=Preferences.Enabled()?1:0;}
            catch(Exception){Get<CheckBox>("StartupSwitch").IsEnabled=false;}
        }
        InitSizes();
        for(int i=0;i<5;i++){
            int tab=i;
            Btn("Tab"+i).Click+=(_,_)=>Tab(tab);
            Btn("Reset"+i).Click+=(_,_)=>{
                int[] next=(int[])options.Clone();
                foreach(int key in Preferences.Sections[tab])next[key]=Preferences.Defaults[key];
                ReplaceSettings(next);
            };
            if(i<4){
                Btn("Target"+i).Click+=(_,_)=>SelectBorder(tab,true);
                Btn("FontTarget"+i).Click+=(_,_)=>SelectFonts(tab,true);
            }
        }
        BindValue("Duration",Preferences.PopupSeconds,()=>{
            Text("DurationValue").Text=options[Preferences.PopupSeconds]+" s";
            if(Showing)PreviewPosition();
        });
        Btn("QuitApp").Click+=(_,_)=>Quit();
        void ToggleSetting(string name,int key){
            Get<CheckBox>(name).Click+=(_,_)=>{
                var next=(int[])options.Clone();next[key]^=1;ReplaceSettings(next);
            };
        }
        ToggleSetting("TraySwitch",Preferences.TrayVisible);
        ToggleSetting("HiddenSwitch",Preferences.HiddenStartup);
        ToggleSetting("ParticlesSwitch",Preferences.Particles);
        ToggleSetting("LightingSwitch",Preferences.Lighting);
        ToggleSetting("AlertsSwitch",Preferences.Alerts);
        ToggleSetting("AutoDismissSwitch",Preferences.AutoDismiss);
        BindValue("AlertDuration",Preferences.AlertSeconds,()=>{
            Text("AlertDurationValue").Text=options[Preferences.AlertSeconds]+" s";
            notification?.RestartTimeout();
        });
        BindValue("Threshold",Preferences.Threshold,()=>Text("ThresholdValue").Text=options[Preferences.Threshold]+"%");
        InitFonts();InitBorders();
        for(int i=0;i<7;i++){
            int pos=i;var button=Btn("Pos"+i);button.ToolTip=positions[i];
            button.Click+=(_,_)=>{options[Preferences.Anchor]=pos;MarkAnchor();Save();PreviewPosition();};
        }
        BindOffset("X",Preferences.X);BindOffset("Y",Preferences.Y);
        Get<CheckBox>("StartupSwitch").Click+=(_,_)=>{
            int[] next=(int[])options.Clone();next[Preferences.Startup]^=1;ReplaceSettings(next);
        };
        Get<CheckBox>("PopupSwitch").Click+=(_,_)=>{
            options[Preferences.Popup]^=1;Save();
            if(options[Preferences.Popup]==1)PreviewPosition();else popup?.Dismiss();
        };
        Get<CheckBox>("Motion").Click+=(_,_)=>{
            options[4]^=1;Apply();Product();Render();popup?.Dismiss();Save();
        };
        Btn("PreviewPopup").Click+=(_,_)=>PreviewPosition();
        Btn("Export").Click+=(_,_)=>{
            var dialog=new SaveFileDialog{FileName="AirPulse.json",Filter="AirPulse settings (*.json)|*.json",DefaultExt=".json"};
            if(dialog.ShowDialog(this)!=true)return;
            try{File.WriteAllText(dialog.FileName,Preferences.Encode(options));Text("Notice").Text="Settings exported.";}
            catch(Exception e){Error(e);}
        };
        Btn("Import").Click+=(_,_)=>{
            var dialog=new OpenFileDialog{Filter="AirPulse settings (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true)return;
            try{
                var next=Preferences.Read(dialog.FileName);
                if(next[Preferences.Startup]!=options[Preferences.Startup]&&
                    MessageBox.Show(this,"Importing these settings will turn Windows startup "+(next[Preferences.Startup]==1?"on":"off")+". Continue?",
                     Title,MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
                if(ReplaceSettings(next))Text("Notice").Text="Settings imported.";
            }catch(Exception e){Error(e);}
        };
        InitSteppers();InitEditorType();Sync();Tab(0);
    }
    void Error(Exception e)=>MessageBox.Show(this,e is InvalidDataException?"Choose a valid AirPulse settings file.":"Could not complete the change. Please try again.",Title,MessageBoxButton.OK,MessageBoxImage.Warning);
    void BindValue(string name,int index,Action change)=>BindValue(name,()=>index,change);
    void BindValue(string name,Func<int> index,Action change){
        var slider=Get<Slider>(name);
        slider.ValueChanged+=(_,e)=>{
            if(syncing)return;
            options[index()]=(int)Math.Round(e.NewValue);change();
        };
        double start=0,span=1;
        void Slide(MouseEventArgs e){
            double x=(slider.PointToScreen(e.GetPosition(slider)).X-start)/span;
            slider.Value=slider.Minimum+Math.Max(0,Math.Min(1,x))*(slider.Maximum-slider.Minimum);
        }
        slider.PreviewMouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;slider.Focus();
            start=slider.PointToScreen(new Point(9,0)).X;
            span=Math.Max(1,slider.PointToScreen(new Point(slider.ActualWidth-9,0)).X-start);
            slider.CaptureMouse();Slide(e);
        };
        slider.PreviewMouseMove+=(_,e)=>{if(slider.IsMouseCaptured)Slide(e);};
        slider.PreviewMouseLeftButtonUp+=(_,e)=>{if(slider.IsMouseCaptured){slider.ReleaseMouseCapture();Save();}};
        slider.KeyUp+=(_,_)=>Save();
    }
    void Tab(int index){
        EndPreview();
        if(index==4)SelectFonts(fontTarget,false);
        for(int i=0;i<5;i++){
            Btn("Reset"+i).Visibility=i==index?Visibility.Visible:Visibility.Collapsed;
            Btn("Tab"+i).Background=i==index?Selected:Brushes.Transparent;
            Get<StackPanel>("Page"+i).Visibility=i==index?Visibility.Visible:Visibility.Collapsed;
        }
        if(Showing&&Editing)Place();
        FadeIn(Get<StackPanel>("Page"+index));
    }
    void MarkAnchor(){
        int pos=options[Preferences.Anchor];
        for(int i=0;i<7;i++)Btn("Pos"+i).Background=i==pos?Selected:Brushes.Transparent;
        Text("PositionLabel").Text=positions[pos];
    }
    void BindOffset(string axis,int index){
        var field=Get<TextBox>(axis+"Value");
        void Step(int delta)=>field.Text=Math.Max(-32767,Math.Min(32767,options[index]+delta)).ToString();
        Btn(axis+"Down").Click+=(_,_)=>Step(-1);
        Btn(axis+"Up").Click+=(_,_)=>Step(1);
        field.TextChanged+=(_,_)=>{
            if(syncing||!int.TryParse(field.Text,out int n)||n< -32767||n>32767||n==options[index])return;
            options[index]=n;Save();PreviewPosition();
        };
        field.LostKeyboardFocus+=(_,_)=>Step(0);
        field.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Up||e.Key==Key.Down||e.Key==Key.Enter){
                Step(e.Key==Key.Up?1:e.Key==Key.Down?-1:0);e.Handled=true;
            }
        };
    }
    bool ReplaceSettings(int[] values){
        var before=(int[])options.Clone();
        try{
            if(!preview&&values[Preferences.Startup]!=before[Preferences.Startup])Preferences.Register(values[Preferences.Startup]==1);
            if(values[Preferences.Alerts]!=before[Preferences.Alerts])alerts.Reset();
            values.CopyTo(options,0);
            if(!preview)Persist();
            EndPreview();popup?.Dismiss();Sync();SyncTray();
            if(options[Preferences.Alerts]==0)notification?.Dismiss();
            else if(options[Preferences.AutoDismiss]!=before[Preferences.AutoDismiss]||
                    options[Preferences.AlertSeconds]!=before[Preferences.AlertSeconds])notification?.RestartTimeout();
            Render();return true;
        }catch(Exception e){
            before.CopyTo(options,0);
            try{if(!preview&&values[Preferences.Startup]!=before[Preferences.Startup])Preferences.Register(options[Preferences.Startup]==1);}catch(Exception){}
            Sync();Error(e);return false;
        }
    }
    void Persist(){
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=Config+".tmp";
        File.WriteAllText(temp,Preferences.Encode(options));
        if(File.Exists(Config))File.Replace(temp,Config,null);else File.Move(temp,Config);
    }
    void Save(){
        if(preview||syncing)return;
        try{Persist();}catch(Exception){Text("Notice").Text="Unable to save settings.";}
    }
    void Sync(){
        syncing=true;
        Get<Slider>("Alpha").Value=options[0];
        Get<Slider>("Blur").Value=options[1];
        Get<Slider>("Grain").Value=options[2];
        Get<CheckBox>("Motion").IsChecked=options[4]==1;
        Get<CheckBox>("StartupSwitch").IsChecked=options[Preferences.Startup]==1;
        Get<CheckBox>("PopupSwitch").IsChecked=options[Preferences.Popup]==1;
        Get<TextBox>("XValue").Text=options[Preferences.X].ToString();
        Get<TextBox>("YValue").Text=options[Preferences.Y].ToString();
        Get<CheckBox>("HiddenSwitch").IsChecked=options[Preferences.HiddenStartup]==1;
        Get<CheckBox>("TraySwitch").IsChecked=options[Preferences.TrayVisible]==1;
        Btn("TrayMode").IsEnabled=options[Preferences.TrayVisible]==1;
        Btn("TrayMode").Opacity=Btn("TrayMode").IsEnabled?1:.45;
        if(Text("Notice").Text!="Could not restore your preferences.")Text("Notice").Text=Btn("TrayMode").IsEnabled?"":"Open AirPulse.exe again to show the window.";
        Get<CheckBox>("AlertsSwitch").IsChecked=options[Preferences.Alerts]==1;
        Get<DockPanel>("ThresholdRow").IsEnabled=options[Preferences.Alerts]==1;
        Get<CheckBox>("AutoDismissSwitch").IsChecked=options[Preferences.AutoDismiss]==1;
        Get<DockPanel>("AutoDismissRow").IsEnabled=options[Preferences.Alerts]==1;
        Get<DockPanel>("AlertDurationRow").Visibility=options[Preferences.AutoDismiss]==1?Visibility.Visible:Visibility.Collapsed;
        Get<DockPanel>("AlertDurationRow").IsEnabled=options[Preferences.Alerts]==1;
        Get<Slider>("AlertDuration").Value=options[Preferences.AlertSeconds];
        Text("AlertDurationValue").Text=options[Preferences.AlertSeconds]+" s";
        Get<Slider>("Threshold").Value=options[Preferences.Threshold];
        Text("ThresholdValue").Text=options[Preferences.Threshold]+"%";
        Get<Slider>("Duration").Value=options[Preferences.PopupSeconds];
        Text("DurationValue").Text=options[Preferences.PopupSeconds]+" s";
        Get<CheckBox>("ParticlesSwitch").IsChecked=options[Preferences.Particles]==1;
        Get<CheckBox>("LightingSwitch").IsChecked=options[Preferences.Lighting]==1;
        SelectBorder(borderTarget,false);
        if(fontsLoaded)SelectFonts(fontTarget,false);
        ApplyMainFonts();
        MarkAnchor();SyncSizes();Apply();syncing=false;
    }
}
