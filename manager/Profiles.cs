using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Paper {
    public partial class Manager {
        string[] archived;
        List<Map> providers;
        bool deviceLogin;

        async Task Change(string done,string[] args,string select=null,bool force=false) {
            await Job("Updating profiles",async ()=>{
                var r=await Switcher.Run(new[]{"--json"}.Concat(args).ToArray());
                r.Check();
                if(select!=null)selection=select;
                if(args[0]=="restore" || args[0]=="delete")await FetchArchive();
                await ReadAccounts(force);
                Notice(done+".");
            },true);
        }
        static string Folder(string description,string start) {
            using(var picker=new Forms.FolderBrowserDialog {Description=description,SelectedPath=start,ShowNewFolderButton=true}) {
                return picker.ShowDialog()==Forms.DialogResult.OK ? picker.SelectedPath:null;
            }
        }
        void DrawManage(){
            var p=Selected;
            var add=CardOf(
                Row("Add an account","Sign in with a new alias. Paper makes the new account active.",ButtonFor("Add account",()=>Login(null),"\uE710","primary")),
                Gap(Check("Use a device code for sign-in",deviceLogin,x=>deviceLogin=x),0,13),
                Gap(Rule(),0,17,0,17),
                Row("Import saved sign-ins","Choose an auth.json file or a folder to scan.",H(ButtonFor("File",()=>Import(false),"\uE8A5"),Gap(ButtonFor("Folder",()=>Import(true),"\uE8B7"),8))));
            var list=V();
            if(p!=null){
                var archive=ButtonFor("Archive",()=>Delete(p),"\uE7B8","danger");archive.IsEnabled=!p.Active;
                var signIn=ButtonFor("Sign in again",()=>Login(p));
                list.Children.Add(Gap(H(AccountPicker(),Gap(Badge(p.Plan,Sub,"#323940"),10),p.Active?Gap(Badge("Active"),8):null),0,0,0,15));
                list.Children.Add(CardOf(
                    Row("Rename profile","Change this alias without signing in again.",ButtonFor("Rename",()=>Rename(p),"\uE70F")),
                    Gap(Rule(),0,17,0,17),
                    Row(p.NeedsLogin?"Sign-in needs attention":"Renew sign-in",p.NeedsLogin?"Paper rejected the saved session. Only this account needs attention.":"Replace the saved session for this account.",signIn),
                    Gap(Rule(),0,17,0,17),
                    Row("Archive profile",p.Active?"Switch to another account before archiving this one.":"Remove from rotation. Restore it later in Archive.",archive)));
            }
            list.Children.Add(add);
            Page(list,ButtonFor("View archive",()=>Go(Archive),"\uE7B8","flat"));
        }
        async void Rename(Profile p){
            var name=Prompt("Rename "+p.Alias,"Enter the new profile name.","Rename",p.Alias);
            if(name!=null && name!=p.Alias)await Change("Renamed profile to "+name,new[]{"rename",p.Alias,name},name);
        }
        async void Delete(Profile p) {
            if(p.Active)return;
            if(Dialog("Archive "+p.Alias+"?","This removes the profile from rotation. Its saved credentials stay in Paper’s archive.","Archive",null,true))
                await Change("Archived "+p.Alias,new[]{"delete",p.Alias,"--yes"},"");
        }
        async void Login(Profile p){
            string alias;
            if(p==null) {
                alias=Prompt("Add an account","Choose a new profile name. Completing sign-in makes it active and may restart the Codex app server.","Continue");
                if(alias==null)return;
                if(profiles.Any(q=>string.Equals(q.Alias,alias,StringComparison.OrdinalIgnoreCase))){Notice("This profile already exists. Select it to renew the sign-in.",true);return;}
            } else {
                alias=p.Alias;
                if(!Dialog("Renew "+alias+"?","Completing sign-in can replace this profile’s credentials. For the active account this may restart the app server.","Continue"))return;
            }
            await Job("Waiting for sign-in",async ()=>{
                var args=new List<string>{"login",alias};
                if(deviceLogin)args.Add("--device");
                using(var proc=Switcher.Interactive(null,null,args.ToArray())){
                    await Task.Run(()=>proc.WaitForExit());
                    if(proc.ExitCode!=0){Notice("Sign-in did not complete.",true);return;}
                }
                selection=alias;await ReadAccounts(false);Notice("Sign-in completed for "+alias+".");
            },true);
        }
        async void Import(bool directory){
            string path;
            if(directory)path=Folder("Choose only the folder containing the sign-ins to import.",Switcher.User);
            else {
                var pick=new OpenFileDialog {Title="Import sign-in",Filter="JSON files|*.json",CheckFileExists=true};
                path=pick.ShowDialog(this)==true ? pick.FileName:null;
            }
            if(path==null)return;
            if(!Dialog(directory?"Import from this folder?":"Import this sign-in?",path+(directory?"\n\nPaper scans this folder and its subfolders for profiles.":"")+"\n\nThis can update saved profiles.","Import"))return;
            await Change("Import completed",new[]{"import",path});
        }
        async Task FetchArchive(){
            var r=await Switcher.Run("--json","restore"); r.Check();
            archived=r.Json().Items("deleted").OfType<string>().Distinct().ToArray();
        }
        Task ReadArchive(){
            return Job("Checking archive",async ()=>{
                await FetchArchive();
                if(page==Archive)DrawArchive();
                Notice(archived.Length+" archived profile names.");
            });
        }
        void DrawArchive(){
            var list=V(Gap(Note("Restore the most recently archived sign-in for each alias."),0,0,0,16));
            if(archived==null)list.Children.Add(Note("Reading the archive…"));
            else if(archived.Length==0)list.Children.Add(CardOf(Row("Archive is empty","Archived profiles will appear here.",ButtonFor("Manage profiles",()=>Go(Manage)))));
            else foreach(var item in archived) {
                string name=item;
                list.Children.Add(CardOf(Row(name,"Restore under the original name or choose another alias.",
                    H(ButtonFor("Restore as…",()=>Restore(name,true),"","flat"),Gap(ButtonFor("Restore",()=>Restore(name,false),"\uE777"),8)))));
            }
            Page(list,RefreshButton(),archived==null?"":archived.Length.ToString());
        }
        async void Restore(string name,bool rename) {
            var target=rename?Prompt("Restore as","Choose a name for the restored profile.","Restore",name):name;
            if(target==null || (!rename && !Dialog("Restore "+name+"?","The profile will be available for automatic switching again.","Restore")))return;
            await Change("Restored "+target,rename?new[]{"restore",name,"--as",target}:new[]{"restore",name},target);
        }

        async Task FetchProviders(){
            var r=await Switcher.Run("--json","provider","list");r.Check();
            providers=r.Json().Items("providers").OfType<Map>().ToList();
            if(launchProvider!="" && !providers.Any(v=>v.Str("alias")==launchProvider))launchProvider="";
        }
        Task ReadProviders(){
            return Job("Checking providers",async ()=>{
                await FetchProviders();if(page==Providers)DrawProviders();
                Notice(providers.Count+" custom providers.");
            });
        }
        void DrawProviders(){
            var list=V(Gap(Note("Custom API providers are separate from your ChatGPT accounts and do not use automatic switching."),0,0,0,16));
            if(providers==null)list.Children.Add(Note("Reading saved providers…"));
            else if(providers.Count==0)list.Children.Add(CardOf(
                Txt("No custom providers",16,Main,true),
                Gap(Note("Use Add provider to connect a Responses-compatible service. Your saved ChatGPT profiles work without one."),0,6)));
            else foreach(var v in providers){
                var name=v.Str("alias");
                var models=string.Join(", ",v.Items("models").OfType<Map>().Select(m=>m.Str("id")));
                list.Children.Add(CardOf(
                    Row(name,"Default model · "+v.Str("default_model"),ButtonFor("Launch",()=>{launchProvider=name;launchBest=false;Go(Launch);},"\uE8A7")),
                    Gap(Note(models==""?"Model list unavailable":models),0,8),
                    Gap(H(ButtonFor("Probe",()=>ProviderAction(name,"probe")),Gap(ButtonFor("Fetch models",()=>ProviderAction(name,"fetch-models")),8),
                        Gap(ButtonFor("Rename",()=>ProviderAction(name,"rename")),8),Gap(ButtonFor("Remove",()=>ProviderAction(name,"remove"),"","danger"),8)),0,15)));
            }
            Page(list,H(RefreshButton(),Gap(ButtonFor("Add provider",AddProvider,"\uE710","primary"),9)),"Beta");
        }
        async void AddProvider(){
            var name=Input();var url=Input();var model=Input();
            var fields=V(Field("Provider name",name),Gap(Field("HTTPS base URL",url),0,12),Gap(Field("Default model ID",model),0,12));
            if(!Dialog("Add provider","Enter the API key only in Paper’s hidden terminal prompt after continuing.","Continue",fields))return;
            string alias=name.Text.Trim(),id=model.Text.Trim();Uri endpoint;
            if(!ValidName(alias))return;
            if(!Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out endpoint)||endpoint.Scheme!="https" || endpoint.UserInfo!="" ||endpoint.Query!=""||endpoint.Fragment!=""||id==""||id.StartsWith("-")){
                Notice("Use an HTTPS base URL without credentials, query or fragment, and a model ID.",true);return;
            }
            await Job("Waiting for the provider key",async ()=>{
                using(var proc=Switcher.Interactive(null,null,"provider","add",alias,"--base-url",endpoint.AbsoluteUri,"--model",id)){
                    await Task.Run(()=>proc.WaitForExit());
                    if(proc.ExitCode!=0){Notice("Provider setup did not complete.",true);return;}
                }
                await FetchProviders(); Draw(); Notice("Provider added.");
            },true);
        }
        async void ProviderAction(string alias,string action){
            var args=new List<string>{"--json","provider",action,alias};
            if(action=="rename"){
                string name=Prompt("Rename provider","Choose a new provider alias.","Rename",alias);if(name==null)return;
                args.Add(name);
            } else if(action=="remove"){
                if(!Dialog("Remove "+alias+"?","This permanently removes the provider and its saved API key.","Remove",null,true))return;
                args.Add("--yes");
            } else if(action=="fetch-models"){
                if(!Dialog("Refresh models?","Paper will contact "+alias+" and replace its saved model list.","Fetch models"))return;
            } else if(!Dialog("Probe "+alias+"?","Paper will contact the provider to test its saved models.","Probe"))return;
            await Job("Updating provider",async ()=>{
                var r=await Switcher.Run(args.ToArray()); r.Check();
                await FetchProviders(); Draw();
                if(action=="probe"){
                    var report=r.Json().Items("results").OfType<Map>().Select(p=>{
                        var support=p.Str("support");
                        if(support=="")support=p.Str("status");
                        return p.Str("model")+"  ·  "+(support==""?"Unknown":support);
                    }).ToArray();
                    var tests=string.Join("    /    ",report);
                    Notice(tests==""?"The provider returned no model results.":tests);
                } else Notice(alias+" · "+action+" completed.");
            },true);
        }
    }
}
