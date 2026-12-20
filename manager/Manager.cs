using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

[assembly: AssemblyTitle("ZENARA Usage Monitor")]
[assembly: AssemblyProduct("ZENARA Usage Monitor")]
[assembly: AssemblyDescription("ZENARA Usage Monitor")]
namespace Paper {
    static class Program {
        [STAThread] public static void Main(string[] args) {
            Manager.RunManager(args.Contains(StartupShortcut.Argument,StringComparer.OrdinalIgnoreCase));
        }
    }
    public partial class Manager : Window {
        const string TitleText="ZENARA Usage Monitor";
        const string Accounts="Accounts", Usage="Usage & resets", Auto="Auto switch", Launch="Launch Codex",
                     Manage="Manage profiles", Archive="Archive", Providers="Providers", History="Activity", Tools="Diagnostics";
        readonly string[] pages={Accounts,Usage,Auto,Launch,Manage,Archive,Providers,History,Tools};
        readonly string[] icons={"\uE716","\uE9D9","\uE8AB","\uE756","\uE77B","\uE7B8","\uE968","\uE81C","\uE90F"};
        string page=Accounts, selection="", version=Switcher.Version;
        List<Profile> profiles=new List<Profile>();
        Profile Current { get { return profiles.FirstOrDefault(p=>p.Active); } }
        Profile Selected { get { return profiles.FirstOrDefault(p=>p.Alias==selection) ?? Current ?? profiles.FirstOrDefault(); } }
        readonly List<Tuple<string,string,bool>> events=new List<Tuple<string,string,bool>>();
        bool busy, loaded, compact, initialized, closing;
        DateTime updated;
        readonly Border sidebar=Box(null,Side), body=Box(null,Bg);
        readonly TextBlock status=Txt("Loading accounts…",12,Sub), lastCheck=Txt("",12,Sub);
        readonly TextBox search=Input();
        readonly DispatcherTimer clock=new DispatcherTimer();
        readonly Grid root=Cols(200,-1);
        bool live, loadError;
        DateTime nextUsage=DateTime.MaxValue;
        FrameworkElement LiveToggle(){
            var control=Check("Live usage",live,x=>{
                live=x;nextUsage=live ? DateTime.Now.AddMinutes(1):DateTime.MaxValue;
                Notice(live?"Live usage enabled. Checking every minute while viewing accounts or usage.":"Live usage paused.");
            });
            control.VerticalAlignment=VerticalAlignment.Center;
            control.ToolTip="Check usage every minute on Accounts and Usage & resets. This never switches accounts.";
            return Gap(control,0,0,16);
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);

        public static void RunManager(bool minimized=false) {
            bool first;
            using(var mutex=new Mutex(true,@"Local\PaperCodexSwitcher.WindowsManager",out first)) {
                if(!first) {
                    // A delayed sign-in launch must leave an existing window alone.
                    if(minimized)return;
                    using(var proc=Process.GetCurrentProcess())
                        foreach(var other in Process.GetProcessesByName(proc.ProcessName)) using(other) {
                            var hwnd=FindManagerWindow(other);
                            if(hwnd==IntPtr.Zero || other.Id==proc.Id || other.SessionId!=proc.SessionId)continue;
                            AllowSetForegroundWindow(other.Id);
                            if(openMessage!=0)PostMessage(hwnd,openMessage,IntPtr.Zero,IntPtr.Zero);
                            break;
                        }
                    return;
                }
                var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                try {
                    using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                        app.Resources=(ResourceDictionary)XamlReader.Load(stream);
                    var manager=new Manager();
                    app.MainWindow=manager;
                    app.SessionEnding+=(s,e)=>manager.endingSession=true;
                    app.Startup+=(s,e)=>manager.StartManager(minimized);
                    app.Run();
                } catch(Exception ex) {
                    MessageBox.Show("ZENARA could not open the manager (" + ex.GetType().Name + ").", TitleText);
                }
            }
        }

        public Manager() {
            var area=SystemParameters.WorkArea;
            Title=TitleText;
            Width=Math.Min(area.Width,1160); Height=Math.Min(area.Height,762);
            MinWidth=Math.Min(870,area.Width); MinHeight=Math.Min(555,area.Height);
            Background=B(Side);Foreground=B(Main);FontFamily=new FontFamily("Segoe UI");FontSize=14;
            UseLayoutRounding=true;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            Icon=BitmapFrame.Create(new Uri(Path.Combine(Switcher.Home,"Zenara.ico")));
            WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=52,ResizeBorderThickness=new Thickness(6),
                CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
            var all=new DockPanel {Background=B(Side)};
            var header=TitleBar();
            DockPanel.SetDock(header,Dock.Top);all.Children.Add(header);
            Cell(root,sidebar,0);
            var work=new DockPanel();
            var foot=Box(Pair(Gap(status,0,0,12),lastCheck),"#1B1F24");
            foot.BorderThickness=new Thickness(0,1,0,0);foot.BorderBrush=B(Line);
            foot.Padding=new Thickness(24,0,24,0);foot.Height=35;
            DockPanel.SetDock(foot,Dock.Bottom);work.Children.Add(foot);
            work.Children.Add(body);
            Cell(root,Box(work,Bg,8,0,Line),1);
            all.Children.Add(root);
            Content=all;
            compact=Width<1020;
            Draw();
            SetupWidget();
            Loaded+=(s,e)=>UpdateWidgetVisibility();
            SizeChanged+=(s,e)=>{ if(compact!=(ActualWidth<1020)){compact=ActualWidth<1020;DrawNav();} };
            StateChanged+=(s,e)=>{
                if(WindowState==WindowState.Minimized && tray!=null){
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(!closing && IsVisible && WindowState==WindowState.Minimized)Park(true);
                    }));
                }
                UpdateWidgetVisibility();
                all.Margin=WindowState==WindowState.Maximized ? new Thickness(7) : new Thickness(0);
                maxIcon.Text=WindowState==WindowState.Maximized ? "\uE923" : "\uE922";
            };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.F5){e.Handled=true;Reload();}
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;search.Focus();search.SelectAll();}
                if(e.Key==Key.Escape && search.IsKeyboardFocused){search.Clear();Keyboard.ClearFocus();}
            };
            clock.Interval=TimeSpan.FromSeconds(1);
            clock.Tick+=(s,e)=>Tick();
            Closing+=(s,e)=>{
                if(closing)return;
                if(!endingSession && !exitRequested && tray!=null){
                    e.Cancel=true;
                    Dispatcher.BeginInvoke(new Action(()=>Park(true)));
                    return;
                }
                if(!endingSession && !exitRequested && !ConfirmExit()){e.Cancel=true;return;}
                closing=true;clock.Stop();focusDelay.Stop();watching=false;
                if(widget!=null)widget.Close();
            };
            Closed+=(s,e)=>DisposeTray();
        }

        TextBlock maxIcon;
        FrameworkElement TitleBar() {
            var bar=Cols(-1,0,-1);
            bar.Height=57;
            // Window.Icon is a multi-resolution ICO. An Image would otherwise take
            // the first (16 px) frame and stretch it across the high-DPI title bar.
            var iconSet=BitmapDecoder.Create(new Uri(Path.Combine(Switcher.Home,"Zenara.ico")),
                BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var logo=new Image {Source=iconSet.Frames.OrderByDescending(f=>f.PixelWidth).First(),
                Width=26,Height=26,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
            Cell(bar,Gap(H(logo,Gap(Txt(TitleText,14,Main,true),11)),17),0);
            var lens=Gap(Glyph("\uE721",15,Sub),13,0,11);
            var center=Cols(0,-1,0);
            Cell(center,lens,0);
            search.Background=B(Clear);search.BorderThickness=new Thickness(0);search.Padding=new Thickness(0);
            search.Height=32;search.MaxLength=120;
            System.Windows.Automation.AutomationProperties.SetName(search,"Search accounts or plans");
            var hint=Cell(center,Txt("Search accounts or plans",13,Sub),1);
            hint.IsHitTestVisible=false;
            Cell(center,search,1);
            var clear=IconButton("Clear search","\uE711",()=>search.Clear());
            clear.Height=29;clear.Visibility=Visibility.Collapsed;
            var shortcut=Gap(Txt("Ctrl + F",12,Sub),4,0,11);
            Cell(center,shortcut,2);Cell(center,clear,2);
            var searchBox=Cell(bar,Box(center,"#282E35",6,0,"#383F48"),1);
            searchBox.Width=Width<965 ? 322:394;searchBox.Height=34;searchBox.VerticalAlignment=VerticalAlignment.Center;
            SizeChanged+=(s,e)=>searchBox.Width=ActualWidth<965 ? 322:394;
            WindowChrome.SetIsHitTestVisibleInChrome(searchBox,true);
            searchBox.MouseLeftButtonDown+=(s,e)=>search.Focus();
            search.GotKeyboardFocus+=(s,e)=>searchBox.BorderBrush=B(Blue);
            search.LostKeyboardFocus+=(s,e)=>searchBox.BorderBrush=B("#383F48");
            search.TextChanged+=(s,e)=>{
                bool on=search.Text.Length>0;
                hint.Visibility=shortcut.Visibility=on ? Visibility.Collapsed:Visibility.Visible;
                clear.Visibility=on ? Visibility.Visible:Visibility.Collapsed;
                if(on)page=Accounts;
                if(page==Accounts)Draw();
            };
            var min=IconButton("Minimize","\uE921",()=>SystemCommands.MinimizeWindow(this));
            var max=IconButton("Maximize or restore","\uE922",()=>{if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);});
            var close=IconButton("Close to tray and keep widget visible","\uE8BB",Close);
            var buttons=Cell(bar,H(min,max,close),2);
            buttons.HorizontalAlignment=HorizontalAlignment.Right;buttons.VerticalAlignment=VerticalAlignment.Top;
            WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
            foreach(Button b in buttons.Children){b.Width=46;b.Height=38;((TextBlock)((StackPanel)b.Content).Children[0]).FontSize=11;}
            maxIcon=(TextBlock)((StackPanel)max.Content).Children[0];
            close.MouseEnter+=(s,e)=>close.Background=B("#B82432");
            close.MouseLeave+=(s,e)=>close.Background=B(Clear);
            return bar;
        }

        void DrawNav() {
            root.ColumnDefinitions[0].Width=new GridLength(compact ? 66:199);
            var nav=new DockPanel();
            var active=Current;
            var selected=ButtonFor("Current account",()=>{if(Current!=null) selection=Current.Alias;Go(Usage);},"","flat");
            selected.ToolTip=active==null ? "No active account":active.Alias;
            selected.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            selected.Height=62;
            var indicator=Glyph("\uE77B",17,Blue);
            selected.Content=compact ? (object)indicator:Pair(Gap(V(Txt("Active account",12,Sub),Gap(Txt(active==null ? "—":active.Alias,14,Main,true),0,3)),5,0,6),indicator);
            var bottom=Gap(V(Rule(),Gap(selected,0,6)),9,0,9,9);
            DockPanel.SetDock(bottom,Dock.Bottom);nav.Children.Add(bottom);
            var links=V();
            for(int i=0;i<pages.Length;i++){
                string name=pages[i];
                bool on=page==name;
                if(i==4 || i==7)links.Children.Add(Gap(Rule(),11,11,11,11));
                var b=ButtonFor(name,()=>Go(name),"","flat");
                b.Background=B(on ? "#303841":Clear);b.Height=43;b.Padding=new Thickness(0);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var inner=Cols(3,compact ? 47:46,-1);
                var strip=Cell(inner,Box(null,on ? Blue:Clear,2),0);strip.Height=21;
                Cell(inner,Glyph(icons[i],17,on ? Blue:Main),1);
                if(!compact)Cell(inner,Txt(name,14,Main,on),2);
                if(name==Auto && watching) {
                    var dot=Cell(inner,Box(null,dry ? Gold:Green,5),2);dot.Width=dot.Height=7;
                    dot.HorizontalAlignment=HorizontalAlignment.Right;dot.Margin=new Thickness(0,0,9,0);
                }
                b.Content=inner;
                if(compact)b.ToolTip=name;
                links.Children.Add(Gap(b,0,1,0,1));
            }
            nav.Children.Add(Scroll(Gap(links,8,6,8,6)));sidebar.Child=nav;
        }

        void Go(string name) {
            page=name;
            if(name!=Accounts && search.Text.Length!=0)search.Clear();
            Draw();
            if(name==Archive || name==Providers || name==Tools)Reload();
        }
        void Draw() {
            if(closing)return;
            DrawNav();
            switch(page) {
                case Accounts: DrawAccounts();break;
                case Usage: DrawUsage();break;
                case Auto: DrawAuto();break;
                case Launch: DrawLaunch();break;
                case Manage: DrawManage();break;
                case Archive: DrawArchive();break;
                case Providers: DrawProviders();break;
                case History: DrawHistory();break;
                case Tools: DrawTools();break;
            }
        }
        void Page(UIElement content, UIElement actions=null,string count="",bool custom=false) {
            var head=H(Txt(page,22,Main,true),count=="" ? null:Gap(Badge(count,Sub,"#30353C"),10,2));
            var toolbar=Gap(Pair(head,actions ?? H()),24,0,24);
            toolbar.Height=74;
            var dock=new DockPanel();
            DockPanel.SetDock(toolbar,Dock.Top);dock.Children.Add(toolbar);
            dock.Children.Add(custom ? content : Scroll(Gap((FrameworkElement)content,24,0,24,14)));
            body.Child=dock;
        }
        void Notice(string message,bool error=false,bool add=true) {
            status.Text=message;status.ToolTip=message;status.Foreground=B(error ? Gold:Sub);
            if(add) {
                events.Insert(0,Tuple.Create(DateTime.Now.ToString("h:mm:ss tt"),message,error));
                if(events.Count>150)events.RemoveAt(events.Count-1);
                if(page==History)DrawHistory();
            }
        }
        bool mutating;
        async Task Job(string label,Func<Task> run,bool changes=false) {
            if(busy){Notice("An action is already running. Please wait.",true,false);return;}
            busy=true;mutating=changes;Notice(label+"…",false,false);
            string startPage=page;
            try {await run();}
            catch(Exception e) {
                if(!loaded && label=="Checking accounts"){loadError=true;Draw();}
                Notice(label+" failed. "+ (e is ApplicationException ? e.Message : "Could not complete the request. Try again."),true);
            } finally {
                busy=mutating=false;
                if(startPage!=page && (page==Archive || page==Providers || page==Tools)) Reload();
            }
        }
        async Task ReadAccounts(bool force) {
            var r=await (force ? Switcher.Run("--json","list","--force") : Switcher.Run("--json","list"));r.Check();
            ApplyAccounts(r.Json());
        }
        Task Refresh(bool force) {
            return Job("Checking accounts",async ()=>{
                await ReadAccounts(force);
                int issues=profiles.Count(p=>p.NeedsLogin);
                string count=profiles.Count+" saved "+(profiles.Count==1?"account":"accounts");
                Notice(count+(issues==0 ? "":"   ·   "+issues+" with a sign-in issue")+(profiles.Count>0 && !Aligned?"   ·   "+Mismatch:""),issues>0||Current==null);
            });
        }
        async void Reload(){
            if(page==Archive)await ReadArchive();
            else if(page==Providers)await ReadProviders();
            else if(page==Tools)await Doctor();
            else await Refresh(true);
        }
        Button RefreshButton() { var b=ButtonFor("Refresh",Reload,"\uE72C","flat");b.ToolTip="Refresh now (F5)";return b; }
        void DrawHistory() {
            var list=V(Gap(Note("Actions in this window. History clears when you close the manager."),0,0,0,16));
            foreach(var e in events) {
                var g=Cols(107,-1);Cell(g,Txt(e.Item1,12,Sub),0);Cell(g,Note(e.Item2,e.Item3 ? Gold:Main,14),1);
                list.Children.Add(Gap(g,0,12,0,12));list.Children.Add(Rule());
            }
            Page(list,ButtonFor("Clear activity",()=>{events.Clear();DrawHistory();},"\uE894","flat"));
        }
    }
}
