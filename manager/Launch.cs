using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Paper {
    public partial class Manager {
        bool launchBest, swap;
        string launchProvider="", directory=Switcher.User, model="", swapAt="90";
        string engine, engineVersion="", normalVersion="", minimum="", baseline="", updateInfo="Check the npm registry for a newer release.";
        bool checkedEngine, compatible, verified;
        async Task DetectEngine() {
            var cli=await Switcher.CheckEngine(null);
            var result=cli.Json();
            checkedEngine=true;
            engine=null;compatible=result.Yes("ok");
            normalVersion=result.Child("path_cli").Str("version");
            if(normalVersion=="")normalVersion="Not detected";
            if(!compatible){
                string candidate=Switcher.DesktopEngine();
                if(candidate!=null){
                    var second=await Switcher.CheckEngine(candidate);
                    var fallback=second.Json();
                    if(fallback.Yes("ok")){engine=candidate;result=fallback;compatible=true;}
                }
            }
            minimum=result.Str("minimum_version");baseline=result.Str("aligned_version");
            engineVersion=result.Child("path_cli").Str("version");
            verified=compatible && engineVersion==baseline;
        }
        Task Doctor() {
            return Job("Checking Codex",async ()=>{
                await DetectEngine();
                if(page==Tools || page==Launch)Draw();
                Notice(compatible?"Launch engine meets the minimum version.":"No supported Codex engine was found.",!compatible);
            });
        }
        string EngineDescription() {
            if(!checkedEngine)return "Paper checks the Codex version before starting a session.";
            if(!compatible)return "Launch requires Codex "+minimum+" or later. Check Diagnostics.";
            return (engine==null?"Default CLI ":"Bundled desktop engine ")+engineVersion+(verified?"  ·  Aligned with Paper’s baseline.":"  ·  Meets the minimum. Paper has not verified this version.");
        }
        void DrawLaunch(){
            var active=Selected;
            var source=launchProvider!="" ? launchProvider:launchBest?"Best available":active==null?"No account":active.Alias;
            var modelInput=Input(model,245);
            modelInput.TextChanged+=(s,e)=>model=modelInput.Text.Trim();
            var entry=Input(directory);
            entry.MaxLength=2048;
            entry.TextChanged+=(s,e)=>directory=entry.Text.Trim();
            var browse=ButtonFor("Browse",()=>{
                var folder=Folder("Choose the working folder for Codex.",Directory.Exists(directory)?directory:Switcher.User);
                if(folder!=null)entry.Text=folder;
            },"\uE8B7");
            var sourcePicker=Picker(source,new[]{"Best available"}.Concat(profiles.Select(p=>p.Alias)),name=>{
                launchProvider="";launchBest=name=="Best available";if(!launchBest)selection=name;DrawLaunch();
            });
            var options=H(Field(launchProvider!=""?"Custom provider":"Account",sourcePicker),Gap(Field("Model (optional)",modelInput),18));
            var label=Txt("Start a Codex CLI session",16,Main,true);
            var form=CardOf(label,Gap(Note("Codex opens in a terminal with the chosen working folder. You can leave this window open."),0,5),
                Gap(options,0,18),Gap(Field("Working folder",Pair(entry,Gap(browse,10))),0,16));
            var thresholdBox=Input(swapAt,65);thresholdBox.MaxLength=3;
            thresholdBox.TextChanged+=(s,e)=>swapAt=thresholdBox.Text.Trim();
            thresholdBox.IsEnabled=swap;
            var auto=Check("Restart on a different account at",swap,x=>{swap=x;thresholdBox.IsEnabled=x;});
            var restarts=CardOf(H(auto,Gap(thresholdBox,12,0,8),Txt("% used",14)),
                Gap(Note("Auto-swap restarts the session and tries to resume the same thread. An in-flight turn can be lost.",Gold),0,10));
            var run=ButtonFor("Launch Codex",LaunchSession,"\uE768","primary");
            run.IsEnabled=launchProvider!="" || launchBest || active!=null;
            Page(V(form,launchProvider!="" ? null:restarts,Gap(Note(EngineDescription()),0,6)),run);
        }

        async void LaunchSession(){
            string alias=launchProvider!="" ? launchProvider:launchBest ? "":Selected==null ? "":Selected.Alias;
            bool auto=swap && launchProvider=="";
            int cutoff=0;
            if(auto && (!int.TryParse(swapAt,out cutoff)||cutoff<1||cutoff>100)){Notice("Use a threshold from 1 to 100.",true);return;}
            if(!Path.IsPathRooted(directory) || !Directory.Exists(directory)){Notice("Choose an existing working folder.",true);return;}
            if(model.StartsWith("-")){Notice("Choose a valid model name.",true);return;}
            if(!Dialog("Launch Codex?",(alias==""?"Paper will choose the best account.":"Launch with "+alias+".")+
                (launchProvider==""?" Paper temporarily stages the selected sign-in.":"")+(auto?" Automatic restarts can interrupt a turn.":""),"Launch"))return;
            var args=new List<string>{"launch"};
            if(auto){args.Add("--auto-swap");args.Add("--swap-threshold");args.Add(cutoff.ToString());}
            if(model!=""){args.Add("--model");args.Add(model);}
            if(alias!="")args.Add(alias);
            var work=directory;
            await Job("Preparing Codex",async ()=>{
                await DetectEngine();
                if(page==Launch)DrawLaunch();
                if(!compatible){Notice(EngineDescription(),true);return;}
                var proc=Switcher.Interactive(work,engine,args.ToArray());
                Notice("Opened the Codex terminal.");
                WatchTerminal(proc,"Codex",true);
            },true);
        }
        async void WatchTerminal(Process proc,string name,bool refresh){
            using(proc){
                try{
                    await Task.Run(()=>proc.WaitForExit());
                    if(closing)return;
                    if(proc.ExitCode!=0)Notice(name+" closed with exit code "+proc.ExitCode+". Check Diagnostics.",true);
                    else if(refresh && !busy) await Refresh(false);
                }catch(Exception){if(!closing)Notice("Could not read the terminal status.",true);}
            }
        }
        void DrawTools(){
            var tools=CardOf(Row("Codex CLI  ·  "+(checkedEngine?normalVersion:"Checking…"),
                    checkedEngine?"Paper requires "+minimum+" or later. Its compatibility baseline is "+baseline+".":"Reading the local setup.",
                    Badge(!checkedEngine?"Checking":!compatible?"Unavailable":engine==null?"Default CLI":"Fallback available",!checkedEngine||!compatible ? Gold:Blue)),
                Gap(Rule(),0,15,0,15),Txt("Launch engine",15,Main,true),
                Gap(Note(EngineDescription()+(engine==null?"":" Only Launch uses this fallback. Your Windows PATH stays unchanged.")),0,4));
            var paper=CardOf(
                Row("Paper Codex Switcher  ·  "+version,updateInfo,ButtonFor("Check for updates",CheckUpdate,"\uE72C")),
                Gap(Note("Reinstalling or updating the npm package can replace this local manager.",Gold,12),0,8),
                Gap(Rule(),0,15,0,15),
                Row("Data folder","Contains private sign-in files. Keep them local.",ButtonFor("Open folder",OpenFolder,"\uE8B7")),
                Gap(Rule(),0,15,0,15),
                Row("Terminal dashboard","Open Paper’s original dashboard and advanced settings.",ButtonFor("Open dashboard",OpenTui,"\uE756")));
            var credit=CardOf(Row("About ZENARA Usage Monitor",
                "Thanks to Cazorlas for Paper Codex Switcher, the open-source project behind this manager. Released under the MIT License.",
                ButtonFor("View on GitHub",OpenCredits,"\uE8A7")));
            var floating=CardOf(Txt("Floating widget",15,Main,true),
                Gap(StartupToggle(),0,6),
                Note("Start with the widget and system tray icon. Auto switch stays off. Turn this off and on to replace an older Startup shortcut with a sign-in task."),
                Gap(Check("Show when another app is in front",floatInBackground,SetWidgetPreference),0,6),
                Note("The widget always appears when minimized. Switch this off to hide it while other apps are in front."),
                Gap(Check("Shrink when idle",shrinkWhenIdle,SetIdlePreference),0,6),
                Note("After 1.5 seconds away, the outer ring shows 5h remaining and the inner ring shows the week. Hover to see both bars."));
            var traySettings=CardOf(Row("System tray",
                "Close or minimize to keep the widget visible. Click the tray icon to reopen ZENARA. Right-click for more options.",
                ButtonFor("Exit ZENARA",ExitZenara,"\uE7E8")));
            Page(V(floating,traySettings,Aligned?null:AlignmentCard(),credit,tools,paper),ButtonFor("Run checks",Reload,"\uE9D9"));
        }
        void OpenCredits(){
            try { Process.Start(new ProcessStartInfo("https://github.com/Cazorlas/Paper.Codex-switcher") {UseShellExecute=true}); }
            catch(Exception){Notice("Unable to open the GitHub project in your browser.",true);}
        }
        async void CheckUpdate(){
            await Job("Checking for updates",async ()=>{
                var r=await Switcher.UpdateCheck();r.Check();
                var match=Regex.Match(r.Output,@"->\s+([0-9]+\.[0-9]+\.[0-9]+)");
                updateInfo=match.Success?"Version "+match.Groups[1].Value+" is available.":r.Output.Contains("up to date")?"Up to date.":"Could not determine the latest version.";
                Notice(updateInfo);if(page==Tools)DrawTools();
            });
        }
        async void OpenFolder(){
            await Job("Opening folder",async ()=>{var r=await Switcher.Run("open");r.Check();Notice("Paper data folder opened.");});
        }
        void OpenTui(){
            try {WatchTerminal(Switcher.Interactive(null,null,"tui"),"Dashboard",true);Notice("Terminal dashboard opened.");}
            catch(Exception){Notice("Unable to open the dashboard.",true);}
        }
    }
}
