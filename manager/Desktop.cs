using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace Paper {
    public partial class Manager {
        bool showAfterSwitch;
        delegate bool EnumCallback(IntPtr window,IntPtr extra);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback callback,IntPtr extra);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int capacity);

        // The topmost widget can be enumerated before the actual taskbar window.
        static IntPtr FindManagerWindow(Process process) {
            var handle=IntPtr.Zero;
            EnumWindows((w,x)=>{
                uint owner;
                GetWindowThreadProcessId(w,out owner);
                if(owner!=process.Id)return true;
                var title=new StringBuilder(128);
                GetWindowText(w,title,title.Capacity);
                if(title.ToString()!=TitleText)return true;
                handle=w;return false;
            },IntPtr.Zero);
            return handle;
        }
        void ShowChatGPT() {
            try {
                foreach(var app in Process.GetProcessesByName("ChatGPT"))using(app){
                    var handle=app.MainWindowHandle;
                    if(handle==IntPtr.Zero)continue;
                    if(IsIconic(handle))ShowWindow(handle,9);
                    if(SetForegroundWindow(handle))return;
                }
                // Activate the registered Windows app only. Its login stays under ChatGPT's control.
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                    @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App") {UseShellExecute=false});
            } catch(Exception) {Notice("Could not bring ChatGPT forward. Open it from Start to check the active account.",true);}
        }

        UsageWidget widget;
        DateTime nextWidgetCheck=DateTime.MaxValue;
        WindowState restoreTo=WindowState.Normal;
        bool polling;
        static readonly string WidgetPreference=Path.Combine(Switcher.Home,"widget.preference");
        bool floatInBackground=ReadWidgetPreference("minimized");
        bool shrinkWhenIdle=ReadWidgetPreference("full");
        readonly DispatcherTimer focusDelay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(320)};
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static bool ReadWidgetPreference(string disabled){
            try{return !File.Exists(WidgetPreference) || !File.ReadAllLines(WidgetPreference).Any(x=>x.Trim()==disabled);}
            catch(Exception){return true;}
        }
        void SetWidgetPreference(bool background){
            floatInBackground=background;
            UpdateWidgetVisibility();
            SaveWidgetPreferences(background?"Widget visible when ZENARA is in the background.":"Widget visible only when minimized.");
        }
        void SetIdlePreference(bool shrink){
            shrinkWhenIdle=shrink;
            if(widget!=null)widget.SetShrinkWhenIdle(shrink);
            SaveWidgetPreferences(shrink?"Widget shrinks after 1.5 seconds.":"Full usage bars stay visible.");
        }
        void SaveWidgetPreferences(string message){
            try{
                string mode=floatInBackground?"background":"minimized";
                File.WriteAllText(WidgetPreference,shrinkWhenIdle?mode:mode+Environment.NewLine+"full");
                Notice(message);
            } catch(Exception){Notice("Widget preference changed for this session only.",true);}
        }
        internal static bool WantsWidget(bool minimized,bool background,bool active,bool dialog){
            return minimized || (background && !active && !dialog);
        }
        bool OwnDialogInFront(){
            if(!IsEnabled)return true;
            var foreground=GetForegroundWindow();
            if(foreground==IntPtr.Zero)return false;
            if(widget!=null && widget.IsVisible && foreground==new WindowInteropHelper(widget).Handle)return false;
            uint pid;
            GetWindowThreadProcessId(foreground,out pid);
            using(var self=Process.GetCurrentProcess())return pid==self.Id;
        }
        void SetupWidget(){
            focusDelay.Tick+=(s,e)=>{focusDelay.Stop();UpdateWidgetVisibility();};
            Activated+=(s,e)=>{focusDelay.Stop();UpdateWidgetVisibility();};
            Deactivated+=(s,e)=>{
                if(closing)return;
                focusDelay.Stop();focusDelay.Start();
            };
        }
        void UpdateWidgetVisibility() {
            if(closing || (mode==DisplayMode.Manager && !IsLoaded))return;
            if(mode==DisplayMode.Tray){
                if(widget!=null && widget.IsVisible)widget.Hide();
                return;
            }
            bool minimized=mode==DisplayMode.Widget || WindowState==WindowState.Minimized;
            if(!minimized)restoreTo=WindowState;
            bool ownDialog=!minimized && !IsActive && floatInBackground && OwnDialogInFront();
            if(!WantsWidget(minimized,floatInBackground,IsActive,ownDialog)) {
                if(widget!=null && widget.IsVisible)widget.Hide();
                return;
            }
            if(widget!=null && widget.IsVisible)return;
            if(widget==null){
                widget=new UsageWidget(RestoreManager);
                widget.SetShrinkWhenIdle(shrinkWhenIdle);
            }
            widget.PlaceAndShow();
            widget.Display(Current,false);
            if(nextWidgetCheck==DateTime.MaxValue)nextWidgetCheck=DateTime.Now;
            if(initialized && !busy && DateTime.Now>=nextWidgetCheck)CheckWidget();
        }
        void RestoreManager() {
            if(closing || !IsEnabled)return;
            mode=DisplayMode.Manager;
            if(widget!=null && widget.IsVisible)widget.Hide();
            if(WindowState==WindowState.Minimized)WindowState=restoreTo;
            if(!IsVisible)Show();
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
        }
        async void CheckWidget() {
            // Paper status uses its own marker. If it disagrees with the selected
            // workspace, use the matched row from the refreshed account list.
            if(polling || closing || widget==null || !widget.IsVisible)return;
            polling=true;
            nextWidgetCheck=DateTime.Now.AddMinutes(1);
            var prior=updated;
            try {
                if(Aligned && authStamp==LiveAccount.Stamp) {
                    var r=await Switcher.Run("--json","status","--force");
                    if(closing || busy || updated!=prior)return;
                    if(r.Code==0){
                        var latest=Profile.From(r.Json());
                        var match=LiveAccount.Resolve(profiles);
                        if(match!=null && match.Active && latest.Alias==match.Alias && latest.Issue==""
                            && LiveAccount.Match(profiles,latest.Email,latest.Workspace)==match){
                            match.Five=latest.Five;match.Week=latest.Week;match.Fetched=latest.Fetched;
                            match.Issue="";match.NeedsLogin=false;match.Cards=latest.Cards;
                            if(page==Accounts || page==Usage || page==Manage)Draw();
                            if(widget.IsVisible)widget.Display(match,false);
                            return;
                        }
                    }
                }
                var list=await Switcher.Run("--json","list","--force");
                if(closing || busy || updated!=prior)return;
                list.Check();ApplyAccounts(list.Json());
            } catch(Exception) {
                if(!closing && widget.IsVisible && prior==updated)widget.Display(Current,true);
            } finally {
                polling=false;
            }
        }
    }
}
