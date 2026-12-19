using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Zexian
{
    internal sealed class Options
    {
        public string[] Codes {get;set;}
        public bool Verify {get;set;}
        public int Minutes {get;set;}
        public int Margin {get;set;}
        public bool Resume {get;set;}
        public bool Tray {get;set;}
        public bool SystemProxy {get;set;}
        public bool ChinaDirect {get;set;}
        public int Port {get;set;}
        public bool Daily {get;set;}
        public Options(){Verify=true;Minutes=5;Margin=25;Tray=true;SystemProxy=true;Port=17890;Daily=true;}
        public Options Copy(){return (Options)MemberwiseClone();}
        public void Normalize() {
            if(Codes!=null)Codes=Codes.Where(n=>n!=null&&Regions.Labels.ContainsKey(n)).Distinct().ToArray();
            if(!new[]{1,3,5,10,15,30,60}.Contains(Minutes))Minutes=5;
            if(!new[]{0,25,50,100}.Contains(Margin))Margin=25;
            if(Port<1024||Port>65535)Port=17890;
            if(Codes==null||Codes.Length==0)Resume=false;
        }
    }

    internal static class Vault
    {
        internal static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZexianSolo");
        public static string DataPath {get{return Path.Combine(Home,"subscription.dat");}}
        public static string PrefPath {get{return Path.Combine(Home,"settings.dat");}}
        public static string BackupPath {get{return Path.Combine(Home,"proxy-restore.dat");}}
        public static bool HasProfile {get{return File.Exists(DataPath);}}
        public static void Put<T>(string path,T data) {
            Directory.CreateDirectory(Home);
            var text=Json.Stringify(data);
            byte[] clear=Encoding.UTF8.GetBytes(text);
            string temp=Path.Combine(Home,Guid.NewGuid().ToString("N")+".tmp");
            try {
                byte[] bytes=ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser);
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(bytes,0,bytes.Length);f.Flush(true);
                }
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally {
                Array.Clear(clear,0,clear.Length);
                if(File.Exists(temp))File.Delete(temp);
            }
        }
        public static T Get<T>(string path) where T:class {
            if(!File.Exists(path))return null;
            byte[] bytes=File.ReadAllBytes(path);
            byte[] clear=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
            try{return Json.New().Deserialize<T>(Encoding.UTF8.GetString(clear));}
            finally{Array.Clear(clear,0,clear.Length);}
        }
        public static Options LoadOptions(){
            try{var data=Get<Options>(PrefPath)??new Options{ChinaDirect=true};data.Normalize();return data;}catch{return new Options();}
        }
        public static void Save(Options opts){var o=opts.Copy();o.Normalize();Put(PrefPath,o);}
        public static void Save(Plan data){Put(DataPath,data);}
        public static Plan Load(){
            try{return Get<Plan>(DataPath);}catch{throw new UserError("本机加密订阅无法读取。请使用原 Windows 账户或重新导入。");}
        }
        public static void Remove(){
            if(File.Exists(DataPath))File.Delete(DataPath);
        }
    }

    internal sealed class Plan
    {
        public string Address {get;set;}
        public string Payload {get;set;}
        public string Tag {get;set;}
        public DateTime Updated {get;set;}
        public string Id {get;set;}
        public int Excluded {get;set;}
        public Plan(){}
        public Snapshot Catalog(){return Feed.Catalog(this);}
    }

    internal static class Y
    {
        public static YamlNode Get(YamlMappingNode m,string k){
            YamlNode n;
            return m!=null&&m.Children.TryGetValue(new YamlScalarNode(k),out n)?n:null;
        }
        public static string Field(YamlMappingNode m,string k){
            var s=Get(m,k) as YamlScalarNode;
            return s==null?"":s.Value??"";
        }
        public static YamlScalarNode Quote(string s){return new YamlScalarNode(s??""){Style=ScalarStyle.DoubleQuoted};}
        public static string Encode(YamlNode root){
            var text=new StringWriter(CultureInfo.InvariantCulture);
            new YamlStream(new YamlDocument(root)).Save(text,false);return text.ToString();
        }
        public static YamlNode Parse(string text){
            if(string.IsNullOrWhiteSpace(text)||text.Length>Feed.Maximum)throw new UserError("订阅为空或超过大小限制。");
            int depth=0,events=0,aliases=0;
            var parser=new Parser(new StringReader(text));
            while(parser.MoveNext()) {
                string kind=parser.Current.GetType().Name;
                if(kind=="SequenceStart"||kind=="MappingStart")depth++;
                if(kind=="SequenceEnd"||kind=="MappingEnd")depth--;
                if(kind=="AnchorAlias")aliases++;
                if(++events>320000 || depth>52 || aliases>800)throw new UserError("订阅的 YAML 结构过于复杂。");
            }
            var stream=new YamlStream();stream.Load(new StringReader(text));
            if(stream.Documents.Count!=1)throw new UserError("请选择一份包含节点的 YAML 配置。");
            return stream.Documents[0].RootNode;
        }
        static readonly HashSet<string> Forbidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "dialer-proxy","interface-name","routing-mark","ip-version-override","ca","ca-str","client-certificate",
            "client-key","private-key-path","certificate","private-key-file","ca-cert","cert-path","key-path","script","command",
            "post-up","post-down","tun","listeners","external-controller","external-controller-pipe","proxy-providers"
        };
        public static YamlNode Copy(YamlNode n,int depth,ref int budget){
            if(n==null||depth>14||--budget<0)throw new InvalidDataException();
            var value=n as YamlScalarNode;
            if(value!=null) {
                string s=value.Value??"";
                if(s.Length>65536 || s.Contains("\0"))throw new InvalidDataException();
                budget-=s.Length/12;
                if(budget<0)throw new InvalidDataException();
                // Do not retain anchors, application tags or references from an untrusted feed.
                return new YamlScalarNode(s){Style=value.Style==ScalarStyle.Plain?ScalarStyle.Plain:ScalarStyle.DoubleQuoted};
            }
            var sequence=n as YamlSequenceNode;
            if(sequence!=null) {
                var items=new YamlSequenceNode();
                foreach(var x in sequence.Children)items.Add(Copy(x,depth+1,ref budget));
                return items;
            }
            var map=n as YamlMappingNode;
            if(map==null)throw new InvalidDataException();
            var result=new YamlMappingNode();
            foreach(var entry in map.Children) {
                var scalar=entry.Key as YamlScalarNode;
                if(scalar==null||string.IsNullOrWhiteSpace(scalar.Value)||scalar.Value.Length>128)throw new InvalidDataException();
                string k=scalar.Value;
                if(Forbidden.Contains(k))throw new InvalidDataException();
                if(depth==0&&k=="private-key"&&Y.Field(map,"type")!="wireguard")throw new InvalidDataException();
                if(depth==0 && k=="private-key" && !Regex.IsMatch(Field(map,k),@"^[a-zA-Z0-9+/=_-]{42,48}$"))throw new InvalidDataException();
                result.Add(new YamlScalarNode(k),Copy(entry.Value,depth+1,ref budget));
            }
            return result;
        }
        public static YamlMappingNode Safe(YamlMappingNode input){
            int budget=3600;
            return (YamlMappingNode)Copy(input,0,ref budget);
        }
    }

    internal static class Feed
    {
        public const int Maximum=8000000;
        const int MaxNodes=1600;
        static readonly HashSet<string> Types=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "vmess","vless","ss","ssr","trojan","hysteria","hysteria2","tuic","anytls","snell","wireguard",
            "mieru","socks5","http","sudoku","trusttunnel","masque"
        };
        static string DirectoryPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"io.github.clash-verge-rev.clash-verge-rev");}}
        static string VergeIndex {get{return Path.Combine(DirectoryPath,"profiles.yaml");}}
        public static bool CanImport {get{return File.Exists(VergeIndex);}}

        public static string ReadDisk(string path){
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(file.Length>Maximum)throw new UserError("文件超过 8 MB，请使用精简节点订阅。");
                using(var reader=new StreamReader(file,new UTF8Encoding(false,true),true))return reader.ReadToEnd();
            }
        }
        // Imported once on request. Future launches and refreshes use the
        // independently encrypted profile, never the original client's state.
        public static Plan ImportLocal(){
            try{
                var index=Y.Parse(ReadDisk(VergeIndex)) as YamlMappingNode;
                string current=Y.Field(index,"current");
                var items=Y.Get(index,"items") as YamlSequenceNode;
                if(string.IsNullOrWhiteSpace(current)||items==null)throw new UserError("找不到正在使用的订阅，请粘贴链接。");
                var selected=items.Children.OfType<YamlMappingNode>().FirstOrDefault(n=>Y.Field(n,"uid")==current);
                string filename=Y.Field(selected,"file");
                if(string.IsNullOrWhiteSpace(filename)||Path.GetFileName(filename)!=filename||
                   !(filename.EndsWith(".yaml",StringComparison.OrdinalIgnoreCase)||filename.EndsWith(".yml",StringComparison.OrdinalIgnoreCase)))
                    throw new UserError("本机没有可导入的 YAML 订阅缓存。");
                string file=Path.Combine(DirectoryPath,"profiles",filename);
                if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new UserError("无法读取重定向的订阅文件。");
                string address=Y.Field(selected,"url").Trim();
                if(address.Length>0 && !ValidUrl(address))address=null;
                Plan p=Parse(ReadDisk(file),address,"本机导入");
                p.Updated=File.GetLastWriteTimeUtc(file);
                return p;
            }catch(UserError){throw;}catch{throw new UserError("无法读取本机订阅，请改用链接或文件导入。");}
        }

        public static bool ValidUrl(string address){
            Uri u;
            if(string.IsNullOrWhiteSpace(address)||address.Length>8192||address.Any(c=>char.IsControl(c))||!Uri.TryCreate(address,UriKind.Absolute,out u))return false;
            return (u.Scheme=="https"||u.Scheme=="http")&&!string.IsNullOrEmpty(u.Host)&&string.IsNullOrEmpty(u.UserInfo);
        }
        public static Plan GetOnline(string url,int proxyPort,CancellationToken token) {
            if(!ValidUrl(url))throw new UserError("请粘贴以 https:// 或 http:// 开头的订阅链接。");
            try {
                string content=Download(new Uri(url),proxyPort,token);
                return Parse(content,url,"在线订阅");
            }catch(OperationCanceledException){throw;}
            catch(UserError){throw;}
            catch(WebException e) {
                token.ThrowIfCancellationRequested();
                var response=e.Response as HttpWebResponse;
                if(response!=null) {
                    int status=(int)response.StatusCode;response.Dispose();
                    throw new UserError("订阅服务器返回 HTTP "+status+"。请确认链接有效，旧订阅已保留。");
                }
                if(e.Status==WebExceptionStatus.TrustFailure||e.Status==WebExceptionStatus.SecureChannelFailure)
                    throw new UserError("订阅服务器的 HTTPS 验证失败。请检查地址或证书。");
                throw new UserError("未能连接订阅服务器。请检查网络、链接或稍后再试。");
            }catch{throw new UserError("更新失败。请检查订阅地址或导入本地 YAML 文件。");}
        }
        private static string Download(Uri uri,int port,CancellationToken token){
            for(int i=0;i<5;i++){
                token.ThrowIfCancellationRequested();
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.AllowAutoRedirect=false;req.Method="GET";req.UserAgent="mihomo/1.19.35";
                req.Accept="application/yaml, text/yaml, text/plain, */*";
                req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                req.Proxy=port==0?null:new WebProxy("http://127.0.0.1:"+port,false);
                req.Credentials=null;req.UseDefaultCredentials=false;
                req.Timeout=18000;req.ReadWriteTimeout=12000;req.KeepAlive=false;
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var cancel=token.Register(req.Abort))
                using(var timeout=new Timer(delegate{try{req.Abort();}catch{}},null,30000,Timeout.Infinite))
                using(var result=(HttpWebResponse)req.GetResponse()){
                    int code=(int)result.StatusCode;
                    if(code>=300&&code<400) {
                        Uri next;
                        string loc=result.Headers["Location"];
                        if(string.IsNullOrWhiteSpace(loc)||!Uri.TryCreate(uri,loc,out next)||!ValidUrl(next.AbsoluteUri)||
                            (uri.Scheme=="https"&&next.Scheme!="https"))throw new UserError("订阅返回了不安全的重定向。");
                        uri=next;continue;
                    }
                    if(code!=200||result.ContentLength>Maximum)throw new UserError("订阅响应异常或超过 8 MB。");
                    using(var stream=result.GetResponseStream())
                    using(var buffer=new MemoryStream()){
                        byte[] bytes=new byte[32768];int n;
                        while((n=stream.Read(bytes,0,bytes.Length))>0){
                            token.ThrowIfCancellationRequested();
                            if(buffer.Length+n>Maximum)throw new UserError("解压后的订阅超过 8 MB。");
                            buffer.Write(bytes,0,n);
                        }
                        return new UTF8Encoding(false,true).GetString(buffer.GetBuffer(),0,(int)buffer.Length);
                    }
                }
            }
            throw new UserError("订阅重定向次数过多，请检查原始链接。");
        }

        public static Plan Parse(string raw,string address,string tag) {
            try {
                if(string.IsNullOrWhiteSpace(raw)||raw.Length>Maximum)throw new UserError("订阅为空或大于 8 MB。");
                string text=raw.Trim().TrimStart('\uFEFF').TrimStart();
                if(text.StartsWith("<",StringComparison.Ordinal))throw new UserError("链接返回的是网页。请复制服务商提供的 Clash 订阅地址。");
                var list=new List<YamlMappingNode>();
                int excluded=0;
                if(Links.LooksLikeList(text))list.AddRange(Links.Parse(text,ref excluded));
                else {
                    YamlNode rawDoc=Y.Parse(text);
                    var root=rawDoc as YamlMappingNode;
                    var inline=rawDoc as YamlSequenceNode??Y.Get(root,"proxies") as YamlSequenceNode;
                    if(inline!=null)list.AddRange(inline.Children.OfType<YamlMappingNode>());
                    var providers=Y.Get(root,"proxy-providers") as YamlMappingNode;
                    if(providers!=null)foreach(var value in providers.Children.Values.OfType<YamlMappingNode>()){
                        if(Y.Field(value,"type")!="inline")continue;
                        var contents=Y.Get(value,"payload") as YamlSequenceNode;
                        if(contents!=null)list.AddRange(contents.Children.OfType<YamlMappingNode>());
                    }
                    if(list.Count==0 && providers!=null)
                        throw new UserError("这份配置只引用外部节点集合。请直接粘贴服务商提供的节点订阅地址。");
                }
                if(list.Count>MaxNodes)throw new UserError("节点超过 1600 个，请换用精简订阅。");
                var entries=new YamlSequenceNode();
                var used=new HashSet<string>(StringComparer.Ordinal);
                int recognized=0;
                foreach(YamlMappingNode rawNode in list) {
                    try {
                        string name=Y.Field(rawNode,"name").Trim();
                        string kind=Y.Field(rawNode,"type").Trim().ToLowerInvariant();
                        string host=Y.Field(rawNode,"server").Trim();
                        int port;
                        if(name.Length==0 || name.Length>340||name.Any(char.IsControl)||name.IndexOf("://",StringComparison.Ordinal)>-1||
                            !Types.Contains(kind)||host.Length==0||host.Length>255||host.Any(char.IsControl)||
                            host.IndexOfAny(new[]{'/','\\','@',' '})>=0||
                            !int.TryParse(Y.Field(rawNode,"port"),NumberStyles.None,CultureInfo.InvariantCulture,out port)||port<1||port>65535)
                            throw new InvalidDataException();
                        var node=Y.Safe(rawNode);
                        string clean=name;
                        int ordinal=1;
                        while(!used.Add(clean))clean=name+" #"+(++ordinal);
                        node.Children[new YamlScalarNode("name")]=Y.Quote(clean);
                        node.Children[new YamlScalarNode("type")]=new YamlScalarNode(kind);
                        node.Children[new YamlScalarNode("server")]=Y.Quote(host);
                        node.Children[new YamlScalarNode("port")]=new YamlScalarNode(port.ToString(CultureInfo.InvariantCulture));
                        entries.Add(node);
                        if(Regions.Detect(clean)!=null)recognized++;
                    }catch{excluded++;}
                }
                if(entries.Children.Count==0)throw new UserError("未找到支持的代理节点。请使用 Clash / Mihomo YAML 或常见节点分享链接订阅。");
                if(recognized==0)throw new UserError("没有识别到国家或地区。请使用带地区名称、代码或旗帜的节点。");
                var payload=Y.Encode(new YamlMappingNode{{"proxies",entries}});
                if(payload.Length>Maximum)throw new UserError("规范化后的订阅超过 8 MB。");
                return new Plan{Address=address,Payload=payload,Updated=DateTime.UtcNow,Tag=tag,Excluded=excluded,Id=Guid.NewGuid().ToString("N")};
            }catch(UserError){throw;}
            catch{throw new UserError("订阅格式无法识别。请检查链接或选择包含 proxies 的 YAML。");}
        }

        public static Snapshot Catalog(Plan plan) {
            var doc=(YamlMappingNode)Y.Parse(plan.Payload);
            var list=Y.Get(doc,"proxies") as YamlSequenceNode;
            if(list==null||list.Children.Count==0)throw new UserError("订阅中没有可用节点。");
            var catalog=new Snapshot{Signature=plan.Id,Mode="idle",Now="",Unclassified=plan.Excluded};
            int serial=0;
            foreach(var item in list.Children.OfType<YamlMappingNode>()){
                string name=Y.Field(item,"name");
                string id="n"+(++serial).ToString("D5",CultureInfo.InvariantCulture);
                string code=Regions.Detect(name);
                item.Children[new YamlScalarNode("name")]=new YamlScalarNode(id);
                if(code==null){catalog.Unclassified++;continue;}
                var n=new Node{Name=name,Code=code,Type=Y.Field(item,"type"),Id=id,Entry=item};
                catalog.Nodes.Add(name,n);catalog.Members.Add(name);
            }
            return catalog;
        }
    }
}
