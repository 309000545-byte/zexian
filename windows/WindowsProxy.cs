using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Diagnostics;
using System.Globalization;

namespace Zexian
{
    internal sealed class InternetSettings
    {
        public int Flags {get;set;}
        public string Server {get;set;}
        public string Bypass {get;set;}
        public string Pac {get;set;}
        public InternetSettings(){}
        public bool PointsAt(int port) {
            return (Flags&2)!=0&&string.Equals(Server,"127.0.0.1:"+port,StringComparison.OrdinalIgnoreCase);
        }
        public bool OtherProxy {get{return (Flags&6)!=0;}}
        internal static InternetSettings Local(int port,InternetSettings prior) {
            return new InternetSettings{Flags=2,Server="127.0.0.1:"+port,Bypass="localhost;127.*;[::1]",Pac=prior.Pac};
        }
    }

    internal interface IWindowsSettings {
        InternetSettings Query();
        void Apply(InternetSettings settings);
    }

    // Operate only on this user's default LAN connection. Never touch WinHTTP,
    // machine-wide registry values, the firewall, TUN adapters or DNS.
    internal sealed class WindowsSettings : IWindowsSettings
    {
        [StructLayout(LayoutKind.Explicit,Size=8)]
        struct Data {
            [FieldOffset(0)] public int Number;
            [FieldOffset(0)] public IntPtr Text;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Option {public int Key;public Data Value;}
        [StructLayout(LayoutKind.Sequential)]
        struct Options {public int Size;public IntPtr Connection;public int Count;public int Error;public IntPtr Items;}
        [DllImport("wininet.dll",EntryPoint="InternetQueryOptionW",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool QueryInternet(IntPtr handle,int option,ref Options list,ref int size);
        [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool SetInternet(IntPtr handle,int option,ref Options list,int size);
        [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true)]
        static extern bool Notify(IntPtr handle,int option,IntPtr dummy,int size);
        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr item);
        static int Width {get{return Marshal.SizeOf(typeof(Option));}}
        static Option Read(Options list,int i) {
            return (Option)Marshal.PtrToStructure(IntPtr.Add(list.Items,i*Width),typeof(Option));
        }
        static void Write(Options list,int i,Option item) {
            Marshal.StructureToPtr(item,IntPtr.Add(list.Items,i*Width),false);
        }
        static Options Allocate(int count) {
            return new Options{Size=Marshal.SizeOf(typeof(Options)),Count=count,Items=Marshal.AllocHGlobal(count*Width)};
        }
        static string Value(Options list,int index) {
            var p=Read(list,index).Value.Text;
            return p==IntPtr.Zero?null:Marshal.PtrToStringUni(p);
        }
        public InternetSettings Query(){
            foreach(int key in new[]{10,1}) {
                Options list=Allocate(4);
                try{
                    int[] fields={key,2,3,4};
                    for(int j=0;j<4;j++)Write(list,j,new Option{Key=fields[j]});
                    int size=list.Size;
                    if(!QueryInternet(IntPtr.Zero,75,ref list,ref size))continue;
                    return new InternetSettings{Flags=Read(list,0).Value.Number,Server=Value(list,1),Bypass=Value(list,2),Pac=Value(list,3)};
                }finally{
                    for(int j=1;j<4;j++){
                        IntPtr p=Read(list,j).Value.Text;
                        if(p!=IntPtr.Zero)GlobalFree(p);
                    }
                    Marshal.FreeHGlobal(list.Items);
                }
            }
            throw new UserError("无法读取 Windows 当前用户的代理设置。可改用仅本地端口。");
        }
        public void Apply(InternetSettings s){
            Options list=Allocate(3);
            var strings=new List<IntPtr>();
            try {
                Write(list,0,new Option{Key=1,Value=new Data{Number=s.Flags}});
                for(int j=1;j<3;j++){
                    string str=j==1?s.Server:s.Bypass;
                    var p=Marshal.StringToHGlobalUni(str??"");
                    strings.Add(p);
                    Write(list,j,new Option{Key=j+1,Value=new Data{Text=p}});
                }
                // The PAC URL is left in place. Flags alone control its use.
                if(!SetInternet(IntPtr.Zero,75,ref list,list.Size))throw new UserError("Windows 未接受代理设置。可选择仅本地端口。");
                Notify(IntPtr.Zero,39,IntPtr.Zero,0);
                Notify(IntPtr.Zero,37,IntPtr.Zero,0);
            } finally{
                foreach(var p in strings)Marshal.FreeHGlobal(p);
                Marshal.FreeHGlobal(list.Items);
            }
        }
    }

    internal sealed class RestorePoint
    {
        public InternetSettings Prior {get;set;}
        public int Port {get;set;}
        public string Key {get;set;}
        public int Owner {get;set;}
        public long Born {get;set;}
        public RestorePoint(){}
    }

    internal sealed class ProxyLease : IDisposable
    {
        const string LockName=@"Local\Zexian.Solo.InternetSettings.v2";
        readonly IWindowsSettings windows;
        RestorePoint record;
        EventWaitHandle stop;
        public bool Active {get{return record!=null;}}
        public ProxyLease(IWindowsSettings backend){windows=backend;}
        public bool Owns(){return record!=null&&windows.Query().PointsAt(record.Port);}
        static void Locked(Action action) {
            using(var mutex=new Mutex(false,LockName)){
                try{if(!mutex.WaitOne(7000))throw new UserError("系统代理正在恢复，请稍后重试。");}
                catch(AbandonedMutexException){}
                try{action();}finally{mutex.ReleaseMutex();}
            }
        }
        internal static bool RestoreIfMine(IWindowsSettings settings,RestorePoint state) {
            if(state==null||state.Prior==null||state.Port<1024||state.Port>65535)return false;
            if(!settings.Query().PointsAt(state.Port))return false;
            settings.Apply(state.Prior);
            if(settings.Query().PointsAt(state.Port)&&!state.Prior.PointsAt(state.Port))
                throw new UserError("之前的系统代理尚未恢复。可再次断开或退出后重新打开择线。");
            return true;
        }
        static bool IsCurrent(RestorePoint point){
            if(point==null||point.Owner<=0)return false;
            try{
                using(var owner=Process.GetProcessById(point.Owner))
                    return !owner.HasExited&&owner.StartTime.ToUniversalTime().Ticks==point.Born;
            }catch{return false;}
        }
        static string SignalName(string key){return @"Local\Zexian.Solo.Watch."+key;}
        private void SpawnWatch(){
#if QA
            if(!(windows is WindowsSettings))return;
#endif
            stop=new EventWaitHandle(false,EventResetMode.ManualReset,SignalName(record.Key));
            var info=new ProcessStartInfo{
                FileName=Assembly.GetExecutingAssembly().Location,UseShellExecute=false,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden,Arguments="--watch "+record.Key
            };
            using(var watcher=Process.Start(info)){
                if(watcher==null)throw new UserError("无法启动系统代理恢复保护。");
            }
        }

        public void Acquire(int port) {
            if(Active)throw new UserError("已在管理系统代理。");
            if(port<1024||port>65535)throw new UserError("代理端口无效。");
            Locked(delegate{
                if(File.Exists(Vault.BackupPath)){
                    var saved=Vault.Get<RestorePoint>(Vault.BackupPath);
                    if(IsCurrent(saved))throw new UserError("另一实例正在管理系统代理。");
                    if(saved!=null)RestoreIfMine(windows,saved);
                    File.Delete(Vault.BackupPath);
                }
                var prior=windows.Query();
                if(prior.PointsAt(port))throw new UserError("Windows 已经使用这个端口。请先更换独立版端口，避免接管其他程序的设置。");
                using(var self=Process.GetCurrentProcess()){
                    var state=new RestorePoint{Key=Guid.NewGuid().ToString("N"),Owner=self.Id,Born=self.StartTime.ToUniversalTime().Ticks,Prior=prior,Port=port};
                    Vault.Put(Vault.BackupPath,state);
                    record=state;
                }
                try{
                    SpawnWatch();
                    windows.Apply(InternetSettings.Local(port,prior));
                    if(!Owns())throw new UserError("系统代理已被其他程序接管。请关闭其他代理的自动守护后重试。");
                }catch{
                    ReleaseInternal();
                    throw;
                }
            });
        }
        void ReleaseInternal(){
            if(record==null)return;
            RestoreIfMine(windows,record);
            if(File.Exists(Vault.BackupPath)) {
                var stored=Vault.Get<RestorePoint>(Vault.BackupPath);
                if(stored!=null&&stored.Key==record.Key)File.Delete(Vault.BackupPath);
            }
            record=null;
            if(stop!=null){stop.Set();stop.Dispose();stop=null;}
        }
        public void Dispose(){if(record!=null)Locked(ReleaseInternal);}

        public static void Recover(string expected=null){
            Locked(delegate{
                if(!File.Exists(Vault.BackupPath))return;
                var p=Vault.Get<RestorePoint>(Vault.BackupPath);
                if(p==null||expected!=null&&p.Key!=expected||IsCurrent(p))return;
                RestoreIfMine(new WindowsSettings(),p);
                File.Delete(Vault.BackupPath);
            });
        }
        internal static int Watch(string key){
            Guid id;
            if(!Guid.TryParseExact(key,"N",out id))return 2;
            try{
                var state=Vault.Get<RestorePoint>(Vault.BackupPath);
                if(state==null||state.Key!=key)return 0;
                if(IsCurrent(state)) {
                    try{
                        using(var owner=Process.GetProcessById(state.Owner))
                        using(var finished=EventWaitHandle.OpenExisting(SignalName(key))){
                            while(!owner.HasExited)if(finished.WaitOne(900))return 0;
                        }
                    }catch(ArgumentException){}catch(WaitHandleCannotBeOpenedException){}
                }
                Recover(key);return 0;
            }catch{return 1;}
        }
    }
}
