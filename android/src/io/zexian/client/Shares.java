package io.zexian.client;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.regex.Pattern;
import org.json.JSONObject;

final class Shares {
    static final Pattern SCHEME=Pattern.compile("^(vmess|vless|trojan|ss|hysteria2|hy2|tuic|anytls|socks5)://",Pattern.CASE_INSENSITIVE);
    static String decode(String s) {
        String raw=s.replaceAll("\\s+","").replace('-','+').replace('_','/');
        return new String(Base64.getDecoder().decode(raw), StandardCharsets.UTF_8).replaceFirst("^\uFEFF","");
    }
    static String unescape(String s) throws Exception {
        return s==null?"":URLDecoder.decode(s.replace("+","%2B"),"UTF-8");
    }
    static Map<String,String> query(String s) throws Exception {
        Map<String,String> q=new HashMap<>();
        if(s!=null) for(String pair:s.split("&")) {
            String[] a=pair.split("=",2);
            if(a.length==2)q.put(unescape(a[0]).toLowerCase(Locale.ROOT),unescape(a[1]));
        }
        return q;
    }
    static String val(Map<String,String> m,String... keys) {
        for(String k:keys) {String v=m.get(k);if(v!=null&&!v.isEmpty())return v;}
        return "";
    }
    static void add(Map<String,Object> m,String key,String v) {if(v!=null&&!v.isEmpty())m.put(key,v);}
    static Map<String,Object> map(Object... pairs) {
        Map<String,Object> m=new LinkedHashMap<>();
        for(int i=0;i<pairs.length;i+=2)m.put((String)pairs[i],pairs[i+1]);
        return m;
    }
    private static void transport(Map<String,Object> m,String type,String net,String path,String host,
            String sni,String fp,String sec,String pk,String sid,String alpn) {
        if("tls".equals(sec)||"reality".equals(sec)||Arrays.asList("trojan","tuic","anytls","hysteria2").contains(type)) {
            boolean v=type.startsWith("v");
            if(v)m.put("tls",true);
            add(m,v?"servername":"sni",sni.isEmpty()?host:sni);
            add(m,"client-fingerprint",fp);
            if(!alpn.isEmpty())m.put("alpn",Arrays.asList(alpn.split(",")));
            if(sec.equals("reality")) {
                if(pk.isEmpty())throw new IllegalArgumentException();
                m.put("reality-opts",map("public-key",pk,"short-id",sid));
            }
        }
        if(net.isEmpty()||"tcp".equals(net)||"none".equals(net))return;
        if(net.equals("websocket"))net="ws";
        m.put("network",net);
        switch(net) {
            case "ws": {
                Map<String,Object> opts=map("path",path.isEmpty()?"/":path);
                if(!host.isEmpty())opts.put("headers",map("Host",host));
                m.put("ws-opts",opts);break;
            }
            case "grpc":m.put("grpc-opts",map("grpc-service-name",path.replaceFirst("^/","")));break;
            case "h2":m.put("h2-opts",map("host",Collections.singletonList(host),"path",path));break;
            case "httpupgrade":m.put("ws-opts",map("v2ray-http-upgrade",true,"path",path,"headers",map("Host",host)));m.put("network","ws");break;
            case "http":m.put("http-opts",map("path",Collections.singletonList(path),"headers",map("Host",Collections.singletonList(host))));break;
            default:throw new IllegalArgumentException();
        }
    }
    static Map<String,Object> parse(String line) throws Exception {
        int sep=line.indexOf("://");
        if(sep<0||line.length()>65536)throw new IllegalArgumentException();
        String type=line.substring(0,sep).toLowerCase(Locale.ROOT);
        if("hy2".equals(type))type="hysteria2";
        String[] parts=line.substring(sep+3).split("#",2);
        String label=parts.length==2?unescape(parts[1]):"";
        String raw=parts[0];
        if("vmess".equals(type)&&!raw.contains("@")){
            JSONObject j=new JSONObject(decode(raw));
            Map<String,Object> m=map("name",j.optString("ps",label),"server",j.getString("add"),"port",j.getInt("port"),
                "uuid",j.getString("id"),"type","vmess","alterId",j.optInt("aid",0),"cipher",j.optString("scy","auto"),"udp",true);
            transport(m,type,j.optString("net"),j.optString("path"),j.optString("host"),j.optString("sni"),j.optString("fp"),j.optString("tls"),"","",j.optString("alpn"));
            return m;
        }
        if("ss".equals(type)&&!raw.contains("@"))raw=decode(raw.split("\\?",2)[0]);
        URI uri=new URI(type+"://"+raw);
        String user=unescape(uri.getRawUserInfo());
        Map<String,String> q=query(uri.getRawQuery());
        String server=uri.getHost();
        if(server==null)throw new IllegalArgumentException();
        server=server.replaceAll("^\\[|\\]$","");
        int port=uri.getPort();
        if(port<0&&"hysteria2".equals(type))port=443;
        Map<String,Object> m=map("name",label,"type",type,"server",server,"port",port,"udp",true);
        switch(type) {
            case "ss":{
                if(!user.contains(":"))user=decode(user);
                String[] pair=user.split(":",2);
                m.put("cipher",pair[0]);m.put("password",pair[1]);
                String plugin=val(q,"plugin");
                if(!plugin.isEmpty()) {
                    String[] a=plugin.split(";");
                    String id="obfs-local".equals(a[0])?"obfs":a[0];
                    if(!Arrays.asList("obfs","v2ray-plugin").contains(id))throw new IllegalArgumentException();
                    Map<String,Object> opts=map();
                    for(int i=1;i<a.length;i++) {
                        String[] kv=a[i].split("=",2);
                        String k=kv[0].equals("obfs")?"mode":kv[0].equals("obfs-host")?"host":kv[0];
                        opts.put(k,kv.length==1?Boolean.TRUE:kv[1]);
                    }
                    m.put("plugin",id);m.put("plugin-opts",opts);
                }
                return m;
            }
            case "vless":case "vmess":
                m.put("uuid",user);
                if(type.equals("vmess")){m.put("cipher","auto");m.put("alterId",0);}
                add(m,"flow",val(q,"flow"));add(m,"packet-encoding",val(q,"packetencoding","packet-encoding"));break;
            case "tuic": case "socks5":{
                if(!user.isEmpty()) {
                    String[] auth=user.split(":",2);
                    m.put(type.equals("tuic")?"uuid":"username",auth[0]); m.put("password",auth[1]);
                }
                if(type.equals("socks5"))return m;
                add(m,"congestion-controller",val(q,"congestion_control","congestion-controller"));break;
            }
            case "hysteria2":
                add(m,"obfs",val(q,"obfs"));add(m,"obfs-password",val(q,"obfs-password","obfs_password"));
                add(m,"ports",val(q,"mport"));m.put("password",user);break;
            case "trojan":case "anytls":m.put("password",user);break;
            default:throw new IllegalArgumentException();
        }
        transport(m,type,val(q,"type","network"),val(q,"servicename","path"),val(q,"host"),
            val(q,"sni","peer","servername"),val(q,"fp","fingerprint"),val(q,"security"),val(q,"pbk"),val(q,"sid"),val(q,"alpn"));
        return m;
    }
}
