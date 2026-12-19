package io.zexian.client;

import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.net.VpnService;
import android.os.*;
import java.io.IOException;
import java.util.*;

public final class Tunnel extends VpnService {
    private static final String CHANNEL="zx_vpn";
    static final String STOP="io.zexian.client.STOP";
    static final String START="io.zexian.client.START";
    private static final int NOTE=318;
    private ZxApp app;
    private String last="";
    private boolean ending;
    @Override public void onCreate(){
        super.onCreate();app=(ZxApp)getApplication();
        NotificationChannel ch=new NotificationChannel(CHANNEL,"VPN 连接",NotificationManager.IMPORTANCE_LOW);
        ch.setDescription("显示当前 VPN 状态并提供断开按钮");ch.setShowBadge(false);
        getSystemService(NotificationManager.class).createNotificationChannel(ch);
    }
    private PendingIntent open(){
        return PendingIntent.getActivity(this,0,new Intent(this,MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),PendingIntent.FLAG_UPDATE_CURRENT|PendingIntent.FLAG_IMMUTABLE);
    }
    private Notification note(String text){
        PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,Tunnel.class).setAction(STOP),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        return new Notification.Builder(this,CHANNEL).setSmallIcon(R.drawable.ic_status).setContentTitle("择线")
            .setContentText(text).setOngoing(true).setOnlyAlertOnce(true).setShowWhen(false).setContentIntent(open())
            .setCategory(Notification.CATEGORY_SERVICE).setVisibility(Notification.VISIBILITY_PRIVATE)
            .addAction(new Notification.Action.Builder(android.R.drawable.ic_media_pause,"断开",stop).build()).build();
    }
    void updateNote(String text){
        if(ending||text.equals(last))return;
        last=text;
        try{getSystemService(NotificationManager.class).notify(NOTE,note(text));}catch(RuntimeException ignored){}
    }
    @Override public int onStartCommand(Intent intent,int flags,int id){
        if(intent==null||!START.equals(intent.getAction())) {
            if(app.vpn())app.stop();else complete();
            return START_NOT_STICKY;
        }
        if(app.job!=null)return START_NOT_STICKY;
        ParcelFileDescriptor fd=null;
        try{
            if(!app.starting||!app.ready||VpnService.prepare(this)!=null)throw new Catalog.Problem("请先允许系统 VPN 连接。");
            startForeground(NOTE,note("正在建立 VPN"));
            Prefs p=new Prefs(app.prefs);
            p.validate(app.catalog,true);
            Builder builder=new Builder().setSession("择线 · "+p.mode()).setConfigureIntent(open()).setMtu(1500)
                    .addAddress("172.29.239.1",30).addRoute("0.0.0.0",0).addDnsServer("172.29.239.2").setBlocking(false);
            if(Build.VERSION.SDK_INT>=29)builder.setMetered(false);
            // No allowBypass and no IPv6 family opt-in. Our own UID runs all
            // upstream sockets and must not be routed back into the VPN.
            if(p.scope==Prefs.ONLY){
                int count=0;
                for(String name:p.apps) {
                    if(name.equals(getPackageName()))continue;
                    builder.addAllowedApplication(name);count++;
                }
                if(count==0)throw new Catalog.Problem("请选择至少一个已安装的应用。");
            }else{
                builder.addDisallowedApplication(getPackageName());
                if(p.scope==Prefs.EXCEPT)for(String name:p.apps) {
                    if(!name.equals(getPackageName()))builder.addDisallowedApplication(name);
                }
            }
            fd=builder.establish();
            if(fd==null)throw new Catalog.Problem("VPN 授权已失效，请重新授权。");
            app.launch(this,fd);fd=null;
        }catch(Exception|LinkageError e){
            if(fd!=null)try{fd.close();}catch(IOException ignored){}
            app.failStart(e instanceof Catalog.Problem?e.getMessage():e instanceof PackageManager.NameNotFoundException?
                "列表中有已卸载的应用，请重新选择。":"无法启动系统 VPN，请检查授权或其他 VPN 连接。");
            complete();
        }
        return START_NOT_STICKY;
    }
    void complete(){
        if(ending)return;
        ending=true;stopForeground(STOP_FOREGROUND_REMOVE);stopSelf();
    }
    @Override public void onRevoke(){
        app.main.post(()->{if(app.vpn())app.stop();else complete();});
    }
    @Override public void onDestroy(){
        if(app.job!=null&&app.job.vpn==this)app.stop();
        super.onDestroy();
    }
}
