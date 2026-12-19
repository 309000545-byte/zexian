package io.zexian.client;

import java.io.*;
import java.util.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.regex.Pattern;
import org.yaml.snakeyaml.*;
import org.yaml.snakeyaml.constructor.SafeConstructor;
import org.yaml.snakeyaml.nodes.Tag;
import org.yaml.snakeyaml.representer.Representer;
import org.yaml.snakeyaml.resolver.Resolver;
import org.json.*;

final class Catalog {
    static final int LIMIT=6*1024*1024;
    static final class Problem extends Exception { Problem(String tip){super(tip);} }
    static final class Node {
        final String name, region, id, type;
        final JSONObject entry;
        Node(String n,String c,String key,JSONObject e) {
            name=n;region=c;id=key;entry=e;type=e.optString("type");
        }
    }
    final List<Node> nodes=new ArrayList<>();
    int skipped;
    final Map<String,Integer> counts=new LinkedHashMap<>();
    String url="";
    long updated=System.currentTimeMillis();

    private static final Set<String> TYPES=new HashSet<>(Arrays.asList(
        "vmess vless ss ssr trojan hysteria hysteria2 tuic anytls snell wireguard mieru socks5 http".split(" ")));
    private static final Set<String> BLOCK=new HashSet<>(Arrays.asList(
        ("dialer-proxy interface-name routing-mark ip-version-override ca ca-str client-certificate client-key private-key-path "+
         "certificate private-key-file ca-cert cert-path key-path script command post-up post-down tun listeners external-controller "+
         "external-controller-pipe external-controller-unix proxy-providers rule-providers proxy-chains path-to-key include-uid "+
         "exclude-uid geodata-loader hosts hosts-path rules url-test external-ui external-ui-url").split(" ")));
    private static final Pattern LINK_DATA=Pattern.compile("[A-Za-z0-9+/=_\\-\\s]+");
    private static final class TextResolver extends Resolver {
        @Override protected void addImplicitResolvers() {
            // Keep credential-like numbers, yes/no names and dates in their original form.
            addImplicitResolver(Tag.BOOL,Pattern.compile("^(?:true|false|TRUE|FALSE|True|False)$"),"tTfF");
            addImplicitResolver(Tag.NULL, Pattern.compile("^(?:~|null|NULL|Null)$"),"~nN");
        }
    }
    private static Yaml reader() {
        LoaderOptions opt=new LoaderOptions();
        opt.setAllowDuplicateKeys(false);
        opt.setAllowRecursiveKeys(false);
        opt.setMaxAliasesForCollections(60);
        opt.setNestingDepthLimit(35);
        opt.setCodePointLimit(LIMIT);
        DumperOptions dump=new DumperOptions();
        return new Yaml(new SafeConstructor(opt),new Representer(dump),dump,opt,new TextResolver());
    }
    private static Object clean(Object x,int level,int[] budget) throws Exception {
        if(level>13||--budget[0]<0)throw new IOException();
        if(x instanceof String) {
            String s=(String)x;
            if(s.length()>65536||s.indexOf('\0')>=0) throw new IOException();
            budget[0]-=s.length()/12;
            if(budget[0]<0)throw new IOException();
            return s;
        }
        if(x instanceof Boolean||x instanceof Long||x instanceof Integer||x instanceof Double)return x;
        if(x instanceof Map) {
            JSONObject obj=new JSONObject();
            for(Map.Entry<?,?> p:((Map<?,?>)x).entrySet()) {
                if(!(p.getKey() instanceof String))throw new IOException();
                String k=(String)p.getKey();
                if(k.isEmpty()||k.length()>255||k.indexOf('\0')>=0||
                   BLOCK.contains(k.toLowerCase(Locale.ROOT).trim().replace('_','-')))throw new IOException();
                if(p.getValue()!=null)obj.put(k,clean(p.getValue(),level+1,budget));
            }
            return obj;
        }
        if(x instanceof List) {
            JSONArray a=new JSONArray();
            for(Object v:(List<?>)x)if(v!=null)a.put(clean(v,level+1,budget));
            return a;
        }
        throw new IOException();
    }
    private void add(Regions rs,Map<?,?> m,int[] total) throws Exception {
        if(nodes.size()>=1200)throw new Problem("节点超过 1200 个，请使用精简订阅。");
        if(!m.containsKey("name")||!(m.get("name") instanceof String)||m.size()>135)throw new IOException();
        String name=((String)m.get("name")).trim();
        if(name.matches("(?s).*[\\p{Cc}\\u202a-\\u202e\\u2066-\\u2069].*"))throw new IOException();
        String code=rs.detect(name);
        if(code==null)throw new IOException();
        int[] budget={Math.min(12000,total[0])}; int initial=budget[0];
        JSONObject e;
        try{e=(JSONObject)clean(m,0,budget);}finally{total[0]-=initial-budget[0];}
        String type=e.optString("type").toLowerCase(Locale.ROOT);
        if("hy2".equals(type))type="hysteria2";
        String server=e.optString("server").trim();
        int port=Integer.parseInt(e.optString("port"));
        if(!TYPES.contains(type)||server.isEmpty()||server.length()>253||server.matches("(?s).*[\\s/\\\\@?#\\p{Cc}].*")||port<1||port>65535)throw new IOException();
        if(!e.optString("plugin").isEmpty()&&!Arrays.asList("obfs","v2ray-plugin","shadow-tls","restls").contains(e.optString("plugin")))throw new IOException();
        if((type.equals("vmess")||type.equals("vless"))&&e.optString("uuid").isEmpty())throw new IOException();
        if(Arrays.asList("ss","ssr","trojan","anytls","hysteria2").contains(type)&&e.optString("password").isEmpty())throw new IOException();
        if(type.equals("ss")&&e.optString("cipher").isEmpty())throw new IOException();
        String id="n"+(10001+nodes.size());
        e.put("name",id);e.put("type",type);e.put("server",server);e.put("port",port);
        if(e.has("alterId"))e.put("alterId",e.optInt("alterId",0));
        Node node=new Node(name,code,id,e);
        nodes.add(node);
        counts.put(code,counts.getOrDefault(code,0)+1);
    }
    static Catalog parse(Regions rs,String source,String url) throws Problem {
        if(source==null||source.length()>LIMIT)throw new Problem("订阅为空或超过 6 MB。");
        String t=source.replaceFirst("^\uFEFF","").trim();
        if(t.isEmpty()||t.startsWith("<"))throw new Problem("订阅没有返回节点。请确认你粘贴的是订阅地址。");
        Catalog result=new Catalog();
        result.url=url==null?"":url;
        int[] total={450000};
        try{
            if(t.length()>22&&LINK_DATA.matcher(t).matches())t=Shares.decode(t).trim();
            if(Shares.SCHEME.matcher(t).find()||(!t.contains("proxies:")&&t.contains("://")&&!t.startsWith("{"))){
                String[] lines=t.split("[\\r\\n]+",1902);
                if(lines.length>1900)throw new Problem("节点过多，请使用精简订阅。");
                for(String line:lines) {
                    try {result.add(rs,Shares.parse(line.trim()),total);}
                    catch(Problem p){throw p;}catch(Exception bad){result.skipped++;}
                    if(total[0]<=0)throw new Problem("节点配置过大。");
                }
            }else{
                Object root=reader().load(t);
                Object list=root instanceof Map?((Map<?,?>)root).get("proxies"):root;
                if(!(list instanceof List))throw new Problem("需要包含 proxies 节点列表的 Clash YAML，或常用的节点链接订阅。");
                if(((List<?>)list).size()>1900)throw new Problem("节点过多，请使用精简订阅。");
                for(Object row:(List<?>)list) {
                    try{result.add(rs,(Map<?,?>)row,total);}
                    catch(Problem p){throw p;}catch(Exception bad){result.skipped++;}
                    if(total[0]<=0)throw new Problem("节点配置过大。");
                }
            }
        }catch(Problem e){throw e;}catch(Exception | StackOverflowError bad){throw new Problem("无法解析订阅。请检查 YAML 格式或使用节点链接列表。");}
        if(result.nodes.isEmpty())throw new Problem("未找到地区明确的可用节点。请检查节点名称和订阅格式。");
        return result;
    }
    JSONObject encode() throws Exception {
        JSONArray list=new JSONArray();
        for(Node n:nodes)list.put(new JSONObject().put("name",n.name).put("entry",n.entry));
        return new JSONObject().put("url",url).put("updated",updated).put("skipped",skipped).put("nodes",list);
    }
    static Catalog restore(Regions rs,JSONObject obj)throws Exception {
        Catalog c=new Catalog();
        c.url=obj.optString("url");c.updated=obj.optLong("updated");c.skipped=obj.optInt("skipped");
        JSONArray a=obj.getJSONArray("nodes");
        for(int i=0;i<a.length();i++){
            JSONObject j=a.getJSONObject(i);
            String name=j.getString("name"),code=rs.detect(name);
            if(code==null){c.skipped++;continue;}
            JSONObject item=j.getJSONObject("entry");
            String id="n"+(10001+c.nodes.size()); item.put("name",id);
            c.nodes.add(new Node(name,code,id,item));
            c.counts.put(code,c.counts.getOrDefault(code,0)+1);
        }
        return c;
    }
    List<Node> selected(Set<String> allowed) {
        List<Node> n=new ArrayList<>();
        for(Node k:nodes)if(allowed.contains(k.region))n.add(k);
        return n;
    }
    static String text(InputStream stream) throws Exception {
        if(stream==null)throw new Problem("无法打开文件。");
        try(InputStream in=stream;ByteArrayOutputStream out=new ByteArrayOutputStream()) {
            byte[] buf=new byte[16384];
            for(int n;(n=in.read(buf))!=-1;){
                if(out.size()+n>LIMIT)throw new Problem("文件超过 6 MB，请使用精简订阅。");
                out.write(buf,0,n);
            }
            return new String(out.toByteArray(),StandardCharsets.UTF_8);
        }
    }
    static Catalog fetch(Regions rs,String address) throws Problem {
        try {
            String input=address.trim();
            URL url=new URL(input);
            for(int i=0;i<5;i++){
                if(!"https".equalsIgnoreCase(url.getProtocol())||url.getHost().isEmpty()||url.getUserInfo()!=null||url.toString().length()>8192)
                    throw new Problem("订阅地址需使用 HTTPS。也可以导入已下载的 YAML 文件。");
                HttpURLConnection h=(HttpURLConnection)url.openConnection(Proxy.NO_PROXY);
                try {
                    h.setInstanceFollowRedirects(false);h.setUseCaches(false);
                    h.setRequestProperty("User-Agent","Clash.Meta/1.19.35 (Zexian Android)");
                    h.setConnectTimeout(12000);h.setReadTimeout(19000);
                    int status=h.getResponseCode();
                    if(status==301||status==302||status==303||status==307||status==308) {
                        url=new URL(url,h.getHeaderField("Location"));continue;
                    }
                    if(status!=200)throw new Problem("订阅服务器返回 HTTP "+status+"，原订阅已保留。");
                    return parse(rs,text(h.getInputStream()),input);
                } finally {h.disconnect();}
            }
            throw new Problem("订阅跳转次数过多。");
        }catch(Problem p){throw p;}catch(Exception e){throw new Problem("订阅下载失败。请确认地址有效、设备联网并能直接访问订阅站点。");}
    }
}
