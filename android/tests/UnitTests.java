package io.zexian.client;

import java.util.*;
import java.io.*;
import java.nio.file.*;
import java.nio.charset.StandardCharsets;
import org.json.*;

public final class UnitTests {
    static int count;
    static void ok(boolean cond,String name) {
        if(!cond)throw new AssertionError(name);
        count++;
    }
    interface Checked{void run()throws Exception;}
    static void bad(Checked c,String name)throws Exception {
        try{c.run();}catch(Catalog.Problem expected){count++;return;}
        throw new AssertionError(name);
    }
    static String b64(String s){return Base64.getEncoder().encodeToString(s.getBytes(StandardCharsets.UTF_8));}
    static String str(byte[] b){return new String(b,StandardCharsets.UTF_8);}
    static ByteArrayInputStream input(String s){return new ByteArrayInputStream(s.getBytes(StandardCharsets.US_ASCII));}
    public static void main(String[] args)throws Exception{
        Regions regions=new Regions(new FileInputStream("assets/regions.txt"));
        ok(Routing.forYaml("https:\\/\\/test.invalid\\/x").equals("https://test.invalid/x"),"Android URI escaping");
        ok(Routing.forYaml("a\\\\\\/b").equals("a\\\\/b"),"escaped literal backslash");
        for(Map.Entry<String,String> r:regions.names.entrySet()) {
            ok(r.getKey().equals(regions.detect(r.getKey()+" 01")),"region "+r.getKey());
        }
        ok("JP".equals(regions.detect("🇯🇵东京 01")),"flag");
        ok("US".equals(regions.detect("美國-LAX-2")),"traditional");
        ok("HK".equals(regions.detect("Hong-Kong 08")),"alias");
        ok("SG".equals(regions.detect("Singapore-1")),"country");
        ok(regions.detect("HK 日本 02")==null,"ambiguous");
        ok(regions.detect("🇸🇬 美国")==null,"mismatched flag");
        ok(regions.detect("剩余流量 US 22GB")==null,"notice");
        ok(regions.detect("us server")==null,"weak clue");
        ok(regions.detect("fictional")==null,"unknown");
        String y="external-controller: 0.0.0.0:9090\nallow-lan: true\nrules: [MATCH,DIRECT]\n"+
                "proxies:\n  - {name: '东京 01', type: http, server: 127.0.0.1, port: 1, password: 002300}\n"+
                "  - {name: 'US 03', type: http, server: forbidden.invalid, port: 443}\n"+
                "  - {name: 'SG 03', type: socks5, server: 127.0.0.1, port: 2}\n"+
                "  - {name: 'HK 04', type: http, server: 127.0.0.1, port: 443, dialer-proxy: outside}\n"+
                "  - {name: '加拿大 05', type: direct, server: bad.invalid, port: 443}\n"+
                "  - {name: 'UK JP 03', type: http, server: 127.0.0.1, port: 1}\n";
        Catalog c=Catalog.parse(regions,y,"https://example.invalid/sub");
        ok(c.nodes.size()==3&&c.skipped==3,"filter");
        ok("002300".equals(c.nodes.get(0).entry.getString("password")),"leading zeros");
        Catalog rebuilt=Catalog.restore(regions,new JSONObject(c.encode().toString()));
        ok(rebuilt.nodes.size()==3&&rebuilt.counts.equals(c.counts)&&rebuilt.url.equals(c.url),"payload roundtrip");
        Set<String> allowed=new HashSet<>(Arrays.asList("JP","SG"));
        List<Catalog.Node> nodes=c.selected(allowed);
        ok(nodes.size()==2,"two countries");
        List<Routing.Lane> lanes=Arrays.asList(new Routing.Lane(1,34552));
        for(boolean vpn:new boolean[]{false,true})for(boolean cn:new boolean[]{false,true}){
            String config=str(Routing.configuration(nodes,lanes,vpn,cn));
            JSONObject json=new JSONObject(config);
            ok(!config.contains("forbidden.invalid")&&!config.contains("example.invalid")&&!config.contains("0.0.0.0:9090"),"no outside nodes");
            ok(json.has("rule-providers")== (cn&&vpn),"CN mode");
            ok(config.contains("DIRECT")== (cn&&vpn),"no direct fallback");
            ok(!config.contains("MATCH,DIRECT")&&json.has("tun")==vpn,"VPN modes");
            JSONArray rules=json.getJSONArray("rules");
            ok(rules.getString(rules.length()-1).equals(vpn?"MATCH,ZxAllowed":"MATCH,REJECT"),"final route");
            JSONArray groups=json.getJSONArray("proxy-groups");
            for(int i=0;i<groups.length();i++){
                JSONArray list=groups.getJSONObject(i).getJSONArray("proxies");
                ok(list.length()==3&&"REJECT".equals(list.getString(0))&&!list.toString().contains("DIRECT"),"locked selector");
            }
            if(args.length>0)Files.write(Paths.get(args[0],"config-"+vpn+"-"+cn+".json"),config.getBytes(StandardCharsets.UTF_8));
        }
        Routing.Result jp=new Routing.Result(nodes.get(0),90,"JP",""),sg=new Routing.Result(nodes.get(1),80,"SG","");
        Routing.Result other=new Routing.Result(c.nodes.get(1),30,"US","");
        Routing.Result wrong=new Routing.Result(nodes.get(1),4,"JP",""),timeout=new Routing.Result(nodes.get(0),0,null,"timeout");
        ok(Routing.best(Arrays.asList(jp,sg,other,wrong,timeout),nodes,null,0)==sg,"fastest");
        ok(Routing.best(Arrays.asList(jp,sg,other),nodes,jp.node.id,25)==jp,"hysteresis");
        ok(Routing.best(Arrays.asList(other,wrong,timeout),nodes,null,25)==null,"fail closed");
        Prefs prefs=new Prefs();
        bad(()->prefs.validate(c,true),"empty countries");prefs.countries.addAll(allowed);
        prefs.scope=Prefs.ONLY;
        bad(()->prefs.validate(c,true),"empty app list");
        prefs.apps.add("test.app");prefs.china=false;prefs.validate(c,true);
        Prefs copy=Prefs.decode(new JSONObject(prefs.encode().toString()));
        ok(copy.countries.equals(allowed)&&!copy.china&&copy.apps.contains("test.app")&&copy.scope==Prefs.ONLY,"settings");
        String id="00000000-0000-4000-8000-000000000001";
        String shares="vless://"+id+"@node.invalid:443?type=ws&security=tls&sni=cdn.invalid&path=%2Fws#JP%2001\n"+
            "vmess://"+b64("{\"ps\":\"US 01\",\"add\":\"node.invalid\",\"port\":\"443\",\"id\":\""+id+"\",\"net\":\"ws\",\"tls\":\"tls\"}")+"\n"+
            "ss://"+b64("aes-256-gcm:test")+"@node.invalid:443#香港%2002\n"+
            "trojan://value@node.invalid:8443?sni=example.org#SG%2003\n"+
            "hy2://value@node.invalid:8443?sni=example.org#US%2004\n"+
            "socks5://test:password@node.invalid:4401#UK%2005\n";
        Catalog links=Catalog.parse(regions,b64(shares),"");
        ok(links.nodes.size()==6&&links.skipped==0,"share formats");
        ok(links.nodes.get(0).entry.getJSONObject("ws-opts").getString("path").equals("/ws"),"vless ws");
        ok(links.nodes.get(5).region.equals("GB"),"UK alias");
        bad(()->Catalog.parse(regions,"<html>no</html>",""),"error body");
        bad(()->Catalog.parse(regions,"!!java.io.File [bad]",""),"unsafe tags");
        bad(()->Catalog.parse(regions,"proxies: [{name: JP, type: http, server: a, port: 1, ca: /bad}]",""),"external files");
        bad(()->Catalog.parse(regions,"proxies: [{name: JP, type: http, server: a, port: 1, port: 2}]",""),"duplicate fields");
        bad(()->Catalog.parse(regions,"proxies: [{name: JP, type: http, server: a, port: -1}]",""),"bad port");
        bad(()->Catalog.fetch(regions,"http://example.invalid/"),"refuse plaintext URL");
        ok("HK".equals(Wire.location("ip=0.0.0.0\nloc=HK\n")),"exit");
        ok(Wire.location("loc=CN\nloc=US\n")==null,"conflicting exit");
        ok(Wire.location("country=JP")==null,"missing loc");
        Wire.Reply r=Wire.receive(input("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n2\r\nde\r\n0\r\n\r\n"),false,20);
        ok("abcde".equals(r.body),"chunked");
        boolean overflow=false;
        try{Wire.receive(input("HTTP/1.1 200 OK\r\nContent-Length: 5000000\r\n\r\n"),false,20);}catch(IOException expected){overflow=true;}
        ok(overflow,"response cap");
        System.out.println("PASS "+count+" checks including "+regions.names.size()+" regions");
    }
}
