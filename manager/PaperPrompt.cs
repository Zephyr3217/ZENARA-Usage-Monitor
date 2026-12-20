using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Paper {
    // A single interactive Paper command. ConPTY lets the manager show the native
    // confirmation as a button. Never put credentials on the command line or in logs.
    internal static class PaperPrompt {
        const string Kernel="kernel32.dll";
        [StructLayout(LayoutKind.Sequential)] struct Info {
            public int Size;
            public IntPtr Reserved,Desktop,Title;
            public int X,Y,W,H,CX,CY,Fill,Flags;
            public short Show,ReservedSize;
            public IntPtr ReservedData,Input,Output,Error,Attributes;
        }
        [StructLayout(LayoutKind.Sequential)] struct Child {
            public IntPtr Process,Thread;
            public int Pid,Tid;
        }
        [DllImport(Kernel,SetLastError=true)] static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,IntPtr attrs,int size);
        [DllImport(Kernel)] static extern int CreatePseudoConsole(int size,SafeFileHandle input,SafeFileHandle output,int flags,out IntPtr console);
        [DllImport(Kernel)] static extern void ClosePseudoConsole(IntPtr console);
        [DllImport(Kernel,SetLastError=true)] static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
        [DllImport(Kernel,SetLastError=true)] static extern bool UpdateProcThreadAttribute(IntPtr list,int flags,IntPtr attribute,IntPtr value,IntPtr size,IntPtr previous,IntPtr returned);
        [DllImport(Kernel)] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport(Kernel,EntryPoint="CreateProcessW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateProcess(string app,StringBuilder command,IntPtr processAttrs,IntPtr threadAttrs,bool inherit,int flags,IntPtr environment,string folder,ref Info startup,out Child child);
        [DllImport(Kernel)] static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
        [DllImport(Kernel)] static extern bool GetExitCodeProcess(IntPtr process,out uint code);
        [DllImport(Kernel)] static extern bool CloseHandle(IntPtr handle);
        [DllImport(Kernel,SetLastError=true)] static extern bool PeekNamedPipe(SafeFileHandle pipe,IntPtr buffer,int length,IntPtr read,out int count,IntPtr left);
        static void Require(bool ok){if(!ok)throw new Win32Exception();}
        static readonly Regex Ansi=new Regex(@"\x1b(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1b]*(?:\x07|\x1b\\)|.)");
        static readonly Regex Question=new Regex(@"\[[yY]/[nN]\]\s*$");
        static readonly Regex Overwrite=new Regex(@"Current auth\.json does not belong to any saved profile\s*--\s*switching will overwrite it\.\s*Continue\?\s*\[y/N\]\s*$");
        public static Task<bool> Switch(string alias,Func<bool> approve) {
            if(String.IsNullOrWhiteSpace(alias)||alias.StartsWith("-"))throw new ApplicationException("Choose a saved profile.");
            return Task.Run(()=>Run(alias,approve));
        }
        static bool Run(string alias,Func<bool> approve) {
            SafeFileHandle input=null,writer=null,reader=null,output=null;
            IntPtr terminal=IntPtr.Zero,attributes=IntPtr.Zero,size=IntPtr.Zero;
            Child child=new Child();bool initialized=false;
            try {
                Require(CreatePipe(out input,out writer,IntPtr.Zero,0));
                Require(CreatePipe(out reader,out output,IntPtr.Zero,65536));
                Marshal.ThrowExceptionForHR(CreatePseudoConsole((32<<16)|300,input,output,0,out terminal));
                input.Dispose();output.Dispose();
                InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref size);
                attributes=Marshal.AllocHGlobal(size);
                Require(InitializeProcThreadAttributeList(attributes,1,0,ref size));initialized=true;
                Require(UpdateProcThreadAttribute(attributes,0,new IntPtr(0x20016),terminal,new IntPtr(IntPtr.Size),IntPtr.Zero,IntPtr.Zero));
                var setup=new Info { Size=Marshal.SizeOf(typeof(Info)), Attributes=attributes, Flags=0x100 };
                var args=new StringBuilder(Switcher.Quote(Switcher.Exe)+" --color never use "+Switcher.Quote(alias));
                Require(CreateProcess(Switcher.Exe,args,IntPtr.Zero,IntPtr.Zero,false,0x80000,IntPtr.Zero,Switcher.User,ref setup,out child));
                using(var read=new FileStream(reader,FileAccess.Read,1,false))
                using(var write=new FileStream(writer,FileAccess.Write,1,false)){
                    var buffer=new byte[4096];
                    string pending="";
                    var clock=Stopwatch.StartNew();
                    bool confirmed=false,asked=false,rejected=false;
                    int prompts=0;
                    while(WaitForSingleObject(child.Process,25)==258){
                        int count;
                        if(PeekNamedPipe(reader,IntPtr.Zero,0,IntPtr.Zero,out count,IntPtr.Zero) && count>0) {
                            int n=read.Read(buffer,0,Math.Min(buffer.Length,count));
                            pending+=Encoding.UTF8.GetString(buffer,0,n);
                            if(pending.Length>16384)pending=pending.Substring(pending.Length-8192);
                            var plain=Ansi.Replace(pending,"").Trim();
                            if(!Question.IsMatch(plain))continue;
                            bool yes=false;
                            // Paper may first ask to save or re-sync a different workspace.
                            // Decline those offers so no saved sign-in is replaced.
                            if(!asked && Overwrite.IsMatch(plain)){
                                asked=true;
                                yes=approve();
                                confirmed=yes;
                                rejected=!yes;
                            }
                            var answer=Encoding.ASCII.GetBytes(yes?"y\r":"n\r");
                            write.Write(answer,0,answer.Length);write.Flush();
                            pending="";clock.Restart();
                            if(++prompts>4)throw new ApplicationException("Paper asked an unexpected question. No further answers were sent.");
                        }
                        if(!confirmed && clock.Elapsed.TotalSeconds>30) {
                            throw new ApplicationException("Paper did not finish the confirmation. Refresh accounts before trying again.");
                        }
                    }
                    uint exit;
                    Require(GetExitCodeProcess(child.Process,out exit));
                    if(rejected)return false;
                    if(exit!=0)throw new ApplicationException("Paper did not complete the switch. Refresh accounts and check the selected sign-in.");
                    return true;
                }
            } finally {
                if(child.Thread!=IntPtr.Zero)CloseHandle(child.Thread);
                if(child.Process!=IntPtr.Zero)CloseHandle(child.Process);
                if(initialized)DeleteProcThreadAttributeList(attributes);
                if(attributes!=IntPtr.Zero)Marshal.FreeHGlobal(attributes);
                foreach(var handle in new[]{input,writer,reader,output})if(handle!=null)handle.Dispose();
                if(terminal!=IntPtr.Zero)ClosePseudoConsole(terminal);
            }
        }
    }
}
