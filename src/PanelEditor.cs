using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AirPulse;

internal sealed partial class Panel
{
    static FrameworkElement Chevron(bool up)=>new System.Windows.Shapes.Path{
        Data=Geometry.Parse(up?"M 0 5 L 5 0 L 10 5":"M 0 0 L 5 5 L 10 0"),
        Stroke=Brushes.White,StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,
        StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
    };
    void InitSteppers(){
        foreach(string axis in new[]{"X","Y"})foreach(bool up in new[]{false,true}){
            var b=Btn(axis+(up?"Up":"Down"));b.Content=Chevron(up);
            AutomationProperties.SetName(b,(up?"Increase ":"Decrease ")+axis+" offset");
        }
        void Add(string name,FrameworkElement value){
            var slider=Get<Slider>(name);
            var row=(DockPanel)value.Parent;
            int index=row.Children.IndexOf(value);
            value.VerticalAlignment=VerticalAlignment.Center;
            row.Children.RemoveAt(index);
            var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(group,Dock.Right);
            row.Children.Insert(index,group);group.Children.Add(value);
            foreach(bool up in new[]{false,true}){
                string id=name+(up?"Up":"Down");
                var b=new Button{Name=id,Content=Chevron(up),Width=23,Height=23,Margin=new Thickness(3,0,0,0),
                    Background=new SolidColorBrush(Color.FromArgb(22,255,255,255)),Focusable=true};
                view.RegisterName(id,b);
                string label=AutomationProperties.GetName(slider);
                AutomationProperties.SetName(b,(up?"Increase ":"Decrease ")+(label==""?name:label));
                b.Click+=(_,_)=>{
                    slider.Value=Math.Max(slider.Minimum,Math.Min(slider.Maximum,Math.Round(slider.Value+(up?1:-1),1)));
                    Save();
                };
                group.Children.Add(b);
            }
        }
        Add("Alpha",Text("AlphaLabel"));Add("Blur",Text("BlurLabel"));Add("Grain",Text("GrainLabel"));
        Add("Round",Text("RoundValue"));Add("StrokeSize",Text("WidthValue"));
        foreach(var name in new[]{"TextSize","NumberSize","TraySize","Threshold","Duration","AlertDuration"})Add(name,Text(name+"Value"));
        for(int i=0;i<4;i++)Add("Scale"+i,(Border)((DockPanel)Get<TextBox>("ScaleText"+i).Parent).Parent);
    }

    // Cache the original logical dimensions once. No template internals or icon glyphs
    // are restyled, and repeated adjustments never multiply already-scaled values.
    readonly List<Action<Lettering,double>> editorStyles=new();
    Lettering? applied;
    static bool Numeric(string name)=>name.EndsWith("Value")||name.StartsWith("ScaleText")||
        name is "AlphaLabel" or "BlurLabel" or "GrainLabel"||name=="ColorHex"||name=="DefaultHex";
    void InitEditorType(){
        void Visit(FrameworkElement el){
            if(el.Name is "SampleText" or "SampleNumber"||el is Slider or CheckBox)return;
            if(el is Button button&&(button.Name.StartsWith("Pos")||button.Content is System.Windows.Shapes.Path)){
                editorStyles.Add((style,k)=>{
                    double scale=1+(k-1)*.35;
                    button.LayoutTransform=new ScaleTransform(scale,scale);
                });
                return;
            }
            if(el is Grid pos&&pos.Name=="Positions"){
                editorStyles.Add((style,k)=>pos.Height=90*(1+(k-1)*.35));
            }
            bool numeric=Numeric(el.Name)||el is TextBlock pct&&pct.Text=="%";
            if(el is TextBlock text){
                double size=text.FontSize;
                if(text.Name!="DefaultHex")editorStyles.Add((style,k)=>style.Style(text,size,numeric));
                else editorStyles.Add((style,k)=>text.FontSize=size*style.DigitPercent/100);
                if(text.Name=="Notice"||text.Parent is DockPanel)text.TextWrapping=TextWrapping.Wrap;
            }else if(el is Control control&&control is Button or TextBox or ComboBox){
                double size=control.FontSize;
                editorStyles.Add((style,k)=>{
                    if(control.Name!="ColorHex")control.FontFamily=Typefaces.Family(numeric?style.Digits:style.Text);
                    control.FontSize=size*(numeric?style.DigitPercent:style.TextPercent)/100;
                });
            }
            double w=el.Width,h=el.Height;
            if(!double.IsNaN(w)&&w>=52){
                editorStyles.Add((style,k)=>el.Width=Math.Ceiling(w*(numeric?Math.Max(1,style.DigitPercent/100d):k)));
            }
            if(!double.IsNaN(h)&&h>=23&&el is not Grid){
                el.Height=double.NaN;
                editorStyles.Add((style,k)=>el.MinHeight=Math.Ceiling(h*(1+.52*(k-1))));
                if(el is Button b)b.Padding=new Thickness(4);
            }
            if(el is ComboBox or TextBox or TextBlock)return;
            foreach(object child in LogicalTreeHelper.GetChildren(el))if(child is FrameworkElement nested)Visit(nested);
        }
        Visit(Get<StackPanel>("Settings"));
    }
    void ApplyEditorType(Lettering type){
        if(applied==type)return;
        applied=type;
        double t=type.TextPercent/100d,n=type.DigitPercent/100d;
        double k=Math.Max(1,Math.Max(t,n));
        foreach(var change in editorStyles)change(type,k);
        // Keep the 3D viewport at a constant aspect ratio. Added space belongs
        // to the 2D badges and header only, never to the model's camera.
        sideSpace=(int)Math.Max(0,Math.Ceiling(Math.Max(labels[0].SideWidth,labels[1].SideWidth)-86));
        if(model.Settled)PlaceLabels();
        headerExtra=(int)Math.Max(0,Math.Ceiling(26*(t-1)));
        titleExtra=(int)Math.Max(0,Math.Ceiling(32*(Math.Max(t,n)-1)));
        Get<Grid>("PageFrame").RowDefinitions[0].Height=new GridLength(42+headerExtra);
        Get<Grid>("Home").RowDefinitions[0].Height=new GridLength(51+titleExtra);
        Text("Product").MaxWidth=392+sideSpace*2;
        settingsWidth=(int)Math.Ceiling(472+440*(k-1));
        if(type.Text!=0){
            var probe=new TextBlock{Text="Appearance",FontFamily=Typefaces.Family(type.Text),FontSize=13*t};
            probe.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            settingsWidth=Math.Max(settingsWidth,(int)Math.Ceiling(148+probe.DesiredSize.Width*5));
        }
    }
}
