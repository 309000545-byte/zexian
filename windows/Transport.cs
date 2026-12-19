using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Zexian
{
    internal sealed class UserError : Exception
    {
        public UserError(string message) : base(message) {}
    }

    internal static class Json
    {
        public static JavaScriptSerializer New() {return new JavaScriptSerializer{MaxJsonLength=16777216,RecursionLimit=64};}
        public static Dictionary<string,object> Read(string str){return New().DeserializeObject(str) as Dictionary<string,object>;}
        public static string Stringify(object obj){return New().Serialize(obj);}
        public static object Get(this Dictionary<string,object> map, string key) {
            object val;
            return map!=null && map.TryGetValue(key,out val)?val:null;
        }
        public static string Str(this Dictionary<string,object> map,string key) {return map.Get(key) as string ?? "";}
        public static object[] List(this Dictionary<string,object> map,string key){return map.Get(key) as object[] ?? new object[0];}
        public static Dictionary<string,object> Obj(this Dictionary<string,object> map, string key){return map.Get(key) as Dictionary<string,object>;}
    }

    // A tiny HTTP/1 reader for the local pipe and the authenticated loopback verification listener.
    // It stops at Content-Length / the final chunk instead of relying on peer disconnect.
    internal sealed class Reply
    {
        public int Status;
        public string Text;
        static string Line(Stream stream,int limit) {
            var buf=new StringBuilder();
            while(buf.Length<limit) {
                int read=stream.ReadByte();
                if(read<0) throw new EndOfStreamException();
                if(read==10)return buf.ToString().TrimEnd('\r');
                buf.Append((char)read);
            }
            throw new InvalidDataException();
        }
        static void Take(Stream src,MemoryStream dst,int count,int limit) {
            if(count<0 || (long)count+dst.Length>limit) throw new InvalidDataException();
            byte[] buf=new byte[Math.Min(count,16384)];
            while(count>0) {
                int n=src.Read(buf,0,Math.Min(count,buf.Length));
                if(n<=0)throw new EndOfStreamException();
                dst.Write(buf,0,n);
                count-=n;
            }
        }

        public static Reply Read(Stream input, int limit, bool headOnly=false) {
            Stream stream=headOnly?input:new BufferedStream(input,16384);
            string statusLine=Line(stream,8192);
            string[] start=statusLine.Split(' ');
            int status;
            if(start.Length<2 || !start[0].StartsWith("HTTP/1.",StringComparison.Ordinal) ||
                !int.TryParse(start[1],out status)) throw new InvalidDataException();
            int len=-1;
            bool chunks=false;
            int used=0;
            while(true) {
                string h=Line(stream,16384);
                if(h.Length==0) break;
                if((used+=h.Length)>65536)throw new InvalidDataException();
                int split=h.IndexOf(':');
                if(split<=0) continue;
                string key=h.Substring(0,split).Trim().ToLowerInvariant();
                string val=h.Substring(split+1).Trim().ToLowerInvariant();
                if(key=="transfer-encoding" && val.Contains("chunked"))chunks=true;
                if(key=="content-length") {
                    if(!int.TryParse(val,NumberStyles.None,CultureInfo.InvariantCulture,out len) || len<0)throw new InvalidDataException();
                }
            }
            var r=new Reply{Status=status,Text=""};
            if(headOnly || status==204 || status==304)return r;
            using(var body=new MemoryStream()) {
                if(chunks) {
                    while(true) {
                        string s=Line(stream,128).Split(';')[0];
                        int n;
                        if(!int.TryParse(s,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n) || n<0)throw new InvalidDataException();
                        if(n==0)break;
                        Take(stream,body,n,limit);
                        if(Line(stream,4).Length!=0)throw new InvalidDataException();
                    }
                } else if(len>=0) Take(stream,body,len,limit);
                else {
                    byte[] buf=new byte[8192];
                    int n;
                    while((n=stream.Read(buf,0,buf.Length))>0) {
                        if(body.Length+n>limit)throw new InvalidDataException();
                        body.Write(buf,0,n);
                    }
                }
                r.Text=Encoding.UTF8.GetString(body.GetBuffer(),0,(int)body.Length);
                return r;
            }
        }
    }

}
