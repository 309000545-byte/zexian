package io.zexian.client;

import android.net.LocalSocket;
import android.net.LocalSocketAddress;
import android.net.Credentials;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.regex.*;
import javax.net.ssl.*;
import org.json.*;

final class Wire {
    private final String path;
    private final int pid;
    Wire(File dir,int child) {path=new File(dir,Routing.CONTROL).getAbsolutePath();pid=child;}
    static final class Reply {
        final int status;final String body;
        Reply(int code,String text){status=code;body=text;}
        JSONObject json()throws Exception {
            if(status!=200)throw new IOException("status");
            return new JSONObject(body);
        }
    }
    private static String line(InputStream input)throws IOException {
        ByteArrayOutputStream data=new ByteArrayOutputStream(128);
        while(data.size()<=8192){
            int b=input.read();
            if(b<0)throw new EOFException();
            if(b=='\n')return data.toString("ISO-8859-1");
            if(b!='\r')data.write(b);
        }
        throw new IOException("header");
    }
    private static void readN(InputStream in,ByteArrayOutputStream out,int count,int limit)throws IOException {
        if(count<0||count>limit-out.size())throw new IOException("size");
        byte[] buffer=new byte[Math.min(count,8192)];
        while(count>0){
            int n=in.read(buffer,0,Math.min(count,buffer.length));
            if(n<0)throw new EOFException();
            count-=n;out.write(buffer,0,n);
        }
    }
    static Reply receive(InputStream in,boolean tunnel,int max)throws Exception {
        String[] status=line(in).split(" ",3);
        if(status.length<2||!status[0].startsWith("HTTP/1."))throw new IOException("http");
        int code=Integer.parseInt(status[1]),len=-1;
        boolean chunks=false;
        for(int i=0;;i++){
            if(i>100)throw new IOException("headers");
            String h=line(in);
            if(h.length()==0)break;
            String[] p=h.split(":",2);
            if(p.length!=2)continue;
            if(p[0].equalsIgnoreCase("content-length"))len=Integer.parseInt(p[1].trim());
            if(p[0].equalsIgnoreCase("transfer-encoding")&&p[1].toLowerCase(Locale.ROOT).contains("chunked"))chunks=true;
        }
        if(tunnel||code==204||code==304)return new Reply(code,"");
        ByteArrayOutputStream data=new ByteArrayOutputStream();
        if(chunks) {
            for(;;) {
                int sz=Integer.parseInt(line(in).split(";",2)[0].trim(),16);
                if(sz==0)break;
                readN(in,data,sz,max);
                if(!line(in).isEmpty())throw new IOException("chunk");
            }
        }else if(len>=0)readN(in,data,len,max);
        else {
            byte[] b=new byte[8192];
            for(int n;(n=in.read(b))>=0;){
                if(n>max-data.size())throw new IOException("size");
                data.write(b,0,n);
            }
        }
        return new Reply(code,data.toString("UTF-8"));
    }
    private Reply call(String method,String target,String body,int timeout)throws Exception {
        try(LocalSocket s=new LocalSocket()){
            s.connect(new LocalSocketAddress(path,LocalSocketAddress.Namespace.FILESYSTEM));
            s.setSoTimeout(timeout);
            Credentials peer=s.getPeerCredentials();
            if(peer==null||peer.getPid()!=pid||peer.getUid()!=android.os.Process.myUid())throw new IOException("unexpected peer");
            byte[] bytes=body==null?null:body.getBytes(StandardCharsets.UTF_8);
            String header=method+" "+target+" HTTP/1.1\r\nHost: localhost\r\nAccept: application/json\r\nConnection: close\r\n"+
                    (bytes==null?"":"Content-Type: application/json\r\nContent-Length: "+bytes.length+"\r\n")+"\r\n";
            OutputStream out=s.getOutputStream();
            out.write(header.getBytes(StandardCharsets.US_ASCII));
            if(bytes!=null)out.write(bytes);out.flush();
            return receive(new BufferedInputStream(s.getInputStream()),false,1024*1024);
        }
    }
    String selected(String group)throws Exception{
        return call("GET","/proxies/"+group,null,2000).json().getString("now");
    }
    void set(String group,String id)throws Exception {
        if(!id.matches("n[0-9]+|REJECT"))throw new IOException("selector");
        Reply change=call("PUT","/proxies/"+group,new JSONObject().put("name",id).toString(),2800);
        if(change.status!=204||!id.equals(selected(group)))throw new IOException("selection");
    }
    boolean initialized(boolean cn,boolean tun)throws Exception {
        if(!Routing.REJECT.equals(selected(Routing.ROUTE)))return false;
        if(cn&&tun){
            JSONObject all=call("GET","/providers/rules",null,2000).json().getJSONObject("providers");
            for(String k:new String[]{"cn-domains","cn-ips"})
                if(all.getJSONObject(k).getInt("ruleCount")<1000)return false;
        }
        if(tun) {
            JSONObject cfg=call("GET","/configs",null,2300).json();
            JSONObject t=cfg.optJSONObject("tun");
            if(t==null||!t.optBoolean("enable"))return false;
        }
        return true;
    }
    void drop()throws Exception{
        int c=call("DELETE","/connections",null,3000).status;
        if(c!=204&&c!=200)throw new IOException("connections");
    }
    int delay(String node)throws Exception{
        for(String url:new String[]{"https://cp.cloudflare.com/generate_204","https://www.gstatic.com/generate_204"}){
            if(Thread.currentThread().isInterrupted())throw new InterruptedException();
            try{
                String path="/proxies/"+node+"/delay?timeout=4600&expected=204&url="+URLEncoder.encode(url,"UTF-8");
                int time=call("GET",path,null,6700).json().optInt("delay");
                if(time>0&&time<=60000)return time;
            }catch(IOException|JSONException ignored){}
        }
        return 0;
    }
    private static final Pattern COUNTRY=Pattern.compile("(?m)^loc=([A-Z]{2})\\r?$");
    static String location(String trace) {
        Matcher m=COUNTRY.matcher(trace);
        if(!m.find())return null;
        String code=m.group(1);return m.find()?null:code;
    }
    static String exit(Routing.Lane lane)throws InterruptedException{
        for(String host:new String[]{"www.cloudflare.com","one.one.one.one"}) {
            if(Thread.currentThread().isInterrupted())throw new InterruptedException();
            try(Socket client=new Socket()){
                client.connect(new InetSocketAddress("127.0.0.1",lane.port),2200);
                client.setSoTimeout(6000);
                String auth=Base64.getEncoder().encodeToString(("check:"+lane.secret).getBytes(StandardCharsets.US_ASCII));
                client.getOutputStream().write(("CONNECT "+host+":443 HTTP/1.1\r\nHost: "+host+":443\r\n"+
                    "Proxy-Authorization: Basic "+auth+"\r\nProxy-Connection: keep-alive\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
                if(receive(client.getInputStream(),true,0).status!=200)continue;
                SSLSocketFactory factory=(SSLSocketFactory)SSLSocketFactory.getDefault();
                try(SSLSocket tls=(SSLSocket)factory.createSocket(client,host,443,true)){
                    tls.setSoTimeout(6500);
                    SSLParameters params=tls.getSSLParameters();
                    params.setEndpointIdentificationAlgorithm("HTTPS");
                    params.setServerNames(Collections.singletonList(new SNIHostName(host)));
                    tls.setSSLParameters(params);tls.startHandshake();
                    String request="GET /cdn-cgi/trace HTTP/1.1\r\nHost: "+host+"\r\nUser-Agent: Zexian/1.0\r\nAccept-Encoding: identity\r\nConnection: close\r\n\r\n";
                    tls.getOutputStream().write(request.getBytes(StandardCharsets.US_ASCII));
                    Reply r=receive(new BufferedInputStream(tls.getInputStream()),false,32768);
                    String c=location(r.body);
                    if(r.status==200&&c!=null&&!"XX".equals(c))return c;
                }
            }catch(Exception ignored){}
        }
        return null;
    }
}
