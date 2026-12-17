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
    // The complete window result must be readable and each input row must
    // have a corresponding nonempty output. No translated text is stored.
    static class VolumeTest {
        static readonly Regex Han=new Regex(@"[\u3400-\u4dbf\u4e00-\u9fff]");
        static async Task Run(Desktop d,int rounds){
            var window=d.View;
            var box=(TextBox)window.FindName("Input");
            var result=(TextBox)window.FindName("Output");
            var status=(TextBlock)window.FindName("Status");
            var live=(CheckBox)window.FindName("Live");
            string[] rows=File.ReadAllLines(".local/eval/large-zh.txt",Encoding.UTF8);
            if(rows.Any(String.IsNullOrWhiteSpace) || Han.Matches(String.Concat(rows)).Count!=100000)throw new Exception("Invalid 100k sample.");
            await d.WarmTask;
            if(!d.FastReady)throw new Exception(status.Text);
            live.IsChecked=true;
            int slow=0;
            using(var ten=new StreamWriter("bin/live-10000.csv",false,new UTF8Encoding(false))){
                ten.WriteLine("round,han,unique_rows,output_rows,output_chars,changed_sentences,worker_ms,including_input_ms");
                for(int round=0;round<10;round++){
                    int need=10000;
                    var selected=new System.Collections.Generic.List<string>();
                    for(int j=0;j<rows.Length && need>0;j++){
                        string row=rows[(round*283+j)%rows.Length];
                        int n=Han.Matches(row).Count;
                        if(n!=need && need-n<10)continue;
                        need-=n;selected.Add(row);
                    }
                    if(need!=0 || selected.Count!=selected.Distinct().Count())throw new Exception("Invalid 10k sample");
                    box.Clear();
                    string text=String.Join("\r\n",selected);
                    var watch=Stopwatch.StartNew();
                    box.Text=text;
                    while((result.Text.Length==0 || !d.AvailableForCopy()) && watch.ElapsedMilliseconds<15000)await Task.Delay(8);
                    window.UpdateLayout();
                    string full=result.Text;watch.Stop();
                    string[] translated=Regex.Split(full,@"\r?\n");
                    if(box.Text!=text || d.LastRoute!="zh-en" || translated.Length!=selected.Count ||
                       translated.Any(String.IsNullOrWhiteSpace) || d.LastComputeMs<=0)throw new Exception("Incomplete 10k sample");
                    if(watch.Elapsed.TotalMilliseconds>=1000)slow++;
                    string sample=String.Format(CultureInfo.InvariantCulture,"{0},10000,{1},{2},{3},{4},{5:F2},{6:F2}",
                        round+1,selected.Count,translated.Length,full.Length,d.LastChanged,d.LastComputeMs,watch.Elapsed.TotalMilliseconds);
                    ten.WriteLine(sample);ten.Flush();Console.WriteLine(sample);
                    await Task.Delay(120);
                }
            }
            box.Clear();
            Console.WriteLine("Automatic 10k runs under 1 second: "+(10-slow)+"/10");
            int missed=0;
            using(var csv=new StreamWriter("bin/volume.csv",false,new UTF8Encoding(false))){
                csv.WriteLine("round,mode,han,chars,rows,unique_rows,output_chars,output_rows,empty,worker_ms,window_ms,including_input_ms,warnings");
                for(int i=0;i<rounds;i++){
                    int offset=(251*i)%rows.Length;
                    string text=String.Join("\r\n",rows.Skip(offset).Concat(rows.Take(offset)));
                    live.IsChecked=i%2!=0;
                    var wall=Stopwatch.StartNew();
                    box.Text=text;
                    var req=Stopwatch.StartNew();
                    if(live.IsChecked==true){
                        while((result.Text.Length==0 || !d.AvailableForCopy()) && wall.ElapsedMilliseconds<25000)await Task.Delay(8);
                    }else await d.Translate();
                    window.UpdateLayout();
                    string rendered=result.Text;
                    req.Stop();wall.Stop();
                    string[] lines=Regex.Split(rendered,@"\r?\n");
                    int empty=lines.Count(String.IsNullOrWhiteSpace);
                    string line=String.Format(CultureInfo.InvariantCulture,"{0},{1},100000,{2},{3},{4},{5},{6},{7},{8:F2},{9:F2},{10:F2},{11}",
                        i+1,live.IsChecked==true?"live":"button",box.Text.Length,rows.Length,rows.Distinct().Count(),rendered.Length,lines.Length,
                        empty,d.LastComputeMs,req.Elapsed.TotalMilliseconds,wall.Elapsed.TotalMilliseconds,d.LastWarnings);
                    csv.WriteLine(line);csv.Flush();Console.WriteLine(line);
                    if(d.LastRoute!="zh-en" || box.Text!=text || empty!=0 || lines.Length!=rows.Length || rendered.Length<150000)
                        throw new Exception("Incomplete: "+status.Text);
                    if(wall.Elapsed.TotalMilliseconds>=3000)missed++;
                    await Task.Delay(180);
                }
            }
            if(live.IsChecked==true){
                string before=result.Text;
                string[] old=Regex.Split(before,@"\r?\n");
                int at=rows.Length/2;
                int a=box.GetCharacterIndexFromLineIndex(0);
                string raw=box.Text;
                for(int j=0;j<at;j++)a=raw.IndexOf('\n',a)+1;
                int b=raw.IndexOf('\r',a);
                int largestRemoval=0;
                result.TextChanged+=delegate(object s,TextChangedEventArgs e){
                    foreach(var change in e.Changes)largestRemoval=Math.Max(largestRemoval,change.RemovedLength);
                };
                box.Select(a,b-a);
                var edit=Stopwatch.StartNew();
                box.SelectedText="图书馆明天早上开放。";
                if(result.Text!=before)throw new Exception("The published translation disappeared during editing.");
                while((before==result.Text || !d.AvailableForCopy()) && edit.ElapsedMilliseconds<15000)await Task.Delay(10);
                window.UpdateLayout();
                edit.Stop();
                var after=Regex.Split(result.Text,@"\r?\n");
                if(after.Length!=old.Length || old.Where((s,i)=>i!=at && s!=after[i]).Any() || d.LastChanged!=1 ||
                   !after[at].ToLowerInvariant().Contains("library") || largestRemoval>old[at].Length)
                    throw new Exception("Nonlocal edit");
                Console.WriteLine("Edited one line of "+old.Length+" in "+edit.ElapsedMilliseconds+" ms including debounce. "+
                    (old.Length-1)+" other lines unchanged. Largest removal "+largestRemoval+" characters.");
            }
            Console.WriteLine("Under 3 seconds, including paste assignment and layout: "+(rounds-missed)+"/"+rounds);
            if(missed>0 || slow>0)Environment.ExitCode=2;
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
                try{await Run(d,args.Length>0?int.Parse(args[0]):10);rc=Environment.ExitCode;}
                catch(Exception e){Console.Error.WriteLine(e);}
                finally{w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);app.Shutdown();return rc;
        }
    }
}
