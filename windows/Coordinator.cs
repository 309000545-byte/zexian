using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.IO;

namespace Zexian
{
    internal enum InputKind{Local,File,Address,Update}
    internal sealed class Report
    {
        public Snapshot Live;
        public bool Active,Testing,Updating,Blocked,Opening,SystemProxy,CanUpdate,Connected,Busy;
        public string Message,Level,Source,Current,Recommended;
        public DateTime Next,Last,Updated;
        public int Total,Port;
        public List<Measurement> Rows;
    }

    // All route and operating-system mutations are serialized here. Workers only
    // fetch feeds or test nodes. The version check discards stale completions.
    internal sealed class Coordinator:IDisposable
    {
        readonly Thread worker;
#if QA
        internal Plan TestPlan;
        internal void EndCoreForCheck(){Enqueue(delegate{if(session!=null)session.Dispose();watch=Now;});}
#endif
        readonly Action<Report> changed;
        readonly ConcurrentQueue<Action> commands=new ConcurrentQueue<Action>();
        readonly ConcurrentDictionary<int,Task> jobs=new ConcurrentDictionary<int,Task>();
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        readonly ProxyLease lease;
        volatile bool done;
        volatile CancellationTokenSource work;
        bool updating,active,testing,opening,recovering,quick,busy;
        int epoch,total;
        DateTime next=DateTime.MaxValue,watch=DateTime.MaxValue,ping=DateTime.MaxValue,updatedDue=DateTime.MaxValue,last=DateTime.MinValue;
        Options settings;
        HashSet<string> selected=new HashSet<string>(StringComparer.Ordinal);
        Plan profile;
        Snapshot live;
        Session session;
        Dictionary<string,Measurement> entries=new Dictionary<string,Measurement>(StringComparer.Ordinal);
        string level="info",message="正在读取加密订阅…",cache,preferred,preview;
        static DateTime Now {get{return DateTime.UtcNow;}}
        public Coordinator(Options initial,Action<Report> notify,IWindowsSettings backend=null) {
            settings=initial.Copy();settings.Normalize();
            selected=new HashSet<string>(settings.Codes??new string[0]);
            changed=notify;lease=new ProxyLease(backend??new WindowsSettings());
            worker=new Thread(Run){IsBackground=true,Name="Zexian Solo"};
        }
        public void Start(){worker.Start();}
        void Say(string text,string kind="info"){message=text;level=kind;}
        string CacheKey(){return live==null?null:live.Signature+"-"+settings.Verify+"-"+string.Join(",",selected.OrderBy(x=>x,StringComparer.Ordinal));}
        void Send() {
            if(done)return;
            var report=new Report{
                Live=live,Connected=live!=null,Active=active,Testing=testing,Updating=updating,Opening=opening,
                Busy=busy,SystemProxy=lease.Active,Blocked=active&&(session==null||session.Blocked),
                CanUpdate=profile!=null&&!string.IsNullOrEmpty(profile.Address),Source=profile==null?null:profile.Tag,
                Current=session==null||!active||session.Blocked?null:session.Target,Recommended=preview,
                Next=next,Last=last,Updated=profile==null?DateTime.MinValue:profile.Updated.ToUniversalTime(),
                Total=total,Port=active?settings.Port:0,Rows=entries.Values.ToList(),Message=message,Level=level
            };
            changed(report);
        }
        void Enqueue(Action action){
            if(done)return;
            commands.Enqueue(action);
            try{signal.Set();}catch{}
        }
        void Track(int id,Action job) {
            var t=Task.Run(job);jobs[id]=t;
            t.ContinueWith(delegate(Task finished){Task old;jobs.TryRemove(id,out old);},TaskScheduler.Default);
        }
        void CancelImmediately(){
            var old=work;
            if(old!=null)try{old.Cancel();}catch(ObjectDisposedException){}
        }
        void CancelTasks(){
            ++epoch;CancelImmediately();work=null;
            testing=false;updating=false;opening=false;quick=false;
        }
        void ForgetResults(){cache=null;entries.Clear();last=DateTime.MinValue;preview=null;total=0;}
        void DisposeCore(){var old=session;session=null;if(old!=null)old.Dispose();}
        void Deactivate() {
            CancelTasks();active=false;recovering=false;busy=false;
            next=watch=ping=DateTime.MaxValue;
            try{lease.Dispose();}finally{DisposeCore();}
        }

        public void Configure(Options o,bool clear=false) {
            var copy=o.Copy();
            Enqueue(delegate{
                settings.Daily=copy.Daily;settings.Resume=copy.Resume;settings.Tray=copy.Tray;
                if(!active&&!testing&&!updating) {
                    settings=copy;settings.Normalize();
                    selected=new HashSet<string>(settings.Codes??new string[0]);
                    if(clear){
                        ForgetResults();Say(selected.Count==0?"请选择至少一个国家或地区。":"仅使用已选地区的节点。");
                    }
                }
                SetUpdateDue();
                Send();
            });
        }
        public void Test(Options o){
            var copy=o.Copy();
            Enqueue(delegate{
                if(updating||busy||opening||testing)return;
                if(!active)Use(copy);
                Begin(!active);
            });
        }
        public void Connect(Options o) {
            var copy=o.Copy();
            Enqueue(delegate{
                if(active||testing||updating||busy)return;
                Use(copy);StartConnection();
            });
        }
        void Use(Options o){
            o.Normalize();settings=o;selected=new HashSet<string>(o.Codes??new string[0]);
            if(live==null)throw new UserError("请先添加订阅。");
            if(selected.Count==0)throw new UserError("请先勾选国家或地区。");
        }
        public void Disconnect(){
            CancelImmediately();
            Enqueue(delegate{
                bool was=active;
                busy=true;Say(was?"正在断开并恢复系统代理…":"正在停止测试…");Send();
                bool partial=testing||opening;
                Deactivate();
                if(partial)ForgetResults();
                Say(was?"已断开连接，停止自动优选。":"已取消测速。");Send();
            });
        }
        public void Import(InputKind kind,string text=null){
            Enqueue(delegate{BeginImport(kind,text,false);});
        }
        public void RemoveProfile(){
            Enqueue(delegate{
                if(active||opening||testing||updating)throw new UserError("请先断开连接，再移除订阅。");
                Vault.Remove();profile=null;live=null;ForgetResults();
                selected.Clear();settings.Codes=null;settings.Resume=false;
                Vault.Save(settings);
                Say("已从本机移除独立版订阅。");Send();
            });
        }

        void SetUpdateDue(){
            updatedDue=settings.Daily&&profile!=null&&Feed.ValidUrl(profile.Address)&&profile.Address.StartsWith("https:",StringComparison.OrdinalIgnoreCase)
                ?profile.Updated.ToUniversalTime().AddHours(24):DateTime.MaxValue;
        }
        void BeginImport(InputKind kind,string text,bool automatic){
            if(updating||testing||busy||opening)return;
            if(kind!=InputKind.Update&&active)throw new UserError("请先断开连接再更换订阅。");
            if(kind==InputKind.Update && (profile==null||!Feed.ValidUrl(profile.Address)))throw new UserError("没有在线订阅地址，请添加订阅链接。");
            if(kind==InputKind.Update&&active&&(session==null||session.Blocked)){
                updatedDue=Now.AddMinutes(30);
                if(!automatic)throw new UserError("当前处于阻断状态，请断开后再更新订阅。");
                return;
            }
            CancelTasks();
            updating=true;
            string address=kind==InputKind.Update?profile.Address:text;
            int route=active?settings.Port:0;
            int id=epoch;
            var source=new CancellationTokenSource();work=source;
            var token=source.Token;
            Say(kind==InputKind.Update?"正在更新订阅，校验通过后才会替换。":"正在导入并验证节点…");Send();
            Track(id,delegate{
                try{
                    Plan nextPlan;
                    if(kind==InputKind.Local)nextPlan=Feed.ImportLocal();
                    else if(kind==InputKind.File)nextPlan=Feed.Parse(Feed.ReadDisk(text),null,"本地文件");
                    else nextPlan=Feed.GetOnline(address,route,token);
                    Session.Validate(nextPlan,token);
                    var built=nextPlan.Catalog();
                    token.ThrowIfCancellationRequested();
                    Enqueue(delegate{if(id==epoch)Commit(nextPlan,built,kind);});
                }catch(Exception e){
                    Enqueue(delegate{
                        if(id!=epoch)return;
                        updating=false;work=null;updatedDue=Now.AddMinutes(60);
                        Say(e is UserError?e.Message:"无法导入这份订阅。已保留原有数据。","error");Send();
                    });
                }finally{source.Dispose();}
            });
        }

        void Commit(Plan incoming,Snapshot s,InputKind kind){
            updating=false;work=null;
            bool same=profile!=null&&profile.Payload==incoming.Payload;
            if(same){incoming.Id=profile.Id;s.Signature=profile.Id;}
            try{Vault.Save(incoming);}catch{throw new UserError("订阅有效，但加密保存失败，请检查本机应用数据目录。");}
            profile=incoming;live=s;
            SetUpdateDue();
            if(!same)ForgetResults();
            if(active&&!same){
                Say("订阅已更新，正在重新核验所选地区。");Send();
                StopForReload();
                return;
            }
            Say((kind==InputKind.Update?"订阅已更新":"已加密保存订阅")+"，共 "+live.Nodes.Count+" 个可识别节点。","ok");
            Send();
        }
        void StopForReload(){
            CancelTasks();recovering=true;
            try{if(session!=null&&session.Running)session.Apply(Choice.Deny,true);}catch{}
            DisposeCore();
            next=Now;watch=DateTime.MaxValue;Send();
        }
        void Load(){
            busy=true;Send();
            try{
#if QA
                profile=TestPlan??Vault.Load();
#else
                profile=Vault.Load();
#endif
                if(profile!=null) {
                    live=profile.Catalog();
                    Say("订阅已就绪，选择地区后即可测速或连接。");
                    SetUpdateDue();
                    if(updatedDue<=Now)updatedDue=Now.AddSeconds(15);
                }else Say("添加订阅后，选择想使用的国家或地区。");
            }catch(UserError e){profile=null;live=null;Say(e.Message,"error");}
            catch{profile=null;live=null;Say("订阅数据无法读取，请重新导入。","error");}
            busy=false;
            Send();
            if(settings.Resume&&live!=null&&selected.Count>0)StartConnection();
        }

        void StartConnection() {
            if(selected.Count==0||live==null)throw new UserError("请先导入订阅并选择允许的地区。");
            if(!live.Eligible(selected).Any()&&!settings.Resume)throw new UserError("所选地区暂时没有节点。");
            active=true;
            recovering=false;
            Begin(true);
        }

        void Begin(bool create){
            if(work!=null||updating||testing||busy)return;
            if(live==null || selected.Count==0)throw new UserError("请添加订阅并选择至少一个地区。");
            CancelTasks();
            int id=epoch;
            var source=new CancellationTokenSource();work=source;
            var token=source.Token;
            bool reuse=active&&create&&!recovering&&cache!=null&&cache==CacheKey()&&Now-last<TimeSpan.FromSeconds(60)&&entries.Values.Any(m=>m.Accepted);
            try{
                if(create){
                    opening=true;busy=true;
                    Say(active?"正在启动独立代理，准备核验所选地区。":"准备测试节点，当前系统代理保持不变。");Send();
                    DisposeCore();
                    session=new Session(live,selected,active?settings.Port:0,settings.Verify,token,settings.ChinaDirect);
                    token.ThrowIfCancellationRequested();
                    if(reuse){
                        string hit=Choice.Best(live,selected,entries.Values,settings.Verify,settings.Margin,null);
                        if(hit!=Choice.Deny)session.Apply(hit,false);
                        else reuse=false;
                    }
                    if(active&&settings.SystemProxy&&!lease.Active)lease.Acquire(settings.Port);
                    opening=false;busy=false;recovering=false;
                    watch=active?Now.AddSeconds(3):DateTime.MaxValue;
                    if(reuse){
                        work=null;source.Dispose();
                        next=Now.AddMinutes(settings.Minutes);ping=Now.AddSeconds(45);
                        Say("已连接，沿用刚完成的测速结果。","ok");Send();return;
                    }
                }
                token.ThrowIfCancellationRequested();
            }catch{
                source.Dispose();work=null;
                throw;
            }
            preferred=active?session.Target:null;
            ForgetResults();
            total=session.Nodes.Count;
            foreach(var n in session.Nodes)entries[n.Name]=new Measurement{Node=n,Note="等待中"};
            testing=true;
            bool blocked=active&&session.Blocked;
            Say(blocked?"等待首个合格节点，暂时阻断代理流量。":"正在测试所选地区的节点…",blocked?"warning":"info");Send();
            var current=session;
            Track(id,delegate{
                try{
                    var result=current.Test(token,m=>Enqueue(delegate{if(id==epoch&&testing)Progress(m);}));
                    Enqueue(delegate{if(id==epoch&&testing)Finish(result);});
                }catch(OperationCanceledException){}
                catch(Exception){
                    Enqueue(delegate{if(id==epoch){HandleError(new UserError("测速中断，未使用不完整的结果。"));}});
                }finally{source.Dispose();}
            });
        }
        void Progress(Measurement m) {
            entries[m.Node.Name]=m;
            if(active&&m.Finished&&session!=null){
                bool invalid=!m.Accepted&&m.Node.Name==session.Target;
                if((session.Blocked&&m.Accepted)||invalid) {
                    string pick=Choice.Best(live,selected,entries.Values,settings.Verify,settings.Margin,preferred);
                    session.Apply(pick,invalid);
                    if(!session.Blocked)Say("已接入合格节点，正在完成其余测试。","ok");
                    else Say("当前节点未通过复测，暂时阻断代理流量。","warning");
                }
            }
            Send();
        }
        void Finish(List<Measurement> list){
            testing=false;work=null;
            entries=list.ToDictionary(x=>x.Node.Name,StringComparer.Ordinal);last=Now;
            cache=CacheKey();
            string pick=Choice.Best(live,selected,list,settings.Verify,settings.Margin,preferred);
            preview=pick==Choice.Deny?null:pick;
            int count=list.Count(x=>x.Accepted);
            if(active) {
                string before=session.Target;
                session.Apply(pick,before!=Choice.Deny&&!list.Any(m=>m.Node.Name==before&&m.Accepted));
                next=Now.AddSeconds(session.Blocked?30:settings.Minutes*60);
                ping=Now.AddSeconds(45);
                if(session.Blocked)Say(count==0&&list.Count>0?"没有节点通过筛选，已阻断代理流量，30 秒后重试。":"所选地区暂时没有节点，已阻断代理流量。","warning");
                else Say("本轮 "+count+" 个节点可用，自动优选已开启。","ok");
            }else{
                DisposeCore();
                if(count==0)Say("没有节点通过筛选。鼠标停在结果上可查看原因。","warning");
                else Say(count+" 个节点可用。仅测速完成，还没有连接。","ok");
            }
            Send();
        }
        void Health() {
            if(!active||session==null||session.Blocked||quick)return;
            var current=session;var name=current.Target;
            int id=epoch;quick=true;ping=Now.AddSeconds(45);
            Track(id,delegate{
                int value=0;
                try{value=current.Ping(name,CancellationToken.None);}catch{}
                Enqueue(delegate{
                    if(id!=epoch||!active||current!=session)return;
                    quick=false;
                    if(value==0&&name==session.Target){
                        session.Apply(Choice.Deny,true);
                        next=Now;Say("当前节点没有响应，正在重新优选。","warning");Send();
                    }
                });
            });
        }
        void Loop(){
            if(done||!active&&updating)return;
            if(active){
                if(Now>=watch) {
                    watch=Now.AddSeconds(3);
                    if(lease.Active&&!lease.Owns()){
                        Deactivate();
                        Say("其他软件已更改 Windows 代理。连接已停止，请关闭其他代理后重试。","error");
                        Send();return;
                    }
                    if(session!=null&&session.Guard()){Say("已恢复选择的代理线路。","ok");Send();}
                }
                if(!busy&&!testing&&!updating){
                    if(Now>=next){Begin(session==null);return;}
                    if(session!=null&&!session.Blocked&&Now>=ping&&!quick)Health();
                }
            }
            if(settings.Daily&&profile!=null&&!testing&&!updating&&!busy&&!quick&&Now>=updatedDue)
                BeginImport(InputKind.Update,null,true);
        }
        void HandleError(Exception e){
            bool aborted=e is OperationCanceledException||work!=null&&work.IsCancellationRequested;
            string hint=e is UserError?e.Message:"操作未完成，请检查订阅或端口设置。";
            if(aborted) {
                try{Deactivate();}catch{}
                ForgetResults();Say("操作已取消。");Send();return;
            }
            if(!busy&&!testing&&!opening&&!updating&&active&&session!=null&&session.Running&&
                (e is UserError)&&!hint.Contains("端口")&&!hint.Contains("节点切换")&&!hint.Contains("旧线路")&&!hint.Contains("内核")){
                Say(hint,"error");Send();return;
            }
            bool retry=active&&(recovering||lease.Active||session!=null&&!opening);
            CancelTasks();busy=false;
            if(retry) {
                recovering=true;
                try{if(session!=null&&session.Running)session.Apply(Choice.Deny,true);}catch{}
                DisposeCore();ForgetResults();
                next=Now.AddSeconds(10);watch=Now.AddSeconds(3);ping=DateTime.MaxValue;
                Say("独立内核暂不可用，10 秒后重启。"+hint,"error");
            }else{
                try{Deactivate();}catch{hint="系统代理恢复未完成，请退出后重新打开择线。";}
                Say(hint,"error");
            }
            Send();
        }
        void Run(){
            try{Load();}catch(Exception e){HandleError(e);}
            while(!done){
                Action cmd;
                while(!done&&commands.TryDequeue(out cmd)) {
                    try{cmd();}catch(Exception e){HandleError(e);}
                }
                if(done)break;
                try{Loop();}catch(Exception e){HandleError(e);}
                signal.WaitOne(260);
            }
            try{Deactivate();}catch{}
        }
        public void Dispose(){
            done=true;CancelImmediately();signal.Set();
            if(worker.IsAlive)worker.Join(4500);
            try{Task.WaitAll(jobs.Values.ToArray(),2000);}catch(AggregateException){}
        }
    }
}
