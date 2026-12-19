#if QA
using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YamlDotNet.RepresentationModel;

namespace Zexian
{
    internal static class Tests
    {
        static int count;
        static string folder;
        static void Assert(bool valid,string message){
            if(!valid)throw new Exception("FAILED "+message);
            Interlocked.Increment(ref count);
        }
        static void ExpectFailure(Action operation,string label) {
            try{operation();}catch(UserError){Assert(true,label);return;}
            throw new Exception("Expected rejection: "+label);
        }
        static void WaitUntil(Func<bool> verify,int millis,string label){
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<millis){
                if(verify()){Assert(true,label);return;}
                Thread.Sleep(80);
            }
            throw new Exception("Timeout "+label);
        }
        [STAThread]
        public static int Main(string[] args){
            Console.OutputEncoding=Encoding.UTF8;
            try{Program.Prepare();return Run(args);}
            catch(Exception e){
                Console.WriteLine(e.GetType().Name+" "+(e is UserError||e.GetType()==typeof(Exception)?e.Message:"")+" "+e.StackTrace);
                if(e.InnerException!=null)Console.WriteLine("Inner "+e.InnerException.GetType().Name);
                return 1;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Run(string[] args){
            folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"qa");
            Directory.CreateDirectory(folder);
            // Real subscription data, if explicitly requested, stays in memory.
            Plan real=args.Contains("--live")?Vault.Load():null;
            var os=new WindowsSettings();
            var before=os.Query();
            Console.WriteLine("Read-only Windows query OK. Has proxy="+before.OtherProxy+" flags="+before.Flags);
            Vault.Home=Path.Combine(folder,"isolated");
            if(File.Exists(Vault.DataPath))File.Delete(Vault.DataPath);
            if(File.Exists(Vault.PrefPath))File.Delete(Vault.PrefPath);
            if(File.Exists(Vault.BackupPath))File.Delete(Vault.BackupPath);
            var example=Example();
            Unit(example);
            if(args.Contains("--ui"))Screens(example);
            if(args.Contains("--engine"))OfflineEngine(example);
            if(args.Contains("--live")){
                Assert(real!=null,"encrypted profile available");
                Online(real,args.Contains("--timer"));
            }
            var after=os.Query();
            Assert(before.Server==after.Server&&before.Bypass==after.Bypass&&before.Flags==after.Flags&&before.Pac==after.Pac,"real Windows settings unchanged");
            string sessions=Path.Combine(Vault.Home,"sessions");
            Assert(!Directory.Exists(sessions)||Directory.GetDirectories(sessions).Length==0,"test process directories released");
            Console.WriteLine("PASS "+count+" assertions. Windows proxy unchanged.");
            return 0;
        }

        static Plan Example(){
            string[] codes={"JP","HK","US","SG","TW","KR","MY","GB","DE","CA","TR","TH","RU","ID","VN","AU"};
            int[] sizes={8,8,13,6,5,3,2,2,2,1,1,1,1,1,1,1};
            var yaml=new StringBuilder("external-controller: 0.0.0.0:9000\nallow-lan: true\ntun: {enable: true}\nproxies:\n");
            for(int i=0;i<codes.Length;i++)for(int j=0;j<sizes[i];j++)
                yaml.AppendLine("- {name: '"+Regions.Label(codes[i])+" "+(j+1).ToString("00")+(j%2==0?" · 优选":" · 标准")+"', type: http, server: 127.0.0.1, port: 1}");
            yaml.AppendLine("rules: [MATCH,DIRECT]");
            return Feed.Parse(yaml.ToString(),"https://example.invalid/s?token=secret-only","在线订阅");
        }
        sealed class SimulatedWindows:IWindowsSettings {
            public InternetSettings Data=new InternetSettings{Flags=15,Server="127.0.0.1:9999",Bypass="localhost;*.invalid",Pac="http://example.invalid/test"};
            public int Writes;
            public bool RejectNext;
            public InternetSettings Query(){return Data;}
            public void Apply(InternetSettings s){
                if(RejectNext){RejectNext=false;throw new UserError("synthetic failure");}
                Data=s;Writes++;
            }
        }
        static string Base(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));}
        static void Unit(Plan p){
            foreach(string key in Regions.Order){
                Assert(Regions.Detect(Regions.Label(key))==key,"Chinese region "+key);
                Assert(Regions.Detect(key+" 01")==key,"ISO "+key);
            }
            var s=p.Catalog();
            Assert(s.Nodes.Count==56&&s.Nodes.Values.Select(n=>n.Code).Distinct().Count()==16,"fixture counts");
            Assert(Regions.Detect("🇯🇵 新加坡")==null&&Regions.Detect("香港 > 美国")==null,"conflicting region blocked");
            Assert(Regions.Detect("新加坡 · 剩余流量 10G")==null,"notice excluded");
            Assert(Regions.Detect("印度尼西亚 1")=="ID","overlapping labels");
            Assert(Regions.Detect("🇨🇦 Toronto #4")=="CA","flag and city");
            Assert(Regions.Detect("荷兰 Amsterdam")=="NL","multiple agreeing names");
            Assert(s.Eligible(new HashSet<string>{"US","JP"}).Count()==21,"multi-select union");
            Assert(s.Eligible(new HashSet<string>()).Count()==0,"empty allowlist");
            Assert(!p.Payload.Contains("external-controller")&&!p.Payload.Contains("allow-lan")&&!p.Payload.Contains("rules")&&!p.Payload.Contains("tun:"),"feed cannot set control API or network policy");
            Assert(Feed.ValidUrl(p.Address)&&!Feed.ValidUrl("file:///example")&&!Feed.ValidUrl("https://x:y@a.b")&&!Feed.ValidUrl("https://host/\n"),"url validation");
            ExpectFailure(()=>Feed.Parse("<html>test</html>",null,""),"html");
            ExpectFailure(()=>Feed.Parse("proxies: []",null,""),"empty proxies");
            ExpectFailure(()=>Feed.Parse("proxy-providers:\n  p: {type: http, url: 'https://example.invalid'}",null,""),"unrequested external provider");
            ExpectFailure(()=>Feed.Parse("proxies:\n- {name: '日本',type: http,server: 127.0.0.1,port: 9,dialer-proxy: DIRECT}",null,""),"chained outbounds");
            ExpectFailure(()=>Feed.Parse("proxies:\n- {name: '美国', type: direct, server: 127.0.0.1, port: 1}",null,""),"direct forbidden");
            ExpectFailure(()=>Feed.Parse("proxies:\n- {name: '美国', type: http,server: 127.0.0.1,port: 1,ca: 'secret.pem'}",null,""),"local path forbidden");
            ExpectFailure(()=>Feed.Parse("proxies:\n- {name: '美国', type: http,server: 127.0.0.1,port: 99999}",null,""),"invalid port");
            var dupe=Feed.Parse("proxies:\n- {name: '日本 #1', type: http, server: 127.0.0.1, port: 1}\n- {name: '日本 #1', type: http, server: 127.0.0.1, port: 1}\n",null,"file");
            Assert(dupe.Catalog().Nodes.Count==2,"duplicate names isolated");
            var uris="ss://"+Base("aes-256-gcm:secret")+"@example.invalid:443#JP-01\n"+
                "vless://11111111-1111-1111-1111-111111111111@example.invalid:443?security=tls&type=ws&host=example.invalid&path=%2Ftest#SG-02\n"+
                "vmess://"+Base(@"{""v"":""2"",""ps"":""美国 02"",""add"":""example.invalid"",""port"":443,""id"":""11111111-1111-1111-1111-111111111111"",""net"":""tcp""}")+"\n"+
                "trojan://samplepass@example.invalid:443?security=tls#%E9%A6%99%E6%B8%AF-01\nhy2://sample@example.invalid:443#CA05";
            var decoded=Feed.Parse(Base(uris),null,"");
            Assert(decoded.Catalog().Nodes.Count==5&&decoded.Payload.Contains("ws-opts"),"base64 links");
            Assert(Feed.Parse(uris,null,"").Catalog().Nodes.Count==5,"direct URI list");
            Assert(ExitProbe.Country("fl=0\nloc=US\ncolo=HKG\n")=="US","trace country");
            Assert(ExitProbe.Country("loc=XX\n")==null,"unknown country");
            var allowed=new HashSet<string>{"JP","SG"};
            var jp=s.Nodes.Values.First(n=>n.Code=="JP");
            var sg=s.Nodes.Values.First(n=>n.Code=="SG");
            var us=s.Nodes.Values.First(n=>n.Code=="US");
            var wrong=Ok(us,1);
            var a=Ok(jp,102);var b=Ok(sg,90);
            Assert(Choice.Best(s,allowed,new[]{a,b,wrong},true,0,null)==sg.Name,"choose only allowed");
            Assert(Choice.Best(s,allowed,new[]{a,b,wrong},true,25,jp.Name)==jp.Name,"keep within margin");
            a.Exit="US";b.Exit=null;
            Assert(Choice.Best(s,allowed,new[]{a,b,wrong},true,0,null)=="REJECT","reject unverified and wrong regions");
            Assert(Choice.Best(s,allowed,new[]{a,b,wrong},false,0,null)==sg.Name,"name-only explicit");
            Assert(Choice.Best(s,allowed,new Measurement[0],true,0,null)=="REJECT","all unavailable blocked");
            var body=Session.Configuration("example",new[]{jp,sg},17890,new ProbePort[0]);
            Assert(body.Contains("MATCH,REJECT")&&!body.Contains("DIRECT")&&!body.Contains(us.Id)&&body.Contains(jp.Id)&&body.Contains(sg.Id),"only selected leaf nodes in kernel");
            Assert(body.Contains("127.0.0.1")&&!body.Contains("0.0.0.0"),"loopback only");
            string split=Session.Configuration("example",new[]{jp,sg},17890,new ProbePort[0],true);
            Assert(!split.Contains(us.Id)&&split.Contains("MATCH,ZxAllowed")&&!split.Contains("MATCH,DIRECT"),"split keeps default proxy selection");
            Assert(split.Contains("RULE-SET,cn-domains,DIRECT")&&split.Contains("cn-ips,DIRECT,no-resolve")&&split.Contains("DOMAIN-SUFFIX,cn,DIRECT"),"local CN rules only");
            var parsed=(YamlMappingNode)Y.Parse(split);
            Assert(Y.Get((YamlMappingNode)((YamlSequenceNode)Y.Get(parsed,"listeners")).Children[0],"proxy")==null,"split listener enters rule engine");
            Assert(!Session.Configuration("sample",new[]{jp},0,new ProbePort[0],true).Contains("DIRECT"),"test path never goes direct");
            Vault.Save(p);
            Assert(Vault.Load().Payload==p.Payload&&Vault.Load().Address==p.Address,"DPAPI roundtrip");
            Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(Vault.DataPath)).Contains("secret-only"),"no plaintext token");
            Vault.Remove();Assert(!Vault.HasProfile,"profile removal");
            var win=new SimulatedWindows();
            var routePref=new Options{ChinaDirect=true};
            Vault.Save(routePref);
            Assert(Vault.LoadOptions().ChinaDirect,"route setting persisted");
            var old=win.Query();
            using(var lease=new ProxyLease(win)){
                lease.Acquire(17890);
                Assert(lease.Owns()&&File.Exists(Vault.BackupPath),"backed up before changing proxy");
                Assert(win.Query().PointsAt(17890)&&win.Query().Pac==old.Pac,"lease points at dedicated port");
            }
            Assert(win.Query().Server==old.Server&&win.Query().Bypass==old.Bypass&&win.Query().Flags==old.Flags&&!File.Exists(Vault.BackupPath),"restore flags server bypass and PAC");
            using(var lease=new ProxyLease(win)){
                lease.Acquire(17890);
                win.Data=new InternetSettings{Flags=2,Server="127.0.0.1:9876"};
            }
            Assert(win.Query().Server=="127.0.0.1:9876","respect outside changes");
            win.RejectNext=true;
            using(var lease=new ProxyLease(win))ExpectFailure(()=>lease.Acquire(17890),"failure recovery");
            Assert(!File.Exists(Vault.BackupPath)&&win.Query().Server=="127.0.0.1:9876","failure leaves prior route intact");
            win.Data=InternetSettings.Local(18020,old);
            Assert(ProxyLease.RestoreIfMine(win,new RestorePoint{Port=18020,Prior=old})&&win.Query()==old,"crash restore only if current owner");
            Console.WriteLine("Parser, allowlist, vault and simulated lease tests passed.");
        }

        static Measurement Ok(Node n,int delay){
            return new Measurement{Node=n,Accepted=true,Delay=delay,Exit=n.Code,Note="已核验",Finished=true};
        }

        // All targets resolve to this disposable local fixture. The proxy
        // selector stays on REJECT. Only an explicit DIRECT match can arrive.
        static void TestTraffic(Snapshot state, CancellationToken ct) {
            var candidate=state.Nodes.Values.First(n=>n.Code=="CA");
            var endpoint=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
            endpoint.Start();
            int port=((System.Net.IPEndPoint)endpoint.LocalEndpoint).Port;
            int proxy=ProbePort.Reserve(new[]{"traffic"}).First().Port;
            int connected=0;
            var server=new Thread(new ThreadStart(delegate{
                try{
                    while(true)using(var socket=endpoint.AcceptTcpClient()) {
                        socket.ReceiveTimeout=3000;socket.SendTimeout=3000;
                        using(var stream=socket.GetStream()) {
                            var bytes=new byte[2048];
                            int n=stream.Read(bytes,0,bytes.Length);
                            if(n==0)continue;
                            Interlocked.Increment(ref connected);
                            byte[] message=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 8\r\nConnection: close\r\n\r\nverified");
                            stream.Write(message,0,message.Length);
                        }
                    }
                }catch(System.Net.Sockets.SocketException){}catch(ObjectDisposedException){}
            }));
            server.IsBackground=true;
            server.Start();
            try {
                foreach(bool china in new[]{true,false}) {
                    string pipe="ZxFixture"+Guid.NewGuid().ToString("N");
                    var cfg=(YamlMappingNode)Y.Parse(Session.Configuration(pipe,new[]{candidate},proxy,new ProbePort[0],china));
                    var hosts=new YamlMappingNode();
                    foreach(string h in new[]{"www.baidu.com","fixture.invalid.cn","outside.invalid"})hosts.Add(h,"127.0.0.1");
                    cfg.Add("hosts",hosts);
                    using(var child=new ChildCore(Binary.Ready(),Y.Encode(cfg),ct,china)) {
                        WaitUntil(()=>child.Alive&&SocketOwner.Owns(child.Id,new[]{proxy}),16000,"rule test listener");
                        var client=new CoreClient(pipe,child.Id);
                        WaitUntil(()=>client.Selected(Session.Route)==Choice.Deny&&(!china||client.RulesReady()),10000,"local rule providers loaded");
                        Thread.Sleep(125);
                        foreach(string host in new[]{"www.baidu.com","fixture.invalid.cn","outside.invalid"}){
                            int before=connected;
                            string result="";
                            try {
                                using(var socket=new System.Net.Sockets.TcpClient("127.0.0.1",proxy)){
                                    socket.ReceiveTimeout=3000;socket.SendTimeout=2500;
                                    using(var io=socket.GetStream()){
                                        string dest=host+":"+port;
                                        byte[] q=Encoding.ASCII.GetBytes("GET http://"+dest+"/check HTTP/1.1\r\nHost: "+dest+"\r\nConnection: close\r\n\r\n");
                                        io.Write(q,0,q.Length);
                                        using(var reader=new StreamReader(io)) result=reader.ReadToEnd();
                                    }
                                }
                            }catch(IOException){}catch(System.Net.Sockets.SocketException){}
                            bool expected=china&&host!="outside.invalid";
                            Assert(result.Contains("verified")==expected&&connected-before==(expected?1:0),"actual rule result "+china+" "+host);
                        }
                    }
                }
            }finally{endpoint.Stop();server.Join(1000);}
        }

        static void OfflineEngine(Plan p){
            var ct=CancellationToken.None;
            Session.Validate(p,ct);
            TestTraffic(p.Catalog(),ct);
            var s=p.Catalog();
            using(var core=new Session(s,new HashSet<string>{"CA"},0,true,ct)){
                Assert(core.Running&&core.Blocked&&core.Nodes.Count==1,"isolated selector starts blocked");
                var results=core.Test(ct,m=>{});
                Assert(results.Count==1&&results.All(x=>!x.Accepted),"unreachable node excluded");
                ExpectFailure(()=>core.Apply("DIRECT",false),"DIRECT not selectable");
                ExpectFailure(()=>core.Apply(s.Nodes.Values.First(n=>n.Code=="US").Name,false),"foreign node not selectable");
            }
            int port=ProbePort.Reserve(new[]{"test"}).First().Port;
            using(var empty=new Session(s,new HashSet<string>{"ZZ"},port,true,ct)){
                Assert(empty.Running&&empty.Nodes.Count==0&&empty.Blocked,"empty country after subscription change stays blocked");
                Assert(empty.Test(ct,m=>{}).Count==0,"no probes outside empty selection");
                ExpectFailure(()=>SocketOwner.CheckFree(port),"port conflict detected");
            }
            using(var splitCore=new Session(s,new HashSet<string>{"CA"},port,true,ct,true)){
                Assert(splitCore.Running&&splitCore.Blocked&&splitCore.Nodes.Count==1,"split routing starts with proxy rejected");
                ExpectFailure(()=>splitCore.Apply("DIRECT",false),"CN mode cannot switch proxy to DIRECT");
                ExpectFailure(()=>splitCore.Apply(s.Nodes.Values.First(n=>n.Code=="US").Name,false),"split mode rejects outside country");
            }
            var o=new Options{Codes=new[]{"CA"},SystemProxy=true,Port=port,Daily=false,ChinaDirect=true};
            var fake=new SimulatedWindows();
            Report last=null;
            using(var control=new Coordinator(o,r=>Interlocked.Exchange(ref last,r),fake)){
                control.TestPlan=p;control.Start();
                WaitUntil(()=>last!=null&&last.Connected,30000,"test profile ready");
                control.Import(InputKind.File,Path.Combine(folder,"missing-input.yaml"));
                WaitUntil(()=>last.Level=="error"&&!last.Updating,15000,"bad feed rejected");
                Assert(last.Live.Nodes.Count==56&&last.Connected,"failed import preserves prior catalog");
                control.Test(o);
                control.Disconnect();
                WaitUntil(()=>!last.Testing&&!last.Busy&&last.Message.Contains("取消"),45000,"cancel");
                Assert(fake.Writes==0,"cancel never wrote system proxy");
                control.Connect(o);
                WaitUntil(()=>last.Active&&!last.Testing&&!last.Opening&&last.Blocked&&last.Level=="warning",65000,"no working nodes blocked");
                Assert(last.SystemProxy&&fake.Query().PointsAt(port),"assigned simulated system proxy");
                Assert(last.Next>DateTime.UtcNow&&last.Next<DateTime.UtcNow.AddSeconds(32),"retry 30 seconds");
                control.Import(InputKind.Update);
                WaitUntil(()=>last.Level=="error"&&last.Message.Contains("阻断"),6500,"blocked update does not use direct");
                control.Disconnect();
                WaitUntil(()=>!last.Active&&!last.Busy,12000,"disconnect release");
                Assert(fake.Query().Server=="127.0.0.1:9999","restore on disconnect");
                control.Connect(o);
                WaitUntil(()=>last.Active&&last.Blocked&&!last.Testing&&!last.Opening&&last.SystemProxy,60000,"second connection");
                control.EndCoreForCheck();
                WaitUntil(()=>last.Level=="error"&&last.Active,20000,"core failure detected");
                Assert(fake.Query().PointsAt(port),"no automatic direct fallback on core failure");
                WaitUntil(()=>last.Active&&last.Blocked&&!last.Testing&&!last.Opening&&last.Level=="warning",90000,"independent core relaunched");
                fake.Data=new InternetSettings{Flags=2,Server="127.0.0.1:9123"};
                WaitUntil(()=>!last.Active&&last.Level=="error",15000,"proxy ownership conflict detected");
                Assert(fake.Query().Server=="127.0.0.1:9123","do not overwrite external proxy switch");
            }
            Console.WriteLine("Real standalone core and synthetic failure tests passed.");
        }

        static void Online(Plan p,bool timer){
            var s=p.Catalog();
            Console.WriteLine("Independent subscription nodes="+s.Nodes.Count+" regions="+s.Nodes.Values.Select(x=>x.Code).Distinct().Count());
            int port=ProbePort.Reserve(new[]{"test"}).Single().Port;
            var cfg=new Options{Port=port,Codes=new[]{"US"},Daily=false,SystemProxy=false,Minutes=1};
            var fake=new SimulatedWindows();Report last=null;
            using(var control=new Coordinator(cfg,r=>Interlocked.Exchange(ref last,r),fake)){
                control.TestPlan=p;
                control.Start();
                WaitUntil(()=>last!=null&&last.Connected,40000,"read encrypted profile");
                control.Connect(cfg);
                WaitUntil(()=>last.Active&&!last.Blocked&&!last.Opening&&!last.Testing&&last.Last!=DateTime.MinValue,125000,"actual connection");
                Assert(fake.Writes==0&&!last.SystemProxy,"manual port does not touch system proxy");
                Assert(last.Rows.Count>0&&last.Rows.All(r=>r.Node.Code=="US"&&(!r.Accepted||r.Exit=="US")),"exit and name agree");
                Assert(s.Nodes[last.Current].Code=="US","selected node approved");
                string country=ExitProbe.Check(new ProbePort{Port=port},CancellationToken.None);
                Assert(country=="US","mixed port egress");
                Console.WriteLine("Real local port egress="+country+"; pass="+last.Rows.Count(r=>r.Accepted)+"/"+last.Rows.Count);
                var scan=last.Last;
                if(timer) {
                    WaitUntil(()=>!last.Testing&&last.Last>scan&&!last.Blocked,175000,"scheduled retest");
                    Assert((last.Last-scan).TotalSeconds>=59.0,"respected one minute");
                    Console.WriteLine("Scheduled scan completed after "+(last.Last-scan).TotalSeconds.ToString("0.0")+" seconds.");
                }
                control.Disconnect();
                WaitUntil(()=>!last.Active&&!last.Busy,13000,"local proxy disconnected");
                Assert(fake.Writes==0,"Windows stayed untouched");
                SocketOwner.CheckFree(port);
            }
        }

        static void Pump(Window w) {
            w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));w.UpdateLayout();
        }
        static void Shot(Dashboard d,string name) {
            Pump(d.Window);
            var root=d.UI<Grid>("Root");
            var image=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
            image.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var f=File.Create(Path.Combine(folder,name+".png")))png.Save(f);
            Console.WriteLine("Rendered "+name);
        }
        static void Click(Dashboard d,string key){
            var button=d.UI<Button>(key);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));Pump(d.Window);
        }
        static void Screens(Plan example){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Vault.Save(new Options{Codes=new[]{"US"}});
            var s=example.Catalog();
            using(var d=new Dashboard(true)){
                var w=d.Window;
                w.ShowInTaskbar=false;w.ShowActivated=false;w.WindowStartupLocation=WindowStartupLocation.Manual;
                w.Left=-15000;w.Top=-15000;w.Show();Pump(w);
                var r=new Report{Connected=true,Live=s,CanUpdate=true,Updated=DateTime.UtcNow,Rows=new List<Measurement>(),Message="订阅已就绪，选择地区后即可测速或连接。",Level="info",Source="在线订阅"};
                d.Render(r);Shot(d,"home");
                d.UI<RadioButton>("ChinaDirect").IsChecked=true;
                Assert(!d.UI<RadioButton>("GlobalRoute").IsChecked.Value&&d.UI<RadioButton>("ChinaDirect").IsChecked.Value,"split toggle selected");
                Shot(d,"split");
                Assert(d.UI<UniformGrid>("Places").Children.Count==16,"render 16 regions");
                Assert(d.UI<Button>("Auto").IsEnabled,"connection button enabled");
                Click(d,"Subscription");Shot(d,"subscription");
                var field=d.UI<PasswordBox>("FeedUrl");
                field.Password="https://example.invalid/secret";
                Assert(!d.UI<TextBlock>("LinkHint").IsVisible,"private address entry");
                Click(d,"DialogCancel");Assert(field.Password.Length==0,"link cleared on cancel");
                Click(d,"Settings");Shot(d,"settings");
                d.UI<TextBox>("PortEdit").Text="70000";
                Click(d,"DialogOK");Assert(d.UI<Grid>("Modal").IsVisible,"port validation");d.Dismiss();
                Click(d,"Auto");Shot(d,"connect");d.Dismiss();
                Click(d,"Clear");Assert(d.chosen.Count==0&&!d.UI<Button>("Auto").IsEnabled,"no country no activation");
                Click(d,"All");Assert(d.chosen.Count==16,"select all");
                Click(d,"Clear");
                foreach(var x in d.UI<UniformGrid>("Places").Children.OfType<ToggleButton>().Where(item=>(string)item.Tag=="US"||(string)item.Tag=="JP")){
                    x.IsChecked=true;x.RaiseEvent(new RoutedEventArgs(ToggleButton.ClickEvent,x));
                }
                Assert(d.chosen.Count==2,"select two regions");
                r.Rows=s.Eligible(d.chosen).Select((n,i)=>Ok(n,73+i*12)).ToList();
                r.Last=DateTime.UtcNow;r.Total=r.Rows.Count;r.Active=true;r.SystemProxy=true;r.Current=r.Rows[0].Node.Name;
                r.Level="ok";r.Message="本轮 21 个节点可用，自动优选已开启。";r.Port=17890;r.Next=DateTime.UtcNow.AddMinutes(5);
                d.Render(r);Shot(d,"active");
                Assert(!d.UI<UniformGrid>("Places").IsEnabled&&!d.UI<CheckBox>("SystemProxy").IsEnabled,"locked during operation");
                Assert(!d.UI<StackPanel>("RouteChoices").IsEnabled,"split switch locked during operation");
                w.Width=902;w.Height=588;Pump(w);Shot(d,"small");
                Click(d,"Settings");Shot(d,"smallsettings");d.Dismiss();
                w.Width=1088;w.Height=762;Pump(w);
                r.Active=false;r.Connected=false;r.CanUpdate=false;r.Live=null;r.Rows.Clear();r.Message="添加订阅后，选择想使用的国家或地区。";
                r.Last=DateTime.MinValue;r.Current=null;r.Port=0;r.Level="info";
                d.Render(r);Shot(d,"welcome");
                Assert(d.UI<Border>("Welcome").IsVisible&&!d.UI<Button>("Auto").IsEnabled,"empty home");
                w.Close();
            }
            app.Shutdown();
            if(File.Exists(Vault.PrefPath))File.Delete(Vault.PrefPath);
        }
    }
}
#endif
