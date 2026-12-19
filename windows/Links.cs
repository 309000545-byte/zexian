using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Zexian
{
    // Direct, offline decoding of common share-link formats. No external converter.
    internal static class Links
    {
        static readonly Regex Scheme=new Regex(@"^(?:vmess|vless|trojan|ss|hy2|hysteria2|tuic|anytls|socks5)://",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static bool LooksLikeList(string s){
            if(Scheme.IsMatch(s))return true;
            if(s.Length<24 || s.Any(c=>!char.IsWhiteSpace(c)&&!(c>='A'&&c<='Z')&&!(c>='a'&&c<='z')&&!(c>='0'&&c<='9')&&!"+/-_=".Contains(c)))return false;
            return true;
        }
        static string Decode(string src){
            string data=Regex.Replace(src,@"\s","").Replace('-','+').Replace('_','/');
            data=data.PadRight(data.Length+(4-data.Length%4)%4,'=');
            return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(data)).TrimStart('\uFEFF');
        }
        static string Escape(string s){return Uri.UnescapeDataString(s??"");}
        static Dictionary<string,string> Query(string s){
            var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string pair in s.TrimStart('?').Split('&')){
                string[] kv=pair.Split(new[]{'='},2);
                if(kv.Length==2)map[Escape(kv[0])]=Escape(kv[1]);
            }
            return map;
        }
        static string V(Dictionary<string,string> q,params string[] aliases){
            string val;
            foreach(string name in aliases)if(q.TryGetValue(name,out val)&&!string.IsNullOrWhiteSpace(val))return val;
            return "";
        }
        static void Add(YamlMappingNode m,string key,string value){if(!string.IsNullOrEmpty(value))m.Add(key,Y.Quote(value));}
        static YamlMappingNode New(string type,string host,int port,string name) {
            var n=new YamlMappingNode{{"name",Y.Quote(name)},{"type",type},{"server",Y.Quote(host)},{"port",port.ToString(CultureInfo.InvariantCulture)},{"udp","true"}};
            return n;
        }
        static void Decorate(YamlMappingNode node,string kind,string network,string path,string host,string sni,string finger,string security,string pbk,string sid,string alpn) {
            bool tls=security=="tls"||security=="reality"||kind=="trojan"||kind=="hysteria2"||kind=="anytls"||kind=="tuic";
            if((kind=="vless"||kind=="vmess")&&tls)node.Add("tls","true");
            if(tls){
                Add(node,kind=="vless"||kind=="vmess"?"servername":"sni",string.IsNullOrEmpty(sni)?host:sni);
                Add(node,"client-fingerprint",finger);
                if(security=="reality"){
                    if(string.IsNullOrWhiteSpace(pbk))throw new InvalidDataException();
                    var reality=new YamlMappingNode{{"public-key",Y.Quote(pbk)}};
                    Add(reality,"short-id",sid);node.Add("reality-opts",reality);
                }
                if(!string.IsNullOrWhiteSpace(alpn)){
                    var sequence=new YamlSequenceNode();
                    foreach(string x in alpn.Split(','))if(!string.IsNullOrWhiteSpace(x))sequence.Add(Y.Quote(x.Trim()));
                    node.Add("alpn",sequence);
                }
            }
            if(kind!="vmess"&&kind!="vless"&&kind!="trojan")return;
            network=(network??"").ToLowerInvariant();
            if(network=="tcp"||network==""||network=="raw"||network=="none")return;
            if(network=="ws"){
                var settings=new YamlMappingNode();
                Add(settings,"path",string.IsNullOrWhiteSpace(path)?"/":path);
                if(!string.IsNullOrWhiteSpace(host))settings.Add("headers",new YamlMappingNode{{"Host",Y.Quote(host)}});
                node.Add("network","ws");node.Add("ws-opts",settings);
            }else if(network=="grpc"){
                node.Add("network","grpc");
                node.Add("grpc-opts",new YamlMappingNode{{"grpc-service-name",Y.Quote(path.TrimStart('/'))}});
            }else if(network=="h2"){
                node.Add("network","h2");
                var settings=new YamlMappingNode();
                Add(settings,"path",path);
                if(host.Length>0)settings.Add("host",new YamlSequenceNode(Y.Quote(host)));
                node.Add("h2-opts",settings);
            }else if(network=="httpupgrade"){
                node.Add("network","ws");
                var settings=new YamlMappingNode{{"v2ray-http-upgrade","true"},{"v2ray-http-upgrade-fast-open","true"}};
                Add(settings,"path",path);
                if(host.Length>0)settings.Add("headers",new YamlMappingNode{{"Host",Y.Quote(host)}});
                node.Add("ws-opts",settings);
            }else throw new InvalidDataException();
        }
        static YamlMappingNode Vmess(string data,string label) {
            var m=Json.Read(Decode(data));
            Func<string,string> get=k=>Convert.ToString(m.Get(k),CultureInfo.InvariantCulture)??"";
            int port=int.Parse(get("port"),CultureInfo.InvariantCulture);
            var node=New("vmess",get("add"),port,!string.IsNullOrEmpty(label)?label:get("ps"));
            Add(node,"uuid",get("id"));Add(node,"cipher",get("scy")==""?"auto":get("scy"));
            int aid;int.TryParse(get("aid"),out aid);
            node.Add("alterId",aid.ToString(CultureInfo.InvariantCulture));
            Decorate(node,"vmess",get("net"),get("path"),get("host"),get("sni"),get("fp"),get("tls"),"","",get("alpn"));
            return node;
        }
        static YamlMappingNode Shadowsocks(string body,string label){
            string[] parts=body.Split(new[]{'?'},2);
            if(parts.Length>1&&Query(parts[1]).ContainsKey("plugin"))throw new InvalidDataException();
            string raw=parts[0].TrimEnd('/');
            if(!raw.Contains("@"))raw=Decode(raw);
            int at=raw.LastIndexOf('@');if(at<1)throw new InvalidDataException();
            string user=Escape(raw.Substring(0,at));
            if(!user.Contains(":"))user=Decode(user);
            string[] pair=user.Split(new[]{':'},2);
            var endpoint=new Uri("ss://"+raw.Substring(at+1));
            var node=New("ss",endpoint.DnsSafeHost,endpoint.Port,label);
            Add(node,"cipher",pair[0]);Add(node,"password",pair[1]);return node;
        }
        static YamlMappingNode One(string line){
            string[] parts=line.Split(new[]{'#'},2);
            string label=parts.Length==2?Escape(parts[1].Replace("+"," ")):"";
            string body=parts[0];
            int start=body.IndexOf("://",StringComparison.Ordinal);
            if(start<1)throw new InvalidDataException();
            string kind=body.Substring(0,start).ToLowerInvariant();
            if(kind=="vmess")return Vmess(body.Substring(start+3),label);
            if(kind=="ss")return Shadowsocks(body.Substring(start+3),label);
            var uri=new Uri(body);
            if(kind=="hy2")kind="hysteria2";
            var q=Query(uri.Query);
            var node=New(kind,uri.DnsSafeHost,uri.Port>0?uri.Port:443,label);
            string user=Escape(uri.UserInfo);
            if(kind=="vless"){
                Add(node,"uuid",user);
                Add(node,"flow",V(q,"flow"));
                Add(node,"encryption",V(q,"encryption"));
            }else if(kind=="tuic"||kind=="socks5"){
                string[] pair=user.Split(new[]{':'},2);
                if(kind=="tuic"&&pair.Length==1)Add(node,"token",user);
                else if(pair.Length==2){Add(node,kind=="tuic"?"uuid":"username",pair[0]);Add(node,"password",pair[1]);}
                Add(node,"congestion-controller",V(q,"congestion_control","congestion-controller"));
            }else if(kind=="trojan"||kind=="hysteria2"||kind=="anytls"){
                Add(node,"password",user);
                if(kind=="hysteria2"){Add(node,"obfs",V(q,"obfs"));Add(node,"obfs-password",V(q,"obfs-password"));}
            }else throw new InvalidDataException();
            Decorate(node,kind,V(q,"type","network"),V(q,"serviceName","path"),V(q,"host"),V(q,"sni","peer","serverName"),
                V(q,"fp","fingerprint"),V(q,"security"),V(q,"pbk","publicKey"),V(q,"sid","shortId"),V(q,"alpn"));
            return node;
        }
        public static List<YamlMappingNode> Parse(string text,ref int skipped) {
            if(!Scheme.IsMatch(text))text=Decode(text).Trim();
            var output=new List<YamlMappingNode>();
            foreach(var raw in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string item=raw.Trim();
                if(output.Count+skipped>3000)throw new UserError("订阅链接条目过多。");
                if(item.Length>65536||!Scheme.IsMatch(item)){skipped++;continue;}
                try{output.Add(One(item));}catch{skipped++;}
            }
            return output;
        }
    }
}
