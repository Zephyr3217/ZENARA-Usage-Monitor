using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Shapes;

namespace Paper {
    public partial class Manager : Window {
        const string Bg="#181B1F", Side="#1E2329", Card="#22272D", Line="#343A42", Main="#F4F6FA", Sub="#ACB7C4",
                     Blue="#79D3FF", Green="#67D6A4", Gold="#F2BD6A", Red="#FF9292", Ink="#102737", Clear="#00000000";
        static readonly Dictionary<string,Brush> palette = new Dictionary<string,Brush>();
        static Brush B(string color) {
            Brush result;
            if (!palette.TryGetValue(color,out result)) {
                result = (Brush)new BrushConverter().ConvertFromString(color);
                result.Freeze();
                palette.Add(color,result);
            }
            return result;
        }
        static T Gap<T>(T element, double l=0,double t=0,double r=0,double b=0) where T:FrameworkElement {
            element.Margin=new Thickness(l,t,r,b);
            return element;
        }
        static TextBlock Txt(string text,double size=14,string color=Main,bool bold=false) {
            return new TextBlock {Text=text, FontSize=size, Foreground=B(color), VerticalAlignment=VerticalAlignment.Center,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming=TextTrimming.CharacterEllipsis };
        }
        static TextBlock Note(string text,string color=Sub,double size=13) {
            var x=Txt(text,size,color); x.TextWrapping=TextWrapping.Wrap; x.LineHeight=size+6; return x;
        }
        static TextBlock Glyph(string glyph,double size=16,string color=Main) {
            var t=Txt(glyph,size,color);
            t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.TextAlignment=TextAlignment.Center;
            return t;
        }
        static StackPanel PanelOf(Orientation dir, params UIElement[] children) {
            var s=new StackPanel { Orientation=dir };
            foreach(var child in children) if(child!=null) s.Children.Add(child);
            return s;
        }
        static StackPanel H(params UIElement[] items) { return PanelOf(Orientation.Horizontal,items); }
        static StackPanel V(params UIElement[] items) { return PanelOf(Orientation.Vertical,items); }
        static Border Box(UIElement child,string color=Clear,double radius=0,double pad=0,string stroke=Clear) {
            return new Border { Child=child, Background=B(color), CornerRadius=new CornerRadius(radius), Padding=new Thickness(pad),
                BorderBrush=B(stroke), BorderThickness=new Thickness(stroke==Clear ? 0:1) };
        }
        static Border Rule() { return new Border {Background=B(Line),Height=1}; }
        static Grid Cols(params double[] widths) {
            var g=new Grid();
            foreach(double w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width=w<0 ? new GridLength(-w,GridUnitType.Star) : w==0 ? GridLength.Auto : new GridLength(w) });
            return g;
        }
        static T Cell<T>(Grid g, T child,int col) where T:UIElement { Grid.SetColumn(child,col); g.Children.Add(child); return child; }
        static Grid Pair(UIElement left,UIElement right) {
            var g=Cols(-1,0); Cell(g,left,0); Cell(g,right,1); return g;
        }
        static ScrollViewer Scroll(UIElement content) {
            return new ScrollViewer { Content=content, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, PanningMode=PanningMode.VerticalOnly };
        }
        static Button ButtonFor(string name, Action run,string icon="", string kind="normal") {
            bool primary=kind=="primary", flat=kind=="flat";
            var color=primary ? Ink : kind=="danger" ? Red : Main;
            var label=Txt(name,13,color,primary);
            var btn=new Button { Height=34,Background=B(primary ? Blue:flat ? Clear:"#30363E"), BorderThickness=new Thickness(flat || primary ? 0:1),
                Content=icon=="" ? (object)label : H(Glyph(icon,15,color), name=="" ? null:Gap(label,8)) };
            if(flat) btn.Padding=new Thickness(9,4,9,4);
            AutomationProperties.SetName(btn,name);
            btn.Click+=(s,e)=>run();
            return btn;
        }
        static Button IconButton(string name,string icon,Action run) {
            var b=ButtonFor("",run,icon,"flat"); b.ToolTip=name; AutomationProperties.SetName(b,name); return b;
        }
        static TextBox Input(string value="",double width=Double.NaN) {
            return new TextBox { Text=value, Width=width, Height=35,FontSize=14,MaxLength=512 };
        }
        static StackPanel Field(string label, FrameworkElement input) {
            AutomationProperties.SetName(input,label);
            return V(Gap(Txt(label,13,Sub),0,0,0,6),input);
        }
        static CheckBox Check(string label,bool value,Action<bool> changed) {
            var x=new CheckBox { Content=label, IsChecked=value, FontSize=14, Margin=new Thickness(0,6,0,6) };
            x.Click+=(s,e)=>changed(x.IsChecked==true); return x;
        }
        static Button Picker(string text,IEnumerable<string> entries,Action<string> choose, double width=245) {
            var b=ButtonFor(text,()=>{});
            b.Width=width; b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Content=Pair(Gap(Txt(text,13),0,0,10),Glyph("\uE70D",12,Sub));
            b.Click+=(s,e)=>{
                var list=V();
                var popup=new Popup {PlacementTarget=b,Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,VerticalOffset=3};
                foreach(var entry in entries) {
                    var item=entry;
                    var opt=ButtonFor(item,()=>{popup.IsOpen=false;choose(item);},"","flat");
                    opt.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    opt.Background=B(item==text ? "#364451":Clear);
                    opt.ToolTip=item;
                    list.Children.Add(opt);
                }
                var frame=Box(Scroll(list),Card,6,4,"#515A66");
                frame.Width=width;frame.MaxHeight=276;
                popup.Child=frame;
                frame.PreviewKeyDown+=(o,a)=>{if(a.Key==Key.Escape) popup.IsOpen=false;};
                popup.IsOpen=true;
                if(list.Children.Count>0) list.Children[0].Focus();
            };
            return b;
        }
        static Border CardOf(params UIElement[] items) { return Gap(Box(V(items),Card,8,19,Line),0,0,0,12); }
        static Grid Row(string title,string description,UIElement action) {
            var t=Gap(V(Txt(title,15,Main,true),Gap(Note(description),0,4)),0,0,18);
            t.VerticalAlignment=VerticalAlignment.Center;
            return Pair(t,action);
        }
        static Border Badge(string caption,string color=Blue,string bg="#20394B") {
            var pill=Box(Txt(caption,12,color,true),bg,5);
            pill.Padding=new Thickness(8,3,8,3); pill.VerticalAlignment=VerticalAlignment.Center;
            pill.HorizontalAlignment=HorizontalAlignment.Left;
            return pill;
        }

        bool Dialog(string title,string detail,string accept,FrameworkElement field=null,bool danger=false) {
            var window=new Window { Title=title, Owner=this, ShowInTaskbar=false, Width=455, SizeToContent=SizeToContent.Height,
                Background=B(Card),Foreground=B(Main), FontFamily=FontFamily,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation=WindowStartupLocation.CenterOwner };
            var cancel=ButtonFor("Cancel",()=>window.DialogResult=false);
            cancel.IsCancel=true;
            var ok=ButtonFor(accept,()=>window.DialogResult=true,"",danger ? "danger":"primary");
            var buttons=H(cancel,Gap(ok,8));buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var body=V(Txt(title,19,Main,true),Gap(Note(detail,Sub,14),0,12),field==null ? null:Gap(field,0,18),Gap(buttons,0,22));
            window.Content=Box(body,Card,0,24,"#4A5360");
            window.Loaded+=(s,e)=>{ if(field is TextBox) { field.Focus(); ((TextBox)field).SelectAll(); } else cancel.Focus(); };
            return window.ShowDialog()==true;
        }
        string Prompt(string title,string detail,string accept,string value="") {
            var input=Input(value);
            AutomationProperties.SetName(input,title);
            if(!Dialog(title,detail,accept,input)) return null;
            var name=input.Text.Trim();
            if(!ValidName(name)) return null;
            return name;
        }
        bool ValidName(string value) {
            if(string.IsNullOrWhiteSpace(value) || value.StartsWith("-") || value.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0 || value==".." || value==".") {
                Notice("Choose a valid name that does not start with a dash.",true);return false;
            }
            return true;
        }
    }
}
