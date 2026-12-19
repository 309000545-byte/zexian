using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

[assembly: AssemblyTitle("择线 · 独立版")]
[assembly: AssemblyDescription("订阅管理、地区筛选、出口核验与延迟优选")]
[assembly: AssemblyProduct("择线独立版")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]
[assembly: ComVisible(false)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName=".NET Framework 4.8")]

namespace Zexian
{
    internal static class Program
    {
        public static Stream Resource(string name) {
            var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Zexian."+name);
            if(stream==null)throw new InvalidOperationException("缺少程序资源");
            return stream;
        }

        internal static void Prepare() {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
                if(new AssemblyName(e.Name).Name!="YamlDotNet")return null;
                using(var s=Resource("YamlDotNet.dll"))
                using(var copy=new MemoryStream()) {
                    s.CopyTo(copy);return Assembly.Load(copy.ToArray());
                }
            };
            int workers,ports;
            ThreadPool.GetMinThreads(out workers,out ports);
            ThreadPool.SetMinThreads(Math.Max(workers,12),Math.Max(ports,12));
        }

#if !QA
        [STAThread]
        public static int Main(string[] args) {
            try {
                Prepare();
                if(args.Length==2 && args[0]=="--watch")return ProxyLease.Watch(args[1]);
                return Launch();
            }catch(Exception e) {
                MessageBox.Show("择线未能启动。请使用 Windows 10 或 11，并确认已安装 .NET Framework 4.8。\n\n错误类型  "+e.GetType().Name,
                    "择线",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Launch() {
            bool first;
            using(var one=new Mutex(true,@"Local\Zexian.Solo.SelectedRegion.v1",out first))
            using(var reopen=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Zexian.Solo.Show.v1")) {
                if(!first){reopen.Set();return 0;}
                try{ProxyLease.Recover();}
                catch{MessageBox.Show("上一次的 Windows 代理没有成功恢复。请检查系统代理设置。仍可使用本地端口模式。","择线 · 独立版",MessageBoxButton.OK,MessageBoxImage.Warning);}
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var view=new Dashboard(false);
                var hook=ThreadPool.RegisterWaitForSingleObject(reopen,delegate(object state,bool timeout){
                    try{app.Dispatcher.BeginInvoke(new Action(view.Show));}catch{}
                },null,-1,false);
                app.MainWindow=view.Window;
                app.SessionEnding+=delegate {view.SessionEnding();};
                try{return app.Run(view.Window);}
                finally {hook.Unregister(null);view.Dispose();one.ReleaseMutex();}
            }
        }
#endif
    }
}
