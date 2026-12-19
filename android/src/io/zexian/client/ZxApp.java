package io.zexian.client;

import android.app.Application;
import android.os.*;
import android.content.*;
import java.util.*;
import java.util.concurrent.*;
import org.json.JSONObject;

public final class ZxApp extends Application {
    final Handler main=new Handler(Looper.getMainLooper());
    final ExecutorService io=Executors.newSingleThreadExecutor();
    Regions regions;
    Catalog catalog;
    Prefs prefs=new Prefs();
    Vault vault;
    boolean ready,busy,starting,damaged,stopping,testing;
    String message="正在读取本机订阅";
    String error="";
    volatile Monitor job;
    final Map<String,Routing.Result> rows=new LinkedHashMap<>();
    Routing.Result pick;
    Runnable ui;
    int version;
    long nextAt;
    @Override public void onCreate(){
        super.onCreate();
        vault=new Vault(this);
        io.execute(()->{
            try{
                Regions rs=new Regions(getAssets().open("regions.txt"));
                regions=rs;
                JSONObject saved=vault.read();
                Catalog c=saved!=null&&saved.has("catalog")?Catalog.restore(rs,saved.getJSONObject("catalog")):null;
                Prefs p=Prefs.decode(saved==null?null:saved.optJSONObject("settings"));
                main.post(()->{
                    ready=true;catalog=c;prefs=p;
                    message=c==null?"添加订阅后即可选择地区":p.countries.isEmpty()?"请先选择地区":"已就绪，可以连接";
                    version++;changed();
                });
            }catch(Exception|LinkageError e){
                main.post(()->{ready=regions!=null;damaged=true;message="本机数据无法解密，请重新导入";error=message;changed();});
            }
        });
    }
    void changed(){if(ui!=null)ui.run();}
    boolean locked(){return !ready||busy||starting||job!=null;}
    boolean vpn(){return job!=null&&job.vpn!=null;}
    void alert(String text){error=text;changed();}
    void clearResults(){rows.clear();pick=null;nextAt=0;testing=false;}
    void change(Prefs p){
        if(locked()||damaged)return;
        boolean invalid=!p.countries.equals(prefs.countries);
        prefs=new Prefs(p);version++;
        if(invalid){clearResults();message="已更新地区，等待测速";}
        if(catalog!=null) {
            Catalog c=catalog;Prefs copy=new Prefs(prefs);
            io.execute(()->{try{vault.save(c,copy);}catch(Exception e){main.post(()->alert("设置未能保存，请检查设备存储。"));}});
        }
        changed();
    }
    interface Source {Catalog get()throws Exception;}
    void load(Source source){
        if(locked())return;
        busy=true;message="正在导入并验证订阅";changed();
        Prefs p=new Prefs(prefs);
        io.execute(()->{
            try{
                Catalog incoming=source.get();
                CoreSession.validate(this,incoming);
                // Keep the user's previous whitelist exactly. A missing country
                // must never silently become a different country after refresh.
                vault.save(incoming,p);
                main.post(()->{
                    catalog=incoming;prefs=p;busy=false;damaged=false;clearResults();
                    message=p.countries.isEmpty()?"导入完成，请选择地区":
                        incoming.selected(p.countries).isEmpty()?"原选区无节点，请重新选择":"订阅更新完成";
                    version++;changed();
                });
            }catch(Exception|LinkageError e){
                String text=e instanceof Catalog.Problem?e.getMessage():"导入失败，请检查文件格式和设备存储。";
                main.post(()->{busy=false;message=catalog==null?"订阅尚未导入":"已保留原订阅";alert(text);});
            }
        });
    }
    void remove(){
        if(locked())return;
        busy=true;changed();
        io.execute(()->{
            try{
                vault.remove();
                main.post(()->{catalog=null;prefs=new Prefs();clearResults();version++;busy=false;damaged=false;message="已移除本机订阅和设置";changed();});
            }catch(Exception e){main.post(()->{busy=false;alert("本机数据清理失败，请检查设备。");});}
        });
    }
    void startCheck(){
        if(locked())return;
        try{
            prefs.validate(catalog,false);
            launch(null,null);
        }catch(Catalog.Problem e){alert(e.getMessage());}
    }
    void launch(Tunnel vpn,ParcelFileDescriptor fd){
        clearResults();starting=false;stopping=false;testing=true;message="正在准备内核";
        job=new Monitor(this,vpn,fd,catalog.selected(prefs.countries),new Prefs(prefs));
        changed();job.start();
    }
    void failStart(String text){starting=false;stopping=false;message=text;alert(text);}
    void stop(){
        if(job!=null){stopping=true;message="正在断开";changed();job.cancel();}
    }
    void finished(Monitor owner,String tip){
        if(owner!=job)return;
        boolean wasVPN=vpn();
        job=null;starting=false;testing=false;stopping=false;nextAt=0;message=tip;
        if(wasVPN)pick=null;
        if(owner.vpn!=null)owner.vpn.complete();
        changed();
    }
}
