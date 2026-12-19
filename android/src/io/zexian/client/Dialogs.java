package io.zexian.client;

import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.*;
import android.os.*;
import android.text.*;
import android.view.*;
import android.widget.*;
import java.text.DateFormat;
import java.util.*;
import java.util.List;
import static io.zexian.client.Art.*;

final class Dialogs {
    private final MainActivity a;
    private final Art v;
    private final ZxApp app;
    private Dialog current;
    Dialogs(MainActivity activity){a=activity;v=a.v;app=a.app;}
    void close(){if(current!=null)current.dismiss();current=null;}
    void info(String title,String details){
        close();
        current=new AlertDialog.Builder(a).setTitle(title).setMessage(details).setPositiveButton("知道了",null).show();
    }
    void confirm(String title,String details,String label,Runnable onOK){
        close();
        current=new AlertDialog.Builder(a).setTitle(title).setMessage(details).setNegativeButton("取消",null)
            .setPositiveButton(label,(d,i)->onOK.run()).show();
    }
    private LinearLayout form(){LinearLayout box=v.stack();box.setPadding(v.d(21),v.d(14),v.d(21),v.d(3));return box;}
    private Dialog show(String title,LinearLayout content,String accept,Runnable submit,boolean secure) {
        close();
        ScrollView scroller=new ScrollView(a);scroller.addView(content,new ScrollView.LayoutParams(F,W));
        AlertDialog.Builder b=new AlertDialog.Builder(a).setTitle(title).setView(scroller).setNegativeButton(submit==null?"完成":"取消",null);
        if(submit!=null)b.setPositiveButton(accept,null);
        AlertDialog d=b.create();
        if(secure)d.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        d.show();
        if(submit!=null)d.getButton(DialogInterface.BUTTON_POSITIVE).setOnClickListener(x->submit.run());
        current=d;return d;
    }
    private TextView action(LinearLayout l,String label,Runnable r){
        v.spacer(l,10);TextView b=v.button(label,BLUE,PALE,0,14);v.add(l,b,F,46);
        b.setOnClickListener(x->r.run());return b;
    }
    void subscription(){
        if(app.locked())return;
        LinearLayout root=form();Catalog existing=app.catalog;
        if(existing!=null) {
            String source=existing.url.isEmpty()?"文件导入":"HTTPS 订阅";
            v.add(root,v.text(source+"　"+existing.nodes.size()+" 个节点",15,INK,true),F,W);
            v.spacer(root,5);v.add(root,v.hint(DateFormat.getDateTimeInstance(DateFormat.SHORT,DateFormat.SHORT,Locale.CHINA).format(new Date(existing.updated))+
                " 更新　·　跳过 "+existing.skipped+" 项"),F,W);
            if(!existing.url.isEmpty())action(root,"立即更新",()->{close();app.load(()->Catalog.fetch(app.regions,existing.url));});
            v.spacer(root,17);v.line(root);v.spacer(root,16);
        }
        v.add(root,v.text(existing==null?"订阅链接":"更换订阅",14,INK,true),F,W);
        v.spacer(root,7);
        EditText entry=new EditText(a);entry.setTextSize(14);entry.setSingleLine();
        entry.setHint("粘贴 HTTPS 订阅链接");entry.setTextColor(INK);entry.setHintTextColor(SUB);
        entry.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);entry.setSaveEnabled(false);
        entry.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        entry.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|
            android.view.inputmethod.EditorInfo.IME_ACTION_DONE);
        entry.setFilters(new InputFilter[]{new InputFilter.LengthFilter(8192)});
        entry.setBackground(v.round(CANVAS,BORDER,11));v.pad(entry,12,7);v.add(root,entry,F,49);
        action(root,"从设备选择 YAML 或节点文件",()->{
            entry.setText("");close();
            if(existing==null)a.chooseFile();
            else confirm("更换为本地文件？","导入成功后会替换原有订阅，文件不会自动更新。","选择文件",a::chooseFile);
        });
        v.spacer(root,12);
        v.add(root,v.hint("链接和节点通过 Android 密钥库加密保存。订阅更新直接访问服务商，不经过第三方转换服务。导入失败会保留原数据。"),F,W);
        if(existing!=null||app.damaged){
            TextView remove=action(root,"移除本机订阅和设置",this::remove);
            remove.setTextColor(RED);v.surface(remove,0xfffdf1f0,0,12);
        }
        Dialog d=show("订阅管理",root,existing==null?"导入链接":"更换链接",()->{
            String address=entry.getText().toString().trim();
            if(!address.toLowerCase(Locale.ROOT).startsWith("https://")){entry.setError("请填写 HTTPS 链接，也可导入本地文件");return;}
            entry.setText("");close();
            Runnable load=()->app.load(()->Catalog.fetch(app.regions,address));
            if(existing==null)load.run();
            else confirm("替换原订阅？","新订阅通过验证后会替换旧数据，已选地区不会自动改变。","更换",load);
        },true);
        d.setOnDismissListener(z->entry.setText(""));
    }
    void remove(){
        confirm("移除本机订阅？","将删除本机加密订阅、地区和应用设置，不影响服务商的订阅。","移除",app::remove);
    }
    void routes(){
        info("如何分流","国内直连\n命中内置中国大陆域名规则、.cn 后缀或已知大陆目标 IP 时，使用本机网络。规则可能漏判或误判。其他目标仅走所选地区的代理。\n\n全局代理\n纳入 VPN 的应用统一使用所选地区。未纳入 VPN 的应用保持原网络。\n\n连接期间不放行未处理的 IPv6 流量。切换模式、地区或应用时请先断开。断开后系统恢复原网络。");
    }
    void node(Routing.Result row){
        String text=row.node.name+"\n"+row.node.type.toUpperCase(Locale.ROOT)+"  ·  "+app.regions.label(row.node.region)+"\n\n"+
            (row.ms>0?"响应时间 "+row.ms+" ms":"未测得有效响应")+"\n"+
            (row.exit==null?"未取得可信的实际出口":("实际出口 "+app.regions.label(row.exit)+" ("+row.exit+")"))+
            "\n"+(row.valid()?"已通过核验":row.reason+"，不参与自动选择");
        info("节点详情",text);
    }
    private Spinner selector(LinearLayout root,String title,int[] options,int value,String unit){
        v.add(root,v.text(title,14,INK,true),F,W);
        String[] labels=new String[options.length];int j=0;
        for(int i=0;i<options.length;i++){labels[i]=options[i]+" "+unit;if(options[i]==value)j=i;}
        Spinner s=new Spinner(a);
        s.setAdapter(new ArrayAdapter<String>(a,android.R.layout.simple_spinner_dropdown_item,labels));s.setSelection(j);
        v.add(root,s,F,48);return s;
    }
    void preferences(){
        LinearLayout root=form();
        int[] periods={1,3,5,10,15,30,60},margins={0,25,50,100};
        Spinner minute=selector(root,"完整复测间隔",periods,app.prefs.minutes,"分钟");
        v.spacer(root,9);
        Spinner lead=selector(root,"新节点至少快多少才切换",margins,app.prefs.margin,"ms");
        v.add(root,v.hint("当前节点失效时立即重选。没有合格节点时，代理流量保持阻断，每 30 秒重试。"),F,W);
        boolean locked=app.locked()||app.damaged;minute.setEnabled(!locked);lead.setEnabled(!locked);
        if(locked){v.spacer(root,7);v.add(root,v.text("请先断开连接再修改设置。",12,BLUE,false),F,W);}
        v.spacer(root,18);v.line(root);v.spacer(root,14);
        v.add(root,v.text("择线 Android 1.0.0",15,INK,true),F,W);v.spacer(root,5);
        v.add(root,v.hint("内置 Mihomo 1.19.35  ·  GPL v3"),F,W);
        action(root,"测速、分流与隐私",()->info("测速与隐私",
            "只测试已选地区，先通过节点请求 HTTPS 204，再经同一节点向 Cloudflare 核验出口。延迟反映响应时间。检测站点能看到代理出口 IP。核验只代表当次结果，无法保证其他网站看到的地址一致。\n\n"+
            "测速使用 cp.cloudflare.com，失败时尝试 www.gstatic.com。出口检查使用 www.cloudflare.com 或 one.one.one.one。节点域名的引导解析使用公共 DNS，分流直连会向目标暴露本机出口。\n\n"+
            "应用列表仅用于本机分流。订阅和选择保存在本机，不包含分析 SDK。未连接 VPN 或系统终止服务后，系统可能直接联网。"));
        action(root,"开源许可",()->info("开源许可",
            "择线采用 GNU GPL v3。Mihomo 1.19.35 原版内核和 MetaCubeX 国内规则由各自项目提供。SnakeYAML 2.5 使用 Apache 2.0 许可。\n\n许可全文随应用包含在 assets/GPL-3.0.txt 和 assets/Apache-2.0.txt。源码包包含依赖来源和编译说明。"));
        show("设置",root,"保存",locked?null:()->{
            Prefs p=new Prefs(app.prefs);p.minutes=periods[minute.getSelectedItemPosition()];p.margin=margins[lead.getSelectedItemPosition()];
            close();app.change(p);
        },false);
    }
    static final class AppInfo {
        final String name,pkg;
        AppInfo(String label,String packageName){name=label;pkg=packageName;}
    }
    void appScope(){
        if(app.locked())return;
        LinearLayout root=form();Prefs edit=new Prefs(app.prefs);
        RadioGroup modes=new RadioGroup(a);modes.setOrientation(RadioGroup.VERTICAL);
        for(int i=0;i<3;i++){
            RadioButton b=new RadioButton(a);b.setId(600+i);b.setText(new String[]{"全部应用","仅代理选定应用","排除选定应用"}[i]);
            b.setTextSize(15);b.setTextColor(INK);modes.addView(b,new RadioGroup.LayoutParams(F,v.d(43)));
        }
        modes.check(600+edit.scope);v.add(root,modes,F,W);v.spacer(root,6);
        TextView hint=v.hint("");v.add(root,hint,F,W);
        EditText filter=new EditText(a);filter.setTextSize(14);filter.setSingleLine(true);filter.setHint("搜索应用名称或包名");
        v.add(root,filter,F,44);
        LinearLayout list=v.stack();v.add(root,list,F,W);
        List<AppInfo> apps=new ArrayList<>();
        Set<String> installed=new LinkedHashSet<>();boolean[] loaded={false};
        Runnable updateList=()->{
            hint.setText(edit.scope==Prefs.ALL?"所有应用均按上方模式分流，择线自身除外。":
                (edit.scope==Prefs.ONLY?"仅勾选的应用进入 VPN，其他应用直连。":"勾选的应用直连，其余应用进入 VPN。")+
                "\n"+(loaded[0]?"已选 "+edit.apps.size()+" 个 · 显示可从桌面启动的应用":"正在读取应用列表…"));
            filter.setVisibility(edit.scope==Prefs.ALL?View.GONE:View.VISIBLE);
            list.setVisibility(edit.scope==Prefs.ALL?View.GONE:View.VISIBLE);list.removeAllViews();
            if(edit.scope==Prefs.ALL)return;
            String q=filter.getText().toString().toLowerCase(Locale.ROOT);
            for(AppInfo item:apps){
                if(!(item.name+" "+item.pkg).toLowerCase(Locale.ROOT).contains(q))continue;
                CheckBox b=new CheckBox(a);b.setText(item.name);b.setTextColor(INK);b.setTextSize(14);
                b.setSingleLine();b.setEllipsize(TextUtils.TruncateAt.END);b.setChecked(edit.apps.contains(item.pkg));
                b.setOnCheckedChangeListener((x,on)->{
                    if(on)edit.apps.add(item.pkg);else edit.apps.remove(item.pkg);
                    hint.setText(hint.getText().toString().replaceAll("已选 [0-9]+ 个","已选 "+edit.apps.size()+" 个"));
                });
                v.add(list,b,F,46);
            }
            if(loaded[0]&&list.getChildCount()==0)v.add(list,v.hint("未找到可选应用。"),F,40);
        };
        modes.setOnCheckedChangeListener((r,id)->{edit.scope=id-600;updateList.run();});
        filter.addTextChangedListener(new TextWatcher(){
            public void beforeTextChanged(CharSequence s,int a,int b,int c){}
            public void onTextChanged(CharSequence s,int a,int b,int c){updateList.run();}
            public void afterTextChanged(Editable e){}
        });
        updateList.run();
        Dialog shown=show("应用范围",root,"保存",()->{
            if(edit.scope!=Prefs.ALL){
                if(!loaded[0]){a.shortNote("正在读取应用列表");return;}
                edit.apps.retainAll(installed);
                if(edit.apps.isEmpty()){a.shortNote("请勾选至少一个应用");return;}
            }
            close();app.change(edit);
        },false);
        app.io.execute(()->{
            List<AppInfo> data=new ArrayList<>();Set<String> unique=new HashSet<>();
            try{
                PackageManager pm=a.getPackageManager();
                Intent launch=new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
                for(ResolveInfo r:pm.queryIntentActivities(launch,0)){
                    String pkg=r.activityInfo.packageName;
                    if(!a.getPackageName().equals(pkg)&&unique.add(pkg)){
                        CharSequence title=r.loadLabel(pm);
                        data.add(new AppInfo(title==null?pkg:title.toString(),pkg));
                    }
                }
                data.sort((x,y)->x.name.compareToIgnoreCase(y.name));
            }catch(RuntimeException ignored){}
            app.main.post(()->{
                if(shown!=current||!shown.isShowing())return;
                installed.addAll(unique);edit.apps.retainAll(installed);apps.addAll(data);loaded[0]=true;updateList.run();
            });
        });
    }
}
