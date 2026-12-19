package io.zexian.client;

import android.content.Context;
import android.os.SystemClock;
import android.os.ParcelFileDescriptor;
import java.io.*;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;
import java.security.MessageDigest;

final class CoreSession implements AutoCloseable {
    interface Progress {void result(Routing.Result row)throws Exception;}
    private final File dir;
    private NativeCore process;
    private Wire wire;
    private ExecutorService pool;
    private final List<Routing.Lane> lanes=new ArrayList<>();
    final List<Catalog.Node> allowed;
    private final boolean tun;
    private volatile boolean closed;
    private String target=Routing.REJECT;
    static final String[] FILES={Routing.CONTROL,"cache.db","geosite.mrs","geoip.mrs","config.yaml"};
    CoreSession(Context context,List<Catalog.Node> nodes,ParcelFileDescriptor vpn,boolean china,boolean validate)throws Exception {
        dir=new File(context.getNoBackupFilesDir(),"run-"+UUID.randomUUID().toString().substring(0,10));
        if(!dir.mkdir())throw new IOException("runtime");
        allowed=Collections.unmodifiableList(new ArrayList<>(nodes));tun=vpn!=null;
        try {
            if(tun&&china) {
                install(context,"geosite.mrs","0b8c7c4d9773471991dd65737fdb16f3bf1baf2512c8b764d4c235318f01b7c6");
                install(context,"geoip.mrs","aa4ca144d92cb78fe57d5dec51a18968e09513cbd56e525cb994808ab272eab7");
            }
            List<ServerSocket> reserved=new ArrayList<>();
            try{
                for(int i=0;i<(validate?0:Math.min(nodes.size(),4));i++) {
                    ServerSocket socket=new ServerSocket();
                    reserved.add(socket);socket.setReuseAddress(false);
                    socket.bind(new InetSocketAddress("127.0.0.1",0));
                    lanes.add(new Routing.Lane(i,socket.getLocalPort()));
                }
            }finally{for(ServerSocket s:reserved)try{s.close();}catch(IOException ignored){}}
            String exe=new File(context.getApplicationInfo().nativeLibraryDir,"libmihomo.so").getAbsolutePath();
            if(!new File(exe).canExecute())throw new Catalog.Problem("设备没有可运行的内核，请检查处理器架构和安装包。");
            byte[] data=Routing.configuration(nodes,lanes,tun,china);
            process=new NativeCore(exe,dir,tun?vpn.getFd():-1,data);
            wire=new Wire(dir,process.child());
            long until=SystemClock.elapsedRealtime()+35000;
            boolean ready=false;
            while(SystemClock.elapsedRealtime()<until) {
                if(Thread.currentThread().isInterrupted())throw new InterruptedException();
                if(!process.alive())throw new Catalog.Problem("内核未能启动。请检查订阅中的协议参数或设备兼容性。");
                try {if(wire.initialized(china,tun)){ready=true;break;}}
                catch(Exception ignored){}
                Thread.sleep(85);
            }
            if(!ready)throw new Catalog.Problem("内核或分流规则未就绪，已停止接入。");
            if(!validate)pool=Executors.newFixedThreadPool(lanes.size(),r->{Thread t=new Thread(r,"zx-probe");t.setDaemon(true);return t;});
        }catch(Exception|LinkageError e){close();throw e;}
    }
    private void install(Context c,String name,String sha)throws Exception{
        MessageDigest hash=MessageDigest.getInstance("SHA-256");
        try(InputStream in=c.getAssets().open(name);OutputStream out=new FileOutputStream(new File(dir,name))){
            byte[] buf=new byte[32768];
            for(int n;(n=in.read(buf))!=-1;){out.write(buf,0,n);hash.update(buf,0,n);}
        }
        StringBuilder h=new StringBuilder();
        for(byte b:hash.digest())h.append(String.format(Locale.US,"%02x",b&255));
        if(!sha.contentEquals(h))throw new Catalog.Problem("内置国内规则不完整，不能启用分流。");
    }
    static void validate(Context c,Catalog catalog)throws Exception {
        try(CoreSession ignored=new CoreSession(c,catalog.nodes,null,false,true)) { }
    }
    boolean alive(){return !closed&&process!=null&&process.alive();}
    private Routing.Result measure(Catalog.Node n,Routing.Lane lane) throws InterruptedException {
        int delay=0;
        if(closed||Thread.currentThread().isInterrupted())throw new InterruptedException();
        try {
            delay=wire.delay(n.id);
            if(delay<=0)return new Routing.Result(n,0,null,"超时");
            wire.set(lane.name,n.id);
            String code=Wire.exit(lane);
            return new Routing.Result(n,delay,code,code==null?"无法核验":code.equals(n.region)?"":"出口不符");
        }catch(InterruptedException e){throw e;}
        catch(Exception e){return new Routing.Result(n,delay,null,"未通过");}
    }
    List<Routing.Result> test(Progress progress)throws Exception {
        ArrayBlockingQueue<Routing.Lane> available=new ArrayBlockingQueue<>(lanes.size(),true,lanes);
        ExecutorCompletionService<Routing.Result> work=new ExecutorCompletionService<>(pool);
        for(Catalog.Node node:allowed)work.submit(()->{
            Routing.Lane lane=available.take();
            try{return measure(node,lane);}finally{available.offer(lane);}
        });
        List<Routing.Result> results=new ArrayList<>();
        for(int i=0;i<allowed.size();i++){
            Future<Routing.Result> f;
            while((f=work.poll(1000,TimeUnit.MILLISECONDS))==null)if(!alive())throw new IOException("stopped");
            Routing.Result row=f.get();results.add(row);
            if(!alive())throw new IOException("stopped");
            progress.result(row);
        }
        return results;
    }
    Routing.Result health(Catalog.Node n)throws Exception {
        if(!allowed.contains(n)||!n.id.equals(wire.selected(Routing.ROUTE)))throw new IOException("route drift");
        return measure(n,lanes.get(0));
    }
    void apply(Routing.Result chosen)throws Exception {
        if(!tun||!alive())throw new IOException("inactive");
        if(chosen!=null&&(!chosen.valid()||!allowed.contains(chosen.node)))throw new IOException("region");
        String next=chosen==null?Routing.REJECT:chosen.node.id;
        if(!next.equals(target)||!next.equals(wire.selected(Routing.ROUTE))){
            String before=target;
            wire.set(Routing.ROUTE,next);target=next;
            if(!before.equals(Routing.REJECT))wire.drop();
        }
    }
    @Override public synchronized void close(){
        if(closed)return;
        closed=true;
        if(pool!=null)pool.shutdownNow();
        if(process!=null)process.close();
        for(String name:FILES){File f=new File(dir,name);if(f.isFile()||name.equals(Routing.CONTROL))f.delete();}
        dir.delete();
    }
}
