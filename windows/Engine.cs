using System;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using YamlDotNet.RepresentationModel;

namespace Zexian
{
    internal static class Binary
    {
        internal const string Version="1.19.35";
        internal const string Expected="c9fd94ddd922bbf0151d046f3b3db4f4be02da9f8bfc32cf288acde0cd507f27";
        static object gate=new object();
        static bool Matches(string file){
            try {
                if(!File.Exists(file)||new FileInfo(file).Length!=61241856L)return false;
                using(var f=File.OpenRead(file))using(var hash=new SHA256Cng()){
                    return BitConverter.ToString(hash.ComputeHash(f)).Replace("-","").ToLowerInvariant()==Expected;
                }
            }catch{return false;}
        }
        public static string Ready(){
            lock(gate){
                try {
                    if(!Environment.Is64BitOperatingSystem)throw new UserError("独立版内核需要 64 位 Windows。");
                    string dir=Path.Combine(Vault.Home,"engine",Version);
                    Directory.CreateDirectory(dir);
                    string target=Path.Combine(dir,"mihomo.exe");
                    if(Matches(target))return target;
                    string stage=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
                    try {
                        using(var resource=Program.Resource("mihomo.zip"))
                        using(var archive=new ZipArchive(resource,ZipArchiveMode.Read)){
                            var item=archive.Entries.Single(e=>e.Name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase));
                            if(item.Length!=61241856L)throw new UserError("内置内核包校验失败，请重新获取独立版。");
                            using(var src=item.Open())
                            using(var dst=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                                src.CopyTo(dst);dst.Flush(true);
                            }
                        }
                        if(!Matches(stage))throw new UserError("内置内核校验不匹配，已停止启动。");
                        if(File.Exists(target))File.Replace(stage,target,null);
                        else File.Move(stage,target);
                        using(var license=Program.Resource("Mihomo.LICENSE.txt"))
                        using(var output=File.Create(Path.Combine(dir,"LICENSE.txt")))license.CopyTo(output);
                    }finally{if(File.Exists(stage))File.Delete(stage);}
                    return target;
                }catch(UserError){throw;}
                catch{throw new UserError("无法准备内置代理内核。请确认磁盘可写且至少有 100 MB 空间。");}
            }
        }
    }

    internal static class SocketOwner
    {
        [DllImport("iphlpapi.dll",SetLastError=true)]
        static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool sort,int family,int tableClass,uint reserved);
        internal static bool Owns(int pid,IEnumerable<int> ports) {
            var need=new HashSet<int>(ports.Where(p=>p>0));
            if(need.Count==0)return true;
            int bytes=0;
            GetExtendedTcpTable(IntPtr.Zero,ref bytes,false,2,3,0);
            if(bytes<=0||bytes>10000000)return false;
            var table=Marshal.AllocHGlobal(bytes);
            try {
                if(GetExtendedTcpTable(table,ref bytes,false,2,3,0)!=0)return false;
                int n=Marshal.ReadInt32(table);
                if(n<0||n>(bytes-4)/24)return false;
                for(int i=0;i<n;i++){
                    int off=4+24*i;
                    if(Marshal.ReadInt32(table,off+20)!=pid||Marshal.ReadInt32(table,off+4)!=0x0100007F)continue;
                    int port=(Marshal.ReadByte(table,off+8)<<8)|Marshal.ReadByte(table,off+9);
                    need.Remove(port);
                }
                return need.Count==0;
            }finally{Marshal.FreeHGlobal(table);}
        }
        internal static void CheckFree(int port){
            var listener=new TcpListener(IPAddress.Loopback,port);
            try{listener.ExclusiveAddressUse=true;listener.Start();}
            catch(SocketException){throw new UserError("本机端口 "+port+" 已被占用。请在设置中换一个端口。");}
            finally{listener.Stop();}
        }
    }

    internal sealed class CoreClient
    {
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
        readonly string name;
        readonly int pid;
        public CoreClient(string pipeName,int process){name=pipeName;pid=process;}

        Reply Call(string method,string path,string body,int timeout,CancellationToken token){
            token.ThrowIfCancellationRequested();
            using(var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
                pipe.Connect(Math.Min(650,timeout));
                uint actual;
                if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out actual)||actual!=pid)throw new UserError("内核控制通道与本次启动的进程不匹配，已停止。");
                Action stop=delegate{try{pipe.Dispose();}catch{}};
                using(var timer=new Timer(delegate{stop();},null,timeout,Timeout.Infinite))
                using(var cancel=token.Register(stop)){
                    byte[] data=body==null?new byte[0]:Encoding.UTF8.GetBytes(body);
                    string headers=method+" "+path+" HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\nAccept: application/json\r\n"+
                        (body==null?"":"Content-Type: application/json\r\nContent-Length: "+data.Length.ToString(CultureInfo.InvariantCulture)+"\r\n")+"\r\n";
                    byte[] h=Encoding.ASCII.GetBytes(headers);
                    pipe.Write(h,0,h.Length);if(data.Length>0)pipe.Write(data,0,data.Length);
                    pipe.Flush();return Reply.Read(pipe,4194304);
                }
            }
        }
        public string Selected(string group,int timeout=2200) {
            var r=Call("GET","/proxies/"+group,null,timeout,CancellationToken.None);
            if(r.Status!=200)throw new UserError("无法读取独立内核的代理选择（HTTP "+r.Status+"）。");
            return Json.Read(r.Text).Str("now");
        }
        public void Set(string group,string node,CancellationToken token){
            var r=Call("PUT","/proxies/"+group,Json.Stringify(new{name=node}),3000,token);
            if(r.Status!=204||Selected(group)!=node)throw new UserError("节点切换没有生效。");
        }
        internal bool RulesReady(){
            var reply=Call("GET","/providers/rules",null,1800,CancellationToken.None);
            if(reply.Status!=200)return false;
            var sets=Json.Read(reply.Text).Get("providers") as Dictionary<string,object>;
            foreach(var name in new[]{"cn-domains","cn-ips"}){
                var data=sets.Get(name) as Dictionary<string,object>;
                if(data==null||Convert.ToInt32(data.Get("ruleCount"),CultureInfo.InvariantCulture)<1000)return false;
            }
            return true;
        }
        public void DropAll(){
            var r=Call("DELETE","/connections",null,3600,CancellationToken.None);
            if(r.Status!=204&&r.Status!=200)throw new UserError("旧线路未能断开。");
        }
        public int Delay(string id,CancellationToken token) {
            foreach(string url in new[]{"https://cp.cloudflare.com/generate_204","https://www.gstatic.com/generate_204"}){
                token.ThrowIfCancellationRequested();
                try{
                    var r=Call("GET","/proxies/"+id+"/delay?url="+Uri.EscapeDataString(url)+"&timeout=4500&expected=204",null,6300,token);
                    if(r.Status!=200)continue;
                    int delay=Convert.ToInt32(Json.Read(r.Text).Get("delay"),CultureInfo.InvariantCulture);
                    if(delay>0&&delay<=60000)return delay;
                }catch(OperationCanceledException){throw;}catch{}
            }
            token.ThrowIfCancellationRequested();
            return 0;
        }
    }

    // A new process receives ONLY the selected-country nodes by stdin. Its
    // user-facing listener uses the private selector, or the locally bundled CN exceptions.
    // REJECT is the first member and no DIRECT or automatic fallback is present.
    internal sealed class Session : IDisposable
    {
        internal const string Route="ZxAllowed";
        private ChildCore child;
        private CoreClient api;
        private readonly List<ProbePort> lanes;
        public readonly List<Node> Nodes;
        public readonly int Port;
        public readonly bool Verify;
        public readonly string Signature;
        public string Target {get;private set;}
        public bool Blocked {get{return Target==Choice.Deny;}}
        public bool Running {get{return child!=null&&child.Alive;}}
        public int Pid {get{return child==null?0:child.Id;}}
        static YamlMappingNode Selector(string name,IEnumerable<Node> nodes){
            var keys=new YamlSequenceNode(new YamlScalarNode(Choice.Deny));
            foreach(Node n in nodes)keys.Add(new YamlScalarNode(n.Id));
            return new YamlMappingNode{{"name",name},{"type","select"},{"proxies",keys}};
        }
        internal static string Configuration(string pipe,IList<Node> nodes,int port,IEnumerable<ProbePort> probes,bool split=false) {
            var proxies=new YamlSequenceNode();
            foreach(Node n in nodes)proxies.Add(n.Entry);
            var groups=new YamlSequenceNode(Selector(Route,nodes));
            var listeners=new YamlSequenceNode();
            bool direct=split&&port!=0;
            if(port!=0) {
                var userListener=new YamlMappingNode{
                    {"name","user-in"},{"type","mixed"},{"listen","127.0.0.1"},
                    {"port",port.ToString(CultureInfo.InvariantCulture)},{"udp","true"}
                };
                if(!direct)userListener.Add("proxy",Route);
                listeners.Add(userListener);
            }
            foreach(ProbePort t in probes){
                groups.Add(Selector(t.Name,nodes));
                var user=new YamlMappingNode{{"username","check"},{"password",t.Password}};
                listeners.Add(new YamlMappingNode{
                    {"name","verify-"+t.Port},{"type","http"},{"listen","127.0.0.1"},
                    {"port",t.Port.ToString(CultureInfo.InvariantCulture)},{"proxy",t.Name},{"users",new YamlSequenceNode(user)}
                });
            }
            var root=new YamlMappingNode{
                {"mode","rule"},{"allow-lan","false"},{"ipv6","false"},{"log-level","silent"},
                {"unified-delay","true"},{"tcp-concurrent","true"},{"geo-auto-update","false"},
                {"profile",new YamlMappingNode{{"store-selected","false"},{"store-fake-ip","false"}}},
                {"external-controller-pipe",Y.Quote(@"\\.\pipe\"+pipe)},
                {"proxies",proxies},{"proxy-groups",groups},{"listeners",listeners},
                {"rules",new YamlSequenceNode(new YamlScalarNode("MATCH,REJECT"))}
            };
            if(direct){
                // Only literal destination IPs are checked by the IP rule. Do not do
                // a local DNS lookup just to decide how to route a foreign domain.
                root.Add("rule-providers",new YamlMappingNode{
                    {"cn-domains",new YamlMappingNode{{"type","file"},{"behavior","domain"},{"format","mrs"},{"path","./geosite.mrs"}}},
                    {"cn-ips",new YamlMappingNode{{"type","file"},{"behavior","ipcidr"},{"format","mrs"},{"path","./geoip.mrs"}}}
                });
                root.Children[new YamlScalarNode("rules")]=new YamlSequenceNode(
                    new YamlScalarNode("DOMAIN-SUFFIX,cn,DIRECT"),
                    new YamlScalarNode("RULE-SET,cn-domains,DIRECT"),
                    new YamlScalarNode("RULE-SET,cn-ips,DIRECT,no-resolve"),
                    new YamlScalarNode("MATCH,"+Route));
            }
            return Y.Encode(root);
        }
        internal Session(Snapshot snapshot,HashSet<string> regions,int port,bool verify,CancellationToken token,bool split=false){
            Nodes=snapshot.Eligible(regions).OrderBy(n=>Regions.Order.IndexOf(n.Code)).ThenBy(n=>n.Name,StringComparer.Ordinal).ToList();
            Verify=verify;Port=port;Signature=snapshot.Signature;Target=Choice.Deny;
            if(Nodes.Count==0&&(regions.Count==0||port==0))throw new UserError("勾选的地区暂时没有可用节点。");
            string pipe="Zexian-Solo-"+Guid.NewGuid().ToString("N");
            string exe=Binary.Ready();
            if(port>0)SocketOwner.CheckFree(port);
            int count=verify?Math.Min(6,Nodes.Count):0;
            do{lanes=ProbePort.Reserve(Enumerable.Range(1,count).Select(n=>"CheckLane"+n));}while(lanes.Any(t=>t.Port==port));
            try{
                token.ThrowIfCancellationRequested();
                child=new ChildCore(exe,Configuration(pipe,Nodes,port,lanes,split),token,split&&port!=0);
                api=new CoreClient(pipe,child.Id);
                var elapsed=Stopwatch.StartNew();
                while(elapsed.ElapsedMilliseconds<35000) {
                    token.ThrowIfCancellationRequested();
                    if(!child.Alive)throw new UserError("内置内核没有接受节点配置，请检查订阅格式或端口设置。");
                    try {
                        bool ready=api.Selected(Route,1400)==Choice.Deny && SocketOwner.Owns(child.Id,lanes.Select(t=>t.Port).Concat(new[]{port}));
                        if(ready&&(!split||port==0||api.RulesReady()))return;
                    }catch(UserError ex){
                        if(!ex.Message.Contains("HTTP 404")&&!ex.Message.Contains("HTTP 503"))throw;
                    }catch{}
                    token.WaitHandle.WaitOne(80);
                }
                throw new UserError("内置内核启动超时，请稍后重试或更换本机端口。");
            }catch(UserError){Dispose();throw;}
            catch(OperationCanceledException){Dispose();throw;}
            catch{Dispose();throw new UserError("内置内核未能启动，请检查系统环境和本机端口。");}
        }
        internal static void Validate(Plan plan,CancellationToken token) {
            var s=plan.Catalog();
            using(var session=new Session(s,new HashSet<string>(s.Nodes.Values.Select(n=>n.Code)),0,false,token)){
                if(!session.Running||session.api.Selected(Route)!=Choice.Deny)throw new UserError("节点验证失败，已保留现有订阅。");
            }
        }

        string IdOf(string name){
            if(name==Choice.Deny)return Choice.Deny;
            var n=Nodes.FirstOrDefault(node=>node.Name==name);
            if(n==null)throw new UserError("尝试连接的节点不属于所选地区，已拒绝。");
            return n.Id;
        }
        public void Apply(string name,bool closeOld) {
            if(!Running)throw new UserError("独立内核意外退出。");
            string id=IdOf(name);
            if(api.Selected(Route)!=id)api.Set(Route,id,CancellationToken.None);
            Target=name;
            if(closeOld)api.DropAll();
        }
        public bool Guard() {
            if(!Running||!SocketOwner.Owns(child.Id,new[]{Port}))throw new UserError("本机端口已失去连接。");
            if(api.Selected(Route)==IdOf(Target))return false;
            Apply(Target,true);return true;
        }
        public int Ping(string target,CancellationToken token){return api.Delay(IdOf(target),token);}
        public void Dispose(){
            if(child!=null){child.Dispose();child=null;}
        }

        static Measurement Mark(Node n,int delay,string note,bool ok,bool finished,string country=null,string detail=null) {
            return new Measurement{Node=n,Delay=delay,Note=note,Accepted=ok,Finished=finished,Exit=country,Detail=detail};
        }
        public List<Measurement> Test(CancellationToken token,Action<Measurement> report) {
            var results=new ConcurrentBag<Measurement>();
            var queue=new ConcurrentQueue<Node>(Nodes.OrderByDescending(n=>n.Name==Target));
            var options=new ParallelOptions{MaxDegreeOfParallelism=6,CancellationToken=token};
            Action<Measurement> finish=m=>{results.Add(m);report(m);};
            Parallel.For(0,Math.Min(6,Nodes.Count),options,worker=>{
                ProbePort t=Verify?lanes[worker]:null;
                Node n;
                while(queue.TryDequeue(out n)) {
                    token.ThrowIfCancellationRequested();
                    report(Mark(n,0,"测速中",false,false));
                    int ms=api.Delay(n.Id,token);
                    if(ms<=0){finish(Mark(n,0,"不可用",false,true,null,"两次 HTTPS 延迟测试均未成功。"));continue;}
                    if(!Verify){finish(Mark(n,ms,"按名称",true,true,null,"仅按节点名称筛选，没有验证出口。"));continue;}
                    report(Mark(n,ms,"核验中",false,false));
                    string loc=null;
                    try{
                        api.Set(t.Name,n.Id,token);
                        loc=ExitProbe.Check(t,token);
                    }catch(OperationCanceledException){throw;}catch{}
                    finally{
                        try{if(Running)api.Set(t.Name,Choice.Deny,CancellationToken.None);}catch{}
                    }
                    token.ThrowIfCancellationRequested();
                    bool ok=!string.IsNullOrEmpty(loc)&&loc==n.Code;
                    string state=ok?"已核验":(loc==null?"未核实":"出口 "+Regions.Label(loc));
                    string detail=ok?"检测到的出口为"+Regions.Label(loc)+"，与节点标注一致。":
                        (loc==null?"未获得可信的出口地区，已排除。":"标注为"+Regions.Label(n.Code)+"，检测到"+Regions.Label(loc)+"，已排除。");
                    finish(Mark(n,ms,state,ok,true,loc,detail));
                }
            });
            token.ThrowIfCancellationRequested();
            return results.ToList();
        }
    }
}
