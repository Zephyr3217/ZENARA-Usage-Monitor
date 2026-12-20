using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Paper {
    public partial class Manager {
        int sortColumn=0;
        bool descending;
        double accountOffset;
        ScrollViewer rowsView;
        readonly string[] columns={"Account","Plan","5h used","7d used","Plan until"};
        static string MeterColor(double used){return used>=90 ? Red : used>=70 ? Gold : Green;}
        static FrameworkElement Meter(Limit limit,double height=5) {
            var g=Cols(-Math.Max(0,Math.Min(100,limit.Used)),-Math.Max(0,100-Math.Max(0,limit.Used)));
            if(limit.Used>0)Cell(g,Box(null,MeterColor(limit.Used),height/2),0);
            var meter=Box(g,"#404750",height/2);
            meter.Height=height;
            return meter;
        }
        static FrameworkElement Quota(Limit limit) {
            if(limit.Used<0)return Txt("—",14,Sub);
            var size=Txt(limit.Percent,14,limit.Used>=70 ? MeterColor(limit.Used):Main,true);
            var info=Txt(limit.Countdown,12,Sub);
            info.HorizontalAlignment=HorizontalAlignment.Right;
            var block=V(Pair(size,info),Gap(Meter(limit),0,8));
            block.VerticalAlignment=VerticalAlignment.Center;
            block.ToolTip=limit.Reset==DateTime.MinValue ? "Reset time unavailable" : "Resets "+limit.Reset.ToString("ddd, MMM d · h:mm tt");
            return block;
        }
        static Grid TableGrid() {return Cols(-1.5,-.67,-1.16,-1.16,-.94,99);}
        static TextBlock EndLabel(Profile p) {
            if(p.Until==DateTime.MinValue)return Txt("—",14,Sub);
            var label=Txt(p.Until.ToString("MMM d, yyyy"),13,p.Until<DateTime.Now.AddDays(7) ? Gold:Main);
            label.ToolTip=p.Until.ToString("f") + (p.Until<DateTime.Now ? " · Past recorded date, refresh to verify." : " · Last recorded plan end");
            return label;
        }
        object OrderKey(Profile p) {
            switch(sortColumn){
                case 1:return p.Plan;
                case 2:return p.Five.Used;
                case 3:return p.Week.Used;
                case 4:return p.Until;
                default:return p.Alias;
            }
        }
        IEnumerable<Profile> Filtered(){
            var q=search.Text.Trim();
            var matches=profiles.Where(p=>(p.Alias+" "+p.Plan+" "+p.Status+(p.Active?" Active":"")).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
            return descending ? matches.OrderByDescending(OrderKey) : matches.OrderBy(OrderKey);
        }
        void DrawAccounts(){
            var best=ButtonFor("Use best",()=>Switch(null),"\uE945","primary");
            best.IsEnabled=profiles.Count>0;
            var top=H(LiveToggle(),RefreshButton(),Gap(best,12));
            var dock=new DockPanel();
            var labels=TableGrid();
            for(int i=0;i<columns.Length;i++){
                int index=i;
                var b=ButtonFor(columns[i],()=>{descending=sortColumn==index && !descending;sortColumn=index;accountOffset=0;DrawAccounts();},"","flat");
                b.Content=H(Txt(columns[i],13,sortColumn==index?Main:Sub),sortColumn==index?Gap(Glyph(descending?"\uE70D":"\uE70E",10,Blue),7):null);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;
                b.Padding=new Thickness(i==0 ? 0:10,0,0,0);
                b.Height=41;
                Cell(labels,b,i);
            }
            var head=Box(Gap(labels,24,0,20),"#20252B");
            head.BorderThickness=new Thickness(0,1,0,1);head.BorderBrush=B(Line);
            DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
            var filtered=Filtered().ToList();
            var target=filtered.FirstOrDefault(p=>p.Alias==selection) ?? filtered.FirstOrDefault();
            if(target!=null) {
                var actions=H(
                    ButtonFor("Manage",()=>OpenProfile(target,Manage),"\uE713","flat"),
                    Gap(ButtonFor("Usage",()=>OpenProfile(target,Usage),"\uE9D9","flat"),7),
                    Gap(ButtonFor("Launch",()=>OpenProfile(target,Launch),"\uE8A7"),11));
                var summary=V(Txt(target.Alias,15,Main,true),Gap(Txt(target.Issue!=""?target.Status:target.Fetched=="" ? target.Plan : "Usage as of "+target.Fetched,12,Sub),0,3));
                var bar=Box(Gap(Pair(Gap(summary,0,0,12),actions),23,14,23,14),"#20252B");
                bar.BorderThickness=new Thickness(0,1,0,0);bar.BorderBrush=B(Line);
                DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);
            }
            var rows=V();
            foreach(var p in filtered){
                var row=TableGrid();
                bool selected=target==p;
                var name=Txt(p.Alias,14,Main,true);
                name.ToolTip=p.Alias;
                var color=p.NeedsLogin || p.Issue!="" || p.AtLimit?Gold:p.Five.Past||p.Week.Past ? Sub:Green;
                var statusDot=Box(null,color,4);statusDot.Width=statusDot.Height=6;statusDot.VerticalAlignment=VerticalAlignment.Center;
                var secondary=Cols(12,-1);
                Cell(secondary,statusDot,0).HorizontalAlignment=HorizontalAlignment.Left;
                Cell(secondary,Txt(p.Status,12,color==Green ? Sub:color),1);
                var account=V(name,Gap(secondary,0,4));account.VerticalAlignment=VerticalAlignment.Center;
                Cell(row,Gap(account,0,0,6),0);
                Cell(row,Gap(Txt(p.Plan,13),10,0,4),1);
                Cell(row,Gap(Quota(p.Five),10,0,16),2);
                Cell(row,Gap(Quota(p.Week),10,0,16),3);
                Cell(row,Gap(EndLabel(p),10,0,2),4);
                if(p.Active) {
                    var active=H(Glyph("\uE73E",13,Blue),Gap(Txt("Active",13,Blue,true),7));
                    active.Width=76;active.HorizontalAlignment=HorizontalAlignment.Right;
                    Cell(row,active,5);
                } else {
                    var btn=ButtonFor(p.NeedsLogin?"Review":"Switch",()=>{if(p.NeedsLogin)OpenProfile(p,Manage);else Switch(p);});
                    btn.Width=82;btn.Height=31;btn.Padding=new Thickness(4);
                    btn.HorizontalAlignment=HorizontalAlignment.Right;
                    AutomationProperties.SetName(btn,(p.NeedsLogin?"Review ":"Switch to ")+p.Alias);
                    Cell(row,btn,5);
                }
                var cell=Box(Gap(row,selected?21:24,0,20),selected ? "#243442":Bg);
                cell.Height=68;cell.Focusable=true;cell.Cursor=Cursors.Hand;
                cell.BorderBrush=B(selected?Blue:Clear);cell.BorderThickness=new Thickness(selected?3:0,0,0,0);
                cell.MouseEnter+=(s,e)=>{if(!selected)cell.Background=B("#222830");};
                cell.MouseLeave+=(s,e)=>{if(!selected)cell.Background=B(Bg);};
                cell.MouseLeftButtonUp+=(s,e)=>{SelectRow(p);};
                cell.KeyDown+=(s,e)=>{if(e.OriginalSource==cell && (e.Key==Key.Space||e.Key==Key.Enter)) SelectRow(p);};
                AutomationProperties.SetName(cell,p.Alias);
                rows.Children.Add(cell);rows.Children.Add(Rule());
            }
            if(filtered.Count==0){
                var empty=V(Glyph("\uE716",30,Sub),Gap(Txt(loadError?"Could not load accounts":!loaded?"Reading accounts…":profiles.Count==0?"No saved accounts":"No matching accounts",17,Main,true),0,12));
                if(loadError)empty.Children.Add(Gap(ButtonFor("Retry",Reload),0,16));
                if(loaded)empty.Children.Add(Gap(profiles.Count==0 ? ButtonFor("Manage profiles",()=>Go(Manage)) : ButtonFor("Clear search",()=>search.Clear()),0,16));
                empty.HorizontalAlignment=HorizontalAlignment.Center;rows.Children.Add(Gap(empty,0,80));
            }
            var view=rowsView=Scroll(rows);
            view.ScrollChanged+=(s,e)=>{if(view==rowsView)accountOffset=view.VerticalOffset;};
            view.ScrollToVerticalOffset(accountOffset);
            dock.Children.Add(view);
            Page(dock,top,filtered.Count.ToString(),true);
        }
        void SelectRow(Profile p){
            selection=p.Alias;DrawAccounts();
        }
        void OpenProfile(Profile p,string target){
            selection=p.Alias;
            if(target==Launch) {launchBest=false;launchProvider="";}
            Go(target);
        }
        Button AccountPicker(){
            return Picker(Selected==null ? "No account":Selected.Alias,profiles.Select(p=>p.Alias),name=>{selection=name;launchBest=false;launchProvider="";Draw();});
        }
        Border AlignmentCard(){
            var current=Current;
            string text=current==null?"Monitoring retries automatically. Add the workspace in Manage profiles if it is not saved yet.":
                "ZENARA will retry when Paper is available. No new sign-in is required.";
            return CardOf(Row(Mismatch,text,RefreshButton()));
        }
        async void Switch(Profile p) {
            if(profiles.Count==0 || busy)return;
            var before=LiveAccount.Stamp;
            var liveProfile=LiveAccount.Resolve(profiles);
            bool align=p!=null && p==liveProfile;
            var showChatGPT=Check("Show ChatGPT after switching",showAfterSwitch,x=>{});
            string detail="This replaces the current Codex sign-in for new sessions and may restart the Codex app server. ChatGPT’s desktop account may stay the same.";
            if(!Dialog(p==null?"Use the best account?":align?"Use saved sign-in for "+p.Alias+"?":"Switch to "+p.Alias+"?",
                detail,p==null?"Use best":align?"Use saved sign-in":"Switch",showChatGPT))return;
            if(before!=LiveAccount.Stamp || LiveAccount.Resolve(profiles)!=liveProfile){
                Notice("The live account changed. Refresh and review the selected profile again.",true);return;
            }
            showAfterSwitch=showChatGPT.IsChecked==true;
            await Job("Switching account",async ()=>{
                var r=await (p==null?Switcher.Run("--json","use"):Switcher.Run("--json","use",p.Alias));
                if(p!=null && r.NeedsConfirmation){
                    if(liveProfile==null){
                        Notice("This sign-in has no unique saved match. Save it from Manage profiles before replacing it.",true);return;
                    }
                    if(LiveAccount.Stamp!=before){Notice("Sign-in changed. Refresh and try again.",true);return;}
                    bool approved=await PaperPrompt.Switch(p.Alias,()=>Dispatcher.Invoke(new Func<bool>(()=>{
                        if(closing || WindowState==WindowState.Minimized || before!=LiveAccount.Stamp)return false;
                        bool yes=Dialog("Replace the current Codex sign-in?",
                            "Paper does not recognize the exact live session. The workspace and email match "+liveProfile.Alias+
                            ". Switching will replace this session with the saved sign-in for "+p.Alias+
                            ". Neither saved profile will be updated from the live session.","Replace and switch",null,true);
                        return yes && before==LiveAccount.Stamp;
                    })));
                    if(!approved){Notice("Switch cancelled. Current sign-in kept.");return;}
                } else r.Check();
                var target=p==null?r.Json().Str("switched_to"):p.Alias;
                try { await ReadAccounts(false); }
                catch(Exception){Notice("Paper completed the switch but usage could not be refreshed. Check the active workspace before retrying.",true);return;}
                if(Current==null || Current.Alias!=target){
                    Notice("Could not verify the requested switch. "+(Current==null?Mismatch:"Live workspace still shows "+Current.Alias+"."),true);return;
                }
                selection=Current.Alias;
                Draw();
                Notice("Verified live Codex workspace · "+Current.Alias+".");
                if(showAfterSwitch)ShowChatGPT();
            },true);
        }
        static Border DetailMeter(string title,Limit limit) {
            var content=V(Txt(title,15,Main,true),
                Gap(Txt(limit.Percent,34,limit.Used<0?Sub:MeterColor(limit.Used),true),0,14),
                Gap(Meter(limit,8),0,10,0,14),
                Txt(limit.Used<0?"Usage unavailable":Math.Max(0,100-limit.Used).ToString("0.#")+"% remaining",14),
                Gap(Note(limit.Reset==DateTime.MinValue?"No reset time reported":limit.Past?"Refresh to check the next window":"Resets "+limit.Reset.ToString("ddd, MMM d · h:mm tt")+"  ("+limit.Countdown+")"),0,7));
            return Box(content,Card,8,20,Line);
        }
        void DrawUsage(){
            var p=Selected;
            if(p==null){Page(Note("Select a saved account to see usage."),RefreshButton());return;}
            var title=H(AccountPicker(),Gap(Badge(p.Plan,Sub,"#313840"),10),p.Active?Gap(Badge("Active"),8):null);
            var stats=Cols(-1,12,-1);
            Cell(stats,DetailMeter("5-hour usage",p.Five),0);Cell(stats,DetailMeter("7-day usage",p.Week),2);
            var date=p.Until==DateTime.MinValue?"Plan end unavailable":"Plan until "+p.Until.ToString("MMM d, yyyy");
            var about=p.Issue!="" ? Row(p.Status,p.Issue,ButtonFor("Manage",()=>Go(Manage))) :
                Row(date,"Usage as of "+(p.Fetched==""?"the last check":p.Fetched)+"  ·  Local time",ButtonFor("Active status",CheckStatus,"\uE9D9"));
            var card=ButtonFor("Use reset card",()=>Reset(p));card.IsEnabled=p.Cards>0;
            Page(V(Gap(title,0,0,0,15),Gap(stats,0,0,0,12),CardOf(about),
                CardOf(Row(p.Cards<0?"Reset cards unavailable":"Reset cards available  ·  "+p.Cards,"Use the earliest-expiring card for this account.",card),
                    Gap(Rule(),0,17,0,17),
                    Row("Start a 5-hour window","Warmup sends a small request for each eligible account.",H(ButtonFor("Warm up all",()=>Warm(null),"","flat"),Gap(ButtonFor("Warm up",()=>Warm(p)),6))))),
                H(LiveToggle(),RefreshButton()));
        }
        async void CheckStatus(){
            await Job("Checking active status",async ()=>{
                await ReadAccounts(true);
                var active=Current;
                if(active==null){Notice(Mismatch,true);return;}
                selection=active.Alias;Draw();
                Notice("Active · "+active.Alias+"    5h "+active.Five.Percent+"    7d "+active.Week.Percent);
            });
        }
        async void Reset(Profile p){
            if(Dialog("Spend one reset card?","This consumes the earliest-expiring card on "+p.Alias+". You cannot undo this.","Use card",null,true))
                await Change("Reset card used",new[]{"reset-card",p.Alias,"--yes"},null,true);
        }
        async void Warm(Profile p){
            if(Dialog("Start a usage window?","Paper will send a small request for "+(p==null?"all eligible accounts":p.Alias)+". This can use quota.","Warm up"))
                await Change("Warmup finished",p==null?new[]{"warmup"}:new[]{"warmup",p.Alias},null,true);
        }
    }
}
