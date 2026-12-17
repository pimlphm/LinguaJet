using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LinguaJet {
    // One process per document. Only the application invokes the selected model.
    internal static class PdfPipe {
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static string FindRuntime(){
            string root=AppDomain.CurrentDomain.BaseDirectory;
            foreach(string name in new[]{"pdf","turbo"}){
                foreach(string parent in new[]{root,Path.Combine(root,"bin")}){
                    string dir=Path.Combine(parent,name);
                    if(File.Exists(Path.Combine(dir,"py","python.exe")) &&
                       File.Exists(Path.Combine(dir,"lib","pymupdf","__init__.py")) &&
                       File.Exists(Path.Combine(dir,"pdf_worker.py")))return dir;
                }
            }
            throw new InvalidDataException("dependency");
        }
        static void Stop(Process p){
            try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(Win32Exception){}
        }
        static void Send(Stream pipe,JavaScriptSerializer json,object data){
            byte[] bytes=Utf8.GetBytes(json.Serialize(data)+"\n");
            pipe.Write(bytes,0,bytes.Length);
            pipe.Flush();
        }
        public sealed class Message {
            public string type {get;set;}
            public string code {get;set;}
            public string[] texts {get;set;}
            public int page {get;set;}
            public int total {get;set;}
            public int warnings {get;set;}
            public int ocr {get;set;}
        }
        public static void Run(string input,string output,string src,string dst,
            Func<string[],string[]> translate,Func<string> actualTarget,Action<int,int> progress,
            CancellationToken ct,out int total,out int warnings,out int ocr){
            total=warnings=ocr=0;
            ct.ThrowIfCancellationRequested();
            string root=FindRuntime();
            var info=new ProcessStartInfo(Path.Combine(root,"py","python.exe"),"-I -B -X utf8 -u pdf_worker.py"){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,
                RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Utf8,
                RedirectStandardError=true
            };
            info.EnvironmentVariables["OMP_THREAD_LIMIT"]="1";
            using(var p=new Process{StartInfo=info}){
                p.ErrorDataReceived+=(sender,args)=>{};
                try{if(!p.Start())throw new InvalidDataException("dependency");}
                catch(Win32Exception){throw new InvalidDataException("dependency");}
                using(ct.Register(()=>Stop(p))){
                    try{
                        p.BeginErrorReadLine();
                        var json=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};
                        var pipe=p.StandardInput.BaseStream;
                        Send(pipe,json,new{input=Path.GetFullPath(input),output=Path.GetFullPath(output),src=src,dst=dst});
                        while(true){
                            string line=p.StandardOutput.ReadLine();
                            ct.ThrowIfCancellationRequested();
                            if(line==null)throw new InvalidDataException("render");
                            Message reply;
                            try{reply=json.Deserialize<Message>(line);}
                            catch(ArgumentException){throw new InvalidDataException("protocol");}
                            catch(InvalidOperationException){throw new InvalidDataException("protocol");}
                            if(reply==null)throw new InvalidDataException("protocol");
                            switch(reply.type){
                            case "translate":
                                if(reply.texts==null || reply.texts.Length==0)throw new InvalidDataException("protocol");
                                string[] values=translate(reply.texts);
                                ct.ThrowIfCancellationRequested();
                                if(values==null || values.Length!=reply.texts.Length ||
                                   Array.Exists(values,String.IsNullOrWhiteSpace))throw new InvalidDataException("translation");
                                Send(pipe,json,new{texts=values,dst=actualTarget==null?dst:actualTarget()??dst});
                                break;
                            case "progress":
                                if(progress!=null)progress(reply.page,reply.total);
                                break;
                            case "done":
                                total=reply.total;
                                warnings=reply.warnings;
                                ocr=reply.ocr;
                                if(!p.WaitForExit(5000) || p.ExitCode!=0 || !File.Exists(output))
                                    throw new InvalidDataException("output");
                                ct.ThrowIfCancellationRequested();
                                return;
                            case "error":
                                throw new InvalidDataException(reply.code??"render");
                            default:
                                throw new InvalidDataException("protocol");
                            }
                        }
                    }catch(Exception){
                        ct.ThrowIfCancellationRequested();
                        throw;
                    }finally{Stop(p);}
                }
            }
        }
    }
}
