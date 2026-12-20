using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Paper {
    // Local workspace resolution. Paper 1.0.27 can report the token's original workspace
    // as current even after the desktop app selects another workspace for that user.
    static class LiveAccount {
        static string AuthPath {
            get {
                var home=Environment.GetEnvironmentVariable("CODEX_HOME");
                return Path.Combine(string.IsNullOrWhiteSpace(home)?Path.Combine(Switcher.User,".codex"):home,"auth.json");
            }
        }
        public static DateTime Stamp {
            get {try{return File.GetLastWriteTimeUtc(AuthPath);}catch(Exception){return DateTime.MinValue;}}
        }
        public static Profile Match(IEnumerable<Profile> profiles,string email,string workspace){
            if(string.IsNullOrWhiteSpace(workspace)||string.IsNullOrWhiteSpace(email))return null;
            var candidates=profiles.Where(p=>String.Equals(p.Email,email,StringComparison.OrdinalIgnoreCase) &&
                String.Equals(p.Workspace,workspace,StringComparison.Ordinal)).Take(2).ToList();
            return candidates.Count==1 ? candidates[0] : null;
        }
        // Only the local display identity is needed. No credentials are written,
        // sent to a different service, or used to authorize a switch.
        public static Profile Resolve(IEnumerable<Profile> profiles) {
            try {
                var tokens=Data.Parse(File.ReadAllText(AuthPath)).Child("tokens");
                var parts=tokens.Str("id_token").Split('.');
                if(parts.Length!=3)return null;
                var block=parts[1].Replace('-','+').Replace('_','/');
                var payload=Encoding.UTF8.GetString(Convert.FromBase64String(block.PadRight((block.Length+3)/4*4,'=')));
                var info=Data.Parse(payload);
                string workspace=tokens.Str("account_id");
                if(String.IsNullOrWhiteSpace(workspace))workspace=info.Child("https://api.openai.com/auth").Str("chatgpt_account_id");
                return Match(profiles,info.Str("email"),workspace);
            }catch(Exception){return null;}
        }
    }

    public partial class Manager {
        string paperAlias="";
        DateTime authStamp,markerStamp,nextSync,profileDirectoryStamp;
        bool synced;
        bool Aligned {get{return synced && Current!=null && Current.Alias==paperAlias;}}
        bool FollowCurrent(){
            var actual=Current;
            synced=SelectionSync.Follow(profiles,actual,authStamp);
            if(synced)paperAlias=actual.Alias;
            markerStamp=SelectionSync.Stamp;
            nextSync=DateTime.Now.AddSeconds(synced?15:3);
            return synced;
        }
        string Mismatch {
            get {
                if(Current==null)return "Could not match the live Codex sign-in to one saved profile.";
                return "Syncing the live workspace with Paper · "+Current.Alias;
            }
        }
        void ApplyAccounts(Map result){
            if(!(result.Val("profiles") is System.Collections.IList))throw new ApplicationException("The switcher returned no account list.");
            var oldActive=Current;
            profileDirectoryStamp=SelectionSync.DirectoryStamp;
            var rows=result.Items("profiles").OfType<Map>().Select(Profile.From).ToList();
            var reported=rows.FirstOrDefault(p=>p.Active);
            paperAlias=reported==null?"":reported.Alias;
            var stamp=LiveAccount.Stamp;
            var actual=LiveAccount.Resolve(rows);
            foreach(var p in rows)p.Active=p==actual;
            profiles=rows;
            authStamp=stamp;
            FollowCurrent();
            if(actual!=null && (selection=="" || (oldActive!=null && selection==oldActive.Alias)))selection=actual.Alias;
            if(Selected!=null)selection=Selected.Alias;
            updated=DateTime.Now;loaded=true;loadError=false;
            if(live)nextUsage=updated.AddMinutes(1);
            lastCheck.Text="Accounts checked "+updated.ToString("h:mm tt");
            if(widget!=null && widget.IsVisible)widget.Display(Current,false);
            Draw();
        }
        async void RefreshProfilesAfterChange(){await Refresh(false);}
        void CheckWorkspaceChange(){
            if(!loaded || busy || polling)return;
            if(profileDirectoryStamp!=SelectionSync.DirectoryStamp){
                profileDirectoryStamp=SelectionSync.DirectoryStamp;
                RefreshProfilesAfterChange();return;
            }
            var stamp=LiveAccount.Stamp;
            if(stamp==authStamp && markerStamp==SelectionSync.Stamp && DateTime.Now<nextSync)return;
            var previous=Current;
            bool wasAligned=Aligned;
            var now=LiveAccount.Resolve(profiles);
            if(stamp!=LiveAccount.Stamp){nextSync=DateTime.MinValue;return;}
            authStamp=stamp;
            foreach(var p in profiles)p.Active=p==now;
            FollowCurrent();
            if(previous==now && wasAligned==Aligned)return;
            if(now!=null && previous!=now)selection=now.Alias;
            if(widget!=null && widget.IsVisible)widget.Display(now,false);
            nextWidgetCheck=DateTime.Now;
            if(watching && Aligned)nextCheck=DateTime.Now;
            if(page==Accounts||page==Usage||page==Manage||page==Auto||page==Tools)Draw();else DrawNav();
            Notice(Aligned?"Following live Codex workspace · "+now.Alias+".":Mismatch,!Aligned);
        }
    }
}
