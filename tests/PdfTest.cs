using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

namespace LinguaJet {
    static class PdfTest {
        static async Task Run(Desktop d){
            var root=".local/pdfwork/";
            var box=(TextBox)d.View.FindName("Input");
            var right=(TextBox)d.View.FindName("Output");
            await d.WarmTask;
            if(!d.FastReady)throw new Exception("Model unavailable");
            using(var csv=new StreamWriter("bin/files.csv",false,new UTF8Encoding(false))){
                csv.WriteLine("sample,from,to,input_pages,ocr_pages,blocks,layout_warnings,numeric_flags,ms,output_bytes");
                foreach(var name in new[]{"fixture.pdf","long.pdf","scan.pdf","large-zh.txt"}){
                    string path=name.EndsWith(".txt")?".local/eval/"+name:root+name;
                    byte[] before=File.ReadAllBytes(path);
                    var t=Stopwatch.StartNew();
                    var result=await d.TranslateFile(path);t.Stop();
                    if(!File.Exists(result.Path) || !before.SequenceEqual(File.ReadAllBytes(path)) ||
                       new FileInfo(result.Path).Length<100 || right.Text!="" || box.Text!="" ||
                       !d.AvailableForCopy())throw new Exception("File integrity");
                    if(name=="fixture.pdf" && result.Pages!=2 || name=="long.pdf" && result.Pages!=50 ||
                       name=="scan.pdf" && (result.Pages!=1 || result.Ocr!=1 || result.To!="zh"))
                        throw new Exception("Page count or OCR");
                    if(name.EndsWith("txt")){
                        var output=File.ReadAllLines(result.Path);
                        if(output.Length!=File.ReadAllLines(path).Length || output.Any(String.IsNullOrWhiteSpace))
                            throw new Exception("Incomplete TXT");
                    }
                    string line=String.Join(",",name,result.From,result.To,result.Pages,result.Ocr,result.Blocks,result.Warnings,
                        result.Numbers,t.ElapsedMilliseconds,new FileInfo(result.Path).Length);
                    csv.WriteLine(line);csv.Flush();Console.WriteLine(line);
                    File.WriteAllText(root+name+".path",result.Path);
                }
            }
            var cancel=d.TranslateFile(root+"long.pdf");
            ((Button)d.View.FindName("Go")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try{await cancel;throw new Exception("Cancellation ignored");}
            catch(OperationCanceledException){Console.WriteLine("PASS canceled without replacing a source");}
        }
        [STAThread]static int Main(string[] args){
            Console.OutputEncoding=new UTF8Encoding(false);
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desktop(true,Turbo.TestModel);
            var w=d.View;w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            var frame=new DispatcherFrame();int rc=1;
            w.Show();w.UpdateLayout();
            w.Dispatcher.BeginInvoke(new Action(async delegate{
                try{await Run(d);rc=Environment.ExitCode;}
                catch(Exception e){Console.Error.WriteLine(e);}
                finally{w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);app.Shutdown();return rc;
        }
    }
}
