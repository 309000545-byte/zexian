package io.zexian.client;

import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.*;
import android.graphics.drawable.*;
import android.net.*;
import android.os.*;
import android.provider.Settings;
import android.text.*;
import android.view.*;
import android.widget.*;
import java.util.*;
import java.util.List;
import java.text.DateFormat;
import static io.zexian.client.Art.*;

public final class MainActivity extends Activity {
    static final int FILE=204, VPN=205, NOTIFY=206;
    ZxApp app;
    Art v;
    Dialogs dialogs;
    ScrollView scroll;
    LinearLayout body,foot,regionBox,results,routePane;
    TextView headerAdd,settings,headline,detail,status,delay,scope,selected,primary,secondary,global,china,ruleHint,all,clear,actionText,count,tip,summary,showMore;
    ProgressBar progress;
    int drawn=-1;
    boolean first=true,expanded=false,resumed=false;
    final Runnable refresh=this::render;
    final Map<String,TextView> buttons=new LinkedHashMap<>();
    final Runnable ticker=new Runnable(){
        @Override public void run(){if(!resumed)return;updateTime();app.main.postDelayed(this,1000);}
    };
    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        if(Build.VERSION.SDK_INT>=30)getWindow().setDecorFitsSystemWindows(false);
        getWindow().setStatusBarColor(CANVAS);
        getWindow().setNavigationBarColor(WHITE);
        app=(ZxApp)getApplication();v=new Art(this);dialogs=new Dialogs(this);
        LinearLayout root=v.stack();root.setBackgroundColor(CANVAS);
        if(Build.VERSION.SDK_INT>=30)root.setOnApplyWindowInsetsListener((view,insets)->{
            Insets i=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout());
            view.setPadding(i.left,i.top,i.right,i.bottom);return insets;
        });
        LinearLayout top=v.row();v.pad(top,18,7);v.add(root,top,F,W);
        ImageView brand=new ImageView(this);brand.setImageResource(R.drawable.logo);brand.setBackground(v.round(BLUE,0,11));
        v.add(top,brand,36,36);v.gap(top,10);top.addView(v.text("择线",23,INK,true),v.weight(W));
        headerAdd=v.button("订阅管理",BLUE,WHITE,BORDER,13);
        headerAdd.setOnClickListener(x->dialogs.subscription());v.add(top,headerAdd,W,42);
        v.gap(top,4);settings=v.minor("设置");settings.setTextColor(INK);settings.setTextSize(14);
        settings.setOnClickListener(x->dialogs.preferences());v.add(top,settings,W,44);
        scroll=new ScrollView(this);scroll.setFillViewport(true);scroll.setVerticalScrollBarEnabled(false);
        body=v.stack();body.setPadding(v.d(16),v.d(5),v.d(16),v.d(22));scroll.addView(body,new ScrollView.LayoutParams(F,W));
        root.addView(scroll,new LinearLayout.LayoutParams(F,0,1f));
        foot=v.row();foot.setPadding(v.d(16),v.d(12),v.d(16),v.d(14));foot.setBackgroundColor(WHITE);foot.setElevation(v.d(7));v.add(root,foot,F,W);
        secondary=v.button("仅测速",BLUE,PALE,0,15);secondary.setOnClickListener(x->{
            if(app.vpn()&&!app.testing)app.job.requestTest();
            else if(app.job!=null&&!app.vpn())app.stop();
            else app.startCheck();
        });
        v.add(foot,secondary,112,51);v.gap(foot,12);
        primary=v.button("连接并优选",WHITE,BLUE,0,16);
        primary.setOnClickListener(x->{if(app.vpn())app.stop();else requestVPN();});
        foot.addView(primary,v.weight(51));setContentView(root);
        render();
    }
    @Override protected void onResume(){
        super.onResume();resumed=true;app.ui=refresh;render();ticker.run();
    }
    @Override protected void onPause(){
        if(app.ui==refresh)app.ui=null;resumed=false;app.main.removeCallbacks(ticker);super.onPause();
    }
    @Override protected void onDestroy(){dialogs.close();super.onDestroy();}
    void shortNote(String note){Toast.makeText(this,note,Toast.LENGTH_LONG).show();}
    private void build(){
        int pos=scroll.getScrollY();
        drawn=app.version;body.removeAllViews();buttons.clear();regionBox=null;
        if(!app.ready){v.spacer(body,100);TextView text=v.hint(app.message);text.setGravity(Gravity.CENTER);v.add(body,text,F,W);return;}
        boolean empty=app.catalog==null;
        FrameLayout hero=new FrameLayout(this);
        GradientDrawable g=new GradientDrawable(GradientDrawable.Orientation.TL_BR,new int[]{0xff112d60,0xff174995,0xff2566ed});
        g.setCornerRadius(v.d(22));hero.setBackground(g);hero.setClipToOutline(true);
        hero.addView(new Art.Atlas(this),new FrameLayout.LayoutParams(F,F));
        LinearLayout main=v.stack();v.pad(main,20,20);hero.addView(main,new FrameLayout.LayoutParams(F,W));
        LinearLayout line=v.row();v.add(main,line,F,W);
        status=v.single(v.text("",12,0xffdbedff,true));v.pad(status,10,5);status.setBackground(v.round(0x263cc6fa,0,20));v.add(line,status,W,W);
        line.addView(new Space(this),v.weight(1));delay=v.single(v.text("",14,0xffbefff3,true));v.add(line,delay,W,W);
        v.spacer(main,16);
        headline=v.single(v.text("",23,WHITE,true));v.add(main,headline,F,W);
        v.spacer(main,7); detail=v.text("",13,0xffdfedff,false);detail.setMaxLines(3);detail.setEllipsize(TextUtils.TruncateAt.END);
        v.add(main,detail,F,W);
        if(empty){
            v.spacer(main,20);primaryEmpty=v.button("添加订阅",0xff174ba7,WHITE,0,15);
            primaryEmpty.setOnClickListener(x->dialogs.subscription());v.add(main,primaryEmpty,F,47);
        }
        v.add(body,hero,F,W);
        v.spacer(body,15);
        LinearLayout modes=v.card(body);
        LinearLayout modeHead=v.row();v.add(modes,modeHead,F,W);
        modeHead.addView(v.text("代理模式",16,INK,true),v.weight(W));
        TextView how=v.minor("如何分流");how.setOnClickListener(x->dialogs.routes());v.add(modeHead,how,W,32);
        v.spacer(modes,9);
        routePane=v.row();routePane.setBackground(v.round(0xffedf2fa,0,13));v.pad(routePane,4,4);
        china=segment("国内直连",true);global=segment("全局代理",false);
        routePane.addView(china,v.weight(41));routePane.addView(global,v.weight(41));v.add(modes,routePane,F,W);
        v.spacer(modes,10);
        ruleHint=v.hint(app.prefs.china?"国内网站直接访问，其他网站走所选地区。":"纳入 VPN 的应用统一走所选地区。");
        v.add(modes,ruleHint,F,W);v.spacer(modes,13);v.line(modes);v.spacer(modes,3);
        scope=v.button("应用范围",INK,WHITE,0,14);scope.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);v.pad(scope,0,0);
        scope.setOnClickListener(x->dialogs.appScope());v.add(modes,scope,F,W);
        v.spacer(body,14);
        if(empty){
            LinearLayout tips=v.card(body);
            v.add(tips,v.text("首次使用",16,INK,true),F,W);
            instruction(tips,"1","导入订阅","添加 HTTPS 订阅链接，或选取本机 YAML 文件。");
            instruction(tips,"2","选择国家或地区","可以多选。测速会排除实际出口不符的节点。");
            instruction(tips,"3","连接并优选","允许系统 VPN 权限后，择线会持续复测。");
            v.spacer(body,12);
            TextView privacy=v.hint("订阅加密保存在这台设备上。择线不提供节点。");
            privacy.setGravity(Gravity.CENTER);v.add(body,privacy,F,W);
            if(app.damaged) {
                TextView erase=v.button("清理无法读取的数据",RED,WHITE,BORDER,14);
                erase.setOnClickListener(x->dialogs.remove());v.add(body,erase,F,W);
            }
        }else{
            LinearLayout card=v.card(body),title=v.row();v.add(card,title,F,W);
            title.addView(v.text("国家和地区",16,INK,true),v.weight(W));
            selected=v.text("",12,BLUE,true);v.pad(selected,8,3);selected.setBackground(v.round(PALE,0,7));v.add(title,selected,W,W);
            all=v.minor("全选");clear=v.minor("清空");
            all.setOnClickListener(x->selectAll(true));clear.setOnClickListener(x->selectAll(false));
            clear.setTextColor(SUB);v.add(title,all,W,36);v.add(title,clear,W,36);
            regionBox=v.stack();v.add(card,regionBox,F,W);
            int columns=getResources().getConfiguration().screenWidthDp>=560?5:getResources().getConfiguration().screenWidthDp<350?2:3;
            LinearLayout row=null;
            int i=0;
            for(String code:app.regions.names.keySet()){
                Integer n=app.catalog.counts.get(code);if(n==null)continue;
                if(i%columns==0){v.spacer(regionBox,9);row=v.row();v.add(regionBox,row,F,W);}
                if(i%columns!=0)v.gap(row,8);
                boolean on=app.prefs.countries.contains(code);
                String name=app.regions.label(code);
                String label=name+"  "+n;
                TextView b=v.button(label,on?BLUE:SECOND,on?PALE:WHITE,on?BLUE:BORDER,13);
                v.pad(b,4,0);b.setSelected(on);b.setContentDescription(name+"，"+n+" 个节点，"+(on?"已选":"未选"));
                b.setOnClickListener(x->{Prefs p=new Prefs(app.prefs);if(!p.countries.remove(code))p.countries.add(code);app.change(p);});
                row.addView(b,v.weight(43));buttons.put(code,b);i++;
            }
            if(row!=null)while(i++%columns!=0){v.gap(row,8);row.addView(new Space(this),v.weight(43));}
            int many=0;
            for(String c:app.prefs.countries)if(app.catalog.counts.containsKey(c))many++;
            selected.setText("已选 "+many);selected.setVisibility(many>0?View.VISIBLE:View.GONE);
            v.spacer(card,13);summary=v.hint(app.catalog.counts.size()+" 个地区  ·  "+app.catalog.nodes.size()+" 个节点");
            v.add(card,summary,F,W);
            if(!app.catalog.counts.keySet().containsAll(app.prefs.countries)){
                v.spacer(card,7);v.add(card,v.text("部分已选地区暂无节点，未自动放宽范围。",12,0xff956121,false),F,W);
            }
            v.spacer(body,14);
            LinearLayout trace=v.card(body),tr=v.row();v.add(trace,tr,F,W);
            tr.addView(v.text("节点测速",16,INK,true),v.weight(W));
            count=v.text("",12,SUB,false);v.add(tr,count,W,W);
            v.spacer(trace,9);
            progress=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);progress.setMax(1000);v.add(trace,progress,F,6);
            results=v.stack();v.add(trace,results,F,W);
            showMore=v.minor("查看全部结果");showMore.setOnClickListener(x->{expanded=!expanded;renderResults();});v.add(trace,showMore,F,40);
            v.spacer(trace,9);tip=v.hint("");v.add(trace,tip,F,W);
        }
        if(!first)scroll.post(()->scroll.scrollTo(0,pos));first=false;
    }
    TextView primaryEmpty;
    void instruction(LinearLayout into,String number,String title,String bodyText){
        v.spacer(into,16);
        LinearLayout row=v.row();row.setGravity(Gravity.TOP);v.add(into,row,F,W);
        TextView badge=v.text(number,13,BLUE,true);badge.setGravity(Gravity.CENTER);badge.setBackground(v.round(PALE,0,9));
        v.add(row,badge,28,28);v.gap(row,11);
        LinearLayout copy=v.stack();row.addView(copy,v.weight(W));
        v.add(copy,v.text(title,14,INK,true),F,W);v.spacer(copy,5);v.add(copy,v.hint(bodyText),F,W);
    }
    TextView segment(String title,boolean direct){
        boolean on=app.prefs.china==direct;
        TextView b=v.button(title,on?BLUE:SECOND,on?WHITE:0,0,14);b.setSelected(on);
        b.setContentDescription(title+(on?"，已选":"，未选"));
        if(on)b.setElevation(v.d(1));
        b.setOnClickListener(x->{if(app.prefs.china==direct)return;Prefs p=new Prefs(app.prefs);p.china=direct;app.change(p);});
        return b;
    }
    void selectAll(boolean enable){Prefs p=new Prefs(app.prefs);p.countries.clear();if(enable)p.countries.addAll(app.catalog.counts.keySet());app.change(p);}
    void updateTime(){
        if(app.catalog!=null&&tip!=null) {
            long sec=Math.max(0,(app.nextAt-SystemClock.elapsedRealtime()+999)/1000);
            tip.setText(app.vpn()&&app.nextAt>0&&!app.testing?
                String.format(Locale.CHINA,"下次复测  %02d:%02d    ·    健康检查 45 秒",sec/60,sec%60):
                app.testing?"仅检测所选地区，实际出口不符将被排除。":"每 "+app.prefs.minutes+" 分钟复测　·　核验实际出口");
        }
    }
    private void render(){
        if(isFinishing()||isDestroyed())return;
        if(app.version!=drawn||(app.ready&&headline==null))build();
        boolean empty=app.catalog==null;
        foot.setVisibility(!empty&&app.ready?View.VISIBLE:View.GONE);
        v.enabled(headerAdd,!app.locked());v.enabled(settings,app.ready&&!app.busy&&!app.starting);
        if(!app.ready)return;
        if(resumed&&!app.error.isEmpty()){String err=app.error;app.error="";dialogs.info("提示",err);}
        boolean free=!app.locked();
        v.enabled(global,free&&!app.damaged);v.enabled(china,free&&!app.damaged);v.enabled(scope,free&&!app.damaged);
        scope.setText("应用范围　　 "+app.prefs.appsLabel()+"   ›");
        if(empty) {
            v.enabled(primaryEmpty,free);
            primaryEmpty.setText(app.busy?"正在验证订阅…":"添加订阅");
            status.setText(app.busy?"正在导入":"首次使用");
            delay.setText("");
            headline.setText("选地区，自动选线路");
            detail.setText(app.damaged?"本机数据无法解密，请重新导入。":"自动测延迟，核验出口后再连接。");
            return;
        }
        boolean vpn=app.vpn(),check=!vpn&&app.job!=null,online=vpn&&app.pick!=null;
        String badge=app.stopping?"断开中":app.starting?"准备中":online?"已连接":vpn?(app.testing?"核验中":"代理已阻断"):app.testing?"测速中":"未连接";
        status.setText("●  "+badge);status.setTextColor(online?0xffa5ffdf:vpn&&!app.testing?0xffffe4ad:0xffddebff);
        headline.setText(app.pick!=null?(online?"":"推荐 · ")+app.pick.node.name:
            app.starting?"请允许 VPN 连接":app.stopping?"正在断开":app.testing?"正在优选线路":vpn?"等待可用节点":
            app.prefs.countries.isEmpty()?"请选择国家或地区":app.prefs.mode()+" · "+app.prefs.appsLabel());
        delay.setText(app.pick!=null?app.pick.ms+" ms":app.prefs.mode());
        detail.setText(app.message);
        int total=app.catalog.selected(app.prefs.countries).size();
        for(TextView b:buttons.values())b.setEnabled(free);
        v.enabled(all,free);v.enabled(clear,free&&!app.prefs.countries.isEmpty());
        summary.setText(app.catalog.counts.size()+" 个地区  ·  "+app.catalog.nodes.size()+" 个节点  ·  已选 "+total+" 个");
        primary.setText(app.stopping?"正在断开":vpn?"断开连接":app.starting?"准备连接":"连接并优选");
        v.surface(primary,vpn?NAVY:BLUE,0,13);
        secondary.setText(check?"停止测速":vpn?"立即复测":"仅测速");
        v.enabled(primary,!app.stopping&&(vpn||free&&total>0));
        v.enabled(secondary,!app.stopping&&(check||vpn&&!app.testing||free&&total>0));
        renderResults();updateTime();
    }
    int reported=-1;
    private void renderResults(){
        if(app.catalog==null||results==null)return;
        int total=app.catalog.selected(app.prefs.countries).size(),n=app.rows.size();
        progress.setVisibility(app.testing?View.VISIBLE:View.GONE);
        progress.setProgress(total>0?(int)(1000L*n/total):0);
        if(app.testing&&n>30&&n<total&&n%5!=0&&reported>=30)return;
        reported=n;
        int valid=0;List<Routing.Result> a=new ArrayList<>(app.rows.values());
        for(Routing.Result r:a)if(r.valid())valid++;
        count.setText(n==0?"实测出口":valid+" / "+n+" 通过");
        results.removeAllViews();
        if(a.isEmpty()) {
            v.spacer(results,6);v.add(results,v.hint(total==0?"先勾选想使用的地区。":app.testing?"正在检测所选节点…":"点击「仅测速」查看延迟和出口，无需连接 VPN。"),F,W);
        }else{
            a.sort((x,y)->{if(x.valid()!=y.valid())return x.valid()?-1:1;return Integer.compare(x.ms>0?x.ms:Integer.MAX_VALUE,y.ms>0?y.ms:Integer.MAX_VALUE);});
            int limit=expanded?Math.min(n,100):Math.min(n,5);
            for(int i=0;i<limit;i++){
                Routing.Result row=a.get(i);LinearLayout r=v.row();v.add(results,r,F,42);
                TextView name=v.single(v.text(row.node.name,13,INK,true));r.addView(name,v.weight(W));v.gap(r,7);
                boolean ok=row.valid();
                TextView loc=v.single(v.text(ok?"✓ "+app.regions.label(row.exit):row.reason,12,ok?GREEN:SUB,false));v.add(r,loc,W,W);v.gap(r,8);
                TextView ms=v.text(row.ms>0?row.ms+" ms":"—",13,ok?BLUE:SUB,true);ms.setGravity(Gravity.END|Gravity.CENTER_VERTICAL);v.add(r,ms,66,W);
                r.setOnClickListener(x->dialogs.node(row));
                if(i+1<limit)v.line(results);
            }
        }
        showMore.setVisibility(n>5?View.VISIBLE:View.GONE);
        showMore.setText(expanded?"收起结果":n>100?"查看前 100 条结果":"查看全部 "+n+" 条结果");
    }
    void requestVPN(){
        if(app.locked())return;
        try{app.prefs.validate(app.catalog,true);}catch(Catalog.Problem e){dialogs.info("暂时无法连接",e.getMessage());return;}
        Intent grant=VpnService.prepare(this);
        if(grant!=null){
            String explain=app.prefs.mode()+" · "+app.prefs.appsLabel()+"\n\n"+
             (app.prefs.china?"命中国内规则的请求会直接联网，其余请求只走已选地区。":"应用流量只走已选地区。")+
             "测速和出口检测会访问 Cloudflare，必要时也会访问 Google。\n\n允许后会替代当前 VPN。断开后，应用会恢复系统网络。";
            dialogs.confirm("允许择线建立 VPN？",explain,"继续",()->{
                try{startActivityForResult(grant,VPN);}catch(Exception e){shortNote("此设备无法请求 VPN 授权。");}
            });
        }else notifications();
    }
    private void notifications(){
        if(Build.VERSION.SDK_INT>=33&&checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED
            &&!getSharedPreferences("ui",0).getBoolean("asked",false)){
            getSharedPreferences("ui",0).edit().putBoolean("asked",true).apply();
            requestPermissions(new String[]{android.Manifest.permission.POST_NOTIFICATIONS},NOTIFY);
        }else connect();
    }
    private void connect(){
        if(app.locked())return;
        app.starting=true;app.clearResults();app.message="正在建立系统 VPN";app.changed();
        try{startForegroundService(new Intent(this,Tunnel.class).setAction(Tunnel.START));}
        catch(RuntimeException e){app.failStart("无法启动 VPN，请检查系统设置。");}
    }
    @Override public void onRequestPermissionsResult(int id,String[] permissions,int[] grant){
        super.onRequestPermissionsResult(id,permissions,grant);if(id==NOTIFY)connect();
    }
    void chooseFile(){
        Intent i=new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*");
        try{startActivityForResult(i,FILE);}catch(ActivityNotFoundException e){shortNote("未找到文件选择器。");}
    }
    @Override public void onActivityResult(int id,int result,Intent data){
        super.onActivityResult(id,result,data);
        if(id==VPN){
            if(result==RESULT_OK)notifications();else shortNote("已取消 VPN 授权，没有连接。");
        }else if(id==FILE&&result==RESULT_OK&&data!=null&&data.getData()!=null){
            Uri uri=data.getData();
            if(!"content".equals(uri.getScheme())){shortNote("请选择设备上的文档。");return;}
            ZxApp client=app;
            client.load(()->Catalog.parse(client.regions,Catalog.text(client.getContentResolver().openInputStream(uri)),""));
        }
    }
}
