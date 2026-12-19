package io.zexian.client;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.text.Normalizer;
import java.util.*;
import java.util.regex.*;

final class Regions {
    final Map<String,String> names = new LinkedHashMap<>();
    private final Map<String,String> keys = new HashMap<>();
    private final Pattern words;
    private static final Pattern NOTICE = Pattern.compile(
        "剩余|流量|到期|过期|订阅|訂閱|续费|套餐|官网|官網|重置|邀请|余额|机场|群组|通知|公告|客服|更新地址|维护中|节点失效|https?://|expire|traffic|quota|remaining",
        Pattern.CASE_INSENSITIVE);
    private static final Set<String> AMBIGUOUS = new HashSet<>(Arrays.asList(
        "in it at is no id am by be do me to so my can us as go per sin sea la are for or pa ma de ch mm".split(" ")));

    Regions(InputStream data) throws IOException {
        List<String> all = new ArrayList<>();
        try (BufferedReader in = new BufferedReader(new InputStreamReader(data,StandardCharsets.UTF_8))) {
            for (String line; (line=in.readLine())!=null;) {
                String[] parts=line.trim().split("\\|");
                if(parts.length<2) continue;
                names.put(parts[0],parts[1]);
                for (String alias:parts) {
                    keys.put(compact(alias),parts[0]);
                    all.add(alias);
                }
            }
        }
        all.sort((a,b)->Integer.compare(b.length(),a.length()));
        StringBuilder regex=new StringBuilder();
        for(String s:all) {
            if(regex.length()>0) regex.append('|');
            String r=Pattern.quote(s).replace(" ","\\E[\\s_\\-]*\\Q");
            regex.append(s.charAt(0)<128?"(?<![A-Za-z])"+r+"(?![A-Za-z])":r);
        }
        words=Pattern.compile(regex.toString(),Pattern.CASE_INSENSITIVE|Pattern.UNICODE_CASE);
    }
    private static String compact(String s){return s.toLowerCase(Locale.ROOT).replaceAll("[\\s_\\-]+","");}
    String label(String code){String s=names.get(code);return s==null?"未识别":s;}
    String detect(String name){
        if(name==null||name.length()>400||NOTICE.matcher(name).find()) return null;
        String t=Normalizer.normalize(name,Normalizer.Form.NFKC);
        Set<String> hits=new HashSet<>();
        for(int i=0;i+3<t.length();i++) {
            int x=t.codePointAt(i)-0x1F1E6, y=t.codePointAt(i+2)-0x1F1E6;
            if (x>=0&&x<26&&y>=0&&y<26) {
                hits.add(""+(char)('A'+x)+(char)('A'+y));i+=3;
            }
        }
        Matcher m=words.matcher(t);
        while(m.find()) {
            String original=m.group(), key=compact(original);
            if (AMBIGUOUS.contains(key)&&!original.equals(original.toUpperCase(Locale.ROOT))&&
              (m.start()!=0||m.end()==t.length()||!Character.isDigit(t.charAt(m.end())))) continue;
            String c=keys.get(key);
            if(c!=null) hits.add(c);
        }
        if(hits.size()!=1)return null;
        String code=hits.iterator().next();
        return names.containsKey(code)?code:null;
    }
}
