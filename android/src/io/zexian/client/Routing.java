package io.zexian.client;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.*;
import org.json.*;

final class Routing {
    static final String ROUTE="ZxAllowed", REJECT="REJECT";
    static final String CONTROL="control.sock";
    static final class Lane {
        final String name, secret;
        final int port;
        Lane(int n,int p) {
            name="Check"+n;port=p;
            byte[] rand=new byte[24];new SecureRandom().nextBytes(rand);
            secret=Base64.getUrlEncoder().withoutPadding().encodeToString(rand);
        }
    }
    static final class Result {
        final Catalog.Node node;
        final int ms;
        final String exit;
        final String reason;
        Result(Catalog.Node n,int delay,String iso,String note){node=n;ms=delay;exit=iso;reason=note;}
        boolean valid(){return ms>0&&node.region.equals(exit)&&reason.isEmpty();}
    }
    static Result best(List<Result> rows,List<Catalog.Node> selected,String current,int margin) {
        Set<Catalog.Node> allowed=new HashSet<>(selected);
        Result first=null, old=null;
        for(Result r:rows){
            if(!r.valid()||!allowed.contains(r.node))continue;
            if(first==null||r.ms<first.ms||r.ms==first.ms&&r.node.id.compareTo(first.node.id)<0)first=r;
            if(r.node.id.equals(current))old=r;
        }
        if(old!=null&&old.ms<=first.ms+margin)return old;
        return first;
    }
    static JSONObject object(Object... items) throws Exception{
        JSONObject j=new JSONObject();
        for(int i=0;i<items.length;i+=2)j.put((String)items[i],items[i+1]);
        return j;
    }
    static JSONArray arr(Object... args){return new JSONArray(Arrays.asList(args));}
    private static JSONObject group(String name,List<Catalog.Node> nodes)throws Exception {
        JSONArray a=arr(REJECT);
        for(Catalog.Node n:nodes)a.put(n.id);
        return object("name",name,"type","select","proxies",a);
    }
    static byte[] configuration(List<Catalog.Node> nodes, List<Lane> lanes,boolean tun,boolean china)throws Exception{
        if(nodes.isEmpty())throw new Catalog.Problem("没有可用的候选节点。");
        JSONArray proxies=new JSONArray(),groups=new JSONArray(),listeners=new JSONArray();
        for(Catalog.Node n:nodes)proxies.put(n.entry);
        groups.put(group(ROUTE,nodes));
        for(Lane lane:lanes) {
            groups.put(group(lane.name,nodes));
            listeners.put(object("name","probe"+lane.port,"type","http","listen","127.0.0.1","port",lane.port,
                "proxy",lane.name,"users",arr(object("username","check","password",lane.secret))));
        }
        JSONObject cfg=object("mode","rule","allow-lan",false,"log-level","silent","ipv6",false,
            "unified-delay",true,"tcp-concurrent",true,"geo-auto-update",false,"find-process-mode","off",
            "profile",object("store-selected",false,"store-fake-ip",false),
            "external-controller-unix","./"+CONTROL,"proxies",proxies,"proxy-groups",groups,"listeners",listeners);
        JSONArray rules=new JSONArray();
        if(tun&&china){
            cfg.put("rule-providers",object(
                "cn-domains",object("type","file","behavior","domain","format","mrs","path","./geosite.mrs"),
                "cn-ips",object("type","file","behavior","ipcidr","format","mrs","path","./geoip.mrs")));
            rules.put("DOMAIN-SUFFIX,cn,DIRECT");
            rules.put("RULE-SET,cn-domains,DIRECT");
            rules.put("RULE-SET,cn-ips,DIRECT,no-resolve");
        }
        rules.put("MATCH,"+(tun?ROUTE:REJECT));
        cfg.put("rules",rules);

        // Android establishes all OS routes. Hand the existing descriptor to
        // gVisor. With no IPv6 address/family granted, Android blocks IPv6.
        if(tun) cfg.put("tun",object("enable",true,"stack","gvisor","file-descriptor",3,
                "device","tun0","auto-route",false,"auto-detect-interface",false,"auto-redirect",false,
                "mtu",1500,"dns-hijack",arr("any:53","tcp://any:53"),"strict-route",false));
        // DNS for node hosts bootstraps outside the tunnel. Normal application
        // domains are mapped to fake IPs, then recovered for policy matching.
        JSONArray bootstrap=arr("https://223.5.5.5/dns-query","https://1.1.1.1/dns-query");
        JSONObject dns=object("enable",true,"ipv6",false,"listen","","use-hosts",false,"use-system-hosts",false,
            "enhanced-mode","fake-ip","fake-ip-range","198.18.0.1/16","fake-ip-filter",new JSONArray(),
            "default-nameserver",arr("223.5.5.5","1.1.1.1"),"proxy-server-nameserver",bootstrap,
            "nameserver",tun?arr("https://1.1.1.1/dns-query#"+ROUTE,"https://8.8.8.8/dns-query#"+ROUTE):bootstrap);
        if(china&&tun)dns.put("direct-nameserver",arr("https://223.5.5.5/dns-query","https://1.12.12.12/dns-query"));
        cfg.put("dns",dns);
        return forYaml(cfg.toString()).getBytes(StandardCharsets.UTF_8);
    }
    // Android's JSONObject escapes "/" even inside an HTTPS URI. The YAML
    // reader in the native core rejects that optional JSON escape. Respect
    // escaped backslashes in credentials instead of using a global replace.
    static String forYaml(String encoded) {
        StringBuilder out=new StringBuilder(encoded.length());
        for(int i=0;i<encoded.length();i++){
            char c=encoded.charAt(i);
            if(c=='\\'&&i+1<encoded.length()){
                char next=encoded.charAt(++i);
                if(next!='/')out.append(c);
                out.append(next);
            }else out.append(c);
        }
        return out.toString();
    }
}
