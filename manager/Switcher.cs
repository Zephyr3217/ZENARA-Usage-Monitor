using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Paper {
    static class Data {
        public static Map Parse(string s) {
            return new JavaScriptSerializer { MaxJsonLength = 8388608 }.Deserialize<Map>(s);
        }
        public static object Val(this Map m, string key) {
            object v;
            return m != null && m.TryGetValue(key, out v) ? v : null;
        }
        public static Map Child(this Map m, string key) { return m.Val(key) as Map; }
        public static IEnumerable<object> Items(this Map m, string key) {
            var list=m.Val(key) as System.Collections.IList;
            return list==null ? Enumerable.Empty<object>() : list.Cast<object>();
        }
        public static string Str(this Map m, string key) { return Convert.ToString(m.Val(key), CultureInfo.InvariantCulture) ?? ""; }
        public static bool Yes(this Map m, string key) { return true.Equals(m.Val(key)); }
        public static double Num(this Map m, string key, double fallback) {
            double n;
            return double.TryParse(m.Str(key), NumberStyles.Float, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }
        public static DateTime Unix(this Map m, string key) {
            double t = m.Num(key, 0);
            return t <= 0 || t > DateTimeOffset.MaxValue.ToUnixTimeSeconds() ? DateTime.MinValue : new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(t).ToLocalTime();
        }
    }

    sealed class Limit {
        public double Used = -1;
        public DateTime Reset;
        public static Limit Read(Map w) {
            return new Limit { Used = w.Num("used_percent",-1), Reset = w.Unix("resets_at") };
        }
        public string Percent { get { return Used < 0 ? "—" : Used.ToString("0.#") + "%"; } }
        public bool Past { get { return Reset != DateTime.MinValue && Reset <= DateTime.Now; } }
        public string Countdown {
            get {
                if (Reset == DateTime.MinValue) return Used < 0 ? "No data" : "No timer";
                if (Past) return "Refresh due";
                var t = Reset - DateTime.Now;
                if (t.TotalDays >= 1) return t.Days + "d " + t.Hours + "h";
                if (t.TotalHours >= 1) return t.Hours + "h " + t.Minutes + "m";
                return t.Minutes == 0 ? "<1 min" : t.Minutes + " min";
            }
        }
    }

    sealed class Profile {
        public string Alias, Plan, Issue, Fetched;
        internal string Workspace, Email;
        public bool Active, NeedsLogin;
        public DateTime Until;
        public int Cards;
        public Limit Five, Week;
        public bool AtLimit { get { return (Five.Used >= 100 && !Five.Past) || (Week.Used >= 100 && !Week.Past); } }
        public string Status {
            get {
                if (NeedsLogin) return "Sign-in needed";
                if (Issue != "") return "Usage unavailable";
                if (AtLimit) return "At limit";
                if (Five.Past || Week.Past) return "Refresh due";
                return "Available";
            }
        }
        public static Profile From(Map row) {
            var u = row.Child("usage");
            var a = row.Child("account");
            var w = new[] { u.Child("primary"), u.Child("secondary") };
            var plan = a.Str("plan");
            var error = u.Str("error");
            bool auth = Regex.IsMatch(error, @"401|unauthorized|sign in again|reauthenticat", RegexOptions.IgnoreCase);
            DateTimeOffset fetched;
            var item = new Profile {
                Alias = row.Str("alias"), Active = row.Yes("is_current"),
                Workspace=a.Str("account_id"), Email=a.Str("email"),
                Plan = plan.Length == 0 ? "—" : char.ToUpperInvariant(plan[0])+plan.Substring(1),
                Until = a.Unix("subscription_until"),
                Five = Limit.Read(w.FirstOrDefault(i => i.Str("label") == "5h")),
                Week = Limit.Read(w.FirstOrDefault(i => i.Str("label") == "7d")),
                Cards = (int)u.Num("reset_credits_available_count",-1),
                NeedsLogin = auth, Issue = auth ? "Paper could not refresh this sign-in. Retry or sign in again from Manage profiles." :
                    (error.Length != 0 || u == null ? "Paper could not load usage. Try refreshing in a moment." : ""),
                Fetched = DateTimeOffset.TryParse(u.Str("fetched_at"), out fetched) ? fetched.LocalDateTime.ToString("MMM d, h:mm tt") : ""
            };
            if (item.Week.Used < 0 && item.Five.Used < 0 && item.Issue == "") item.Issue = "No usage readings were returned.";
            return item;
        }
    }

    sealed class Result {
        public int Code;
        public string Output, Error;
        public Map Json() {
            var line = Output.Split(new[] {'\r','\n'},StringSplitOptions.RemoveEmptyEntries).LastOrDefault(l=>l.TrimStart().StartsWith("{"));
            return Data.Parse(line ?? "{}");
        }
        public bool NeedsConfirmation {
            get { return Code!=0 && (Error+Output).IndexOf("current auth.json is not tracked",StringComparison.OrdinalIgnoreCase)>=0; }
        }
        public void Check() {
            if (Code == 0) return;
            if (NeedsConfirmation)throw new ApplicationException("Paper needs confirmation before replacing the current Codex sign-in. Select Switch to review it.");
            // Never place raw command output, account IDs, keys or token errors in the UI or activity history.
            var message = Error + Output;
            if (Regex.IsMatch(message,"401|unauthorized|sign in again",RegexOptions.IgnoreCase))
                throw new ApplicationException("The sign-in needs attention. See Manage profiles.");
            if (Regex.IsMatch(message,"already exists|already names|already in use",RegexOptions.IgnoreCase))
                throw new ApplicationException("That name is already in use. Choose another name.");
            if (Regex.IsMatch(message,"no (eligible|viable|available)|all (profiles|accounts).*exhausted",RegexOptions.IgnoreCase))
                throw new ApplicationException("No eligible account is available. Check Usage & resets.");
            if (Regex.IsMatch(message,"network|connect|timed out|dns|registry",RegexOptions.IgnoreCase))
                throw new ApplicationException("Connection failed. Check your network and try again.");
            if (Regex.IsMatch(message,"invalid alias|alias must|alias cannot",RegexOptions.IgnoreCase))
                throw new ApplicationException("Invalid profile name. Try letters, numbers, hyphens or underscores.");
            if (Regex.IsMatch(message,"not found|does not exist",RegexOptions.IgnoreCase))
                throw new ApplicationException("The requested item was not found. Refresh and try again.");
            throw new ApplicationException("Paper could not finish this action (exit " + Code + "). Check Diagnostics.");
        }
    }

    static class Switcher {
        public static readonly string Home = Path.GetDirectoryName(typeof(Switcher).Assembly.Location);
        public static readonly string Root = Path.GetFullPath(Path.Combine(Home, ".."));
        public static readonly string Exe = Path.Combine(Root,"bin","paper-codex-switch.exe");
        public static readonly string User = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string Version { get {
            var path=Path.Combine(Root,"package.json");
            return File.Exists(path) ? Data.Parse(File.ReadAllText(path)).Str("version") : "not installed";
        } }
        // Windows process arguments, never passed to a shell.
        public static string Quote(string value) {
            if (value.IndexOfAny(new[] {'\r','\n','\0'}) >= 0) throw new ApplicationException("Please enter a single line.");
            var b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value) {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') b.Append('\\',slashes + 1);
                b.Append('\\',slashes).Append(c);
                slashes=0;
            }
            return b.Append('\\',slashes * 2).Append('"').ToString();
        }
        public static string DesktopEngine() {
            try {
                using (var packages = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")) {
                    if (packages == null) return null;
                    string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps") + "\\";
                    foreach (var name in packages.GetSubKeyNames().Where(n => n.StartsWith("OpenAI.Codex_") && n.EndsWith("__2p2nqsd0c76g0")).OrderByDescending(n=>n)) {
                        using (var sub = packages.OpenSubKey(name)) {
                            var dir = sub.GetValue("PackageRootFolder") as string;
                            if (!String.Equals(dir,store+name,StringComparison.OrdinalIgnoreCase)) continue;
                            string engine = Path.Combine(dir,"app","resources","codex.exe");
                            if (File.Exists(engine)) return engine;
                        }
                    }
                }
            } catch (Exception) { }
            return null;
        }
        static ProcessStartInfo StartInfo(string[] args, bool interactive, string folder, string engine) {
            var si = new ProcessStartInfo(Exe, string.Join(" ",args.Select(Quote))) {
                WorkingDirectory = folder ?? User, UseShellExecute = false, CreateNoWindow = !interactive,
                RedirectStandardError = !interactive, RedirectStandardOutput = !interactive, RedirectStandardInput = !interactive
            };
            if (engine != null) si.EnvironmentVariables["PATH"] = Path.GetDirectoryName(engine) + ";" + si.EnvironmentVariables["PATH"];
            if (!interactive) { si.StandardOutputEncoding = Encoding.UTF8; si.StandardErrorEncoding = Encoding.UTF8; }
            return si;
        }
        public static Process Interactive(string folder, string engine, params string[] args) {
            return Process.Start(StartInfo(args, true, folder, engine));
        }
        public static Task<Result> Run(params string[] args) { return Capture(StartInfo(args,false,null,null)); }
        public static Task<Result> CheckEngine(string engine) { return Capture(StartInfo(new[]{"--json","doctor"},false,null,engine)); }
        public static Task<Result> UpdateCheck() {
            var si = StartInfo(new[] {Path.Combine(Root,"bin","cli.js"),"self-update","--check"},false,Root,null);
            si.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
            if (!File.Exists(si.FileName)) throw new ApplicationException("Node.js could not be located.");
            return Capture(si);
        }
        static async Task<Result> Capture(ProcessStartInfo si) {
            using (var p = Process.Start(si)) {
                p.StandardInput.Close();
                var output = p.StandardOutput.ReadToEndAsync();
                var error = p.StandardError.ReadToEndAsync();
                await Task.Run(() => p.WaitForExit()).ConfigureAwait(false);
                return new Result { Code = p.ExitCode, Output = (await output.ConfigureAwait(false)).Trim(), Error = await error.ConfigureAwait(false) };
            }
        }
    }
}
