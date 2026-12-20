using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Controls;

namespace Paper {
    // The shortcut itself is the preference. Never add it on install or on launch.
    internal static class StartupShortcut {
        internal const string Argument="--start-minimized";
        static readonly string Target=typeof(StartupShortcut).Assembly.Location;

        internal static string UserLink() {
            var folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);
            if(string.IsNullOrEmpty(folder))throw new DirectoryNotFoundException();
            return Path.Combine(folder,"ZENARA Usage Monitor.lnk");
        }

        internal static bool Enabled(string path) {
            if(!File.Exists(path))return false;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            WithShortcut(path,link=>{
                // Do not overwrite or remove a shortcut created for a different program or launch mode.
                if(!string.Equals((string)link.TargetPath,Target,StringComparison.OrdinalIgnoreCase)
                    || (string)link.Arguments!=Argument)throw new IOException();
            });
            return true;
        }

        internal static void SetEnabled(string path,bool enable) {
            if(Enabled(path)==enable)return;
            if(enable) {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                WithShortcut(path,link=>{
                    link.TargetPath=Target;
                    link.Arguments=Argument;
                    link.Description="Start ZENARA Usage Monitor with only the floating widget";
                    link.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    link.IconLocation=Path.Combine(Switcher.Home,"Zenara.ico")+",0";
                    link.WindowStyle=7; // Minimized without taking focus.
                    link.Save();
                });
            } else {
                File.Delete(path);
            }
            if(Enabled(path)!=enable)throw new IOException();
        }

        static void WithShortcut(string path,Action<dynamic> action) {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            try {
                dynamic link=shell.CreateShortcut(path);
                try {action(link);}
                finally {Marshal.ReleaseComObject(link);}
            } finally {Marshal.ReleaseComObject(shell);}
        }
    }

    public partial class Manager {
        CheckBox StartupToggle() {
            const string label="Start ZENARA when I sign in to Windows";
            try {
                var path=StartupShortcut.UserLink();
                bool enabled=StartupShortcut.Enabled(path);
                CheckBox toggle=null;
                toggle=Check(label,enabled,value=>{
                    try {
                        StartupShortcut.SetEnabled(path,value);
                        enabled=value;
                        Notice(value?"ZENARA will start minimized at Windows sign-in.":"Start at sign-in is off.");
                    } catch(Exception) {
                        toggle.IsChecked=enabled;
                        Notice("Could not change startup. Check the ZENARA shortcut in your Windows Startup folder.",true);
                    }
                });
                return toggle;
            } catch(Exception) {
                var disabled=Check(label,false,x=>{});
                disabled.IsEnabled=false;
                disabled.Content=label+" (check your Startup folder)";
                return disabled;
            }
        }
    }
}
