using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Controls;

namespace Paper {
    // Keep the Startup folder preference from earlier builds until the user turns it off.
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

    // One visible Task Scheduler entry, limited to this interactive user. No password or elevation.
    internal static class SignInTask {
        const int Interactive=3, Logon=9, Execute=0, CreateOnly=2;
        internal const string Description="Start ZENARA Usage Monitor in widget mode when this user signs in to Windows.";
        static readonly string Target=typeof(SignInTask).Assembly.Location;
        static readonly string User=WindowsIdentity.GetCurrent().Name;
        static readonly SecurityIdentifier Sid=WindowsIdentity.GetCurrent().User;
        static readonly string Name="ZENARA Usage Monitor - "+Sid.Value;

        static bool IsUser(string account){
            if(string.IsNullOrEmpty(account))return false;
            if(account==Sid.Value || string.Equals(account,User,StringComparison.OrdinalIgnoreCase))return true;
            return Sid.Equals(new NTAccount(account).Translate(typeof(SecurityIdentifier)));
        }
        internal static bool Owns(dynamic definition){
            if(definition.RegistrationInfo.Description!=Description ||
               definition.Actions.Count!=1 || definition.Triggers.Count!=1 ||
               definition.Principal.LogonType!=Interactive || definition.Principal.RunLevel!=0 ||
               !IsUser((string)definition.Principal.UserId))return false;
            dynamic trigger=definition.Triggers.Item(1), action=definition.Actions.Item(1);
            return trigger.Type==Logon && IsUser((string)trigger.UserId) && action.Type==Execute &&
                string.Equals((string)action.Path,Target,StringComparison.OrdinalIgnoreCase) &&
                action.Arguments==StartupShortcut.Argument;
        }
        internal static void Configure(dynamic definition){
            definition.RegistrationInfo.Description=Description;
            definition.Principal.UserId=User;
            definition.Principal.LogonType=Interactive;
            definition.Principal.RunLevel=0;
            dynamic options=definition.Settings;
            options.DisallowStartIfOnBatteries=false;
            options.StopIfGoingOnBatteries=false;
            options.ExecutionTimeLimit="PT0S";
            options.MultipleInstances=2; // Ignore another trigger while this instance runs.
            options.StartWhenAvailable=true;
            dynamic trigger=definition.Triggers.Create(Logon);
            trigger.UserId=User;
            trigger.Delay="PT5S";
            dynamic action=definition.Actions.Create(Execute);
            action.Path=Target;
            action.Arguments=StartupShortcut.Argument;
            action.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        // A null request only inspects the existing registration. Never write at app launch.
        internal static bool Update(bool? requested){
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            try{
                service.Connect();
                dynamic folder=service.GetFolder(@"\");
                dynamic task=null;
                try{task=folder.GetTask(Name);}
                catch(Exception ex) {
                    if(ex.HResult!=unchecked((int)0x80070002))throw;
                }
                if(task!=null && !Owns(task.Definition))throw new IOException();
                if(requested==false){
                    if(task!=null)folder.DeleteTask(Name,0);
                    return false;
                }
                if(requested==true){
                    if(task==null){
                        dynamic definition=service.NewTask(0);
                        Configure(definition);
                        task=folder.RegisterTaskDefinition(Name,definition,CreateOnly,User,null,Interactive,null);
                    }else if(!task.Enabled)task.Enabled=true;
                }
                return task!=null && task.Enabled && task.Definition.Triggers.Item(1).Enabled;
            }finally{Marshal.ReleaseComObject(service);}
        }
    }

    public partial class Manager {
        CheckBox StartupToggle() {
            const string label="Start ZENARA when I sign in to Windows";
            try {
                var path=StartupShortcut.UserLink();
                bool enabled=StartupShortcut.Enabled(path) || SignInTask.Update(null);
                CheckBox toggle=null;
                toggle=Check(label,enabled,value=>{
                    try {
                        bool legacy=StartupShortcut.Enabled(path);
                        if(SignInTask.Update(value)!=value)throw new IOException();
                        if(legacy)StartupShortcut.SetEnabled(path,false);
                        enabled=value;
                        Notice(value?"ZENARA will start minimized at Windows sign-in.":"Start at sign-in is off.");
                    } catch(Exception) {
                        toggle.IsChecked=enabled;
                        Notice("Could not change startup. Check ZENARA in Task Scheduler and the Windows Startup folder.",true);
                    }
                });
                return toggle;
            } catch(Exception) {
                var disabled=Check(label,false,x=>{});
                disabled.IsEnabled=false;
                disabled.Content=label+" (check Task Scheduler or Startup)";
                return disabled;
            }
        }
    }
}
