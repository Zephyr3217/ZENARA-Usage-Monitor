using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Paper {
    public partial class Manager {
        bool watching, dry, toast, prefer;
        string threshold="90", margin="10", interval="60", cooldown="300", days="7";
        string latest="No checks yet";
        DateTime nextCheck=DateTime.MaxValue;
        DateTime nextMinute=DateTime.MinValue;
        TextBlock countdown;
        int every, delay;
        void Tick() {
            if(!initialized || closing || !IsEnabled)return;
            CheckWorkspaceChange();
            var now=DateTime.Now;
            if(watching){
                if(countdown!=null)countdown.Text=now>=nextCheck?"Checking…":"Next check in "+Math.Ceiling((nextCheck-now).TotalSeconds)+"s";
                if(!busy && !polling && now>=nextCheck)RunCheck(false);
            }
            if(mode==DisplayMode.Tray)return;
            if(!focusDelay.IsEnabled && !IsActive && (widget==null || !widget.IsVisible) && (floatInBackground || mode==DisplayMode.Widget))
                UpdateWidgetVisibility();
            bool floated=widget!=null && widget.IsVisible;
            if(floated && !busy && now>=nextWidgetCheck)CheckWidget();
            if(mode==DisplayMode.Widget || WindowState==WindowState.Minimized)return;
            if(live && !busy && !polling && now>=nextUsage && (page==Accounts||page==Usage)){
                nextUsage=now.AddMinutes(1);
                Reload();
            }
            if(now>=nextMinute){
                nextMinute=now.AddSeconds(60-now.Second);
                if(page==Accounts && !search.IsKeyboardFocused && !IsMouseOver)DrawAccounts();
                if(page==Usage && !IsMouseOver)DrawUsage();
            }
        }
        StackPanel Parameter(string label,string value,Action<string> changed,double width=125){
            var edit=Input(value,width);edit.MaxLength=6;edit.IsEnabled=!watching;
            edit.TextChanged+=(s,e)=>changed(edit.Text.Trim());
            return Field(label,edit);
        }
        void DrawAuto(){
            countdown=Txt(watching?"Monitoring":"Stopped",13,watching?Green:Sub);
            var controls=H(ButtonFor("Preview once",()=>RunCheck(true),"\uE9D9"),
                Gap(ButtonFor(watching?"Stop":"Start monitoring",ToggleWatch,watching?"\uE71A":"\uE768",watching?"danger":"primary"),9));
            ((Button)controls.Children[0]).IsEnabled=!watching;
            var settings=H(
                Parameter("Threshold (%)",threshold,x=>threshold=x),
                Gap(Parameter("Margin (points)",margin,x=>margin=x),16),
                Gap(Parameter("Interval (sec)",interval,x=>interval=x),16),
                Gap(Parameter("Cooldown (sec)",cooldown,x=>cooldown=x),16));
            var options=V(
                Check("Preview only  ·  Never switch accounts",dry,x=>dry=x),
                Check("Show Windows notifications",toast,x=>toast=x),
                H(Check("Prefer plans ending within",prefer,x=>prefer=x),Gap(DayInput(),12,0,8),Txt("days",13,Sub)));
            options.IsEnabled=!watching;
            Page(V(
                CardOf(Pair(Txt(watching?(dry?"Preview running":"Monitoring active"):"Automatic switching is off",16,Main,true),countdown),
                    Gap(Note(latest),0,8)),
                !Aligned ? AlignmentCard() : CardOf(Row("Workspace sync","Following "+Current.Alias+" · Changes in the local Codex workspace are detected automatically.",Badge("Synced",Green,"#193B34"))),
                CardOf(Txt("Switching rules",16,Main,true),
                    Gap(Note("When 5-hour or weekly usage reaches the threshold, Paper looks for an account with at least the chosen margin of extra headroom."),0,6),
                    Gap(settings,0,16),Gap(Rule(),0,18,0,13),options),
                Note("Checks continue in the system tray. Use Stop or Exit ZENARA to end monitoring. A switch affects new sessions and can restart the Codex app server.")),controls);
        }
        TextBox DayInput(){
            var t=Input(days,56);t.MaxLength=4;t.TextChanged+=(s,e)=>days=t.Text.Trim();return t;
        }
        bool ValidRules(){
            int t,m,d;
            bool ok=int.TryParse(threshold,out t)&& t>0&&t<=100&&int.TryParse(margin,out m)&&m>=0&&m<=100
                &&int.TryParse(interval,out every)&&every>=1&&every<=86400&&int.TryParse(cooldown,out delay)&&delay>=0&&delay<=86400
                &&(!prefer || (int.TryParse(days,out d)&&d>=1&&d<=9999));
            if(!ok)Notice("Use whole numbers. Threshold 1–100, margin 0–100, interval 1–86400, cooldown 0–86400 and days 1–9999.",true);
            return ok;
        }
        void ToggleWatch(){
            if(watching){
                watching=false;nextCheck=DateTime.MaxValue;
                Notice("Monitoring stopped."+(busy?" An in-progress check can still finish.":""));Draw();return;
            }
            if(busy){Notice("Wait for the current action to finish.",true);return;}
            if(!ValidRules())return;
            if(!dry && !Dialog("Start automatic switching?","Paper can change the active sign-in for new Codex sessions at "+threshold+"% usage."+
                (prefer?" It may also switch early for expiring plans.":"")+" A switch may restart the Codex app server.","Start"))return;
            watching=true;nextCheck=DateTime.Now;Draw(); RunCheck(false);
        }
        string[] AutoArguments(bool preview){
            var args=new List<string>{"--json","auto","--once","--threshold",threshold,"--margin",margin,"--interval",interval,"--cooldown",cooldown};
            if(preview||dry)args.Add("--dry-run");
            if(prefer){args.Add("--prefer-expiring");args.Add(days);}
            if(toast && !preview)args.Add("--toast");
            return args.ToArray();
        }
        async void RunCheck(bool preview){
            if(busy || !ValidRules())return;
            if(polling){nextCheck=DateTime.Now.AddSeconds(2);return;}
            CheckWorkspaceChange();
            if(busy || !FollowCurrent()){
                nextCheck=DateTime.Now.AddSeconds(5);
                var message=Current==null?"Waiting for a unique saved workspace.":"Waiting for Paper to finish its current operation.";
                if(preview || latest!=message){latest=message;Notice(message,true);Draw();}
                return;
            }
            var args=AutoArguments(preview);
            bool simulation=args.Contains("--dry-run");
            int wait=every;
            await Job("Checking the active account",async ()=>{
                if(LiveAccount.Stamp!=authStamp || SelectionSync.Stamp!=markerStamp){
                    wait=2;latest="Workspace changed. Rechecking…";return;
                }
                var r=await Switcher.Run(args);
                if(r.Code!=0 && r.Code!=2 && r.Code!=3)r.Check();
                var result=r.Json();
                string text;
                switch(result.Str("event")){
                    case "would_switch":text="Would switch from "+result.Str("from")+" to "+result.Str("to")+".";break;
                    case "switched":
                        text="Switched from "+result.Str("from")+" to "+result.Str("to")+".";
                        wait=Math.Max(wait,delay);selection=result.Str("to");await ReadAccounts(false);
                        if(!Aligned || Current.Alias!=result.Str("to"))text="Workspace changed during the check. Following the live selection.";
                        break;
                    case "blocked":
                        text="No eligible account is available.";
                        wait=Math.Max(1,(int)result.Num("next_check_secs",every));break;
                    case "ok":text=result.Str("alias")+" stays active. Highest usage is "+result.Num("pressure",0).ToString("0.#")+"%.";break;
                    default:throw new ApplicationException("No decision was reported. Check the active profile.");
                }
                latest=DateTime.Now.ToString("h:mm:ss tt")+"   ·   "+text;
                Notice((simulation?"Preview · ":"")+text,r.Code==3);
            },!simulation);
            if(!preview && watching)nextCheck=DateTime.Now.AddSeconds(wait);
            if(page==Auto)DrawAuto();
        }
    }
}
