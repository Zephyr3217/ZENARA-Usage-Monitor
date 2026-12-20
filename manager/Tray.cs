using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Paper {
    public partial class Manager {
        enum DisplayMode { Manager, Widget, Tray }
        DisplayMode mode;
        bool exitRequested,endingSession;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip trayMenu;
        Drawing.Icon trayImage;

        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr w,IntPtr l);
        static readonly uint openMessage=RegisterWindowMessage("ZENARA.UsageMonitor.OpenManager.1");

        async void StartManager(bool minimized){
            // Keep a native target for the regular shortcut even before the first Show().
            var hwnd=new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(hwnd).AddHook(HandleOpenRequest);
            SetupTray();
            if(minimized && tray!=null)Park(true);
            else Show();
            initialized=true;
            await Refresh(false);
            if(closing)return;
            UpdateWidgetVisibility();
            clock.Start();
        }
        IntPtr HandleOpenRequest(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled){
            if(openMessage!=0 && message==openMessage){
                handled=true;
                Dispatcher.BeginInvoke(new Action(RestoreManager));
            }
            return IntPtr.Zero;
        }
        void SetupTray(){
            try{
                trayImage=new Drawing.Icon(Path.Combine(Switcher.Home,"Zenara.ico"),Forms.SystemInformation.SmallIconSize);
                trayMenu=new Forms.ContextMenuStrip {ShowImageMargin=false};
                trayMenu.Items.Add("Open ZENARA",null,(s,e)=>RestoreManager());
                trayMenu.Items.Add("Show floating widget",null,(s,e)=>Park(true));
                trayMenu.Items.Add("Hide widget",null,(s,e)=>Park(false));
                trayMenu.Items.Add(new Forms.ToolStripSeparator());
                trayMenu.Items.Add("Exit ZENARA",null,(s,e)=>Dispatcher.BeginInvoke(new Action(ExitZenara)));
                trayMenu.Opening+=(s,e)=>{
                    trayMenu.Items[1].Enabled=mode!=DisplayMode.Widget;
                    trayMenu.Items[2].Enabled=mode!=DisplayMode.Tray;
                };
                tray=new Forms.NotifyIcon {Text=TitleText,Icon=trayImage,ContextMenuStrip=trayMenu};
                tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)RestoreManager();};
                tray.Visible=true;
            }catch(Exception){
                // Never hide the only way to reach the manager if a tray icon cannot be made.
                DisposeTray();
            }
        }
        void DisposeTray(){
            if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
            if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
            if(trayImage!=null){trayImage.Dispose();trayImage=null;}
        }
        void Park(bool showWidget){
            if(closing || tray==null || !IsEnabled)return;
            if(mode==DisplayMode.Manager && WindowState!=WindowState.Minimized)restoreTo=WindowState;
            mode=showWidget?DisplayMode.Widget:DisplayMode.Tray;
            if(IsVisible)Hide();
            focusDelay.Stop();
            UpdateWidgetVisibility();
        }
        bool ConfirmExit(){
            if(mutating || watching)RestoreManager();
            if(mutating){Notice("Please wait for this action to finish before exiting.",true);return false;}
            return !watching || Dialog("Stop monitoring?","Exiting ZENARA stops automatic checks. Close to the tray to keep monitoring.","Stop and exit");
        }
        void ExitZenara(){
            if(closing || !IsEnabled || !ConfirmExit())return;
            exitRequested=true;
            Close();
        }
    }
}
