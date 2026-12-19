using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Runtime.InteropServices;
using YamlDotNet.RepresentationModel;

namespace Zexian
{
    internal sealed class ProbePort
    {
        public string Name,Password;
        public int Port;
        public static List<ProbePort> Reserve(IEnumerable<string> names) {
            var leases=new List<TcpListener>();
            var tickets=new List<ProbePort>();
            try {
                foreach(string name in names) {
                    var lease=new TcpListener(IPAddress.Loopback,0);
                    lease.ExclusiveAddressUse=true;
                    leases.Add(lease);
                    lease.Start();
                    tickets.Add(new ProbePort{Name=name,Port=((IPEndPoint)lease.LocalEndpoint).Port,Password="k"+Guid.NewGuid().ToString("N")});
                }
                return tickets;
            } finally {foreach(var lease in leases)lease.Stop();}
        }
    }

    // Closing this process or its job handle also terminates a still-running probe.
    internal sealed class ChildCore : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct JobInfo {
            public long UserTime,JobTime;
            public uint Flags;
            public UIntPtr MinWorking,MaxWorking;
            public uint Processes;
            public UIntPtr Affinity;
            public uint Priority,Scheduling;
            public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
            public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateJobObject(IntPtr security,string name);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetInformationJobObject(IntPtr h,int info,ref JobInfo data,uint length);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool AssignProcessToJobObject(IntPtr h,IntPtr process);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
        IntPtr job;
        Process process;
        string temp;

        public ChildCore(string corePath, string yaml, CancellationToken token,bool split=false) {
            try {
                temp=Path.Combine(Vault.Home,"sessions",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                if(split)foreach(string file in new[]{"geosite.mrs","geoip.mrs"}){
                    using(var input=Program.Resource(file))
                    using(var output=new FileStream(Path.Combine(temp,file),FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
                }
                job=CreateJobObject(IntPtr.Zero,null);
                JobInfo info=new JobInfo{Flags=0x00002000}; // KILL_ON_JOB_CLOSE
                if(job==IntPtr.Zero || !SetInformationJobObject(job,9,ref info,(uint)Marshal.SizeOf(typeof(JobInfo))))
                    throw new UserError("无法创建受控代理进程。");
                var psi=new ProcessStartInfo {
                    FileName=corePath,WorkingDirectory=temp,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    Arguments="-d \""+temp+"\" -f -"
                };
                // The proxy credentials stay in memory. Never use -config or a file for this payload.
                process=Process.Start(psi);
                if(process==null || !AssignProcessToJobObject(job,process.Handle))throw new UserError("无法管理代理进程的生命周期。");
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                byte[] bytes=Encoding.UTF8.GetBytes(yaml);
                try {
                    using(Stream stdin=process.StandardInput.BaseStream){stdin.Write(bytes,0,bytes.Length);}
                } finally {Array.Clear(bytes,0,bytes.Length);}
                token.ThrowIfCancellationRequested();
            }catch {Dispose();throw;}
        }
        internal int Id {get{return process.Id;}}
        internal bool Alive {get {try{return process!=null&&!process.HasExited;}catch{return false;}}}

        public void Dispose() {
            if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
            if(process!=null) {
                try{if(!process.HasExited && !process.WaitForExit(900)){process.Kill();process.WaitForExit(1000);}}catch{}
                process.Dispose();process=null;
            }
            if(temp!=null) {
                // Windows can retain the process working-directory and database
                // handles briefly after termination. Retry locked files only in
                // this instance's directory, never walk or remove other content.
                for(int attempt=0;attempt<9;attempt++) {
                    try {
                        if(!Directory.Exists(temp))break;
                        if((File.GetAttributes(temp)&FileAttributes.ReparsePoint)!=0)break;
                        foreach(string file in new[]{"cache.db","config.yaml","geosite.mrs","geoip.mrs"}) {
                            string p=Path.Combine(temp,file);
                            if(File.Exists(p))File.Delete(p);
                        }
                        Directory.Delete(temp,false);
                        break;
                    }catch(Exception ex){
#if QA
                        if(attempt==0 || attempt==8)Console.WriteLine("Temp cleanup retry "+attempt+" "+ex.GetType().Name+" "+ex.HResult.ToString("X"));
#else
                        if(!(ex is IOException)&&!(ex is UnauthorizedAccessException))break;
#endif
                        if(attempt<8)Thread.Sleep(40*(attempt+1));
                    }
                }
                temp=null;
            }
        }
    }

    internal static class ExitProbe
    {
        private static void Send(Stream stream,string message) {
            byte[] b=Encoding.ASCII.GetBytes(message);
            stream.Write(b,0,b.Length);stream.Flush();
        }
        internal static string Country(string text) {
            var match=Regex.Match(text,@"(?m)^loc=([A-Z]{2})\r?$",RegexOptions.CultureInvariant);
            if(!match.Success||match.Groups[1].Value=="XX"||match.Groups[1].Value=="T1")return null;
            return match.Groups[1].Value;
        }

        private static string Via(ProbePort t,string host,CancellationToken token) {
            using(var client=new TcpClient(AddressFamily.InterNetwork)) {
                Action close=delegate{try{client.Close();}catch{}};
                using(var timer=new Timer(delegate{close();},null,7000,Timeout.Infinite))
                using(var registration=token.Register(close)) {
                    client.ReceiveTimeout=5500;client.SendTimeout=5500;
                    client.Connect(IPAddress.Loopback,t.Port);
                    var ns=client.GetStream();
                    string auth=string.IsNullOrEmpty(t.Password)?"":"Proxy-Authorization: Basic "+Convert.ToBase64String(Encoding.ASCII.GetBytes("check:"+t.Password))+"\r\n";
                    Send(ns,"CONNECT "+host+":443 HTTP/1.1\r\nHost: "+host+":443\r\n"+auth+"\r\n");
                    if(Reply.Read(ns,0,true).Status!=200)return null;
                    using(var tls=new SslStream(ns,false)) {
                        // Use Windows certificate and host validation, with no insecure fallback.
                        tls.AuthenticateAsClient(host,null,SslProtocols.Tls12,false);
                        Send(tls,"GET /cdn-cgi/trace HTTP/1.1\r\nHost: "+host+"\r\nAccept: text/plain\r\nUser-Agent: Zexian/2.0\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n");
                        var reply=Reply.Read(tls,32768);
                        return reply.Status==200 ? Country(reply.Text) : null;
                    }
                }
            }
        }
        public static string Check(ProbePort t,CancellationToken token) {
            foreach(string host in new [] {"www.cloudflare.com","one.one.one.one"}) {
                token.ThrowIfCancellationRequested();
                try{string loc=Via(t,host,token);if(loc!=null)return loc;}
                catch(OperationCanceledException){throw;}catch{}
            }
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

}
