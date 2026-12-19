package io.zexian.client;

import org.json.*;
import java.util.*;

final class Prefs {
    final Set<String> countries=new LinkedHashSet<>(), apps=new LinkedHashSet<>();
    static final int ALL=0, ONLY=1, EXCEPT=2;
    int scope=ALL, minutes=5, margin=25;
    boolean china=true;
    Prefs(){}
    Prefs(Prefs p) {
        countries.addAll(p.countries); apps.addAll(p.apps);
        scope=p.scope;minutes=p.minutes;margin=p.margin;china=p.china;
    }
    static void loadSet(JSONArray a,Set<String> into) {
        if(a!=null)for(int i=0;i<a.length();i++) {
            String s=a.optString(i);if(!s.isEmpty())into.add(s);
        }
    }
    static Prefs decode(JSONObject o){
        Prefs p=new Prefs();
        if(o==null)return p;
        loadSet(o.optJSONArray("countries"),p.countries);
        loadSet(o.optJSONArray("apps"),p.apps);
        p.scope=o.optInt("scope",ALL);
        if(p.scope<ALL||p.scope>EXCEPT)p.scope=ONLY;
        p.minutes=o.optInt("minutes",5);
        if(!Arrays.asList(1,3,5,10,15,30,60).contains(p.minutes))p.minutes=5;
        p.margin=o.optInt("margin",25);
        if(!Arrays.asList(0,25,50,100).contains(p.margin))p.margin=25;
        p.china=o.optBoolean("china",false);
        return p;
    }
    JSONObject encode()throws Exception {
        return new JSONObject().put("countries",new JSONArray(countries)).put("apps",new JSONArray(apps))
          .put("scope",scope).put("minutes",minutes).put("margin",margin).put("china",china);
    }
    String mode(){return china?"国内直连":"全局代理";}
    String appsLabel(){
        return scope==ONLY?"仅 "+apps.size()+" 个应用":scope==EXCEPT?"排除 "+apps.size()+" 个应用":"全部应用";
    }
    void validate(Catalog c,boolean vpn)throws Catalog.Problem {
        if(c==null||c.nodes.isEmpty())throw new Catalog.Problem("请先导入订阅。");
        if(countries.isEmpty()||c.selected(countries).isEmpty())throw new Catalog.Problem("至少选择一个有节点的地区。");
        if(vpn&&scope!=ALL&&apps.isEmpty())throw new Catalog.Problem("请先勾选应用，或切换到全部应用。");
    }
}
