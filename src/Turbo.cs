using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LinguaJet {
    // Long-lived weights only. Each request crosses a private pipe and performs
    // an independent translation. No sockets, temp input files or result cache.
    internal sealed class Turbo : IDisposable {
        internal const string TestModel="LinguaJet.GpuTest";
        static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"turbo");
        static readonly string Python=Path.Combine(Root,"py","python.exe");
        static readonly string Script=Path.Combine(Root,"turbo.py");
        static readonly string Cuda=FindCuda();
        readonly object serial=new object(), lifetime=new object();
        Process process;
        bool disposed;
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static string FindCuda(){
            var marker=Path.Combine(Root,"cuda-path.txt");
            if(File.Exists(marker)){
                try {
                    string dir=File.ReadAllText(marker).Trim();
                    if(Path.IsPathRooted(dir) && File.Exists(Path.Combine(dir,"cublas64_12.dll")))return dir;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            var cuda=Environment.GetEnvironmentVariable("CUDA_PATH");
            if(!String.IsNullOrWhiteSpace(cuda) && File.Exists(Path.Combine(cuda,"bin","cublas64_12.dll")))return Path.Combine(cuda,"bin");
            return null;
        }
        internal static bool Installed{
            get {return File.Exists(Python)&&File.Exists(Script)&&File.Exists(Path.Combine(Root,"lib","ctranslate2","ctranslate2.dll"))&&File.Exists(Path.Combine(Environment.SystemDirectory,"nvcuda.dll"));}
        }
        static bool Language(string name){return name=="zh" || name=="en" || name=="fr" || name=="es";}
        static bool Pair(string a,string b){
            string dir=Path.Combine(Root,"models",a+"-"+b);
            return (File.Exists(Path.Combine(dir,"model.bin")) && File.Exists(Path.Combine(dir,"source.spm")))||
                   (File.Exists(Path.Combine(dir,"model","model.bin")) && File.Exists(Path.Combine(dir,"sentencepiece.model")));
        }
        internal static bool Supports(string a,string b){
            if(!Installed || !Language(a) || !Language(b) || a==b)return false;
            return a=="en" || b=="en" ? Pair(a,b) : Pair(a,"en") && Pair("en",b);
        }
        internal bool Running{
            get {lock(lifetime){return process!=null && !process.HasExited;}}
        }
        Process GetProcess(){
            lock(lifetime){
                if(disposed)throw new ObjectDisposedException("Turbo");
                if(process!=null && !process.HasExited)return process;
                if(process!=null)process.Dispose();
                var info=new ProcessStartInfo(Python,"-I -B -X utf8 -u turbo.py"){
                    CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=Root,
                    RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Utf8
                };
                info.EnvironmentVariables.Remove("LINGUAJET_CUDA");
                if(Cuda!=null)info.EnvironmentVariables["LINGUAJET_CUDA"]=Cuda;
                process=Process.Start(info);
                return process;
            }
        }
        static void Stop(Process p){
            if(p==null)return;
            try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        internal void Release(){
            lock(lifetime){
                if(process==null)return;
                Stop(process);
                process.Dispose();
                process=null;
            }
        }
        public void Dispose(){lock(lifetime){disposed=true;Release();}}
        public sealed class Reply {
            public bool ok {get;set;}
            public string text {get;set;}
            public string[] route {get;set;}
            public int[][] counts {get;set;}
            public double elapsed {get;set;}
            public int warnings {get;set;}
            public string code {get;set;}
        }
        internal Reply Request(string src,string dst,string input,CancellationToken cancellation){
            if(!Supports(src,dst))throw new IOException("此方向未配置极速模型，请切换到本地大模型。");
            bool warm=input==null;
            lock(serial){
                cancellation.ThrowIfCancellationRequested();
                Process p=GetProcess();
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation)){
                    timeout.CancelAfter(90000);
                    using(timeout.Token.Register(()=>Stop(p))){
                        try{
                            var json=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};
                            byte[] payload=Utf8.GetBytes(json.Serialize(new{src=src,dst=dst,text=input??"",warm=warm})+"\n");
                            var pipe=p.StandardInput.BaseStream;
                            pipe.Write(payload,0,payload.Length);pipe.Flush();
                            string raw=p.StandardOutput.ReadLine();
                            cancellation.ThrowIfCancellationRequested();
                            if(raw==null)throw new IOException("极速进程已退出。请检查 NVIDIA 驱动、CUDA 12 运行库与本地模型。");
                            Reply result=json.Deserialize<Reply>(raw);
                            if(result==null || !result.ok || (!warm && String.IsNullOrWhiteSpace(result.text)))
                                throw new IOException(result!=null && result.code=="ValueError"?
                                    "译文不完整，已停止。请缩短单句或关闭极速模式重试。":
                                    "极速模型无法运行。请检查显存或关闭极速模式重试。");
                            return result;
                        }catch(Exception){
                            cancellation.ThrowIfCancellationRequested();
                            if(timeout.IsCancellationRequested)throw new IOException("极速模型等待超时，已释放。");
                            throw;
                        }
                    }
                }
            }
        }
    }
}
