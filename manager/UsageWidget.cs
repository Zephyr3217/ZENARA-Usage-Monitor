using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Paper {
    public partial class Manager {
        // A separate, unowned window stays visible when Windows minimizes the manager.
        sealed class UsageWidget : Window {
            const int PixelsWide=337,PixelsHigh=155,Inset=12;
            static readonly string positionFile=Path.Combine(Switcher.Home,"widget.position");
            static readonly IntPtr TopmostWindow=new IntPtr(-1);
            [DllImport("user32.dll")] static extern uint GetMessagePos();
            static Drawing.Point PointerPosition(){
                // Read the coordinates attached to this event, even when down/move/up were queued together.
                var word=GetMessagePos();
                return new Drawing.Point(unchecked((short)(word & 0xFFFF)),unchecked((short)(word >> 16)));
            }
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out NativeRect r);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
            [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
            [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int L,T,R,B;}
            readonly Action restore;
            readonly TextBlock alias=Txt("",20,Main,true);
            readonly TextBlock caption=Txt("Remaining",16,Sub);
            readonly TextBlock fiveValue=Txt("",20,Main,true), weekValue=Txt("",20,Main,true);
            readonly Border fiveBar=Box(null),weekBar=Box(null);
            readonly Border frame=Box(null,"#1D232B",18,0,"#506070");
            readonly Border glow=Box(null,"#35FF635A",18,0,"#FF897B");
            readonly Grid canvas=Cols(-1);
            IntPtr handle;
            Drawing.Point start,origin;
            bool pressed,dragging,lowFive,lowWeek;
            string previousAlias="";
            DateTime previousFive,previousWeek;
            public UsageWidget(Action onClick){
                restore=onClick;
                Title="ZENARA • Remaining usage";
                ShowInTaskbar=false;ShowActivated=false;Topmost=true;
                WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
                WindowStartupLocation=WindowStartupLocation.Manual;
                AllowsTransparency=true;Background=Brushes.Transparent;
                Width=PixelsWide;Height=PixelsHigh;
                FontFamily=new FontFamily("Segoe UI");
                TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
                UseLayoutRounding=false;
                Cursor=Cursors.Hand;
                canvas.Width=PixelsWide;canvas.Height=PixelsHigh;
                var heading=Cols(24,-1,0);
                var grip=V();
                for(int i=0;i<3;i++){
                    var a=Box(null,"#8597AC",2);var b=Box(null,"#8597AC",2);
                    a.Width=a.Height=b.Width=b.Height=4;
                    grip.Children.Add(H(a,Gap(b,4)));
                    if(i<2)grip.Children.Add(new Border{Height=4});
                }
                grip.VerticalAlignment=VerticalAlignment.Center;
                Cell(heading,grip,0);Cell(heading,Gap(alias,0,0,5),1);Cell(heading,caption,2);
                heading.Height=33;
                var stats=V(Gap(heading,19,9,18,6),Gap(Rule(),17,0,17,3),
                    UsageLine("5h",fiveBar,fiveValue),UsageLine("Week",weekBar,weekValue));
                frame.Child=stats;frame.BorderThickness=new Thickness(2);
                glow.Opacity=0;glow.IsHitTestVisible=false;glow.BorderThickness=new Thickness(4);
                canvas.Children.Add(frame);canvas.Children.Add(glow);
                Content=new Viewbox {Child=canvas,Stretch=Stretch.Fill};
                ToolTipService.SetInitialShowDelay(this,650);
                SourceInitialized+=(s,e)=>{handle=new WindowInteropHelper(this).Handle;Fit();};
                DpiChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(IsVisible){Fit();Constrain(false);}}));
                MouseLeftButtonDown+=BeginPointer;
                MouseMove+=MovePointer;
                MouseLeftButtonUp+=EndPointer;
                LostMouseCapture+=(s,e)=>{pressed=false;Cursor=Cursors.Hand;};
                MouseRightButtonUp+=(s,e)=>{if(!pressed){PlaceDefault();SavePosition();}e.Handled=true;};
                KeyDown+=(s,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space)restore();};
                IsVisibleChanged+=(s,e)=>{if(!IsVisible){glow.BeginAnimation(OpacityProperty,null);if(IsMouseCaptured)ReleaseMouseCapture();}};
            }
            static FrameworkElement UsageLine(string label,Border bar,TextBlock value){
                var g=Cols(63,-1,70);
                g.Height=45;
                value.TextAlignment=TextAlignment.Right;
                Cell(g,Txt(label,18,"#DCE5EF",true),0);
                Cell(g,bar,1);Cell(g,value,2);
                bar.Height=10;bar.VerticalAlignment=VerticalAlignment.Center;
                return Gap(g,18,0,18);
            }
            static void FillBar(Border bar,TextBlock label,Limit window,bool stale){
                bool missing=window==null || window.Used<0 || window.Past;
                double remaining=missing ? 0 : Math.Min(100,Math.Max(0,100-window.Used));
                string color=missing||stale?Sub:remaining<=5 ? "#FF887E" : remaining<=20 ? Gold : Green;
                var g=Cols(-remaining,-(100-remaining));
                if(remaining>0)Cell(g,Box(null,color,5),0);
                label.Text=missing ? "—":remaining.ToString("0.#")+"%";
                label.Foreground=B(color);
                bar.Child=Box(g,!missing && remaining<=5 && !stale ? "#61383D":"#3B4755",5);
            }
            static bool Low(Limit limit){return limit!=null && !limit.Past && limit.Used>=95;}
            public void Display(Profile p,bool stale){
                bool valid=p!=null && p.Issue=="";
                var five=valid?p.Five:null;
                var week=valid?p.Week:null;
                alias.Text=p==null?"No active account":p.Alias;
                caption.Text=stale?"Offline":p!=null && p.NeedsLogin?"Sign-in":valid?"Remaining":"No data";
                caption.Foreground=B(stale||!valid?Gold:Sub);
                FillBar(fiveBar,fiveValue,five,stale);
                FillBar(weekBar,weekValue,week,stale);
                bool a=Low(five),b=Low(week);
                frame.BorderBrush=B(!stale && (a||b)?"#B65C57":"#4A5869");
                if(!stale && valid){
                    bool changed=p.Alias!=previousAlias;
                    bool warn=(a && (changed || !lowFive || previousFive!=five.Reset)) ||
                              (b && (changed || !lowWeek || previousWeek!=week.Reset));
                    if(warn) {
                        // Five smooth one-second pulses. The readings stay fully legible.
                        var pulse=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(500)){
                            AutoReverse=true,RepeatBehavior=new RepeatBehavior(5),FillBehavior=FillBehavior.Stop,
                            EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}
                        };
                        glow.BeginAnimation(OpacityProperty,pulse);
                    } else if(!a && !b)glow.BeginAnimation(OpacityProperty,null);
                    lowFive=a;lowWeek=b;previousAlias=p.Alias;
                    previousFive=five.Reset;previousWeek=week.Reset;
                }
                string details=stale?"Last known usage. Retrying in a minute.":!valid ? (p==null?"Check the manager for accounts.":p.Issue) :
                    "5h left  "+fiveValue.Text+"   ·   "+TimeLabel(five)+"\nWeekly left  "+weekValue.Text+"   ·   "+TimeLabel(week);
                string tip=alias.Text+"\n"+details+"\nClick to open  ·  Drag to move  ·  Right-click to reset position";
                AutomationProperties.SetName(this,tip);
                ToolTip=new ToolTip{Content=Note(tip,Main,13),Background=B(Card),BorderBrush=B(Line),Padding=new Thickness(11),MaxWidth=370};
            }
            static string TimeLabel(Limit limit){
                return limit.Reset==DateTime.MinValue ? "No reset time":limit.Past?"Reset due":"Resets "+limit.Reset.ToString("ddd h:mm tt");
            }

            // Coordinates are physical screen pixels so the sample size also holds at 175% scaling.
            void Fit(){
                uint dpi=GetDpiForWindow(handle);
                if(dpi==0)dpi=96;
                Width=PixelsWide*96.0/dpi;Height=PixelsHigh*96.0/dpi;
            }
            public void PlaceAndShow(){
                if(handle==IntPtr.Zero)new WindowInteropHelper(this).EnsureHandle();
                int x,y;
                if(LoadPosition(out x,out y))Place(x,y);else PlaceDefault();
                Show();
                Fit();Constrain(false);
            }
            void PlaceDefault(){
                var area=Forms.Screen.PrimaryScreen.WorkingArea;
                Place(area.Right-PixelsWide-Inset,area.Bottom-PixelsHigh-Inset);
            }
            void Place(int x,int y){
                var center=new Drawing.Point(x+PixelsWide/2,y+PixelsHigh/2);
                var area=Forms.Screen.FromPoint(center).WorkingArea;
                x=Math.Max(area.Left,Math.Min(x,area.Right-PixelsWide));
                y=Math.Max(area.Top,Math.Min(y,area.Bottom-PixelsHigh));
                SetWindowPos(handle,TopmostWindow,x,y,PixelsWide,PixelsHigh,0x0010);
            }
            void Constrain(bool persist){
                NativeRect r;
                if(!GetWindowRect(handle,out r))return;
                Place(r.L,r.T);
                if(persist)SavePosition();
            }
            bool LoadPosition(out int x,out int y){
                x=y=0;
                try {
                    if(!File.Exists(positionFile))return false;
                    string[] saved=File.ReadAllText(positionFile).Split(',');
                    if(saved.Length!=2 || !int.TryParse(saved[0],out x) || !int.TryParse(saved[1],out y))return false;
                    var point=new Drawing.Point(x+PixelsWide/2,y+PixelsHigh/2);
                    return Forms.Screen.FromPoint(point).Bounds.Contains(point);
                } catch(Exception){return false;}
            }
            void SavePosition(){
                NativeRect r;
                if(!GetWindowRect(handle,out r))return;
                try {File.WriteAllText(positionFile,r.L+","+r.T);} catch(Exception){}
            }
            void BeginPointer(object sender,MouseButtonEventArgs e){
                NativeRect r;
                if(!GetWindowRect(handle,out r))return;
                start=PointerPosition();
                origin=new Drawing.Point(r.L,r.T);dragging=false;pressed=CaptureMouse();e.Handled=true;
            }
            void MovePointer(object sender,MouseEventArgs e){
                if(!pressed)return;
                var point=PointerPosition();
                int dx=point.X-start.X,dy=point.Y-start.Y;
                if(!dragging && Math.Abs(dx)<6 && Math.Abs(dy)<6)return;
                dragging=true;Cursor=Cursors.SizeAll;
                Place(origin.X+dx,origin.Y+dy);
            }
            void EndPointer(object sender,MouseButtonEventArgs e){
                if(!pressed)return;
                MovePointer(sender,e);
                pressed=false;ReleaseMouseCapture();e.Handled=true;
                if(dragging)Constrain(true);else restore();
            }
        }
    }
}
