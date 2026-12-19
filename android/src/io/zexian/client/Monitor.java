package io.zexian.client;

import java.io.*;
import java.util.*;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;

final class Monitor extends Thread {
    private final ZxApp app;
    final Tunnel vpn;
    private final ParcelFileDescriptor fd;
    private final List<Catalog.Node> nodes;
    private final Prefs prefs;
    private volatile boolean stopped, retest;
    private Routing.Result chosen;
    private int completed,verified;
    private long next;
    Monitor(ZxApp a,Tunnel v,ParcelFileDescriptor descriptor,List<Catalog.Node> allowed,Prefs p) {
        super("zx-controller");app=a;vpn=v;fd=descriptor;nodes=allowed;prefs=p;
    }
    void cancel(){stopped=true;interrupt();}
    void requestTest(){retest=true;}
    void show(String msg,boolean testing,Routing.Result row,boolean clear){
        Routing.Result current=chosen;long when=next;
        app.main.post(()->{
            if(app.job!=this||stopped)return;
            if(clear)app.rows.clear();
            if(row!=null)app.rows.put(row.node.id,row);
            app.pick=current;app.message=msg;app.testing=testing;app.nextAt=when;
            if(vpn!=null)vpn.updateNote(current==null?(testing?"正在核验线路":"代理流量已阻断"):prefs.mode()+" · "+app.regions.label(current.node.region));
            app.changed();
        });
    }
    @Override public void run(){
        String tip=vpn==null?"测速完成":"已断开";
        boolean once=false;
        try {
            while(!stopped){
                try(CoreSession session=new CoreSession(app,nodes,fd,prefs.china,false)){
                    once=true;
                    while(!stopped) {
                        retest=false;next=0;completed=verified=0;
                        show("正在测延迟和核验出口",true,null,true);
                        String preferred=chosen==null?null:chosen.node.id;
                        List<Routing.Result> rows=session.test(r->{
                            if(stopped)throw new InterruptedException();
                            completed++;
                            if(r.valid()) {
                                verified++;
                                if(vpn!=null&&chosen==null){session.apply(r);chosen=r;}
                            } else if(chosen!=null&&chosen.node==r.node) {
                                session.apply(null);chosen=null;
                            }
                            show("已测 "+completed+" / "+nodes.size()+"　通过 "+verified,true,r,false);
                        });
                        Routing.Result best=Routing.best(rows,nodes,preferred,prefs.margin);
                        if(vpn==null){
                            chosen=best;
                            tip=best==null?"没有通过出口核验的节点":"测速完成，"+verified+" 个节点通过核验";
                            show(tip,false,null,false);return;
                        }
                        session.apply(best);chosen=best;
                        next=SystemClock.elapsedRealtime()+(chosen==null?30000:prefs.minutes*60000L);
                        String status=chosen==null?"无合格节点，30 秒后重试":verified+" 个节点通过 · 每 "+prefs.minutes+" 分钟优选";
                        show(status,false,null,false);
                        long health=SystemClock.elapsedRealtime()+45000;
                        while(!stopped&&!retest&&SystemClock.elapsedRealtime()<next){
                            Thread.sleep(700);
                            if(!session.alive())throw new IOException("gone");
                            if(chosen!=null&&SystemClock.elapsedRealtime()>=health){
                                Routing.Result check=session.health(chosen.node);
                                if(!check.valid()){
                                    session.apply(null);chosen=null;
                                    show("当前线路失效，重新优选",true,check,false);break;
                                }
                                chosen=check;show(status,false,check,false);health=SystemClock.elapsedRealtime()+45000;
                            }
                        }
                    }
                }catch(InterruptedException cancelled){break;}
                catch(Exception|LinkageError fail){
                    chosen=null;
                    if(stopped)break;
                    if(!once||vpn==null) {
                        tip=fail instanceof Catalog.Problem?fail.getMessage():"启动失败，请检查网络或重新导入订阅。";
                        final String reason=tip;app.main.post(()->app.alert(reason));break;
                    }
                    // Parent's duplicate descriptor keeps the OS routes in
                    // place during a restart. Never change the whitelist.
                    next=SystemClock.elapsedRealtime()+10000;
                    show("内核中断，10 秒后重试",false,null,false);
                    try{Thread.sleep(10000);}catch(InterruptedException e){break;}
                }
            }
        }finally{
            if(fd!=null)try{fd.close();}catch(IOException ignored){}
            final String finalTip=stopped?(vpn!=null?"已断开":"测速已取消"):tip;
            app.main.post(()->app.finished(this,finalTip));
        }
    }
}
