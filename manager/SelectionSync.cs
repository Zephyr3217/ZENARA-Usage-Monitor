using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Paper {
    // Only Paper's plain-text alias is updated here. Never stage credentials to
    // make the desktop app and the manager agree.
    static class SelectionSync {
        static string Home {
            get {
                var value=Environment.GetEnvironmentVariable("PAPER_CODEX_SWITCH_HOME");
                return String.IsNullOrWhiteSpace(value) ? Path.Combine(Switcher.User,".paper-codex-switch") : value;
            }
        }
        static string Marker { get { return Path.Combine(Home,"current"); } }
        public static DateTime DirectoryStamp {
            get {try{return Directory.GetLastWriteTimeUtc(Path.Combine(Home,"profiles"));}catch(Exception){return DateTime.MinValue;}}
        }
        public static DateTime Stamp {
            get { try {return File.GetLastWriteTimeUtc(Marker);} catch(Exception){return DateTime.MinValue;} }
        }

        static FileStream Take(string name){
            string path=Path.Combine(Home,name);
            if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Unexpected lock path.");
            var stream=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete);
            try {
                // Same order as Paper. Windows LockFile is nonblocking. Retry on the next tick.
                stream.Lock(0,Int64.MaxValue);
                return stream;
            }catch{stream.Dispose();throw;}
        }

        public static bool Follow(IEnumerable<Profile> profiles,Profile active,DateTime expected){
            if(active==null || String.IsNullOrEmpty(active.Alias) ||
               !Regex.IsMatch(active.Alias,@"\A[A-Za-z0-9_.-]+\z") ||
               active.Alias=="." || active.Alias=="..")return false;
            string temp=null;
            try {
                if(!File.Exists(Path.Combine(Home,"profiles",active.Alias,"auth.json")))return false;
                using(Take("launch.lock"))
                using(Take("auth.lock")){
                    if(LiveAccount.Stamp!=expected || LiveAccount.Resolve(profiles)!=active)return false;
                    var path=Marker;
                    bool exists=File.Exists(path);
                    if(exists && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                    if(exists && File.ReadAllText(path).Trim()==active.Alias)return true;
                    temp=Path.Combine(Home,".zenara-"+Guid.NewGuid().ToString("N")+".tmp");
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        var bytes=Encoding.UTF8.GetBytes(active.Alias);
                        stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                    }
                    if(LiveAccount.Stamp!=expected || LiveAccount.Resolve(profiles)!=active)return false;
                    if(exists)File.Replace(temp,path,null);
                    else File.Move(temp,path);
                    temp=null;
                    return File.ReadAllText(path).Trim()==active.Alias && LiveAccount.Stamp==expected;
                }
            }catch(IOException){return false;}
             catch(UnauthorizedAccessException){return false;}
             catch(ArgumentException){return false;}
             catch(NotSupportedException){return false;}
            finally { if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){} }
        }
    }
}
