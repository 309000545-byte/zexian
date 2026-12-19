using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.ComponentModel;
using System.Diagnostics;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Zexian
{
    internal sealed class Tile
    {
        public string Code {get;set;}
        public string Name {get;set;}
        public string Count {get;set;}
    }

    internal sealed class ResultRow
    {
        public string Name {get;set;}
        public string Help {get;set;}
        public string State {get;set;}
        public string Delay {get;set;}
        public string StateColor {get;set;}
        public string DelayColor {get;set;}
        public string Color {get;set;}
        public string RowBackground {get;set;}
        public string Dot {get;set;}
    }

    internal sealed class Dashboard : IDisposable
    {
        public Window Window {get;private set;}
        internal Report Showing {get;private set;}
        internal Options settings;
        internal Coordinator control;
        internal HashSet<string> chosen;
        bool test,exiting,balloon,disposed,busy;
        string regionVersion;
        Action accept;
        Forms.NotifyIcon tray;
        Drawing.Icon trayIcon;
        Forms.ToolStripMenuItem trayTest,trayPause,trayRestore;
        DispatcherTimer clock;
        int tempMargin;

        double fraction=0;
        private static readonly Dictionary<string,Brush> colors=new Dictionary<string,Brush>();
        internal T UI<T>(string name) where T:class {return (T)Window.FindName(name);}
        Button B(string key){return UI<Button>(key);}
        TextBlock Text(string key){return UI<TextBlock>(key);}
        CheckBox Check(string key){return UI<CheckBox>(key);}
        void ShowElement(string key,bool value){UI<UIElement>(key).Visibility=value?Visibility.Visible:Visibility.Collapsed;}
        void Click(string key,Action callee){B(key).Click+=delegate{callee();};}
        static Brush Paint(string html) {
            Brush b;
            if(!colors.TryGetValue(html,out b)){b=(SolidColorBrush)new BrushConverter().ConvertFromString(html);b.Freeze();colors[html]=b;}
            return b;
        }
        public Dashboard(bool testing) {
            test=testing;
            settings=Vault.LoadOptions();
            using(var stream=Program.Resource("Main.xaml")){Window=(Window)XamlReader.Load(stream);}
            var wa=SystemParameters.WorkArea;
            Window.MinHeight=Math.Min(Window.MinHeight,wa.Height-12);
            Window.MinWidth=Math.Min(Window.MinWidth,wa.Width-12);
            Window.Height=Math.Min(Window.Height,wa.Height-24);
            Window.Width=Math.Min(Window.Width,wa.Width-24);
            Check("SystemProxy").IsChecked=settings.SystemProxy;
            UI<RadioButton>(settings.ChinaDirect?"ChinaDirect":"GlobalRoute").IsChecked=true;
            chosen=new HashSet<string>(settings.Codes??new string[0],StringComparer.Ordinal);
            Check("Verify").IsChecked=settings.Verify;
            Text("Minutes").Text=settings.Minutes+" 分钟";
            if(!testing)SetupTray();
            Wire();
            clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
            clock.Tick+=delegate{UpdateClock();};
            if(!testing)clock.Start();
            control=new Coordinator(settings,Post);
            if(!testing)Window.Loaded+=delegate{control.Start();};
            Buttons();
        }

        private void Wire() {
            UI<Grid>("TopBar").MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
                if(e.ChangedButton==MouseButton.Left && e.LeftButton==MouseButtonState.Pressed) {
                    if(e.ClickCount==2)Window.WindowState=Window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
                    else {try{Window.DragMove();}catch(InvalidOperationException){}}
                }
            };
            Click("Close",()=>Window.Close());
            Click("Min",()=>Window.WindowState=WindowState.Minimized);
            Click("Refresh",delegate{Refresh();});
            Click("Settings",SettingsDialog);
            Click("Help",HelpDialog);
            Click("VerifyInfo",AboutVerify);
            Click("All",delegate{Bulk(true);});
            Click("Clear",delegate{Bulk(false);});
            Click("Test",Test);
            Click("Auto",Toggle);
            Click("Port",CopyEndpoint);
            Click("Subscription",SubscriptionDialog);
            Click("WelcomeAdd",SubscriptionDialog);
            Click("WelcomeImport",ImportCurrent);
            Click("ImportLocal",ImportCurrent);
            Click("ImportFile",ChooseFile);
            Click("SubUpdate",delegate{Dismiss();Refresh();});
            Click("Remove",DeleteSubscription);
            RoutedEventHandler modeChanged=delegate{
                bool split=UI<RadioButton>("ChinaDirect").IsChecked==true;
                if(settings.ChinaDirect==split)return;
                settings.ChinaDirect=split;
                if(Save()&&!test)control.Configure(settings);
                if(Showing!=null)Render(Showing);
            };
            UI<RadioButton>("ChinaDirect").Checked+=modeChanged;
            UI<RadioButton>("GlobalRoute").Checked+=modeChanged;
            Check("SystemProxy").Click+=delegate{
                settings.SystemProxy=Check("SystemProxy").IsChecked==true;
                if(Save()&&!test)control.Configure(settings);
                if(Showing!=null)Render(Showing);
            };
            UI<PasswordBox>("FeedUrl").PasswordChanged+=delegate{
                bool filled=UI<PasswordBox>("FeedUrl").SecurePassword.Length>0;
                ShowElement("LinkHint",!filled);
                if(UI<StackPanel>("SubscriptionPage").Visibility==Visibility.Visible)
                    B("DialogOK").Content=filled?"导入链接":"完成";
            };
            Click("Interval",IntervalMenu);
            Click("Tolerance",ToleranceMenu);
            Click("DialogCancel",Dismiss);
            Click("DialogOK",AcceptDialog);
            Check("Verify").Click+=delegate{
                settings.Verify=Check("Verify").IsChecked==true;
                if(!settings.Verify) {
                    settings.Verify=true;
                    Check("Verify").IsChecked=true;
                    Modal("关闭出口核验？","关闭后只按节点名称筛选。名称可能与实际出口不同，工具将无法发现这种偏差。",
                        "如果只想连接所选国家或地区，建议保持核验开启。","仍然关闭",delegate{
                            Check("Verify").IsChecked=false;settings.Verify=false;Invalidate();
                        },true);
                }else Invalidate();
            };
            UI<Grid>("ProgressLine").SizeChanged+=delegate{UpdateBar();};
            Window.SizeChanged+=delegate{
                B("Port").Content=Window.ActualWidth<965?"复制地址":"端口 "+settings.Port;
            };
            UI<UniformGrid>("Places").SizeChanged+=delegate(object sender,SizeChangedEventArgs e){
                ((UniformGrid)sender).Tag=e.NewSize.Width<444?"compact":"full";
            };
            Window.Closing+=OnClosing;
            Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape && IsDialog){Dismiss();e.Handled=true;}
                else if(!IsDialog && e.Key==Key.F5 && B("Refresh").IsEnabled){Refresh();e.Handled=true;}
            };
        }

        void SetupTray() {
            using(var s=Program.Resource("logo.ico")) {
                trayIcon=new Drawing.Icon(s,32,32);
                var image=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(trayIcon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();Window.Icon=image;
            }
            var menu=new Forms.ContextMenuStrip();
            menu.Font=new Drawing.Font("Microsoft YaHei UI",9.2f);
            var open=(Forms.ToolStripMenuItem)menu.Items.Add("打开择线");
            open.Click+=delegate{Show();};
            menu.Items.Add(new Forms.ToolStripSeparator());
            trayTest=(Forms.ToolStripMenuItem)menu.Items.Add("立即复测");
            trayTest.Click+=delegate{if(!IsDialog&&B("Test").IsEnabled)Test();};
            trayPause=(Forms.ToolStripMenuItem)menu.Items.Add("断开连接");
            trayPause.Click+=delegate{if(Active&&!IsDialog)Disconnect();};
            trayRestore=(Forms.ToolStripMenuItem)menu.Items.Add("复制本机端口地址");
            trayRestore.Click+=delegate{if(Active)CopyEndpoint();};
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出择线").Click+=delegate{ConfirmExit();};
            tray=new Forms.NotifyIcon{Icon=trayIcon,Text="择线 · 独立版",ContextMenuStrip=menu,Visible=true};
            tray.DoubleClick+=delegate{Show();};
            tray.BalloonTipClicked+=delegate{Show();};
        }

        internal bool Active {get{return Showing!=null&&Showing.Active;}}
        bool Testing {get{return Showing!=null&&Showing.Testing;}}
        bool Connected {get{return Showing!=null&&Showing.Connected;}}
        bool IsDialog {get{return UI<Grid>("Modal").Visibility==Visibility.Visible;}}
        Snapshot Live {get{return Showing==null?null:Showing.Live;}}
        public void Show() {
            if(disposed)return;
            if(!Window.IsVisible)Window.Show();
            if(Window.WindowState==WindowState.Minimized)Window.WindowState=WindowState.Normal;
            Window.Activate();
        }

        bool Loading {get{return Showing==null||Showing.Updating||Showing.Opening||Showing.Busy;}}
        void OnClosing(object sender,CancelEventArgs e) {
            if(exiting||test)return;
            if(IsDialog){e.Cancel=true;Dismiss();return;}
            if(Active&&settings.Tray) {
                e.Cancel=true;Window.Hide();
                if(!balloon){
                    balloon=true;
                    tray.ShowBalloonTip(3000,"择线已收进托盘","连接会保持。双击图标打开，右键可断开或退出。",Forms.ToolTipIcon.Info);
                }
                return;
            }
            if(Active){e.Cancel=true;ConfirmExit();return;}
            exiting=true;
        }
        void ConfirmExit(){
            if(!Active){Exit();return;}
            Show();
            Modal("断开并退出择线？","将关闭代理端口并停止自动优选。"+(Showing.SystemProxy?"如果当前系统代理仍由择线管理，会恢复连接前的设置。":""),
                "使用这条代理的下载、通话等连接可能中断。","断开并退出",Exit,true);
        }
        public void SessionEnding(){exiting=true;}
        void Exit(){exiting=true;Window.Close();}
        public void Dispose() {
            if(disposed)return;
            disposed=true;clock.Stop();
            control.Dispose();
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();}
            if(trayIcon!=null)trayIcon.Dispose();
        }
        bool Save() {
            if(test)return true;
            try{Vault.Save(settings);return true;}
            catch {
                Modal("无法保存偏好","请检查当前 Windows 账户是否可以写入本地应用数据目录。","原来的加密订阅会保留。","知道了",null,false);return false;
            }
        }

        void Post(Report report) {
            if(disposed || Window.Dispatcher.HasShutdownStarted)return;
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                if(!disposed)Render(report);
            }));
        }

        internal void Render(Report report) {
            bool previouslyActive=Active;
            Showing=report;busy=false;
            bool online=report.Active&&!report.Blocked&&!report.Opening;
            bool warning=report.Active&&report.Blocked&&!report.Opening;
            UI<Border>("OnlineBox").Background=Paint(online?"#E1F5EF":warning?"#FFF0DF":"#E7EDF6");
            UI<Ellipse>("OnlineDot").Fill=Paint(online?"#0AA57F":warning?"#D58739":"#899AB5");
            Text("OnlineText").Text=report.Opening?(Active?"连接中":"准备测速"):online?"已连接":warning?"待接入":"未连接";
            Text("OnlineText").Foreground=Paint(online?"#087A64":warning?"#A26023":"#526984");
            ShowElement("Welcome",!Connected&&Showing!=null&&!report.Busy);
            string current=report.Active?report.Current:report.Recommended;
            Text("CurrentLabel").Text=Active?"当前线路":current!=null?"推荐节点":Connected&&chosen.Count>0&&!Testing?"允许的地区":"连接状态";
            Text("Mode").Text=Active?(report.SystemProxy?"系统代理":"本机端口")+" · "+settings.Port:
                (settings.SystemProxy?"系统代理":"仅本机端口");
            string name=current;
            if(report.Opening)name=Active?"正在连接…":"准备测速…";
            else if(Active&&report.Blocked)name=Testing?"正在筛选可用节点":"已阻断代理流量";
            else if(name==null)name=Testing?"正在测速…":report.Updating?"正在验证订阅":Connected?
                (chosen.Count>0?SelectionLabel():"请选择国家或地区"):report.Busy?"正在加载订阅":"等待添加订阅";
            Text("Current").Text=name;Text("Current").ToolTip=name;
            Info(report.Message,report.Level);
            var hit=report.Rows.FirstOrDefault(m=>m.Node.Name==current&&m.Delay>0);
            Text("Latency").Text=hit==null?"—":hit.Delay.ToString(CultureInfo.InvariantCulture);
            Text("Latency").ToolTip=hit==null?"本轮尚无延迟结果。":"由内置内核测得的 HTTPS 请求延迟。";
            RegionGrid();Results();Buttons();UpdateClock();
            if(tray!=null){
                tray.Text="择线独立版 · "+(online?"已连接 "+settings.Port:warning?"正在等待节点":"未连接");
                if(!Window.IsVisible&&warning&&!Testing)WarnTray("已阻断代理流量","当前没有通过筛选的节点，择线会自动重试。");
                if(!Window.IsVisible&&report.Level=="error"&&(previouslyActive||Active))
                    WarnTray("代理连接需要检查",report.Message);
            }
        }
        DateTime lastWarning=DateTime.MinValue;
        void WarnTray(string title,string body) {
            if(DateTime.UtcNow-lastWarning<TimeSpan.FromMinutes(5))return;
            lastWarning=DateTime.UtcNow;
            tray.ShowBalloonTip(5000,title,body,Forms.ToolTipIcon.Warning);
        }
        void Info(string message,string severity) {
            Text("Message").Text=message;Text("Message").ToolTip=message;
            UI<Ellipse>("MsgDot").Fill=Paint(severity=="error"?"#FF957A":severity=="warning"?"#FFCE6B":severity=="ok"?"#59EACC":"#8DC9FF");
            Text("Message").Foreground=Paint(severity=="error"||severity=="warning"?"#FFDEAC":"#D4E5FF");
        }

        void UpdateClock(){
            Text("ClockLabel").Text=Testing?"测速进度":Active?"下次复测":"自动优选";
            string timer="未开启";
            if(Testing)timer=Showing.Rows.Count(n=>n.Finished)+" / "+Showing.Total;
            else if(Active){
                TimeSpan diff=Showing.Next-DateTime.UtcNow;
                if(diff.TotalSeconds<0||diff.TotalMinutes>61)timer="准备中";
                else timer=((int)diff.TotalMinutes).ToString("00")+":"+diff.Seconds.ToString("00");
            }
            Text("Clock").Text=timer;
        }
        void RegionGrid() {
            var grid=UI<UniformGrid>("Places");
            var counts=Live==null?new Dictionary<string,int>():Live.Nodes.Values.Where(n=>n.Code!=null).GroupBy(n=>n.Code).ToDictionary(g=>g.Key,g=>g.Count());
            foreach(string code in chosen)if(!counts.ContainsKey(code))counts.Add(code,0);
            string fingerprint=string.Join("|",counts.OrderBy(k=>k.Key).Select(k=>k.Key+"="+k.Value));
            if(fingerprint!=regionVersion) {
                grid.Children.Clear();
                regionVersion=fingerprint;
                foreach(string code in Regions.Order.Where(counts.ContainsKey)) {
                    var tile=new Tile{Code=code,Name=Regions.Label(code),Count=counts[code].ToString()};
                    var b=new ToggleButton{Style=(Style)Window.FindResource("Place"),DataContext=tile,IsChecked=chosen.Contains(code),Tag=code};
                    b.ToolTip=tile.Name+"  ·  "+counts[code]+" 个节点"+(counts[code]==0?"（本次订阅暂无）":"");
                    AutomationProperties.SetName(b,tile.Name+" "+tile.Count+" 个节点");
                    b.Click+=delegate{
                        if(b.IsChecked==true)chosen.Add(tile.Code);
                        else chosen.Remove(tile.Code);
                        Invalidate();
                    };
                    grid.Children.Add(b);
                }
            }
            foreach(ToggleButton item in grid.Children)item.IsChecked=chosen.Contains((string)item.Tag);
            int available=counts.Count(k=>k.Value>0);
            int selected=counts.Where(k=>chosen.Contains(k.Key)).Sum(k=>k.Value);
            Text("Selected").Text="已选 "+chosen.Count;
            Text("PlaceStats").Text=available+" 个地区  ·  "+counts.Values.Sum()+" 个节点";
            Text("TotalStats").Text="已选 "+selected+" 个节点";
            if(Live!=null&&Live.Unclassified>0) {
                Text("PlaceStats").Text+="  ·  已排除 "+Live.Unclassified+" 个未识别节点";
            }
            ShowElement("PlacesEmpty",counts.Count==0);
            Text("EmptyTitle").Text="正在读取加密订阅…";Text("EmptyDetail").Text="请稍候";
            ShowElement("SelectionActions",!Active);
            ShowElement("LockNote",Active);
        }
        void Bulk(bool all) {
            if(Live==null||Active||Testing)return;
            chosen.Clear();
            if(all)foreach(var node in Live.Nodes.Values)if(node.Code!=null)chosen.Add(node.Code);
            Invalidate();
        }

        void Invalidate() {
            settings.Codes=Regions.Order.Where(chosen.Contains).ToArray();
            if(chosen.Count==0)settings.Resume=false;
            Save();
            if(Showing!=null) {
                Showing.Rows=new List<Measurement>();Showing.Last=DateTime.MinValue;Showing.Total=0;Showing.Recommended=null;
                Text("Latency").Text="—";
                Render(Showing);
                if(Connected)Info(chosen.Count==0?"请选择至少一个国家或地区。":"仅对所选地区测速。点击「连接并优选」即可接入。","info");
            }
            if(!test)control.Configure(settings,true);
        }

        void Results() {
            if(Showing==null)return;
            var rows=new List<ResultRow>();
            var nodes=Live==null?new List<Node>():Live.Eligible(chosen).OrderBy(n=>Regions.Order.IndexOf(n.Code)).ThenBy(n=>n.Name,StringComparer.Ordinal).ToList();
            var map=Showing.Rows.ToDictionary(x=>x.Node.Name,StringComparer.Ordinal);
            bool tested=Showing.Last!=DateTime.MinValue;
            bool any=nodes.Count>0;
            bool useGeo=settings.Verify;
            int successes=Showing.Rows.Count(m=>m.Finished&&m.Accepted);
            int finished=Showing.Rows.Count(m=>m.Finished);
            if(tested && !Testing) {
                nodes=nodes.OrderBy(n=>map.ContainsKey(n.Name)&&map[n.Name].Accepted?0:1)
                    .ThenBy(n=>map.ContainsKey(n.Name)&&map[n.Name].Delay>0?map[n.Name].Delay:int.MaxValue).ToList();
            }else if(Live!=null)nodes=nodes.OrderByDescending(n=>n.Name==Showing.Current).ToList();
            bool liveShown=false;
            foreach(Node n in nodes) {
                bool active=Active && n.Name==Showing.Current;
                if(active)liveShown=true;
                Measurement m;
                bool has=map.TryGetValue(n.Name,out m);
                var vm=new ResultRow{Name=n.Name,Delay="—",State=useGeo?"待核验":Regions.Label(n.Code),StateColor="#8697AF",
                    Dot=active?"#13AB84":"#CBD6E6",Color=active?"#1555C3":"#2B405F",RowBackground=active?"#EFF6FF":"Transparent",DelayColor="#8396AF"};
                vm.Help=n.Name+"  ·  "+Regions.Label(n.Code)+(active?"  ·  使用中":"");
                if(has) {
                    vm.State=m.Note;
                    if(!string.IsNullOrWhiteSpace(m.Detail))vm.Help+="\n"+m.Detail;
                    if(m.Delay>0)vm.Delay=m.Delay+" ms";
                    if(m.Finished) {
                        if(m.Accepted) {
                            vm.State=useGeo?"✓ "+Regions.Label(m.Exit):Regions.Label(n.Code);
                            vm.StateColor=useGeo?"#008064":"#516888";
                            vm.DelayColor=m.Delay<200?"#008365":m.Delay<=550?"#225CBE":"#AE6B12";
                        } else {
                            vm.StateColor="#B25B22";vm.DelayColor="#987057";
                            if(m.Delay==0)vm.Delay="超时";
                        }
                    } else if(m.Note!="等待中")vm.StateColor="#356FE5";
                }
                rows.Add(vm);
            }
            ShowElement("LiveLegend",liveShown);
            Text("ExitHead").Text=useGeo?"出口核验":"名称地区";
            Text("NodeCount").Text=Testing?finished+" / "+Showing.Total+" 已完成":tested?successes+" / "+nodes.Count+" 可用":nodes.Count+" 个候选";
            UI<ItemsControl>("Results").ItemsSource=rows;
            ShowElement("NoRows",!any);
            Text("EmptyResults").Text=chosen.Count==0?"选择地区后，这里会列出候选节点":"所选地区暂时没有可用节点";
            ShowElement("ProgressLine",Testing);
            fraction=Showing.Total==0?0:(double)finished/Showing.Total;UpdateBar();
            Text("LastTest").Text=Testing?"测试中…":tested?"上次测速  "+Showing.Last.ToLocalTime().ToString("HH:mm:ss"):"尚未测速";
            Text("ResultNote").Text=Testing?"已通过 "+successes+" 个节点":tested?"已按可用性和延迟排序":useGeo?"仅使用出口与名称相符的节点":"出口未核验，仅按名称筛选";
            if(tested && !Testing)UI<ScrollViewer>("ResultsScroll").ScrollToTop();
        }
        void UpdateBar(){UI<Border>("Bar").Width=Math.Max(0,UI<Grid>("ProgressLine").ActualWidth*fraction);}


        string SelectionLabel(){
            string names=string.Join("、",Regions.Order.Where(chosen.Contains).Take(4).Select(Regions.Label));
            return chosen.Count>4?names+" 等 "+chosen.Count+" 个地区":names;
        }
        void Buttons() {
            bool editable=!Active&&!Testing&&!busy&&!Loading;
            bool any=Live!=null && Live.Eligible(chosen).Any();
            bool actionable=!Testing&&!busy&&!Loading;
            B("Subscription").IsEnabled=actionable;
            B("Settings").IsEnabled=actionable;
            B("Refresh").IsEnabled=actionable&&Connected&&Showing.CanUpdate;
            B("Clear").IsEnabled=editable&&chosen.Count>0;
            B("All").IsEnabled=editable&&Connected;
            B("WelcomeImport").IsEnabled=!busy&&!Loading;
            B("WelcomeAdd").IsEnabled=!busy&&!Loading;
            ShowElement("WelcomeImport",!Connected&&Feed.CanImport);
            UI<UniformGrid>("Places").IsEnabled=editable;
            Check("Verify").IsEnabled=editable;
            Check("SystemProxy").IsEnabled=editable;
            UI<StackPanel>("RouteChoices").IsEnabled=editable;
            UI<StackPanel>("RouteChoices").ToolTip=editable?null:"请先断开代理再切换模式。";
            B("Interval").IsEnabled=editable;
            B("Test").IsEnabled=!busy&&(Testing&&!Active||!Loading&&!Testing&&any);
            B("Test").ToolTip=Active?"立即复测所选地区的节点":"测试并核验选中的节点，不接管 Windows 系统代理。";
            Text("TestText").Text=Testing?(Active?"复测中":"取消"):Active?"复测":"仅测速";
            B("Auto").IsEnabled=!busy&&(Active||(!Testing&&!Loading&&Connected&&any));
            Text("AutoText").Text=Active?"断开连接":"连接并优选";
            B("Auto").Background=Paint(Active?"#213F71":"#245DE8");
            UI<System.Windows.Shapes.Path>("Play").Data=Geometry.Parse(Active?"M 0,0 H 12 V 12 H 0 Z":"M 2,1 L 13,8 2,15 Z");
            ShowElement("Port",Active&&!Showing.Opening);
            B("Port").Content=Window.ActualWidth<965?"复制地址":"端口 "+settings.Port;
            B("Close").ToolTip=Active&&settings.Tray?"收进托盘，保持连接":"关闭窗口";
            if(tray!=null){
                trayTest.Enabled=Active&&B("Test").IsEnabled;
                trayPause.Enabled=Active;
                trayRestore.Enabled=Active&&!Showing.Opening;
            }
        }
        void Busy(){busy=true;Buttons();}
        void Refresh(){
            if(test||Showing==null||!Showing.CanUpdate||Loading)return;
            Action update=delegate{Busy();control.Import(InputKind.Update);};
            if(Active)
                Modal("更新当前订阅？","更新请求将通过当前选中的节点发送。新订阅通过内核校验后才会替换现有数据。",
                    "若节点发生变化，择线会按原选区重新连接。现有网络会话可能中断。","立即更新",update,true);
            else update();
        }
        void CopyEndpoint(){
            string address="127.0.0.1:"+settings.Port;
            try{Clipboard.SetText(address);Info("已复制本机地址 "+address+"，支持 HTTP 和 SOCKS5。","ok");}
            catch{Info("本机地址为 "+address+"，支持 HTTP 和 SOCKS5。","info");}
        }
        void Test(){
            if(test)return;
            Busy();
            if(Testing&&!Active)control.Disconnect();
            else control.Test(settings);
        }
        void Disconnect(){
            if(test)return;
            settings.Resume=false;Save();Busy();control.Disconnect();
        }
        void Toggle(){
            if(Active){Disconnect();return;}
            if(Live==null||chosen.Count==0)return;
            string regions=string.Join("、",Regions.Order.Where(chosen.Contains).Select(Regions.Label));
            if(regions.Length>85)regions=regions.Substring(0,82)+"…";
            bool other=false;
            if(settings.SystemProxy&&!test){
                try{other=new WindowsSettings().Query().OtherProxy;}
                catch(UserError e){Modal("暂时无法接管系统代理",e.Message,null,"知道了",null,false);return;}
            }
            string detail=settings.SystemProxy?"将为当前 Windows 用户开启系统代理。断开时，如设置仍由择线管理，会恢复连接前的设置。":
                "只在 127.0.0.1:"+settings.Port+" 提供 HTTP / SOCKS5 代理。需要在应用里手动填写，不改变 Windows 系统代理。";
            detail=(settings.ChinaDirect?"国内直连已开启。命中国内规则的请求会使用本机网络，其余请求只走所选地区。\n":"已选全局代理，经过择线的请求只走所选地区。\n")+detail;
            string warning=(other?"检测到已有系统代理。建议先退出旧代理客户端，避免互相覆盖。":"")+
                "没有符合条件的节点时会临时阻断代理流量并重试。仅对经过择线的流量生效。";
            Modal("连接所选地区？","允许的地区为"+regions+"。\n"+(settings.Verify?"核验通过后才会接入。":"已关闭核验，仅依据名称筛选。")+"每 "+settings.Minutes+" 分钟复测。\n\n"+detail,
                warning,"确认连接",delegate{if(!test&&Save()){Busy();control.Connect(settings);}},true);
        }
        void ChooseMenu(Button anchor,int[] values,int chosenValue,Func<int,string> title,Action<int> choose) {
            var menu=new ContextMenu {PlacementTarget=anchor,Placement=PlacementMode.Bottom,FontFamily=Window.FontFamily,
                FontSize=13,MinWidth=anchor.ActualWidth,Padding=new Thickness(3,4,3,4),Background=Brushes.White,BorderBrush=Paint("#D3E0F3")};
            foreach(int v in values) {
                int option=v;
                var line=new MenuItem{Header=title(option),IsChecked=chosenValue==option,FontWeight=chosenValue==option?FontWeights.DemiBold:FontWeights.Normal,
                    Foreground=Paint(chosenValue==option?"#245BE4":"#273D5E"),Height=30};
                line.Click+=delegate{choose(option);};
                menu.Items.Add(line);
            }
            menu.IsOpen=true;
        }
        void IntervalMenu() {
            ChooseMenu(B("Interval"),new[]{1,3,5,10,15,30,60},settings.Minutes,n=>n+" 分钟",n=>{
                settings.Minutes=n;Text("Minutes").Text=n+" 分钟";if(Save()&&!test)control.Configure(settings);
            });
        }
        void ToleranceMenu() {
            ChooseMenu(B("Tolerance"),new[]{0,25,50,100},tempMargin,n=>n==0?"总选最低":"超过 "+n+" ms",n=>{
                tempMargin=n;MarginHint();
            });
        }
        void MarginHint() {
            Text("ToleranceText").Text=tempMargin==0?"总选最低":"超过 "+tempMargin+" ms";
            Text("MarginHint").Text=tempMargin==0?"每轮选择通过筛选且延迟最低的节点。":"延迟降低超过 "+tempMargin+" ms 时才切换。当前节点失效时立即重选。";
        }

        internal void SettingsDialog(){
            tempMargin=settings.Margin;
            Modal("偏好设置","",null,"保存",delegate{
                int port;
                if(!int.TryParse(UI<TextBox>("PortEdit").Text,out port)||port<1024||port>65535)return;
                settings.Port=port;settings.Margin=tempMargin;
                settings.Tray=Check("Tray").IsChecked==true;
                settings.Daily=Check("Daily").IsChecked==true;
                settings.Resume=Check("Resume").IsChecked==true;
                if(Save()&&!test)control.Configure(settings);
                Buttons();
            },true);
            ShowElement("DialogBody",false);ShowElement("SettingsPage",true);
            Check("Daily").IsChecked=settings.Daily;
            Check("Resume").IsChecked=settings.Resume;
            Check("Resume").IsEnabled=chosen.Count>0&&Connected;
            Check("Tray").IsChecked=settings.Tray;
            B("Tolerance").IsEnabled=!Active;
            UI<TextBox>("PortEdit").Text=settings.Port.ToString(CultureInfo.InvariantCulture);
            UI<TextBox>("PortEdit").IsEnabled=!Active;
            Text("ConfigWarning").Text=Active?"断开后可修改端口和切换条件。手动断开会取消下次自动连接。":"自动连接会沿用主界面的系统代理选项。手动断开会取消自动连接。";
            MarginHint();
        }
        internal void SubscriptionDialog(){
            Modal("订阅管理","",null,"完成",null,true);
            ShowElement("DialogBody",false);ShowElement("SubscriptionPage",true);
            var url=UI<PasswordBox>("FeedUrl");url.Clear();url.IsEnabled=!Active;
            Text("SubTitle").Text=Connected?(Showing.CanUpdate?"在线订阅":"本地订阅")+"  ·  "+Live.Nodes.Count+" 个节点":"尚未添加订阅";
            Text("SubMeta").Text=Connected?"上次更新  "+Showing.Updated.ToLocalTime().ToString("yyyy/MM/dd  HH:mm"):"请选择可信的订阅来源";
            ShowElement("SubUpdate",Connected&&Showing.CanUpdate);
            ShowElement("Remove",Connected);
            ShowElement("ImportLocal",Feed.CanImport);
            B("ImportLocal").IsEnabled=B("ImportFile").IsEnabled=B("Remove").IsEnabled=!Active;
            Text("SubNote").Text=Active?"连接中可更新当前订阅。请先断开再更换或移除。":
                Connected?"导入新订阅会替换当前订阅。只有校验通过后才会保存。":"也可以直接导入已下载的 YAML 或节点链接列表。";
            Text("LinkHint").Text=Active?"请先断开再更换订阅":"粘贴服务商的 HTTPS 订阅链接";
            if(!Active)url.Focus();
        }
        void ChooseFile(){
            if(Active)return;
            var picker=new Microsoft.Win32.OpenFileDialog{Title="导入本地订阅",Filter="YAML 或节点列表|*.yaml;*.yml;*.txt;*.conf|所有文件|*.*",CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(Window)!=true)return;
            if(picker.FileName.StartsWith(@"\\",StringComparison.Ordinal)){Text("SubNote").Text="请选择本机文件。";return;}
            Dismiss();RequestImport(InputKind.File,picker.FileName);
        }
        void ImportCurrent(){
            if(Active)return;
            Dismiss();RequestImport(InputKind.Local,null);
        }
        void RequestImport(InputKind kind,string value){
            if(Active)return;
            Action go=delegate{if(!test){Busy();control.Import(kind,value);}};
            bool plain=kind==InputKind.Address&&value.StartsWith("http:",StringComparison.OrdinalIgnoreCase);
            if(!Connected&&kind!=InputKind.Local&&!plain){go();return;}
            string content=kind==InputKind.Local?"仅读取 Clash Verge 当前订阅的节点和更新地址。导入后独立运行，不会修改原有配置。":
                kind==InputKind.File?"导入选定的本地节点文件。文件订阅无法从网络自动刷新。":"连接到输入的订阅地址并验证节点。";
            if(Connected)content+="\n\n新订阅校验通过后将替换当前订阅。";
            string note=plain?"这个链接使用未加密的 HTTP，网络中的其他人可能看到订阅内容和令牌。建议改用 HTTPS。":"节点和地址只加密保存到本机当前 Windows 账户。";
            Modal(kind==InputKind.Local?"导入当前订阅？":"确认导入订阅？",content,note,plain?"仍然导入":"导入订阅",go,true);
        }
        void DeleteSubscription(){
            if(Active)return;
            Modal("移除本机订阅？","会删除独立版保存的节点和更新链接。需要重新导入后才能连接。",
                "此操作不会取消服务商套餐，也不会删除其他客户端里的订阅。","移除订阅",delegate{
                    if(test)return;
                    chosen.Clear();settings.Codes=null;settings.Resume=false;
                    Busy();control.RemoveProfile();
                },true);
        }
        void AcceptDialog(){
            if(UI<StackPanel>("SubscriptionPage").Visibility==Visibility.Visible){
                string raw=UI<PasswordBox>("FeedUrl").Password.Trim();
                if(raw.Length==0){Dismiss();return;}
                if(!Feed.ValidUrl(raw)){Text("SubNote").Text="请输入有效的 HTTP 或 HTTPS 订阅链接。";return;}
                Dismiss();RequestImport(InputKind.Address,raw);return;
            }
            if(UI<StackPanel>("SettingsPage").Visibility==Visibility.Visible){
                int port;
                if(!int.TryParse(UI<TextBox>("PortEdit").Text,NumberStyles.None,CultureInfo.InvariantCulture,out port)||port<1024||port>65535){
                    Text("ConfigWarning").Text="端口需要是 1024 到 65535 之间的整数。";return;
                }
            }
            var callback=accept;Dismiss();if(callback!=null)callback();
        }
        void HelpDialog(){
            Modal("使用择线独立版","1. 通过「订阅管理」添加链接或文件。已导入时可直接勾选想使用的国家或地区。\n\n2. 点「仅测速」查看延迟和实际出口。点「连接并优选」后，独立内核只加载选区内的节点。全部失败会阻断代理流量并每 30 秒重试。\n\n3. 打开「系统代理」时，使用 Windows 代理设置的应用会通过择线连接。否则请在应用里填写 127.0.0.1:"+settings.Port+"。\n\n4. 连接时关闭窗口默认收进系统托盘。需要更改地区或恢复原系统代理，请点「断开连接」。",
                "4. 断开后可切换模式。「国内直连」使用本地中国大陆域名和 IP 规则，未命中时仅走已选地区。「全局代理」对发到择线的流量统一使用代理。\n\n择线不启用 TUN。绕过系统代理的应用不受此限制。","知道了",null,false);
        }
        void AboutVerify(){
            Modal("核验实际出口地区","先根据名称、地区代码和旗帜归类，再通过各候选节点访问 Cloudflare 的 HTTPS 检测页。出口不符、无法确认或名称有冲突的节点均会排除。\n\n检测服务能看到节点的出口 IP。不会发送你的订阅链接和节点凭据。核验时不必把浏览器切换到候选节点。",
                "结果反映测试当时该请求的出口。动态地址、不同网站的分流和地区库差异可能影响结果。关闭核验后只按名称选择。","知道了",null,false);
        }
        internal void Modal(string title,string body,string note,string yes,Action callback,bool cancel) {
            Text("DialogTitle").Text=title;Text("DialogBody").Text=body;Text("DialogNote").Text=note;
            B("DialogOK").Content=yes;
            ShowElement("SubscriptionPage",false);ShowElement("DialogBody",true);ShowElement("SettingsPage",false);ShowElement("DialogCancel",cancel);
            ShowElement("DialogCallout",!string.IsNullOrWhiteSpace(note));
            accept=callback;
            UI<Grid>("MainView").IsEnabled=false;
            ShowElement("Modal",true);
            if(cancel)B("DialogCancel").Focus();else B("DialogOK").Focus();
        }
        internal void Dismiss() {
            accept=null;ShowElement("SubscriptionPage",false);UI<PasswordBox>("FeedUrl").Clear();ShowElement("Modal",false);UI<Grid>("MainView").IsEnabled=true;
        }
    }
}
