using System;
using System.IO.Pipes;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;

namespace AirPulse;
internal static class InspectControls
{
    internal static bool BlackMark(this Surface surface,FrameworkElement mark)=>
        surface.Check(mark,null,null).Read().Black??throw new Exception("Cannot check logo");
    internal static bool? MeterVisible(this Surface surface,FrameworkElement meter)=>
        surface.Check(null,meter,null).Read().Battery;
}
internal sealed partial class Model
{
    internal double LidProgress=>shut.Value;
    internal double LeftProgress=>leftPod.Dock.Value;
    internal double RightProgress=>rightPod.Dock.Value;
}
internal sealed partial class Panel
{
    Point3D CheckDiscs(){
        var viewport=(Viewport3D)Get<Grid>("Studio").Children[1];
        int count=0;
        var sample=new Point3D();
        foreach(ModelVisual3D group in viewport.Children){
            var geometry=(MeshGeometry3D)((GeometryModel3D)group.Content).Geometry;
            var p=geometry.Positions;
            if(!group.Transform.Value.IsIdentity)throw new Exception("Particle geometry distorted by stream transform");
            for(int i=0;i<p.Count;i+=4){
                var vertical=p[i+1]-p[i];var horizontal=p[i+3]-p[i];
                if(vertical.X!=0||horizontal.Y!=0||vertical.Z!=0||horizontal.Z!=0||
                    Math.Abs(vertical.Length-horizontal.Length)>1e-8||vertical.Length<=0||p[i+2].Z!=p[i].Z)
                    throw new Exception("Non-square or inclined particle");
                sample=p[i];count++;
            }
        }
        if(count<100)throw new Exception("Particle geometry missing");
        return sample;
    }
    void Snapshot(string name){
        var host=new DrawingVisual();
        using(var dc=host.RenderOpen())dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,DesignWidth,DesignHeight));
        view.Measure(new Size(DesignWidth,DesignHeight));view.Arrange(new Rect(0,0,DesignWidth,DesignHeight));view.UpdateLayout();
        if(Editing){
            double bottom=Btn("Done").TranslatePoint(new Point(0,Btn("Done").ActualHeight),view).Y;
            if(bottom>view.ActualHeight-12||Math.Abs(view.ActualHeight-DesignHeight)>1)
                throw new Exception($"Clipped {name} {bottom} / {view.ActualHeight} wanted {DesignHeight}");
        }
        var bitmap=new RenderTargetBitmap(DesignWidth*3/2,(int)Math.Ceiling(DesignHeight*1.5),144,144,PixelFormats.Pbgra32);
        bitmap.Render(host);bitmap.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using var f=File.Create(".build/"+name+".png");png.Save(f);
    }
    static int CheckTextLayer(Visual root){
        if(TextOptions.GetTextFormattingMode(root)!=TextFormattingMode.Ideal||
           TextOptions.GetTextRenderingMode(root)!=TextRenderingMode.Grayscale||
           TextOptions.GetTextHintingMode(root)!=TextHintingMode.Fixed)throw new Exception("Inconsistent text settings");
        int count=0;
        void Walk(Visual node,bool raster){
            raster|=node is UIElement e&&(e.Effect!=null||e.CacheMode!=null);
            if(node is TextBlock block&&block.Visibility==Visibility.Visible&&block.Text.Length>0){
                if(raster)throw new Exception("Rasterized text: "+block.Text);
                if(TextOptions.GetTextRenderingMode(block)==TextRenderingMode.Aliased)throw new Exception("Aliased text: "+block.Text);
                count++;
            }
            if(node is Viewport3D)return;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                if(VisualTreeHelper.GetChild(node,i) is Visual v)Walk(v,raster);
        }
        Walk(root,false);
        if(count==0)throw new Exception("No text to check");
        return count;
    }
    internal void TypeSamples(){
        options[4]=options[Preferences.Particles]=options[Preferences.Lighting]=options[0]=0;
        track.Accept(new Sample(0x2027,new Cell(100,false),new Cell(80,false),new Cell(30,false)),1,-50,DateTime.UtcNow);
        void Draw(string name,double zoom,int dpi){
            view.Width=DesignWidth;view.Height=DesignHeight;
            model.Resolution(zoom*dpi/96);
            view.LayoutTransform=new ScaleTransform(zoom,zoom);
            view.UseLayoutRounding=false;
            var size=new Size(DesignWidth*zoom,DesignHeight*zoom);
            VisualTreeHelper.SetRootDpi(view,new DpiScale(dpi/96d,dpi/96d));
            view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
            var count=CheckTextLayer(view);
            int w=(int)Math.Ceiling(size.Width*dpi/96),h=(int)Math.Ceiling(size.Height*dpi/96);
            var bmp=new RenderTargetBitmap(w,h,dpi,dpi,PixelFormats.Pbgra32);
            bmp.Render(view);
            if(name=="left"||name=="right"){
                // Compare the suspected stem column with adjacent pixels,
                // away from the info badge, within the front of the shell.
                int column=(int)Math.Round(w/2d+(name=="left"?-69:69));
                int y=h-131;
                byte[] row=new byte[21*4];
                for(int line=y;line<y+43;line++){
                    bmp.CopyPixels(new Int32Rect(column-10,line,21,1),row,row.Length,0);
                    for(int i=4;i<row.Length-4;i+=4)
                        if(row[i]<145||row[i]<(row[i-4]+row[i+4])/2-12)
                            throw new Exception($"Case artifact in {name}, scanline {line}, value {row[i]}");
                }
            }
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(".build/text-"+name+".png");png.Save(file);
            Console.WriteLine($"OK {name} {w} x {h}, checked {count} text elements");
        }
        foreach(var (id,zoom,dpi,font) in new[]{("native",.7,120,130),("fractional",.763,120,100),
                ("small",.55,120,100),("normal",1.0,96,100),("large",1.25,144,135),("double",2.0,96,100)}){
            options[Preferences.TextSize]=options[Preferences.NumberSize]=font;
            Settings(false);Sync();Render();Draw(id,zoom,dpi);
            if(id=="native"){
                foreach(bool l in new[]{true,false}){
                    track.Accept(new Sample(0x2027,new Cell(90,l),new Cell(80,!l),default,
                        Pose:new CasePose(true,l,!l)),1,-50,DateTime.UtcNow);
                    Render();Draw(l?"left":"right",zoom,dpi);
                }
                track.Accept(new Sample(0x2027,new Cell(100,false),new Cell(80,false),new Cell(30,false)),1,-50,DateTime.UtcNow);
                Render();
            }
            Settings(true);Tab(0);Draw(id+"-editor",zoom,dpi);
        }
    }
    // Only the screenshot harness can supply synthetic UI readings.
    partial void PreviewSample(DateTime now,ref Sample sample){
        if(preview&&!aap.Active&&track.Live(now))sample=track.CurrentAt(now) with{Pose=sample.Pose};
    }
    static void NativeTests(Action<bool,string> check){
        var a=new AapReadings();
        var now=DateTime.UtcNow;
        Sample Read()=>a.Read(0x2027,default);
        bool Frame(string hex)=>a.Apply(new NativeMessage{Hex=hex}.Bytes()!,now);
        const string battery="04000400040003020164020104016301010801110201";
        check(!Frame(battery)&&!Read().HasBattery,"Offline has no live percentages");
        var status=new NativeMessage{Kind="status",Connected=true,Handle=42};
        a.Status(status);
        check(!Read().HasBattery,"AAP status alone never supplies levels");
        Frame("040004000400010401430201");
        check(Read().Left.Level==67&&Read().Right.Level==null&&Read().Case.Level==null,"Missing AAP slots stay empty");
        check(Frame(battery)&&Read().Left==new Cell(99,true)&&Read().Right.Level==100&&Read().Case.Level==17,"Native exact levels beat advertisements");
        check(!Frame(battery.Substring(0,30))&&Read().Case.Level==17,"Reject partial native report atomically");
        check(Frame("0400040006000002")&&Read().Pose.LeftInside&&Read().RightWorn,"Right primary, left docked");
        check(Frame("04000400080001")&&Read().Pose.RightInside&&Read().LeftWorn&&!Read().Left.Charging,"Primary role remap and removal");
        check(Frame("0400040006000300")&&Read().Pose==new CasePose(false,true,false)&&Read().Left.Cached,"Single left closed pose");
        check(Frame("0400040006000202")&&Read().Pose.Open==true,"Pair seated");
        check(Frame("0400040006000303")&&Read().Pose.Open==false,"Pair closed");
        check(Frame("040004000400010801FF0401")&&Read().Case==new Cell(17,false,true),"Unavailable case keeps marked exact level");
        a.Status(new NativeMessage{Connected=true,Handle=44});
        Frame("04000400040003040143020102014702010801000401");
        Frame("0400040006000002");
        Frame("04000400040003040143020102014701010801FF0401");
        check(Read().Pose==new CasePose(true,false,true)&&Read().Right.Charging&&Read().Case.Level==null,"Case FF during insertion does not close lid");
        Frame("040004000400030401420201020146010108013F0201");
        Frame("04000400080001000000");
        check(Read().Pose.Open==false&&Read().Right.Cached,"Secondary disconnect closes before wear frame");
        Frame("04000400080001000100");
        check(Read().Pose.Open==true&&Read().Right.Cached,"Link restoration without intervening wear");
        Frame("04000400080001000000");
        Frame("0400040006000003");
        check(Read().Pose==new CasePose(false,false,true)&&Read().Right==new Cell(70,false,true)&&Read().Case==new Cell(63,false,true),"Right close hides zap on first wear event");
        Frame("04000400040003040142020102010004010801000401");
        check(Read().Right==new Cell(70,false,true)&&Read().Case==new Cell(63,false,true)&&Read().Left==new Cell(66,false),"Disconnected zeros never erase levels");
        check(BatteryAlerts.Below(Read(),80)==Low.Left,"Cache excluded from warnings");
        Frame("04000400060000FF");
        check(Read().Pose==new CasePose(false,false,true),"Unknown wear does not eject a hidden bud");
        Frame("04000400080001000100");
        check(Read().Pose.Open==true&&Read().Right.Cached,"Secondary return opens before wear frame");
        Frame("0400040006000002");
        check(Read().Pose.Open==true&&Read().Right.Cached&&Read().Case.Cached,"Reopen before fresh battery");
        Frame("040004000400030401420201020147010108013F0201");
        check(Read().Right==new Cell(71,true)&&Read().Case==new Cell(63,false),"Reopen restores live charging");
        Frame("04000400040003040142020102010004010801000401");
        check(Read().Pose==new CasePose(false,false,true)&&Read().Right.Cached,"Correlated dropout after docking");
        Sample Sensor(string body){
            var packet=new NativeMessage{Hex="0719012720"+body+new string('0',36)}.Bytes()!;
            return Sample.Decode(packet)!.Value;
        }
        check(a.Lid(Sensor("51689532"),now)&&Read().Pose.Open==true,"Direct open beats old disconnected wear");
        check(a.Lid(Sensor("5168953A"),now)&&Read().Pose.Open==false,"Seated transmitter closes before AAP");
        check(!a.Lid(Sensor("3186A515"),now)&&Read().Pose.Open==false,"Outside echo cannot reopen lid");
        check(a.Lid(Sensor("04F89533"),now.AddMilliseconds(10))&&Read().Pose.Open==true,"New lid cycle bypasses debounce");
        a.Status(new NativeMessage{});
        check(a.Position(default,now).Open==true,"Seat survives ACL transition");
        a.Status(new NativeMessage{Connected=true,Handle=45});
        Frame("040004000400030201590101040100040108013B0201");
        Frame("04000400080002000000");
        Frame("0400040006000203");
        check(Read().Pose==new CasePose(true,false,true),"Reporting primary plus unlinked secondary stays open");
        Frame("0400040006000201");
        a.Status(new NativeMessage{});
        check(a.Lid(Sensor("20F68F15"),now.AddSeconds(1))&&a.Position(default,now.AddSeconds(1)).Open==false,"Primary drop plus surviving peer closes");
        check(a.Lid(Sensor("04F99531"),now.AddSeconds(2))&&a.Position(default,now.AddSeconds(2)).Open==true,"BLE opens during AAP reconnection");
        check(a.Lid(Sensor("02698F31"),now.AddSeconds(3))&&!a.FreshLid(now.AddSeconds(3)),"Worn report releases bridged seat");
        a.Reset();
        var echo=Sensor("51699537");
        a.Lid(echo,now);
        a.Lid(Sensor("3596B517"),now.AddMilliseconds(118));
        check(!a.Lid(echo,now.AddMilliseconds(126))&&a.Position(default,now.AddMilliseconds(126)).LeftInside,
            "Ignore captured eight ms replay of old single-bud packet");
        a.Reset();
        var both=Sensor("3596B550");
        var one=Sensor("71969550");
        var removed=Sensor("01698F17");
        check(a.Lid(both,now)&&a.Position(default,now)==new CasePose(true,true,true),"Real Pro 3 both seated");
        check(a.Lid(one,now)&&a.Position(both.Pose,now)==new CasePose(true,true,false),"First right removal with left in case");
        check(!removed.LeftWorn&&!removed.RightWorn&&a.Lid(removed,now)&&a.Position(one.Pose,now)==default,"Both on desk supersede 28 second pose on first frame");
        check(!a.Lid(both,now.AddMilliseconds(-1))&&a.Position(one.Pose,now)==default,"Reject older seated report");
        var emptyClosed=Sensor("0169851F");
        var emptyOpen=Sensor("01698510");
        var closedPose=new CasePose(false,false,false);
        check(a.Lid(emptyClosed,now)&&a.Position(default,now)==closedPose,"Empty case can close with both outside");
        a.Lid(removed,now);
        check(a.Position(default,now)==closedPose,"Standalone outside counter cannot reopen empty lid");
        check(a.Lid(emptyOpen,now)&&a.Position(default,now)==new CasePose(true,false,false),"Empty lid cycle wraps immediately");
        check(!a.Lid(emptyClosed,now)&&a.Position(default,now).Open==true,"Empty lid ignores replay from previous cycle");
        a.Reset();a.Status(status);
        a.Lid(emptyClosed,now);
        Frame("0400040006000101");
        Frame("0400040004000304013E020102015902010801000401");
        check(Read().Pose==closedPose&&!Read().Left.Cached&&!Read().Right.Cached,"Live AAP outside slots do not erase a verified close");
        a.Lid(emptyOpen,now);
        check(Read().Pose==new CasePose(true,false,false),"Reopen empty while AAP active");
        a.Reset();
        a.Lid(Sensor("01698F1F"),now);
        check(a.Position(default,now)==default,"No false close from stale counter without case data");
        a.Lid(both,now);
        a.Lid(Sensor("01F98F17"),now);
        check(a.Position(both.Pose,now)==new CasePose(true,true,false),"Solo right discharging only releases right");
        a.Lid(Sensor("2196FF17"),now);
        check(a.Position(both.Pose,now).LeftInside,"Unknown charge flags cannot imply removal");
        a.Reset();a.Status(status);
        Frame("04000400080001");
        Frame("0400040006000202");
        Frame("0400040004000304013E0101020159010108013B0201");
        Frame("0400040004000304013E0101020159020108013B0201");
        check(Read().Pose==new CasePose(true,true,false)&&!Read().Right.Charging,"AAP discharging immediately releases right despite prior 02");
        Frame("0400040004000304013E020102015902010801000401");
        check(Read().Pose==default,"AAP out of case without ear detection");
        Frame("0400040006000101");
        Frame("0400040004000304013E0201020159010108013B0201");
        check(Read().Pose==new CasePose(true,false,true),"Fresh charging reseats right before wear update");
        a.Lid(removed,now);
        check(Read().Pose==default&&!Read().Right.Charging,"BLE removal overrides stale AAP charging");
        Frame("0400040006000202");
        Frame("040004000400030401640201020164020108013B0201");
        check(Read().Pose==new CasePose(true,true,true),"Fully charged buds in reporting case remain seated");
        a.Reset();
        a.Status(new NativeMessage{Connected=true,Handle=43});
        check(!Read().HasBattery,"New ACL resets state");
        a.Status(new NativeMessage{Connected=true,Safe=true});
        check(!a.Active,"Safe mode fallback");
        string name="AirPulse-Test-"+Guid.NewGuid().ToString("N");
        using var server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);
        using var feed=new NativeFeed(name);
        using var done=new ManualResetEventSlim();
        using var ended=new ManualResetEventSlim();
        feed.Start(m=>{
            if(m.Kind=="status"){a.Status(m);if(!a.Active)ended.Set();}
            else if(m.Bytes() is byte[] data&&a.Apply(data,now)&&data[4]==4)done.Set();
        });
        if(!server.WaitForConnectionAsync().Wait(4000))throw new Exception("IPC connection");
        var commands=new StreamReader(server);
        var firstRequest=commands.ReadLineAsync();
        var w=new StreamWriter(server,new System.Text.UTF8Encoding(false),1024,true){AutoFlush=true};
        w.WriteLine("{\"type\":\"aap_frame\",\"hex\":\"0400040006000002\"}");
        w.Write("{\"type\":\"status\",\"aap_connected\":true,");
        w.WriteLine("\"safe_mode\":false,\"acl_handle\":42}");
        w.WriteLine("{\"type\":\"aap_frame\",\"hex\":\""+battery+"\"}");
        check(done.Wait(3000)&&Read().Left.Level==99&&Read().RightWorn,"Early AAP and fragmented service messages over named pipe");

        const string subscribe="{\"type\":\"send_aap\",\"hex\":\"040004000F00FFFFFFFF\"}";

        check(firstRequest.Wait(1500)&&firstRequest.Result==subscribe,"Request current readings when joining an active session");
        var retry=commands.ReadLineAsync();
        w.WriteLine("{\"type\":\"status\",\"aap_connected\":true,\"acl_handle\":42}");
        w.WriteLine("{\"type\":\"aap_frame\",\"hex\":\"0400040006000002\"}");
        w.WriteLine("{\"type\":\"status\",\"aap_connected\":false,\"safe_mode\":true}");
        w.WriteLine("{\"type\":\"aap_frame\",\"hex\":\"0400040006000002\"}");
        check(ended.Wait(1500)&&!retry.Wait(150),"No repeated request or safe-mode write");
        ended.Reset();
        w.WriteLine("{\"type\":\"status\",\"aap_connected\":false,\"acl_handle\":43}");
        w.WriteLine("{\"type\":\"aap_frame\",\"hex\":\"0400040006000002\"}");
        w.WriteLine("{\"type\":\"status\",\"aap_connected\":false,\"acl_handle\":43}");
        w.WriteLine("{\"type\":\"status\",\"aap_connected\":true,\"acl_handle\":43}");
        check(retry.Wait(1500)&&retry.Result==subscribe,"First wear survives pending status and requests missing battery");
        w.Dispose();server.Disconnect();
        check(ended.Wait(3000)&&!Read().HasBattery,"Pipe disconnect clears live readings");
        done.Reset();
        server.Dispose();
        System.Threading.Thread.Sleep(1200);
        using var restarted=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);
        check(restarted.WaitForConnectionAsync().Wait(4000),"Reconnect to late battery service without user input");
        var input=new StreamReader(restarted).ReadLineAsync();
        var replay=System.Text.Encoding.UTF8.GetBytes("{\"type\":\"status\",\"aap_connected\":true,\"acl_handle\":44}\n{\"type\":\"aap_frame\",\"hex\":\""+battery+"\"}\n");
        check(restarted.WriteAsync(replay,0,replay.Length).Wait(3000)&&input.Wait(3000)&&input.Result==subscribe,"Resubscribe when service is ready");
        check(done.Wait(3000)&&Read().Left.Level==99,"Live AAP readings return after service startup");
    }
    internal void RunTests(){
        if(File.Exists(Config)){
            var local=Preferences.Read(Config);
            if(!System.Linq.Enumerable.SequenceEqual(Preferences.Decode(Preferences.Encode(local)),local))throw new Exception("Local migration");
            Console.WriteLine("OK existing settings migration (read only)");
        }
        Snapshot("idle");
        CheckDiscs();
        var data=new byte[27];
        Array.Copy(new byte[]{7,25,1,39,32,11,0xa9,0x8f},data,8);
        Sample Decode()=>Sample.Decode(data)??throw new Exception("Rejected valid data");
        void Assert(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
        NativeTests(Assert);
        Assert(AudioLink.Matches("Headphones (4- AirPods Pro)","AirPods Pro")&&
            AudioLink.Matches("Headphones (AirPods Pro Stereo)","AirPods Pro")&&
            !AudioLink.Matches("Headphones (AirPods Pro 2)","AirPods Pro")&&
            !AudioLink.Matches("Speakers (Realtek Audio)","AirPods Pro"),"Windows playback name matching");
        var expected=new ushort[]{0x2002,0x200F,0x2013,0x2019,0x201B,0x2036,0x2030,0x200E,0x2014,0x2024,0x2027,0x200A,0x201F,0x202D};
        Assert(Devices.Supported.Count==expected.Length,"14 catalog entries");
        foreach(ushort id in expected){
            bool single=id==0x200A||id==0x201F||id==0x202D;
            byte[] raw=new byte[27];raw[0]=7;raw[1]=25;raw[2]=1;raw[3]=(byte)id;raw[4]=(byte)(id>>8);
            for(int flipBit=0;flipBit<2;flipBit++)for(int n=0;n<16;n++){
                raw[5]=(byte)(flipBit<<5);
                raw[6]=(byte)(flipBit==1?0xF0+n:0x0F+(n<<4));
                raw[7]=(byte)((flipBit==1?0x50:0x60)+(single?0:n));
                var sample=Sample.Decode(0x004C,raw);
                if(n>10){if(sample.HasValue)throw new Exception("Invalid nibbles");continue;}
                var reading=sample??throw new Exception($"Missing {id:X4}");
                if(reading.Model!=id||reading.Minimum!=10*n||reading.Right!=default)throw new Exception("Model or level");
                var charged=new Cell(n*10,true);
                if(single?reading.Unit!=charged||reading.Left!=default||reading.Case!=default:
                   reading.Left!=charged||reading.Case!=charged||reading.Unit!=default)throw new Exception("Battery layout");
                var tracker=new Tracker();var when=DateTime.UtcNow;
                if(!tracker.Accept(reading,1,-45,when)||tracker.Value(0,when)!=10*n||tracker.CurrentAt(when)!=reading)throw new Exception("Dropped decoded model");
            }
            Console.WriteLine($"OK {id:X4} {Devices.Lookup(id).Name} levels, unknown slots, flags and both primary sides");
        }
        var invalid=(byte[])data.Clone();invalid[4]=0x21;
        Assert(Sample.Decode(invalid)==null&&Sample.Decode(0xFFFF,data)==null,"Reject wrong manufacturer or high byte");
        var index=BluetoothProducts.Index(new[]{@"BTHENUM\\{GUID}_VID&0001004C_PID&2027\\7&abc&1&010203040506_C00000000"});
        Assert(BluetoothProducts.Find(index,"01:02:03:04:05:06")==0x2027,"Windows product independent of device name");
        var s=Decode();
        Assert(s.Left.Level==100&&s.Right.Level==90&&!s.Case.Level.HasValue,"Pro 3 reference frame");
        data[5]=32;data[7]=0xd3;
        var flip=Decode();
        Assert(flip.Left.Level==90&&flip.Right.Level==100&&flip.Case.Level==30&&flip.Case.Charging&&flip.Left.Charging&&!flip.Right.Charging,"Swapped side and charge flags");
        data[5]=0;data[6]=0x65;data[7]=0xa9;
        var left=Decode();
        Assert(left.Left==new Cell(60,true)&&left.Right==new Cell(50,false)&&left.Case==new Cell(90,false),"Left bud docked, right playing");
        data[5]=32;data[6]=0x56;data[7]=0x99;
        Assert(Decode()==(left with{FromSeat=true})&&!left.FromSeat,"Same levels, seated transmitter distinguished on primary change");
        data[6]=0xf0;
        Assert(Decode().Left.Level==0&&Decode().Right.Level==null,"Zero vs missing battery");
        data[6]=0xff;data[7]=0xff;
        Assert(Sample.Decode(data)==null&&Sample.Decode(new byte[8])==null,"Missing and truncated packets");
        data[6]=0x87;data[5]=0;data[7]=0x46;
        var now=DateTime.UtcNow;
        track.Accept(Decode(),1,-47,now);
        Assert(track.Value(0,now)==70&&track.Value(3,now)==60,"Tray values");
        Render();Snapshot("home");
        Assert(CheckTextLayer(view)>=5,"Sharp independent main text layer");
        CheckDiscs();
        Console.WriteLine("OK circular billboards in search and front views");
        Assert(labels[0].Shown&&labels[0].Attached.X<160&&labels[1].Attached.X>230&&Math.Abs(labels[2].Attached.X-215)<4,"Three projected anchors");
        options[Preferences.TextSize]=options[Preferences.NumberSize]=250;
        ApplyMainFonts();Render();Snapshot("home-xl");
        Assert(Math.Abs(labels[2].Attached.X-(DesignWidth-42)/2d)<3,"Large case badge centered");
        Assert(System.Windows.Controls.Panel.GetZIndex(Get<Canvas>("Labels"))>0,"Flat top label plane");
        options[Preferences.TextSize]=options[Preferences.NumberSize]=100;
        ApplyMainFonts();Render();Snapshot("home");
        var looseL=labels[0].Attached.Y;var looseR=labels[1].Attached.Y;
        void PoseFrame(string name,byte status,byte flags,byte lid,bool open,bool l,bool r){
            data[5]=status;data[6]=0xaa;data[7]=flags;data[8]=lid;
            var frame=Decode();
            Assert(frame.Pose==new CasePose(open,l,r),name+" decoded");
            track.Accept(frame,1,-45,now);Render();Snapshot(name);
            if(!open&&l&&r){
                Assert(!model.Settled&&!labels[0].Shown&&!labels[2].Shown&&studio.State==LightState.Searching,"Closed case enters standby");
                return;
            }
            Assert(model.LidProgress==(open?0:1),name+" single hinge follows lid");
            Assert(labels[0].Shown&&labels[1].Shown,name+" docked visibility");
            Assert(labels[0].IsCached==(!open&&l)&&labels[1].IsCached==(!open&&r)&&labels[2].IsCached==!open,name+" cached badge placement");
            Assert(labels[0].IsCharging==(open&&l&&frame.Left.Charging)&&labels[1].IsCharging==(open&&r&&frame.Right.Charging),name+" charging only on actual flag");
            Assert((labels[0].Attached.Y-looseL>30)==l&&(labels[1].Attached.Y-looseR>30)==r,name+" independent placement");
        }
        PoseFrame("left",0x25,0x93,0x33,true,true,false);
        PoseFrame("right",0x05,0x93,0x33,true,false,true);
        PoseFrame("docked",0x55,0xb3,0x11,true,true,true);
        PoseFrame("full",0x35,0x83,0x11,true,true,true);
        PoseFrame("closed-right",0x05,0x93,0x3B,false,false,true);
        PoseFrame("closed-left",0x25,0x93,0x3B,false,true,false);
        PoseFrame("closed-empty",0x01,0x85,0x1F,false,false,false);
        PoseFrame("open-empty",0x01,0x85,0x10,true,false,false);
        PoseFrame("closed",0x35,0xb3,0x19,false,true,true);
        data[5]=0;data[6]=0x87;data[7]=0x46;data[8]=0;
        track.Accept(Decode(),1,-47,now);Render();
        Assert(Tray.ChargeColor(100).G>200 && Tray.ChargeColor(50).R>210 && Tray.ChargeColor(50).G>195 && Tray.ChargeColor(20).G<110,"Tray charge palette");
        Assert(Array.IndexOf(typeof(Model).Assembly.GetManifestResourceNames(),"Pods.png")==-1,"No product photograph");
        track.Accept(s,2,-69,now.AddSeconds(1));
        Assert(track.Address==1,"Hold closer pair");
        track.Accept(s,1,-50,now);
        Assert(track.Case.Level==60&&track.Value(3,now)==null,"Suppress stale case in tray");
        Assert(track.Value(0,now.AddSeconds(33))==null,"Suppress stale earbud levels");
        Assert(track.Recent(now.AddMinutes(31)).Minimum==null,"Expire old numbers");
        var weak=new Tracker();
        Assert(weak.Accept(left,42,-109,now)&&weak.Value(0,now)==50,"First weak signal is retained");
        Assert(weak.Accept(left,43,-108,now.AddSeconds(1.3)),"Rotating address can update within 1.3 s");
        Assert(!weak.Accept(s,43,-39,now)&&weak.Left.Level==60,"Reject an older frame arriving late");
        var poseTracker=new Tracker();
        foreach(bool leftIn in new[]{true,false}){
            var seated=new Sample(0x2027,new Cell(80,leftIn),new Cell(60,!leftIn),new Cell(60,false),Pose:new CasePose(false,leftIn,!leftIn));
            poseTracker.Accept(seated,1,-41,now);
            poseTracker.Accept(new Sample(0x2027,leftIn?default:seated.Left,leftIn?seated.Right:default,default),1,-41,now);
            Assert(poseTracker.Pose==seated.Pose,"Missing docked bud retains closed lid "+leftIn);
            poseTracker.Accept(seated with{Pose=new CasePose(true,leftIn,!leftIn)},1,-41,now);
            Assert(poseTracker.Pose.Open==true,"Lid reopens "+leftIn);
        }
        Sample Frame(byte state,byte buds,byte flags,byte lid){
            var bytes=new byte[27];
            Array.Copy(new byte[]{7,25,1,39,32,state,buds,flags,lid},bytes,9);
            return Sample.Decode(bytes)??throw new Exception("Missing state packet");
        }
        var outside=Frame(0x0B,0x98,0x8F,0x12);
        var emptyTracker=new Tracker();
        emptyTracker.Accept(Frame(1,0x69,0x85,0x1F),1,-45,now);
        emptyTracker.Accept(Frame(1,0x69,0x8F,0x10),1,-45,now.AddSeconds(1));
        Assert(emptyTracker.Pose==new CasePose(false,false,false),"Keep closed empty pose across standalone repeats");
        emptyTracker.Accept(Frame(1,0x69,0x85,0x10),1,-45,now.AddSeconds(2));
        Assert(emptyTracker.Pose==new CasePose(true,false,false),"Tracker reopens empty lid on direct edge");
        foreach(bool leftIn in new[]{true,false}){
            var pair=new Tracker();pair.Select(0x2027,true);
            var open=leftIn?Frame(0x25,0x89,0x93,0x33):Frame(5,0x98,0x93,0x33);
            var partialOpen=leftIn?Frame(3,0xF8,0x8F,0x13):Frame(0x23,0xF9,0x8F,0x13);
            var partialClosed=leftIn?Frame(3,0xF8,0x8F,0x1B):Frame(0x23,0xF9,0x8F,0x1B);
            var shut=new CasePose(false,leftIn,!leftIn);
            pair.Accept(partialOpen,1,-45,now);
            Assert(pair.Pose==default,"Missing level alone does not seat a bud "+leftIn);
            pair.Accept(partialClosed,1,-45,now.AddMilliseconds(10));
            Assert(pair.Pose==shut,"Closed hint with opposite bud worn "+leftIn);
            pair.Accept(outside,1,-45,now.AddMilliseconds(15));
            Assert(pair.Pose==default,"Explicit removal overrides inference "+leftIn);
            pair.Accept(open,1,-48,now.AddMilliseconds(20));
            Assert(pair.Pose==open.Pose,"Open report wins "+leftIn);
            var change=now.AddMilliseconds(40);
            Assert(pair.Accept(partialOpen,2,-51,change)&&pair.Pose==open.Pose,
                "Handoff cannot close a freshly observed open case "+leftIn);
            Assert(pair.Recent(change).Left.Level==90&&pair.Recent(change).Right.Level==80&&
                pair.CurrentAt(change).Case.Level==null&&pair.LastCase==now.AddMilliseconds(20),
                "Handoff preserves actual readings and timestamps "+leftIn);
            var stateOnly=Frame((byte)(leftIn?0x25:5),0xff,0xff,0x34);
            pair.Accept(stateOnly,2,-50,now.AddSeconds(1));
            Assert(pair.Last==change&&pair.Pose==open.Pose,"Position without battery "+leftIn);
            pair.Accept(outside,2,-50,now.AddSeconds(2));
            Assert(pair.Pose==default,"Removing "+leftIn);
            Assert(!pair.Accept(open,2,-50,now.AddSeconds(1)),"Ignore late lid packet "+leftIn);
            Assert(!pair.Accept(Frame(0x25,0x39,0x93,0x33),3,-54,now.AddSeconds(2.1)),
                "Reject mismatched pair during switch "+leftIn);
        }
        Assert(!Frame(0x0B,0x98,0xFF,0x19).HasSeat,"Unknown flags are not charging");
        // Pro 3 two-advertiser sequence, times relative to the first case report.
        var dual=new Tracker();dual.Select(0x2027,true);
        dual.Accept(Frame(0x23,0x44,0x8F,0x11),1,-32,now.AddSeconds(-35));
        Assert(dual.Accept(Frame(4,0xF4,0x9A,0x51),2,-48,now)&&dual.Pose==new CasePose(true,false,true),
            "Right bud advertises independently inside open case");
        var lOnly=Frame(0x22,0xF4,0x8F,0x11);
        var interleave=now.AddMilliseconds(1013);
        Assert(dual.Accept(lOnly,1,-36,interleave)&&dual.Pose==new CasePose(true,false,true)&&
            dual.CurrentAt(interleave).Case.Level==100&&dual.LastCase==now&&dual.LastRight==now,
            "Independent left sender cannot erase concurrent right + case");
        Assert(dual.Accept(Frame(0,0xF4,0x8F,0x11),2,-44,now.AddMilliseconds(2064))&&dual.Pose==default,
            "Actual right removal beats RSSI hold");
        dual.Accept(Frame(2,0xF4,0x8F,0x11),2,-40,now.AddMilliseconds(2919));
        dual.Accept(lOnly,1,-40,now.AddMilliseconds(3120));
        Assert(dual.Accept(Frame(2,0xF4,0x8F,0x11),2,-40,now.AddMilliseconds(3287))&&dual.Pose==default&&
            dual.CurrentAt(now.AddSeconds(4)).Left.Level==40&&dual.CurrentAt(now.AddSeconds(4)).Right.Level==40,
            "Alternating individual reports merge without false insertion");
        dual.Accept(Frame(0x0B,0x44,0x8F,0x11),2,-30,now.AddSeconds(10));
        Assert(dual.Pose==default,"Combined report after handoff");
        dual.Accept(Frame(4,0xF4,0x9A,0x52),2,-45,now.AddSeconds(12));
        dual.Accept(lOnly,1,-35,now.AddSeconds(13));
        dual.Accept(lOnly,1,-35,now.AddSeconds(15));
        Assert(dual.Pose==new CasePose(false,false,true)&&dual.CurrentAt(now.AddSeconds(15)).Case.Level==null,
            "Sustained solo reports after confirmed seat infer closure");
        dual.Accept(Frame(4,0xF4,0x9A,0x53),2,-73,now.AddSeconds(15.1));
        Assert(dual.Pose==new CasePose(true,false,true),"Reopen at low signal on paired transmitter");
        dual.Accept(Frame(4,0xF4,0x9A,0x5B),2,-73,now.AddSeconds(15.2));
        Assert(dual.Pose==new CasePose(false,false,true),"Explicit close beats incomplete report");
        var lidTest=new Tracker();
        var rightOpen=Frame(4,0xF4,0x9A,0x57);
        var rightClosed=Frame(4,0xF4,0x9A,0x5F);
        lidTest.Accept(rightOpen,3,-50,now);
        lidTest.Accept(rightClosed,3,-50,now.AddMilliseconds(10));
        for(int i=1;i<=12;i++){
            lidTest.Accept(i%2==1?rightOpen:rightClosed,3,-50,now.AddMilliseconds(200*i));
            Assert(lidTest.Pose==rightClosed.Pose,"Do not replay lid motion "+i);
        }
        lidTest.Accept(Frame(0x23,0x44,0x8F,0x17),3,-50,now.AddSeconds(2.6));
        Assert(lidTest.Pose==default,"Live undocked levels release the right bud without requiring wear");
        lidTest.Accept(Frame(4,0xF4,0x9A,0x50),3,-50,now.AddSeconds(3));
        Assert(lidTest.Pose==rightOpen.Pose,"Counter wrap reopens immediately");
        lidTest.Accept(rightClosed,3,-50,now.AddSeconds(3.1));
        Assert(lidTest.Pose==rightOpen.Pose,"Earlier close cannot undo new cycle");
        Assert(BatteryAlerts.Below(rightClosed,50)==Low.None,"Do not warn for hidden seated bud");
        var repeated=new Tracker();repeated.Select(0x2027,true);
        repeated.Accept(rightOpen,3,-50,now);
        repeated.Accept(rightClosed,3,-50,now.AddMilliseconds(10));
        for(int i=1;i<=8;i++){
            repeated.Accept(i%2==1?rightOpen:lOnly,i%2==1?3UL:4UL,-50,now.AddMilliseconds(i*710));
            Assert(repeated.Pose==rightClosed.Pose,"Separate left and stale right cannot bounce "+i);
        }
        var gate=new BatteryAlerts();
        Sample Cells(int? l,int? r,int? c)=>new(0x2027,new Cell(l,false),new Cell(r,false),new Cell(c,false));
        Assert(gate.Observe(Cells(20,30,null),20)==Low.None,"Threshold is strict");
        Assert(gate.Observe(Cells(10,30,null),20)==Low.Left,"First left warning");
        Assert(gate.Observe(Cells(null,30,null),20)==Low.None&&gate.Observe(Cells(0,30,null),20)==Low.None,"Dropouts never rearm a warning");
        Assert(gate.Observe(Cells(10,10,0),20)==(Low.Left|Low.Right|Low.Case),"Grouped low warnings");
        Assert(gate.Observe(Cells(10,10,0),20)==Low.None,"Duplicate warning suppressed");
        Assert(gate.Observe(Cells(20,20,20),20)==Low.None&&gate.Observe(Cells(null,10,null),20)==Low.Right,"Recharge rearms right");
        Assert(gate.Observe(Cells(null,null,10),20)==Low.Case,"Case only");
        Assert(gate.Observe(new Sample(0x200A,default,default,default,new Cell(10,false)),20)==Low.Headphones,"Headphone warning");
        var partial=new Sample(0x2027,new Cell(70,false),default,default);
        weak.Accept(partial,43,-110,now.AddSeconds(2));
        Assert(weak.Recent(now.AddSeconds(2)).Right.Level==50,"Cache each component independently");
        Render();Snapshot("partial");
        Assert(labels[2].Info.IsHitTestVisible&&labels[2].Info.ToolTip is ToolTip,"Live case help");
        Assert(view.FindName("Debug")==null&&view.FindName("Stamp")==null&&view.FindName("Hint")==null,"No technical labels");
        Assert(Text("Product").Text==Devices.Lookup(0x2027).Name,"Model fallback title");
        options[Preferences.Popup]=0;
        inventory=new[]{new PairedDevice("test-a","Desk audio",0x2027)};
        Render();
        Assert(model.Title=="Desk audio"&&!connected,"Paired name without activating audio");
        Assert(Text("Product").Text=="Disconnected"&&model.DisplayTitle=="Disconnected","Show disconnected while retaining identity");
        inventory=new[]{inventory[0],new PairedDevice("test-2","Other pair",0x2027)};
        Assert(DeviceName(0x2027)==null,"Do not guess between two paired names");
        DeviceChanged(new PairedDevice("test-a","M’s Studio",0x2027));Snapshot("custom");
        Assert(Text("Product").Text=="M’s Studio","Friendly name priority");
        DeviceChanged(new PairedDevice("test-a","گوشی من",0x2027));
        Assert(Text("Product").Text=="گوشی من","Live rename");
        DeviceChanged(null);
        Assert(model.Title=="گوشی من"&&DeviceName(0x200A)==null,"Disconnect retains correct name for this model only");
        DeviceChanged(new PairedDevice("test-a","",0x2027));
        Assert(model.Title=="گوشی من","Empty initial connection name cannot flash model label");
        DeviceChanged(new PairedDevice("test-b","",0x200A));
        Assert(track.Recent(now).Left==default&&!track.Accept(s,1,-15,DateTime.UtcNow),"Isolate models and old cache");
        Assert(track.Accept(new Sample(0x200A,default,default,default,new Cell(80,false)),2,-30,DateTime.UtcNow),"Single unit update");
        Render();Snapshot("max");
        Assert(model.Single&&labels[3].Shown&&!labels[0].Shown&&!labels[2].Shown&&track.Value(3,DateTime.UtcNow)==80,"Headphone fallback and unit tray");
        DeviceChanged(null);options[Preferences.Popup]=1;
        Settings(true);Snapshot("settings");
        Assert(CheckTextLayer(view)>=8,"Sharp settings labels");
        Assert(view.FindName("TerminalSwitch")==null&&Get<Slider>("Blur").Visibility==Visibility.Visible,"Manual background only");
        Assert(Get<Border>("Outline").BorderThickness.Left==1&&Text("DefaultHex").Text=="#36FFFFFF","Main outline default");
        for(int i=0;i<4;i++){
            Btn("Target"+i).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Get<Slider>("StrokeSize").Value=i==0?0:7+i;
            SetBorderColor(unchecked((int)0xFF123456)+i);
            Assert(options[Preferences.BorderWidth+i]==(i==0?0:7+i)&&options[Preferences.BorderColor+i]==unchecked((int)0xFF123456)+i,"Border target "+i);
        }
        Assert(Get<Border>("Outline").BorderThickness.Left==0,"Border hidden");
        var strokeJson=Preferences.Encode(options);
        Assert(Preferences.Encode(Preferences.Decode(strokeJson))==strokeJson,"ARGB and width round trip");
        Btn("DefaultBorder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(options[Preferences.BorderColor+3]==Preferences.DefaultColor&&options[Preferences.BorderWidth+3]==10&&options[Preferences.BorderColor]!=Preferences.DefaultColor,"Color reset only changes the selected color");
        Btn("Reset0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SelectBorder(0,false);
        DeviceList(true);Snapshot("devices");
        Assert(Get<StackPanel>("ListDevices").Children.Count==expected.Length,"Settings reflects catalog");
        DeviceList(false);
        var alpha=Get<Slider>("Alpha");
        var blur=Get<Slider>("Blur");
        double initialAlpha=alpha.Value,initialBlur=blur.Value;
        foreach(int b in new[]{0,15,45,100}){
            blur.Value=b;
            int previous=255;
            for(int n=0;n<=100;n++){
                alpha.Value=n;
                int tint=((SolidColorBrush)Get<Border>("Tint").Background).Color.A;
                if(options[0]!=n||Text("AlphaLabel").Text!=n+"%"||tint>previous||n==100&&tint!=0)
                    throw new Exception($"Transparency at {n}, blur {b}, tint {tint}");
                previous=tint;
            }
        }
        blur.Value=initialBlur;
        Snapshot("full-alpha");
        var saved=".build/test-transparency.json";
        File.WriteAllText(saved,Preferences.Encode(options));
        alpha.Value=0;
        Preferences.Read(saved).CopyTo(options,0);Sync();
        Assert(alpha.Value==100&&options[0]==100,"Transparency 0-100, all blur ranges, disk round trip");
        alpha.Value=initialAlpha;
        Tab(1);Snapshot("positions");
        options[Preferences.AutoDismiss]=1;Sync();Snapshot("timed");
        options[Preferences.AutoDismiss]=0;Sync();Tab(2);Snapshot("general");
        var neighbor=Btn("Tab1");
        neighbor.Background=new SolidColorBrush(Color.FromArgb(40,193,193,193));
        Snapshot("tab-gap");
        for(int i=1;i<=4;i++){
            var pill=Btn("Tab"+i);var prior=Btn("Tab"+(i-1));
            double gap=pill.TranslatePoint(new Point(),view).X-prior.TranslatePoint(new Point(prior.ActualWidth,0),view).X;
            Assert(gap>=3.99&&gap<=6.01,"Tab gap "+gap);
        }
        Tab(3);Snapshot("scale");
        Assert((Tray.NotifyFlags&0x84)==0,"No NIF_TIP or NIF_SHOWTIP");
        using(var strip=new System.Drawing.Bitmap(6*42,4*40)){
            using var brush=System.Drawing.Graphics.FromImage(strip);
            brush.Clear(System.Drawing.Color.FromArgb(32,32,32));
            int row=0;
            foreach(int pixels in new[]{16,20,24,32}){
                int column=0;
                foreach(int? percent in new int?[]{0,10,50,80,90,100}){
                    using var bmp=TrayDigits.Draw(percent,pixels);
                    int partialAlpha=0,solid=0;
                    for(int y=0;y<pixels;y++)for(int x=0;x<pixels;x++){
                        int alphaValue=bmp.GetPixel(x,y).A;
                        if(alphaValue is >10 and <245)partialAlpha++;
                        if(alphaValue>245)solid++;
                    }
                    if(partialAlpha<6||solid<2)throw new Exception("Tray coverage "+pixels+" "+percent);
                    brush.DrawImageUnscaled(bmp,column++*42+(42-pixels)/2,row*40+(40-pixels)/2);
                }
                Assert(true,"Antialiased native tray digits at "+pixels+" px");
                row++;
            }
            strip.Save(".build/tray.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        var bar=new System.Drawing.Rectangle(1333,1020,40,60);
        var cardBounds=new System.Drawing.Rectangle(1205,863,296,148);
        var blank=new System.Drawing.Rectangle(1341,986,24,20);
        Assert(TrayTooltip.Matches(bar,cardBounds,blank,1.25,""),"Empty Win11 tray tooltip geometry at 125%");
        Assert(!TrayTooltip.Matches(bar,cardBounds,blank,1.25,"Battery"),"Leave named shell popups alone");
        blank.Offset(-40,0);
        Assert(!TrayTooltip.Matches(bar,cardBounds,blank,1.25,""),"Leave neighboring icon alone");
        var savedSettings=(int[])options.Clone();
        Tab(4);
        Get<ComboBox>("TrayFamily").SelectedIndex=Typefaces.Index("Consolas");
        Get<Slider>("TraySize").Value=72;
        var trayOptions=Preferences.Decode(Preferences.Encode(options));
        Assert(trayOptions[Preferences.TraySize]==72&&trayOptions[Preferences.TrayFont]==Typefaces.Index("Consolas"),"Custom tray typography persists");
        using(var digits=TrayDigits.Draw(100,20,trayOptions[Preferences.TrayFont],72))
            Assert(digits.Width==20,"Tray typography fits shell canvas");
        Get<ComboBox>("TrayFamily").SelectedIndex=0;
        Get<Slider>("TraySize").Value=100;
        foreach(var name in new[]{"Alpha","Blur","Grain","Round","StrokeSize","Scale0","Scale1","Scale2","Scale3","Threshold","Duration","AlertDuration","TextSize","NumberSize"}){
            var stepper=Get<Slider>(name);
            var priorValue=stepper.Value;
            Btn(name+"Up").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(Math.Abs(stepper.Value-priorValue-1)<.00001,"Increase "+name);
            Btn(name+"Down").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(Math.Abs(stepper.Value-priorValue)<.00001,"Decrease "+name);
        }
        Get<Slider>("TextSize").Value=250;Get<Slider>("NumberSize").Value=250;
        Assert(Text("Section").FontSize==60&&Text("DurationValue").FontSize==35,"Settings follow main sizes");
        for(int p=0;p<5;p++){Tab(p);Snapshot("xl-"+p);}
        Get<Slider>("TextSize").Value=40;Get<Slider>("NumberSize").Value=40;
        Snapshot("fonts-xs");
        savedSettings.CopyTo(options,0);Sync();
        var family=Typefaces.Index("Consolas");
        Assert(family>0,"Installed typefaces");
        for(int i=0;i<4;i++){
            SelectFonts(i,false);
            Get<ComboBox>("NumberFamily").SelectedIndex=family;
            Get<Slider>("NumberSize").Value=112+i;
            Get<Slider>("TextSize").Value=96+i;
            if(i==0)Snapshot("fonts");
        }
        var roundTrip=Preferences.Decode(Preferences.Encode(options));
        for(int i=0;i<4;i++)Assert(Lettering.Read(roundTrip,i)==new Lettering(0,family,96+i,112+i),"Independent fonts "+i);
        var mixed=new TextBlock();
        Lettering.Read(options,0).Mixed(mixed,"AirPods 3",20);
        Assert(mixed.Inlines.Count==2&&mixed.Inlines.LastInline.FontFamily.Source.StartsWith("Consolas"),"Device name digit styling");
        Lettering.Read(savedSettings,0).Mixed(mixed,"AirPods 3",20);
        Assert(mixed.Text=="AirPods 3"&&mixed.Inlines.Count==1,"Reset mixed name");
        savedSettings.CopyTo(options,0);Sync();
        Assert(TrayMenu.HighlightRadius(0,1).TopLeft==0&&TrayMenu.HighlightRadius(100,1).TopLeft>TrayMenu.HighlightRadius(50,1).TopLeft,"Proportional menu highlights");
        for(int page=0;page<5;page++){
            Tab(page);
            for(int k=0;k<options.Length;k++)options[k]=Preferences.Defaults[k]==0?1:0;
            for(int k=10;k<=13;k++)options[k]=750;
            options[Preferences.PopupSeconds]=12;options[Preferences.AlertSeconds]=9;
            for(int k=Preferences.TextSize;k<Preferences.TextFont;k++)options[k]=95;
            options[Preferences.Threshold]=15;
            var old=(int[])options.Clone();
            Btn("Reset"+page).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int k=0;k<options.Length;k++)
                if(options[k]!=(Array.IndexOf(Preferences.Sections[page],k)>=0?Preferences.Defaults[k]:old[k]))throw new Exception("Reset changed wrong tab");
            Assert(Btn("Reset"+page).Visibility==Visibility.Visible,"Scoped defaults "+page);
        }
        savedSettings.CopyTo(options,0);Sync();
        data[6]=255;data[7]=7;
        byte[] tlv=new byte[31]{1,2,3,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};
        Array.Copy(data,0,tlv,4,27);
        Assert(Sample.Decode(tlv) is Sample only&&only.Minimum==null&&only.Case.Level==70,"Case-only 0x07 TLV with prefix");
        var original=Preferences.Encode(options);
        var legacy=original.Substring(0,original.IndexOf(",\n  \"windowScaleTenths"))+"\n}";
        legacy=legacy.Replace("\"version\": 8","\"version\": 1");
        Assert(Preferences.Encode(Preferences.Decode(legacy))==original,"Read older settings with all scales at 100%");
        var v2=original.Substring(0,original.IndexOf(",\n  \"trayVisible\""))+"\n}";
        v2=v2.Replace("\"version\": 8","\"version\": 2");
        Assert(Preferences.Encode(Preferences.Decode(v2))==original,"Migrate version 2 to 7");
        var v3=original.Substring(0,original.IndexOf(",\n  \"windowBorderWidth\""))+",\n  \"terminalAcrylic\": true\n}";
        v3=v3.Replace("\"version\": 8","\"version\": 3");
        Assert(Preferences.Encode(Preferences.Decode(v3))==original,"Migrate version 3 while dropping obsolete switch");
        var v4=original.Substring(0,original.IndexOf(",\n  \"particles\""))+"\n}";
        v4=v4.Replace("\"version\": 8","\"version\": 4");
        Assert(Preferences.Encode(Preferences.Decode(v4))==original,"Migrate version 4 without changing prior options");
        var v5=original.Substring(0,original.IndexOf(",\n  \"lowBatteryAlerts\""))+"\n}";
        v5=v5.Replace("\"version\": 8","\"version\": 5");
        Assert(Preferences.Encode(Preferences.Decode(v5))==original,"Migrate version 5");
        var v7=original.Substring(0,original.IndexOf(",\n  \"trayFont\""))+"\n}";
        Assert(Preferences.Encode(Preferences.Decode(v7.Replace("\"version\": 8","\"version\": 7")))==original,"Read v7 with default tray digits");
        var v6=original.Substring(0,original.IndexOf(",\n  \"autoDismissAlerts\""))+"\n}";
        v6=v6.Replace("\"version\": 8","\"version\": 6");
        Assert(Preferences.Encode(Preferences.Decode(v6))==original,"Migrate version 6 with manual alerts");
        Get<TextBox>("ScaleText0").Text="76.3";
        Get<TextBox>("ScaleText1").Text="۱۲۳٫۴";
        Get<Slider>("Scale2").Value=200;
        Get<Slider>("Scale3").Value=1;
        Assert(options[10]==763&&options[11]==1234&&options[12]==2000&&options[13]==10,"Independent scale values including Persian input");
        var json=Preferences.Encode(options);
        Assert(Preferences.Encode(Preferences.Decode(json))==json,"All preferences round trip");
        foreach(var bad in new[]{json.Replace("\"alertSeconds\": 8","\"alertSeconds\": 61"),json.Replace("\"alertSeconds\": 8","\"alertSeconds\": 0"),json.Replace("\"alertBelow\": 20","\"alertBelow\": 0"),json.Replace("\"alertBelow\": 20","\"alertBelow\": 101"),json.Replace("\"mainTextSize\": 100","\"mainTextSize\": 251"),json.Replace("\"hoverNumberSize\": 100","\"hoverNumberSize\": 39"),json.Replace("#36FFFFFF","#36FFFFFG"),json.Replace("\"menuBorderWidth\": 1","\"menuBorderWidth\": 11"),json.Replace("\"popupSeconds\": 6","\"popupSeconds\": 0"),json.Replace("\"menuRoundness\": 42","\"menuRoundness\": 101"),json.Replace("\"transparency\": 46","\"transparency\": 101"),json.Replace("\"blur\": 45","\"blur\": 101"),json.Replace("\"position\"","\"trayMode\""),json+"x",json.Replace("true","1"),json.Replace("version","extra"),json.Replace("false","\"false\"")}){
            bool rejected=false;try{Preferences.Decode(bad);}catch(InvalidDataException){rejected=true;}
            Assert(rejected,"Reject invalid settings");
        }
        var a=new System.Drawing.Rectangle(-1000,25,1000,900);
        var positionsSeen=new System.Collections.Generic.HashSet<(int,int)>();
        for(int p=0;p<7;p++){
            var orig=Flyout.Anchor(a,361,184,p,0,0);
            positionsSeen.Add(orig);
            Assert(Flyout.Anchor(a,361,184,p,1,-1)==(orig.Item1+1,orig.Item2-1),"Pixel offset for anchor "+p);
        }
        Assert(positionsSeen.Count==7,"Distinct positions");
        var timeline=new Tracker();
        DateTime hours=now.AddHours(-4);
        timeline.Accept(s,42,-55,hours);
        long t=Stopwatch.Frequency;
        Assert(timeline.Last==hours,"Unsuccessful scan does not touch reading timestamp");
        Assert(timeline.Accept(s,42,-55,now)&&timeline.Last==now,"Unchanged valid values refresh timestamp");
        Assert(!timeline.Accept(new Sample(0x2027,default,default,default),42,-40,now.AddSeconds(1))&&timeline.Last==now,"Reject empty battery frame");
        var monitor=new ScanHealth();
        monitor.Reset(t,0);
        Assert(!monitor.Check(5*t,0,true)&&monitor.Check(6*t,0,true),"Stalled watcher restarts after silence");
        Assert(!monitor.Check(15*t,0,true)&&monitor.Check(16*t,0,true)&&!monitor.Check(17*t,1,true),"Recovery backs off and raw traffic resets it");
        Assert(view.FindName("Refresh")==null&&view.FindName("Status")==null,"No home footer");
        Console.WriteLine("OK rendered all views");
    }
    internal async Task IdentityTest(){
        var ids=BluetoothProducts.Read();
        Console.WriteLine("Paired product IDs: "+string.Join(",",ids.Values));
        connection.Changed+=d=>Console.WriteLine("Windows connection, PID="+d?.Product.ToString("X4")+", name="+d?.Name);
        connection.Inventory+=devices=>{
            foreach(var d in devices)Console.WriteLine($"Paired name from Windows PID={d.Product:X4} {d.Name}");
        };
        options[Preferences.Popup]=0;connection.Start();
        using var r=new Radio();
        r.Reading+=(s,_,db,at)=>Console.WriteLine($"Windows BLE {s.Model:X4} L={s.Left.Label} R={s.Right.Label} C={s.Case.Label} unit={s.Unit.Label}");
        r.Start();await Task.Delay(6200);
        Console.WriteLine($"Watcher {connection.Status}, scanner {r.Status}, title={Text("Product").Text}");
        connection.Dispose();
        if(connection.Status!="Watching")throw new Exception("Watcher unavailable");
    }
    internal async Task Profile(){
        var time=Stopwatch.StartNew();
        void Log(string value)=>Console.WriteLine($"{time.Elapsed.TotalMilliseconds:F2}ms {value}");
        ShowActivated=false;
        options[Preferences.Popup]=0;
        int starts=0,frames=0;
        radio.ScanStarted+=(id,ms,ok)=>{
            if(ok)System.Threading.Interlocked.Increment(ref starts);
            Log($"scan {id} ready={ok} in {ms:F2}ms");
        };
        radio.Error+=e=>Log("Radio error "+e);
        radio.Reading+=(report,id,rssi,utc)=>{
            System.Threading.Interlocked.Increment(ref frames);
            var arrival=Stopwatch.StartNew();
            double winAge=(DateTime.UtcNow-utc).TotalMilliseconds;
            Dispatcher.BeginInvoke(new Action(()=>{
                Log($"report OS age {winAge:F2}ms, callback to panel {arrival.Elapsed.TotalMilliseconds:F2}ms, accepted={track.Last==utc}");
            }));
        };
        connection.Changed+=on=>Log("Windows connection event "+on);
        Listen();Present();
        await Task.Delay(750);
        Log($"DeviceWatcher={connection.Status}, Windows connected={connected}");
        for(int i=0;i<5;i++){
            var elapsed=Stopwatch.StartNew();
            Scan();
            Log($"scan {i} UI thread {elapsed.Elapsed.TotalMilliseconds:F2}ms");
            await Task.Delay(i<3?90:1300);
        }
        await Task.Delay(17500);
        Log($"status last {track.Last}");
        Scan();
        await Task.Delay(17500);
        Log($"scans ready={starts}, all packets={radio.Count}, Pro 3 callbacks={frames}");
        exiting=true;timer.Stop();connection.Dispose();radio.Dispose();surface?.Dispose();Close();
        if(starts<7)throw new Exception("Missed scan");
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    // Screen readback can itself make DWM repaint. Exercise the real reveal
    // sequence separately, including a hide between submission and presentation.
    internal async Task NoCapture(){
        options[Preferences.Particles]=options[Preferences.Lighting]=0;
        options[Preferences.MainScale]=800;
        options[0]=100;options[1]=41;options[2]=0;
        Topmost=true;
        Get<Slider>("Blur").Value=41;
        Apply();SetAnchor();first.Warm(Place);
        first.Revealed+=()=>{verifyFrames=0;nextMeterCheck=0;};
        for(int i=0;i<20;i++){
            if(i==10)ResumeDisplay();
            if(i%3==0){
                Toggle(false);
                Conceal();
            }
            if(!first.Invisible||first.Cloaked||!FrameRegion.Masked||!first.Parked)
                throw new Exception("Hidden composition host lost");
            Toggle(false);
            var timeout=Stopwatch.StartNew();
            while(first.Waiting&&timeout.ElapsedMilliseconds<1500)await Task.Delay(10);
            await Task.Delay(120);
            if(first.Waiting||first.Invisible||!Showing||first.LastFlush!=0||
               first.Presentations!=i+1||surface?.Glass!=true||repairStage!=0)
                throw new Exception($"Incomplete reveal {i} presents={first.Presentations} recovery={repairStage}");
            Conceal();
            await Task.Delay(60);
        }
        Console.WriteLine("OK 20 reveals without screen sampling, interrupted opens and simulated resume");
    }
    internal async Task GlassRace(){
        options[Preferences.Particles]=options[Preferences.Lighting]=0;
        options[Preferences.MainScale]=800;
        options[Preferences.MainRound]=100;
        options[0]=100;options[1]=41;options[2]=0;
        Get<Slider>("Blur").Value=41;
        Apply();SetAnchor();first.Warm(Place);
        var r=WindowLayout.Rect(this);
        var bars=new StackPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<90;i++)bars.Children.Add(new Border{Width=9,Background=i%2==0?Brushes.LightGray:Brushes.DimGray});
        var behind=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Content=bars,Topmost=true,Width=650,Height=620,Background=Brushes.LightGray,ShowActivated=false};
        behind.Show();WindowLayout.Move(behind,r.Right-810,r.Bottom-775);
        Topmost=true;
        await Task.Delay(300);
        var mark=Get<Border>("BrandMark");
        var logo=mark.PointToScreen(new Point(mark.ActualWidth/2,mark.ActualHeight/2));
        int lx=(int)logo.X-r.Left,ly=(int)logo.Y-r.Top;
        Console.WriteLine($"panel={r} logo={lx},{ly}");
        int failures=0;
        var icon=new System.Drawing.Rectangle(r.Right-120,r.Bottom+12,40,60);
        // A static pattern alone cannot distinguish a valid blur from the
        // previous opening's desktop. Change luminance while the panel is hidden.
        bool quiet=false;
        first.Revealed+=()=>{if(quiet){verifyFrames=0;nextMeterCheck=0;}};
        for(int i=0;i<40;i++){
            quiet=i%5==4;
            int baseGray=i%2==0?106:22;
            foreach(Border bar in bars.Children){
                int value=baseGray+(bars.Children.IndexOf(bar)%2==0?104:0);
                bar.Background=new SolidColorBrush(Color.FromRgb((byte)value,(byte)value,(byte)value));
            }
            await Task.Delay(70);
            var hit=WindowFromPoint(new System.Drawing.Point(r.Left+lx,r.Top+ly));
            if(!first.Invisible||hit!=new System.Windows.Interop.WindowInteropHelper(behind).Handle)
                throw new Exception($"Parked window failed hit test hidden={first.Invisible} hit={hit}");
            if(i%2==1){
                TrayHover(icon);
                await Task.Delay(100);
                TrayHover(null);
            }
            var tick=Stopwatch.StartNew();
            var values=Task.Run(()=>{
                using var shot=new System.Drawing.Bitmap(r.Width,r.Height);
                using var dc=System.Drawing.Graphics.FromImage(shot);
                var data=new System.Collections.Generic.List<string>();
                int errors=0,start=-1;
                if(quiet)System.Threading.Thread.Sleep(250);
                while(tick.ElapsedMilliseconds<500){
                    dc.CopyFromScreen(r.Location,System.Drawing.Point.Empty,shot.Size);
                    int peak=0,shadow=255;
                    for(int x=lx-7;x<lx+7;x++){
                        var v=shot.GetPixel(x,ly).R;
                        peak=Math.Max(peak,v);shadow=Math.Min(shadow,v);
                    }
                    bool shown=peak>228&&shadow<40;
                    int contrast=0,mean=0;
                    foreach(var pos in new[]{(r.Width/2,ly),(40,r.Height*3/4),(r.Width-40,r.Height*3/4)}){
                        int low=255,high=0;
                        for(int x=pos.Item1-16;x<pos.Item1+16;x+=2){
                            int v=shot.GetPixel(x,pos.Item2).R;
                            high=Math.Max(v,high);low=Math.Min(v,low);mean+=v;
                        }
                        contrast=Math.Max(contrast,high-low);
                    }
                    mean/=48;
                    if(shown&&start<0)start=(int)tick.ElapsedMilliseconds;
                    if(shown&&(contrast>28||Math.Abs(mean-(baseGray+52))>18)||!shown&&start>=0)errors++;
                    data.Add($"{tick.ElapsedMilliseconds}:{(shown?1:0)}/{mean}/{contrast}");
                }
                return (start,errors,data);
            });
            Toggle(false);
            var frames=await values;
            Console.WriteLine($"open {i} first={frames.start} errors={frames.errors} "+string.Join(" ",frames.data));
            if(frames.start<0||frames.errors!=0)failures++;
            Conceal();await Task.Delay(40+i%4*13);
        }
        behind.Close();
        Console.WriteLine($"failed opens={failures}, presented={first.Presentations}");
        if(first.Presentations!=40)throw new Exception("Missing presentation");
        if(failures>0)throw new Exception("Incomplete first frames");
    }
    internal async Task GlassFrames(){
        options[Preferences.Particles]=options[Preferences.Lighting]=0;
        options[0]=58;options[1]=50;options[2]=24;
        Get<Slider>("Blur").Value=50;
        Apply();SetAnchor();first.Warm(Place);
        var r=WindowLayout.Rect(this);
        var bars=new StackPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<30;i++)bars.Children.Add(new Border{Width=10,Background=i%2==0?Brushes.LightGray:Brushes.Gray});
        var behind=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Content=bars,Topmost=true,Width=220,Height=170,Background=Brushes.LightGray,ShowActivated=false};
        behind.Show();WindowLayout.Move(behind,r.Left+r.Width/2-120,r.Top-36);
        Topmost=true;
        await Task.Delay(250);
        Console.WriteLine($"panel={r} target={WindowLayout.Rect(behind)}");
        for(int i=0;i<20;i++){
            if(i==15)ResumeDisplay();
            var tick=Stopwatch.StartNew();
            var values=Task.Run(()=>{
                using var strip=new System.Drawing.Bitmap(44,1);
                using var dc=System.Drawing.Graphics.FromImage(strip);
                var data=new System.Collections.Generic.List<string>();
                while(tick.ElapsedMilliseconds<350){
                    dc.CopyFromScreen(r.Left+r.Width/2-22,r.Top+28,0,0,strip.Size);
                    int min=255,max=0,sum=0;
                    for(int j=0;j<44;j++){int v=strip.GetPixel(j,0).R;min=Math.Min(min,v);max=Math.Max(max,v);sum+=v;}
                    data.Add($"{tick.ElapsedMilliseconds}:{sum/44}/{max-min}");
                }
                return data;
            });
            Toggle(false);
            var frames=await values;
            Console.WriteLine($"open {i} "+string.Join(" ",frames));
            // Gray bars behind the panel have high contrast. Once covered,
            // neither an opaque frame nor the unblurred bars should reappear.
            int stable=int.Parse(frames[frames.Count-1].Split(':','/')[1]);
            if(stable<30||stable>140)throw new Exception("Test background unavailable");
            bool seen=false;
            foreach(var frame in frames){
                var fields=frame.Split(':','/');
                int mean=int.Parse(fields[1]),contrast=int.Parse(fields[2]);
                if(mean<145)seen=true;
                if(seen&&(Math.Abs(mean-stable)>5||contrast>8))throw new Exception("Backdrop flash: "+frame);
            }
            if(!Showing||first.Waiting)throw new Exception("Reveal did not complete");
            Conceal();await Task.Delay(150);
        }
        behind.Close();
    }
    internal async Task LiveSpeed(){
        Present();await Task.Delay(500);
        connected=true;
        track.Accept(new Sample(0x2027,new Cell(90,false),new Cell(80,false),new Cell(60,true)),1,-53,DateTime.UtcNow);
        Render();await Task.Delay(900);
        ResumeDisplay();await Task.Delay(700);
        for(int i=0;i<4;i++){
            if(i==1){
                options[Preferences.MainScale]=700;
                options[Preferences.Lighting]=options[Preferences.Particles]=0;Place();Product();
            }
            if(i==2)Settings(true);
            if(i==3)Settings(false);
            await Task.Delay(400);
            var sw=Stopwatch.StartNew();
            int initial=syncCount;
            for(int k=0;k<4;k++){
                if(i!=2)OnNative(new NativeMessage{Kind="ble_proximity",Hex="0719012720"+(k%2==0?"3596B550":"71969550")+new string('0',36)});
                await Task.Delay(510);
                if(!presenting||meshUnavailable||Editing!=(i==2))throw new Exception("Live UI stopped");
                if(i!=2&&model.RightProgress!=(k%2==0?1:0))throw new Exception("Docking failed");
                if(k<2)direct?.Snapshot($".build/live-{i}-{k}.png");
            }
            Console.WriteLine($"pass {i}: {(syncCount-initial)*1000.0/sw.ElapsedMilliseconds:F1} fps");
        }
        StopDirect();
    }
    internal async System.Threading.Tasks.Task ExerciseWindow(){
        ShowActivated=false;
        async Task Ready(){
            var tick=Stopwatch.StartNew();
            while((this.first.Waiting||this.first.Entering)&&tick.ElapsedMilliseconds<2500)await Task.Delay(6);
            if(this.first.Waiting||this.first.Cloaked||!Showing||this.first.LastFlush!=0||view.Opacity!=1)throw new Exception($"Main frame not ready waiting={this.first.Waiting} cloaked={this.first.Cloaked} showing={Showing} flush={this.first.LastFlush} opacity={view.Opacity} count={renderCount}");
        }
        SetAnchor();this.first.Warm(Place);
        if(Showing||!this.first.Invisible||studio.Running)throw new Exception("Startup revealed a window");
        hover=new HoverCard(model,options);hover.Prewarm();
        var hoverWindow=PresentationSource.FromVisual(hover.Visual());
        ContextFlyout.Prewarm();
        var menuWindow=PresentationSource.FromVisual(ContextFlyout.Visual());
        if(menuWindow==null||ContextFlyout.IsActive||ContextFlyout.Displayed)throw new Exception("Menu activated during warmup");
        Present();
        await Ready();
        Console.WriteLine("Tray raster size "+TrayDigits.Size()+" px");
        Console.WriteLine($"Render tier {RenderCapability.Tier>>16}");
        Conceal();await Task.Delay(45);Present();await Ready();
        if(this.first.Parked||!Showing)throw new Exception("Interrupted main exit");
        if(!studio.Running||studio.State!=LightState.Searching)throw new Exception("Initial state");
        if(surface==null)throw new Exception("Glass failed "+GlassError);
        Topmost=true;Activate();
        var oldTarget=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(view);
        var header=Get<Grid>("Header");
        if(surface.Missing(header))throw new Exception("False positive on visible content");
        ShowWindow(oldTarget.Handle,0);
        if(!surface.Missing(header))throw new Exception("Uncovered glass host missed");
        CheckSurface();await Ready();
        if(surface==null||surface.Missing(header)||!oldTarget.IsDisposed||!header.IsVisible)
            throw new Exception("Automatic content recovery failed");
        CheckSurface();
        var restored=PresentationSource.FromVisual(view);
        Conceal();await Task.Delay(180);refreshSurface=true;Present();await Ready();
        if(restored==PresentationSource.FromVisual(view)||surface==null||surface.Missing(header)||!header.IsVisible)
            throw new Exception("Resume recovery failed");
        Topmost=false;
        Console.WriteLine("OK recovered missing child over glass and renewed parked target on resume");
        var oldSurface=surface;
        var oldControls=PresentationSource.FromVisual(view);
        ResumeDisplay();await Ready();
        StopDirect();needsLive=false;
        if(surface==null||surface==oldSurface||oldControls==PresentationSource.FromVisual(view)||surface.Missing(header))throw new Exception("Visible resume failed "+GlassError);
        Conceal();ResumeDisplay();
        if(Showing||!this.first.Invisible)throw new Exception("Sleep during dismiss reopened the window");
        Toggle(false);ResumeDisplay();await Ready();
        StopDirect();needsLive=false;
        if(surface==null||surface.Missing(header))throw new Exception("Resume during tray activation failed");
        Console.WriteLine("OK renewed controls on resume while visible, closing and reopening");
        Topmost=true;Activate();
        await Task.Delay(150);
        var mark=Get<Border>("BrandMark");
        if(surface.BlackMark(mark))throw new Exception("Healthy mark reported black");
        var black=new Border{Background=Brushes.Black};
        view.Children.Add(black);
        await Task.Delay(180);
        if(!surface.BlackMark(mark)||surface.Missing(header))throw new Exception("Opaque black child was not detected");
        var broken=surface;
        verifyFrames=2;CheckSurface();await inspection;
        view.Children.Remove(black);
        await Ready();await Task.Delay(140);
        if(surface==null||surface==broken||surface.BlackMark(mark))throw new Exception("Black frame not restored");
        var priorSurface=surface;
        oldControls=PresentationSource.FromVisual(view);
        Conceal();await Task.Delay(240);
        ResumeDisplay();ResumeDisplay();
        if(Showing||oldControls!=PresentationSource.FromVisual(view))throw new Exception("Hidden resume recreated graphics prematurely");
        Toggle(false);await Ready();await Task.Delay(130);
        if(surface==null||surface==priorSurface||oldControls==PresentationSource.FromVisual(view)||surface.BlackMark(mark))throw new Exception("Idle reveal failed");
        Console.WriteLine("OK black frame with intact hit testing and long-idle reopen");
        // Hold the fault across recovery, including repeated verification
        // callbacks, as occurred after overnight sleep.
        StopDirect();needsLive=false;
        var opened=this.first.Presentations;
        view.Children.Add(black);
        await Task.Delay(160);
        verifyFrames=2;CheckSurface();
        await Task.Delay(160);
        CheckSurface();await Task.Delay(160);
        var stable=PresentationSource.FromVisual(view);
        for(int k=0;k<80;k++){
            verifyFrames=2;CheckSurface();
            if(this.first.Cloaked||this.first.Waiting||stable!=PresentationSource.FromVisual(view)||
               this.first.Presentations!=opened)throw new Exception("Recovery loop");
        }
        view.Children.Remove(black);
        Console.WriteLine("OK persistent black frame: stable software target, no repeated reveals");
        await Task.Delay(250);
        if(surface==null||surface.Glass||surface.Missing(header)||surface.BlackMark(mark))
            throw new Exception("No visible software controls after compositor failure");
        Conceal();await Task.Delay(230);
        Toggle(false);await Ready();await Task.Delay(140);
        if(surface==null||!surface.Glass||surface.Missing(header)||surface.BlackMark(mark))
            throw new Exception("Tray could not recover normal glass after software fallback");
        surface.Dispose();surface=null;Content=view;
        Toggle(false);await Ready();await Task.Delay(140);
        if(surface==null||!surface.Glass||surface.Missing(header)||surface.BlackMark(mark))
            throw new Exception("Tray did not recover a visible host without the controls HWND");
        Console.WriteLine("OK independent software output, missing child recovery and glass restoration");
        Topmost=false;
        void Click(string name)=>Btn(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("Gear");view.UpdateLayout();
        Click("Tab4");
        Get<Slider>("TextSize").Value=250;
        Get<Slider>("NumberSize").Value=250;
        await Task.Delay(180);
        if(Text("Section").FontSize!=60)throw new Exception("Large settings font");
        void Fits(){
            view.UpdateLayout();
            var bottom=Btn("Done").TranslatePoint(new Point(0,Btn("Done").ActualHeight),view).Y;
            if(bottom>view.ActualHeight-12||
                Math.Abs(view.ActualHeight-EditorHeight())>1)throw new Exception($"Editor fit {bottom} / {view.ActualHeight}, expected {EditorHeight()}");
        }
        Fits();Click("Reset4");
        for(int i=0;i<5;i++){Click("Tab"+i);Fits();}
        Click("Supported");Fits();Click("Supported");Fits();
        Click("Tab0");await Task.Delay(130);
        Console.WriteLine("OK content height for all tabs, large font and reset");
        if(!Get<StackPanel>("Settings").IsVisible || view.ActualHeight<600)throw new Exception("Missing child window");
        if(studio.Running)throw new Exception("Background animation in Settings");
        for(int i=0;i<4;i++){
            Click("Target"+i);
            Get<Slider>("Round").Value=0;
            var target=i switch{1=>popup!.Visual(),2=>previewMenu!.Visual(),3=>hover!.Visual(),_=>view};
            if(((RectangleGeometry)target.Clip).RadiusX!=0)throw new Exception("Sharp corners");
            Get<Slider>("StrokeSize").Value=10;
            SetBorderColor(unchecked((int)0xFF25A9ED));
            var stroke=i==0?Get<Border>("Outline"):(Border)target.Children[target.Children.Count-1];
            if(stroke.BorderThickness.Left!=10||((SolidColorBrush)stroke.BorderBrush).Color.B!=237)throw new Exception("Border preview "+i);
            Get<Slider>("Round").Value=100;
            if(((RectangleGeometry)target.Clip).RadiusX<20)throw new Exception("Round corners "+i);
        }
        Click("Reset0");
        Console.WriteLine("OK 4 independent native window shapes");
        var slider=Get<Slider>("Blur");
        for(int i=0;i<=100;i++){
            slider.Value=i;
            if(Text("BlurLabel").Text!=i+"%")throw new Exception("Bad label at "+i);
        }
        slider.Value=48.25;
        if(slider.Value!=48.25)throw new Exception("Blur snaps");
        Click("Done");
        if(!scene.IsLoaded||scene.ActualWidth<100||scene.IsHitTestVisible)throw new Exception("3D view unavailable or interactive");
        if(!Animates||!studio.Running)throw new Exception("Window animations disabled");
        var first=model.Angle;
        var startParticle=CheckDiscs();
        int frames=0;
        void Count(object sender,EventArgs e)=>frames++;
        CompositionTarget.Rendering+=Count;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        await System.Threading.Tasks.Task.Delay(1080);
        CompositionTarget.Rendering-=Count;
        Console.WriteLine($"Orbit rendering callbacks/s: {1000.0*frames/clock.ElapsedMilliseconds:F1}");
        if(Math.Abs(model.Angle-first)<1)throw new Exception("Orbit stopped");
        if((CheckDiscs()-startParticle).Length<1)throw new Exception("Particles stalled");
        track.Accept(new Sample(0x2027,new Cell(90,false),new Cell(80,false),new Cell(60,true)),1,-53,DateTime.UtcNow);
        Render();
        if(studio.State!=LightState.Nearby)throw new Exception("Nearby should not consume connection pulse");
        connected=true;Render();
        if(studio.State!=LightState.Connected||labels[0].Shown)throw new Exception("Badge before camera");
        ResumeDisplay();await Ready();
        int submitted=renderCount;
        Console.WriteLine($"live renderer={presenting}");
        await Task.Delay(515);if(!presenting)CheckDiscs();
        await Task.Delay(1435);if(!presenting)CheckDiscs();
        if(renderCount-submitted<4||!labels[1].Shown||!labels[0].Shown)throw new Exception("Resume stalled after initial presentation");
        Console.WriteLine("OK frame progression and both battery badges after wake during camera motion");
        Console.WriteLine("OK round particles while orbiting, expanding and settling");
        if(!model.Settled||Math.Abs(model.Angle)>.01||!labels[0].Shown||labels[2].Opacity<.99)throw new Exception("Front view did not settle");
        Topmost=true;Activate();
        await Task.Delay(180);
        bool MetersReady()=>surface!=null&&surface.MeterVisible(labels[0].Meter)==true&&surface.MeterVisible(labels[1].Meter)==true;
        for(int retry=0;retry<6&&!MetersReady();retry++)await Task.Delay(90);
        if(surface==null||!MetersReady()){
            direct?.Snapshot(".build/missing-meters.png");
            throw new Exception($"No battery pixels on screen L={surface?.MeterVisible(labels[0].Meter)} R={surface?.MeterVisible(labels[1].Meter)} bounds={WindowLayout.Rect(this)} Lpos={labels[0].Meter.PointToScreen(new Point())} Rpos={labels[1].Meter.PointToScreen(new Point())} sync={syncCount} active={IsActive}");
        }
        StopDirect();needsLive=false;
        labels[0].Meter.Opacity=0;
        await Task.Delay(200);
        if(surface.MeterVisible(labels[0].Meter)!=false)throw new Exception("Missing battery pixels undetected");
        QueueInspection(true);await inspection;
        QueueInspection(true);await inspection;
        labels[0].Meter.Opacity=1;
        if(!presenting)throw new Exception("Stale target detection failed");
        int before=renderCount;
        await Task.Delay(1250);
        Console.WriteLine($"Target sync: {syncCount} submissions, {renderCount-before} rendering events in 1.25s");
        if(syncCount<15||renderCount-before<20||surface.MeterVisible(labels[0].Meter)!=true)throw new Exception("Hardware presentation failed");
        StopDirect();needsLive=false;Topmost=false;
        Console.WriteLine("OK controls meter verification and synchronized target");
        double yL=labels[0].Attached.Y,yR=labels[1].Attached.Y;
        void Physical(string body)=>OnNative(new NativeMessage{Kind="ble_proximity",Hex="0719012720"+body+new string('0',36)});
        Physical("3596B550");await Task.Delay(440);
        if(model.LeftProgress!=1||model.RightProgress!=1)throw new Exception("Two seated buds");
        Physical("71969550");await Task.Delay(430);
        if(model.LeftProgress!=1||model.RightProgress!=0)throw new Exception("Right bud was not removed");
        var lift=Stopwatch.StartNew();
        Physical("01698F17");
        while(model.LeftProgress==1&&lift.ElapsedMilliseconds<250)await Task.Delay(2);
        Console.WriteLine($"First lift after undocked packet: {lift.ElapsedMilliseconds} ms");
        if(model.LeftProgress==1||model.LeftProgress==0)throw new Exception("Removal did not animate");
        await Task.Delay(400);
        if(model.LeftProgress!=0||model.RightProgress!=0||labels[0].IsCharging||labels[1].IsCharging)
            throw new Exception("Desk pose stale after direct removal");
        Console.WriteLine("OK captured Pro 3 sequence: right then left, neither worn");
        var hinge=Stopwatch.StartNew();
        Physical("0169851F");
        while(model.LidProgress==0&&hinge.ElapsedMilliseconds<250)await Task.Delay(2);
        Console.WriteLine($"First empty lid movement after test packet: {hinge.ElapsedMilliseconds} ms");
        if(model.LidProgress<=0||model.LidProgress>=1)throw new Exception("Empty close skipped animation");
        Physical("01698F10");
        await Task.Delay(300);
        if(model.LidProgress!=1||model.LeftProgress!=0||model.RightProgress!=0||!model.Settled||
           !labels[0].Shown||!labels[1].Shown||studio.State!=LightState.Connected)
            throw new Exception("Empty close moved buds or entered standby");
        Physical("01698510");await Task.Delay(100);
        if(model.LidProgress<=0||model.LidProgress>=1)throw new Exception("Empty reopen skipped animation");
        await Task.Delay(240);
        if(model.LidProgress!=0||model.LeftProgress!=0||model.RightProgress!=0)throw new Exception("Empty reopen failed");
        Console.WriteLine("OK empty hinge animated both ways with two undocked buds");
        aap.Reset();
        OnNative(new NativeMessage{Kind="status",Connected=true,Handle=17});
        OnNative(new NativeMessage{Kind="aap_frame",Hex="04000400080001"});
        void Dock(bool l,bool r,bool open){
            string slot=open?"02":"03";
            OnNative(new NativeMessage{Kind="aap_frame",Hex="040004000600"+(l?slot:"00")+(r?slot:"00")});
            var packet=new Sample(0x2027,new Cell(90,l),new Cell(80,r),new Cell(60,false),Pose:new CasePose(open,l,r));
            track.Accept(packet,1,-53,DateTime.UtcNow);Render();
        }
        Dock(true,false,true);await Task.Delay(140);
        double middle=labels[0].Attached.Y;
        await Task.Delay(480);
        if(middle<=yL+2||labels[0].Attached.Y<middle+2||Math.Abs(labels[1].Attached.Y-yR)>1)
            throw new Exception("Independent joint transition");
        Dock(true,false,false);await Task.Delay(130);
        if(model.LidProgress<=0||model.LidProgress>=1||!labels[0].IsCached||!labels[2].IsCached||labels[0].IsCharging)
            throw new Exception("Single-bud close skipped animation or stale labels");
        await Task.Delay(260);
        if(model.LidProgress!=1||model.LeftProgress!=1||model.RightProgress!=0||!model.Settled)
            throw new Exception("Single-bud close failed");
        var lidWatch=Stopwatch.StartNew();
        OnNative(new NativeMessage{Kind="ble_proximity",Hex="071901272025689533"+new string('0',36)});
        while(model.LidProgress==1&&lidWatch.ElapsedMilliseconds<250)await Task.Delay(2);
        Console.WriteLine($"First opening movement after sensor: {lidWatch.ElapsedMilliseconds} ms");
        if(model.LidProgress==1||model.LidProgress==0)throw new Exception("Lid missed early sensor");
        Dock(true,false,true);await Task.Delay(365);
        Dock(false,false,true);await Task.Delay(145);
        if(model.LeftProgress<=0||model.LeftProgress>=1||model.RightProgress!=0)
            throw new Exception("Removal skipped animation");
        Dock(true,true,true);await Task.Delay(450);
        if(model.LeftProgress!=1||model.RightProgress!=1||model.LidProgress!=0)
            throw new Exception("Pair failed to seat");
        Dock(true,true,false);await Task.Delay(130);
        if(model.LidProgress<=0||model.LidProgress>=1)
            throw new Exception("Pair close skipped animation");
        Dock(true,true,true);await Task.Delay(350);
        if(model.LidProgress!=0)throw new Exception("Reverse during lid movement");
        Dock(true,true,false);
        if(!connected||labels[0].Shown||labels[1].Shown||labels[2].Shown||studio.State!=LightState.Searching)
            throw new Exception("Standby waiting on Windows");
        await Task.Delay(315);
        if(Math.Abs(model.Angle)<1)throw new Exception("Standby camera stalled");
        Console.WriteLine("OK immediate standby while Windows remains connected");
        Dock(false,false,true);await Task.Delay(125);
        if(model.LidProgress<=0||model.LidProgress>=1)throw new Exception("Opening skipped animation");
        await Task.Delay(1175);
        OnNative(new NativeMessage{Kind="status"});
        Console.WriteLine("OK AAP animated lift, seating, hinge reversal, pair close and reopen, single lid animated");
        if(Math.Abs(labels[0].Attached.Y-yL)>1||Math.Abs(labels[1].Attached.Y-yR)>1)throw new Exception("Interrupted docking");
        Console.WriteLine("OK left joint interpolation, stationary right bud and interrupted close");
        var layers=Get<Grid>("Studio").Children;
        options[Preferences.Particles]=0;Product();
        if(layers[1].IsVisible||!layers[0].IsVisible)throw new Exception("Particle switch");
        options[Preferences.Lighting]=0;Product();
        if(studio.Running||layers[0].IsVisible||layers[2].IsVisible)throw new Exception("Lighting switch");
        options[Preferences.Particles]=1;Product();
        if(!layers[1].IsVisible||layers[0].IsVisible)throw new Exception("Particle only mode");
        options[Preferences.Lighting]=1;Product();
        Console.WriteLine("OK independent background effects");
        connected=false;track.Last=DateTime.UtcNow.AddMinutes(-1);Render();
        if(model.Settled||labels[0].Shown)throw new Exception("Search after connection loss");
        await System.Threading.Tasks.Task.Delay(200);
        connected=true;Render();await System.Threading.Tasks.Task.Delay(150);
        connected=false;Render();await System.Threading.Tasks.Task.Delay(1400);
        if(model.Settled||labels[0].Shown)throw new Exception("Interrupted transition showed a stale badge");
        Click("Close");
        await Task.Delay(45);
        if(this.first.Leaving||!this.first.Invisible||view.Opacity!=1)throw new Exception("Main hide left a faded frame");
        await Task.Delay(170);
        if(Showing||!this.first.Invisible||studio.Running)throw new Exception("Hide failed");
        Present();await Ready();
        if(!scene.IsVisible)throw new Exception("Reopen failed");
        // Screenshot encoding can exceed the popup timer on a busy machine.
        // Lifetime is tested separately below. Keep this layout fixture alive.
        int previousTimeout=options[Preferences.PopupSeconds];
        options[Preferences.PopupSeconds]=60;
        Click("Gear");Click("Tab1");Click("Pos3");
        await System.Threading.Tasks.Task.Delay(380);
        if(popup==null||!popup.HasGlass||!popup.Displayed||!popup.IsVisible||popup.HasCase)throw new Exception("Stale case must collapse in popup preview");
        if(!popup.Listening||popup.IsActive||popup.Visual().Cursor!=System.Windows.Input.Cursors.Hand)throw new Exception("Mouse listener or cursor");
        var settingsBounds=WindowLayout.Rect(this);
        popup.OutsidePress(new System.Drawing.Point(settingsBounds.Right-15,settingsBounds.Top+30));
        if(!popup.Displayed)throw new Exception("Preview dismissed on settings click");
        var rect=popup.Geometry();var angle=popup.Angle;
        Click("XUp");Click("YDown");
        await System.Threading.Tasks.Task.Delay(350);
        var moved=popup.Geometry();
        Console.WriteLine($"Real offset {moved.x-rect.x}, {moved.y-rect.y}, angle {angle} -> {popup.Angle}");
        if(moved.x-rect.x!=1||moved.y-rect.y!= -1||angle==popup.Angle)throw new Exception("Popup position or spin");
        void Shot(Flyout f,string path){
            var root=f.Visual();
            CheckTextLayer(root);
            var bmp=new RenderTargetBitmap((int)f.Width*2,(int)f.Height*2,192,192,PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using var output=File.Create(".build/"+path+".png");enc.Save(output);
            var density=VisualTreeHelper.GetDpi(f);
            var actual=f.Geometry();
            var physical=new RenderTargetBitmap(actual.width,actual.height,density.PixelsPerInchX,density.PixelsPerInchY,PixelFormats.Pbgra32);
            physical.Render(root);
            var native=new PngBitmapEncoder();native.Frames.Add(BitmapFrame.Create(physical));
            using var pixels=File.Create(".build/native-"+path+".png");native.Save(pixels);
        }
        Shot(popup,"cached-popup");
        popup.Update(new Sample(0x2027,new Cell(90,false),new Cell(80,false),default));
        await Task.Delay(180);
        if(popup.HasCase)throw new Exception("No history should collapse case");
        rect=popup.Geometry();
        Shot(popup,"buds");
        popup.Update(new Sample(0x2027,new Cell(100,false),new Cell(100,false),new Cell(18,true)));
        await System.Threading.Tasks.Task.Delay(180);
        if(!popup.Displayed||!popup.HasCase||popup.Geometry().width<=rect.width)
            throw new Exception($"Case expansion visible={popup.Displayed} case={popup.HasCase} {rect.width}->{popup.Geometry().width}");
        Shot(popup,"popup");
        popup.Update(new Sample(0x2027,new Cell(80,true),new Cell(70,false),new Cell(30,false),Pose:new CasePose(true,true,false)));
        await Task.Delay(120);Shot(popup,"popup-charging");
        options[Preferences.NumberSize+1]=options[Preferences.TextSize+1]=250;
        options[Preferences.NumberFont+1]=Typefaces.Index("Consolas");
        popup.Update(new Sample(0x2027,new Cell(100,false),new Cell(100,false),new Cell(100,false)));
        await Task.Delay(130);Shot(popup,"popup-largest");
        options[Preferences.NumberSize+1]=options[Preferences.TextSize+1]=100;
        options[Preferences.NumberFont+1]=0;
        options[Preferences.PopupSeconds]=previousTimeout;
        popup.OutsidePress(new System.Drawing.Point(1,1));
        if(popup.Displayed||popup.Listening)throw new Exception("Outside click did not detach immediately");
        await System.Threading.Tasks.Task.Delay(270);
        if(popup.Displayed||!popup.IsVisible)throw new Exception("Popup dismissal did not park");
        var popupChild=PresentationSource.FromVisual(popup.Visual());
        var lowSample=new Sample(0x2027,new Cell(10,false),new Cell(80,false),new Cell(10,false));
        popup.Present(lowSample,false,Low.Left|Low.Case);
        await Task.Delay(660);
        if(!popup.WarningActive||!popup.HasCase||popup.Angle!=0)throw new Exception("Alert must be stationary");
        if(Math.Abs(popup.Width-361)>1)throw new Exception("Stale notification layout: "+popup.Width);
        Shot(popup,"warning");
        var work=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        var alertPos=popup.Geometry();
        if(alertPos.x+alertPos.width!=work.Right-16||alertPos.y+alertPos.height!=work.Bottom-16||popup.Listening)
            throw new Exception("Wrong warning anchor or outside listener");
        popup.OutsidePress(new System.Drawing.Point(1,1));
        popup.Update(default);
        if(!popup.Displayed)throw new Exception("Manual alert lost on outside press or silence");
        var noCase=lowSample with{Case=default};
        popup.Update(noCase);await Task.Delay(180);
        if(popup.Highlighted!=Low.Left||popup.HasCase||popup.Angle!=0)throw new Exception("Alert case stale");
        Shot(popup,"warning-buds");
        popup.Update(new Sample(0x2027,new Cell(70,false),new Cell(85,false),default));
        await Task.Delay(200);
        if(!popup.WarningActive||popup.Highlighted!=Low.None)throw new Exception("Recovery must clear only the red warning");
        var rightLow=new Sample(0x2027,new Cell(80,false),new Cell(10,false),default);
        popup.Present(rightLow,false,Low.Right);await Task.Delay(660);
        if(popup.Highlighted!=Low.Right||popup.HasCase||popup.Angle!=0)throw new Exception("Right warning");
        Shot(popup,"warning-right");
        popup.OpenProduct();await Task.Delay(180);
        if(popup.Displayed||!Editing)throw new Exception("Click must only dismiss alert");
        var both=rightLow with{Left=new Cell(10,false)};
        options[Preferences.AlertSeconds]=1;
        popup.Present(both,false,Low.Left|Low.Right);await Task.Delay(1250);
        if(!popup.WarningActive)throw new Exception("Manual timeout");
        await Task.Delay(765);Shot(popup,"warning-both");
        options[Preferences.AutoDismiss]=1;popup.RestartTimeout();
        await Task.Delay(1300);
        if(popup.Displayed)throw new Exception("Automatic alert timeout");
        options[Preferences.AutoDismiss]=0;options[Preferences.AlertSeconds]=8;
        Console.WriteLine("OK manual and timed dismissal, bottom right, outside press ignored");
        Console.WriteLine("OK warning, stationary camera, live case collapse and recovery");
        options[Preferences.PopupSeconds]=1;
        popup.Present(default,false);await Task.Delay(440);
        if(!popup.Displayed||PresentationSource.FromVisual(popup.Visual())!=popupChild)throw new Exception("Popup not reused");
        await Task.Delay(950);
        if(popup.Displayed||popup.Listening)throw new Exception("Popup duration ignored");
        options[Preferences.PopupSeconds]=6;
        Console.WriteLine("OK popup reuse and duration with no battery packet");
        initiallyHidden=true;
        ConnectionChanged(true);
        if(popup.Displayed)throw new Exception("Startup revealed a popup");
        ConnectionChanged(false);
        initiallyHidden=false;
        ConnectionChanged(true);
        if(!popup.Displayed||popup.IsPreview||popup.HasCase)throw new Exception("Auto popup must exclude cached case");
        track.Accept(new Sample(0x2027,new Cell(60,false),new Cell(90,false),new Cell(70,true)),1,-53,DateTime.UtcNow);
        Render();await System.Threading.Tasks.Task.Delay(300);
        if(!popup.HasCase)throw new Exception("Live case arrival");
        Settings(false);
        var hoverPos=new System.Drawing.Rectangle(400,200,20,20);
        hover.Present(hoverPos,ForPopup(),track.Recent(DateTime.UtcNow),false);
        await Task.Delay(1700);
        double hoverAngle=hover.Angle,popupAngle=popup.Angle;
        await Task.Delay(290);
        if(!model.Settled||model.Angle!=0||hoverAngle==hover.Angle||popupAngle==popup.Angle)
            throw new Exception("Secondary model rotation stopped with main camera");
        hover.Dismiss();Conceal();
        popup.Visual().RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
            RoutedEvent=UIElement.PreviewMouseDownEvent});
        if(popup.Displayed||popup.Listening||!Showing)throw new Exception("Popup activation failed");
        await Ready();
        if(!scene.IsVisible)throw new Exception("Product not visible");
        Console.WriteLine("OK raw input registration, preview exception, outside press, popup activation, independent rotations");
        BatteryPopup.Present(ForPopup(),false);
        ConnectionChanged(false);
        await System.Threading.Tasks.Task.Delay(270);
        if(studio.State!=LightState.Disconnected||popup.Displayed)throw new Exception("Popup must close on disconnect");
        var disconnectedAngle=model.Angle;
        await Task.Delay(320);
        if(Math.Abs(model.Angle-disconnectedAngle)<2)throw new Exception("Disconnected orbit stalled");
        Click("Gear");
        options[Preferences.Popup]=0;
        ConnectionChanged(true);
        if(popup.Displayed)throw new Exception("Disabled popup reappeared");
        ConnectionChanged(false);
        async Task MotionFrame(Flyout f,bool entering){
            var root=f.Visual();var body=((Border)root.Children[0]).Child;
            var tick=Stopwatch.StartNew();
            while(tick.ElapsedMilliseconds<1200){
                double y=body.RenderTransform.Value.OffsetY;
                if(y>0&&y<(entering?7:5)&&root.Opacity>.016&&root.Opacity<1)return;
                await Task.Delay(6);
            }
            throw new Exception($"{f.GetType().Name} missing motion entering={entering}, active={f.IsActive}, open={f.Displayed}, opacity={root.Opacity}");
        }
        OpenMenu();await MotionFrame(menu!,true);await Task.Delay(250);
        if(menu==null||!menu.HasGlass||!menu.Displayed||!menu.IsActive)throw new Exception("Tray flyout not interactive");
        menu.DeviceName=Devices.Lookup(0x2027).Name;menu.Update(true,false);await Task.Delay(100);Shot(menu,"menu");
        var menuGrid=(Grid)((Viewbox)((Border)menu.Visual().Children[0]).Child).Child;
        var entries=(StackPanel)menuGrid.Children[menuGrid.Children.Count-1];
        foreach(int round in new[]{0,50,100}){
            options[Preferences.MenuRound]=round;
            menu.Update(true,false);await Task.Delay(40);
            foreach(var entry in entries.Children)if(entry is Button item){
                var highlight=(Border)item.Template.FindName("Highlight",item);
                if(highlight.CornerRadius!=TrayMenu.HighlightRadius(round,1))throw new Exception("Highlight radius binding");
            }
        }
        options[Preferences.MenuRound]=Preferences.Defaults[Preferences.MenuRound];
        Console.WriteLine("OK menu highlight templates at 0, 50 and 100");
        options[Preferences.TextSize+2]=options[Preferences.NumberSize+2]=250;
        menu.Update(true,false);await Task.Delay(160);Shot(menu,"menu-xl");
        options[Preferences.TextSize+2]=options[Preferences.NumberSize+2]=100;
        menu.Update(true,false);
        Activate();await MotionFrame(menu,false);await Task.Delay(180);
        if(menu.Displayed||!menu.IsVisible)throw new Exception("Menu did not park on deactivation");
        OpenMenu();await Task.Delay(320);
        if(!menu.IsActive||!menu.Displayed||PresentationSource.FromVisual(menu.Visual())!=menuWindow)throw new Exception("Menu surface changed or focus lost");
        int callbacks=0;
        menu.Dismiss(()=>callbacks++);await Task.Delay(200);
        if(callbacks!=1||menu.Displayed)throw new Exception("Dismiss callback");
        Console.WriteLine("OK menu prewarm, shared motion, activation, dismissal, window reuse and callback");
        Click("Tab4");
        var chooser=Get<ComboBox>("TextFamily");
        chooser.IsDropDownOpen=true;await Task.Delay(220);
        if(!chooser.IsDropDownOpen||chooser.Items.Count<2)throw new Exception("Font dropdown");
        chooser.IsDropDownOpen=false;
        Console.WriteLine("OK live font selector");
        var testTip=new ToolTip{Content="",Width=20,Height=16,PlacementTarget=chooser,
            Placement=System.Windows.Controls.Primitives.PlacementMode.Top,IsOpen=true};
        await Task.Delay(250);
        var tipHandle=((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(testTip)).Handle;
        var found=await Task.Run(()=>TrayTooltip.Inspect(tipHandle));
        testTip.IsOpen=false;
        if(found.rect.IsEmpty||!string.IsNullOrWhiteSpace(found.name))throw new Exception("Empty tooltip not detected");
        Console.WriteLine("OK empty WPF tooltip detected through UI Automation "+found.rect);
        Click("Tab3");
        var active=WindowLayout.Rect(this);
        Get<TextBox>("ScaleText0").Text="76.3";await Task.Delay(170);
        var scaled=WindowLayout.Rect(this);var dpi=VisualTreeHelper.GetDpi(this);
        Console.WriteLine($"Main {active} -> {scaled} at {dpi.DpiScaleX}");
        if(Math.Abs(scaled.Width-DesignWidth*.763*dpi.DpiScaleX)>1||Math.Abs(scaled.Right-active.Right)>1)throw new Exception("Main zoom anchor");
        Get<Slider>("Scale1").Value=75;
        if(popup.HasCase||Math.Abs(popup.Geometry().width-216*.75*dpi.DpiScaleX)>1)throw new Exception("Zoom without live case");
        track.Accept(new Sample(0x2027,new Cell(87,false),new Cell(65,false),new Cell(20,true)),1,-53,DateTime.UtcNow);
        Render();
        Get<Slider>("Scale1").Value=76.3;
        Console.WriteLine($"Popup zoom applied: visible={popup.Displayed}, width={popup.Geometry().width}, expected={361*.763*dpi.DpiScaleX:F2}, hasCase={popup.HasCase}");
        if(!popup.Displayed||Math.Abs(popup.Geometry().width-361*.763*dpi.DpiScaleX)>1)throw new Exception("Popup zoom");
        await Task.Delay(330);
        if(!popup.Displayed)throw new Exception("Popup dismissed during scale preview");
        var zoomed=popup.Geometry();
        if((zoomed.x,zoomed.y)!=Flyout.Anchor(System.Windows.Forms.Screen.PrimaryScreen.WorkingArea,zoomed.width,zoomed.height,
            options[Preferences.Anchor],options[Preferences.X],options[Preferences.Y]))throw new Exception("Popup shifted away from saved anchor");
        trayReady=true;
        options[Preferences.TrayVisible]=1;SyncTray();
        if(tray==null)throw new Exception("Tray did not register");
        options[Preferences.TrayVisible]=0;SyncTray();
        if(tray!=null)throw new Exception("Tray did not unregister");
        options[Preferences.TrayVisible]=1;SyncTray();
        using var anchorTray=tray??throw new Exception("Tray did not re-register");
        Console.WriteLine("OK enabling, disabling and restoring tray registration");
        await Task.Delay(350);
        void CheckTrayPosition(Flyout flyout){
            var icon=anchorTray.IconRect();var rect=flyout.Geometry();
            if(icon.IsEmpty||(rect.x,rect.y)!=Flyout.ByIcon(icon,rect.width,rect.height))
                throw new Exception($"Wrong preview anchor {icon} {rect}");
            Console.WriteLine($"OK {flyout.GetType().Name} at {rect} by {icon}");
        }
        Get<Slider>("Scale2").Value=123.4;await Task.Delay(360);
        if(previewMenu==null||!previewMenu.Displayed||previewMenu.IsActive||Math.Abs(previewMenu.Geometry().width-238*1.234*dpi.DpiScaleX)>1)throw new Exception("Menu preview zoom");
        CheckTrayPosition(previewMenu);
        Get<Slider>("Scale3").Value=100.1;await Task.Delay(330);
        if(hover==null||!hover.Displayed||hover.IsActive)throw new Exception("Hover preview");
        CheckTrayPosition(hover);
        hover.Update(new Sample(0x2027,new Cell(87,false),new Cell(65,false),new Cell(20,true)),new Sample(0x2027,new Cell(87,false),new Cell(65,false),new Cell(20,true)));
        hover.Visual().UpdateLayout();Shot(hover,"hover");
        Get<Slider>("Scale3").Value=200;await Task.Delay(100);
        if(Math.Abs(hover.Geometry().width-592*dpi.DpiScaleX)>1)throw new Exception("Hover zoom");
        CheckTrayPosition(hover);
        trayReady=false;tray=null;anchorTray.Dispose();
        Get<Slider>("Scale3").Value=1;await Task.Delay(100);
        Click("Reset3");await Task.Delay(200);
        if(Width!=DesignWidth||options[13]!=1000)throw new Exception("Scale reset");
        Get<Slider>("Scale0").Value=1;
        if(Width<230)throw new Exception("Settings safety floor");
        Click("Done");await Task.Delay(150);
        if(Width>=10)throw new Exception("Smallest main scale");
        Settings(true);
        if(Width<230)throw new Exception("Reopen at safe scale");
        ResetSizes();Settings(false);Conceal();await Task.Delay(190);
        var child=PresentationSource.FromVisual(view);
        var started=this.first.Presentations;
        var stress=Stopwatch.StartNew();
        for(int i=0;i<32;i++){
            if(i%2==0){Toggle(false);Toggle(false);}
            Toggle(false);
            if(view.Opacity!=1||view.HasAnimatedProperties)throw new Exception("Main content must be opaque before presentation");
            if(!this.first.Invisible ||!this.first.Waiting)throw new Exception("Visible before ready");
            await Ready();
            if(child!=PresentationSource.FromVisual(view)||!studio.Running)throw new Exception("Lost surface or stopped lighting");
            Toggle(false);await Task.Delay(180);
            if(!this.first.Invisible||studio.Running)throw new Exception("Park failed");
        }
        if(this.first.Presentations-started!=32)throw new Exception("Stale callback");
        Console.WriteLine($"32 guarded reveals and 16 cancelled opens, one child HWND, {stress.ElapsedMilliseconds} ms");
        var pos=new System.Drawing.Rectangle(400,400,24,24);
        hover.Present(pos,default,default,false);await MotionFrame(hover,true);await Task.Delay(250);
        hover.Dismiss();await MotionFrame(hover,false);await Task.Delay(180);
        var frozen=hover.Angle;await Task.Delay(180);
        if(hover.Displayed||!hover.IsVisible||hover.Angle!=frozen)throw new Exception("Hidden hover still rotating");
        hover.Present(pos,default,default,false);await Task.Delay(320);
        if(hover.Angle==frozen||PresentationSource.FromVisual(hover.Visual())!=hoverWindow)throw new Exception("Hover recreation or no motion");
        Console.WriteLine($"Hover parked at {frozen:F1}, resumed to {hover.Angle:F1}, original surface");
        hover.Dismiss();await Task.Delay(240);
        int selections=0;
        using(var probe=new Tray(()=>{selections++;Toggle(false);},()=>{},TrayHover)){
            await Task.Delay(500);
            var box=probe.IconRect();
            Console.WriteLine("Shell icon rectangle "+box);
            if(box.IsEmpty)throw new Exception("No Shell icon");
            var center=new System.Drawing.Point(box.Left+box.Width/2,box.Top+box.Height/2);
            probe.Dispatch(0x406,center);
            if(!hover.Displayed||hover.Preview)throw new Exception("Card did not open");
            probe.Dispatch(0x407,center);
            await Task.Delay(350);
            if(hover.Displayed)throw new Exception("Stuck card after shell close");
            var overflow=new System.Drawing.Point(center.X,center.Y-140);
            probe.Dispatch(0x200,overflow);
            if(!hover.Displayed)throw new Exception("Missed overflow callback");
            await Task.Delay(480);
            if(hover.Displayed)throw new Exception("Card not released by pointer guard");
            probe.Dispatch(0x406,center);
            probe.Dispatch(0x201,center);
            probe.Dispatch(0x202,center);
            probe.Dispatch(0x400,center);
            probe.Dispatch(0x407,center);
            probe.Dispatch(0x406,center);
            if(!Showing||hover.Displayed)throw new Exception("Duplicate selection or overlapping hover");
            await Ready();
            probe.Dispatch(0x201,center);
            probe.Dispatch(0x400,center);
            probe.Dispatch(0x202,center);
            await Task.Delay(185);
            if(Showing||hover.Displayed||selections!=2)throw new Exception($"Reverse duplicate: {selections} selections, main={Showing}, hover={hover.Displayed}");
            probe.Dispatch(0x202,center);
            await Ready();await Task.Delay(410);
            probe.Dispatch(0x400,center);
            await Task.Delay(185);
            if(Showing||selections!=4)throw new Exception("Stale tray callback suppressed a new gesture");
            Console.WriteLine("OK simulated shell enter, leave, missing-close guard and duplicate click pairs");
        }
        Console.WriteLine("OK scale previews, reset, covered first frames, tray registration");
        hover.Close();previewMenu.Close();
        exiting=true;popup.Close();menu.Close();surface.Dispose();Close();
        Console.WriteLine("OK live compositor, all 101 blur levels, orbit, front view, delayed badges, hide and reopen");
    }
}
static class Test
{
    static int CaseProbe(bool passive){
        var watcher=new Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher();
        watcher.ScanningMode=passive?Windows.Devices.Bluetooth.Advertisement.BluetoothLEScanningMode.Passive:
            Windows.Devices.Bluetooth.Advertisement.BluetoothLEScanningMode.Active;
        watcher.SignalStrengthFilter.SamplingInterval=TimeSpan.Zero;
        using var request=new ScanBurst();
        request.Request(90);
        string previous="";
        int total=0,rx=0;
        var aliases=new System.Collections.Generic.Dictionary<ulong,int>();
        watcher.Received+=(_,a)=>{
            System.Threading.Interlocked.Increment(ref total);
            foreach(var m in a.Advertisement.ManufacturerData){
                if(m.CompanyId!=0x4C||m.Data.Length<27)continue;
                using var reader=Windows.Storage.Streams.DataReader.FromBuffer(m.Data);
                var data=new byte[m.Data.Length];reader.ReadBytes(data);
                if(data[0]!=7||data[1]!=25||data[3]!=0x27||data[4]!=0x20)continue;
                lock(aliases){
                    if(!aliases.TryGetValue(a.BluetoothAddress,out var id))aliases[a.BluetoothAddress]=id=aliases.Count+1;
                    ++rx;
                    var record=id+" "+BitConverter.ToString(data,5,4);
                    if(record!=previous||rx%5==0){
                        previous=record;
                        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {record} {a.RawSignalStrengthInDBm}dBm delay={(DateTime.UtcNow-a.Timestamp.UtcDateTime).TotalMilliseconds:F1}ms");
                    }
                }
            }
        };
        watcher.Start();
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} Watching case");
        var watch=Stopwatch.StartNew();
        for(int i=1;i<=18;i++){
            while(watch.Elapsed.TotalSeconds<i*5){System.Windows.Forms.Application.DoEvents();System.Threading.Thread.Sleep(10);}
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} {watcher.Status} {request.Status} {total} frames, {rx} Pro3");
        }
        watcher.Stop();return 0;
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length==2&&args[0]=="--playback"){
                Console.WriteLine("Active playback: "+AudioLink.PlaybackReady(args[1]));
                return 0;
            }
            if(args.Length>0&&args[0]=="--aap"){
                using var feed=new NativeFeed();
                var a=new AapReadings();
                using var ready=new ManualResetEventSlim();
                feed.Start(m=>{
                    if(m.Kind=="status"){a.Status(m);Console.WriteLine("AAP active="+a.Active);}
                    if(m.Kind=="aap_frame"&&m.Bytes() is byte[] data&&a.Apply(data,DateTime.UtcNow)){
                        var s=a.Read(0,default);
                        Console.WriteLine($"Event {data[4]} L {s.Left.Label} R {s.Right.Label} Case {s.Case.Label} seated {s.Pose.LeftInside}/{s.Pose.RightInside}");
                        if(s.HasBattery)ready.Set();
                    }
                });
                return ready.Wait(20000)?0:2;
            }
            if(args.Length>0&&args[0]=="--lid")return CaseProbe(args.Length>1&&args[1]=="passive");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var p=new Panel(true);
            if(args.Length>0&&(args[0]=="--nocapture"||args[0]=="--race"||args[0]=="--glassframes"||args[0]=="--speed"||args[0]=="--window"||args[0]=="--profile"||args[0]=="--identity")){
                app.Dispatcher.BeginInvoke(new Action(async()=>{
                    try{if(args[0]=="--nocapture")await p.NoCapture();else if(args[0]=="--race")await p.GlassRace();else if(args[0]=="--glassframes")await p.GlassFrames();else if(args[0]=="--speed")await p.LiveSpeed();else if(args[0]=="--identity")await p.IdentityTest();else if(args[0]=="--profile")await p.Profile();else await p.ExerciseWindow();app.Shutdown(0);}
                    catch(Exception e){Console.WriteLine(e);app.Shutdown(1);}
                }));
                return app.Run();
            }
            if(args.Length>0&&args[0]=="--type"){p.TypeSamples();return 0;}
            p.RunTests();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
