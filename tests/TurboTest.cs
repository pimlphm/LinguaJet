using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Web.Script.Serialization;

namespace LinguaJet {
    // Runs the desktop event handler and a layout pass in a private, invisible
    // non-activating WPF window. No synthetic input and no clipboard access.
    static class TurboTest {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static readonly Regex Han = new Regex(@"[\u3400-\u4dbf\u4e00-\u9fff]");
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static readonly List<string> log = new List<string>();
        static string fixture;
        static bool holdout;
        public sealed class Line {public string zh {get;set;} public string en{get;set;}}
        static void Assert(bool value,string label){if(!value)throw new InvalidOperationException(label);}
        static void Print(object row){string s=Json.Serialize(row);Console.WriteLine(s);log.Add(s);}
        static void Save(){File.WriteAllLines(holdout?"bin/holdout-test.jsonl":"bin/turbo-test.jsonl",log,Utf8);}
        [STAThread] public static int Main(string[] args){
            Console.OutputEncoding=Utf8;
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            fixture=args.Length>0?args[0]:".local/eval/zh-en.jsonl";
            holdout=args.Contains("--holdout");
            var frame=new DispatcherFrame(); int rc=1;
            var desktop=new Desktop(true,Turbo.TestModel);
            var w=desktop.View;
            w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            var watch=Stopwatch.StartNew();
            w.Show();w.UpdateLayout();
            w.Dispatcher.BeginInvoke(new Action(async delegate{
                try{
                    await desktop.WarmTask;
                    Print(new{warm_from_show_ms=watch.ElapsedMilliseconds,ready=desktop.FastReady});
                    Assert(desktop.FastReady,"GPU warmup failed: "+((TextBlock)w.FindName("Status")).Text);
                    if(holdout) await Holdout(desktop);else await Run(desktop);
                    rc=0;
                }catch(Exception e){Console.Error.WriteLine(e);}
                finally{Save();w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);
            app.Shutdown();
            return rc;
        }
        static async Task Holdout(Desktop d){
            var w=d.View;
            var input=(TextBox)w.FindName("Input");
            var output=(TextBox)w.FindName("Output");
            var from=(ComboBox)w.FindName("Source");
            var to=(ComboBox)w.FindName("Target");
            var status=(TextBlock)w.FindName("Status");
            var rows=File.ReadAllLines(".local/eval/holdout.jsonl",Utf8)
                .Select(x=>Json.Deserialize<Dictionary<string,string>>(x)).ToArray();
            string[] languages={"zh","en","fr","es"};
            int failed=0;
            foreach(string src in languages)foreach(string dst in languages){
                if(src==dst || !Turbo.Supports(src,dst))continue;
                int count=src=="zh" && dst=="en"?3:1;
                for(int turn=0;turn<count;turn++){
                    int start=new[]{9,306,710}[turn],end=new[]{301,605,994}[turn];
                    var set=rows.Skip(start).Take(end-start);
                    if(src!="zh"){
                        // The first consecutive range with exactly 10k UTF-16 units (WPF CRLF).
                        int sum=0;start=0;end=0;
                        while(end<rows.Length){
                            sum+=rows[end++][src].Length+2;
                            while(sum>10002)sum-=rows[start++][src].Length+2;
                            if(sum==10002)break;
                        }
                        if(sum!=10002){start=0;end=0;sum=0;while(sum<10002)sum+=rows[end++][src].Length+2;}
                        set=rows.Skip(start).Take(end-start);
                    }
                    var subset=set.ToArray();
                    input.Text=String.Join("\r\n",subset.Select(x=>x[src]));
                    from.SelectedIndex=Array.IndexOf(languages,src)+1;
                    to.SelectedIndex=Array.IndexOf(languages,dst);
                    await d.WarmTask;
                    w.UpdateLayout();
                    Assert(d.FastReady,"Not ready: "+status.Text);
                    var t=Stopwatch.StartNew();
                    await d.Translate();w.UpdateLayout();
                    string translated=output.Text;
                    t.Stop();
                    string[] lines=Regex.Split(translated,@"\r?\n");
                    string sample=src+"-"+dst+"-"+turn;
                    bool ok=d.LastRoute!=null && lines.Length==subset.Length && !lines.Any(String.IsNullOrWhiteSpace);
                    Print(new {sample=sample,first=start,end=end,chars=input.Text.Length,han=Han.Matches(input.Text).Count,lines=lines.Length,
                        rendered_chars=translated.Length,route=d.LastRoute,worker_ms=d.LastComputeMs,
                        window_ms=Math.Round(t.Elapsed.TotalMilliseconds,2),warnings=d.LastWarnings,complete=ok});
                    Save();
                    if(!ok){Console.Error.WriteLine(sample+" "+status.Text);failed++;continue;}
                    File.WriteAllLines("bin/dev-"+sample+".jsonl",subset.Select((r,i)=>Json.Serialize(new{src=r[src],hyp=lines[i],@ref=r[dst]})),Utf8);
                }
            }
            Assert(failed==0,"Missing lines in "+failed+" cases");
        }
        static async Task Run(Desktop d){
            var rows=File.ReadAllLines(fixture,Utf8).Select(s=>Json.Deserialize<Line>(s)).ToArray();
            var w=d.View;
            var input=(TextBox)w.FindName("Input");
            var output=(TextBox)w.FindName("Output");
            var status=(TextBlock)w.FindName("Status");
            var to=(ComboBox)w.FindName("Target");
            var from=(ComboBox)w.FindName("Source");
            var sets=new Dictionary<string,Line[]> {
                {"han-a",rows.Skip(216).Take(289).ToArray()},
                {"han-b",rows.Skip(704).Take(288).ToArray()},
                {"char-a",rows.Skip(241).Take(222).ToArray()},
                {"char-b",rows.Skip(716).Take(228).ToArray()}
            };
            var random=new Random(94737);
            var byLen=rows.ToDictionary(x=>x,x=>Han.Matches(x.zh).Count);
            for(int round=1;round<=8;round++){
                var sample=new List<Line>();int need=10000;
                foreach(var x in rows.OrderBy(y=>random.Next())){
                    int n=byLen[x];
                    if(n<=need && (n==need || need-n>=8)){sample.Add(x);need-=n;}
                    if(need==0)break;
                }
                if(need!=0){round--;continue;}
                sets.Add("mix-"+round,sample.ToArray());
            }
            foreach(var pair in sets){
                var src=pair.Value;
                string raw=String.Join("\r\n",src.Select(x=>x.zh));
                input.Text=raw;w.UpdateLayout();
                Assert(src.Length==src.Select(x=>x.zh).Distinct().Count(),"duplicate inputs");
                Assert(pair.Key.StartsWith("char-")?input.Text.Length==10000:Han.Matches(input.Text).Count==10000,"invalid sample size "+input.Text.Length);
                var t=Stopwatch.StartNew();
                await d.Translate();
                w.UpdateLayout();
                string translated=output.Text;
                t.Stop();
                string[] lines=Regex.Split(translated,@"\r?\n");
                Print(new{sample=pair.Key,han=Han.Matches(input.Text).Count,chars=input.Text.Length,lines=lines.Length,
                    rendered_chars=translated.Length,route=d.LastRoute,worker_ms=d.LastComputeMs,window_ms=Math.Round(t.Elapsed.TotalMilliseconds,2),
                    warnings=d.LastWarnings,empty=lines.Count(String.IsNullOrWhiteSpace)});
                Assert(d.LastRoute=="zh-en" && lines.Length==src.Length && !lines.Any(String.IsNullOrWhiteSpace),"UI translation failed: "+status.Text);
                if(!pair.Key.StartsWith("mix-"))
                    File.WriteAllLines("bin/"+pair.Key+".jsonl",src.Select((r,i)=>Json.Serialize(new{src=r.zh, hyp=lines[i],@ref=r.en})),Utf8);
                Save();
            }
            // A single continuous article cannot rely on newlines for batching.
            input.Text=String.Concat(sets["han-b"].Select(x=>x.zh));
            w.UpdateLayout();
            var timer=Stopwatch.StartNew();
            await d.Translate();w.UpdateLayout();timer.Stop();
            Print(new{sample="continuous",han=Han.Matches(input.Text).Count,chars=input.Text.Length,rendered_chars=output.Text.Length,route=d.LastRoute,worker_ms=d.LastComputeMs,window_ms=timer.ElapsedMilliseconds});
            Assert(d.LastRoute=="zh-en" && output.Text.Length>15000,status.Text);

            if(File.Exists("bin/benchmark-input.txt")){
                input.Text=File.ReadAllText("bin/benchmark-input.txt");
                w.UpdateLayout();timer.Restart();await d.Translate();w.UpdateLayout();timer.Stop();
                var words="first second third fourth fifth sixth seventh eighth ninth tenth eleventh twelfth".Split(' ');
                var numbers=Regex.Split(output.Text,@"\r?\n").Select((x,i)=>Regex.IsMatch(x,@"\b"+(i+1)+@"(?:st|nd|rd|th)?\b") ||
                    (i<words.Length && Regex.IsMatch(x,@"\b"+words[i]+@"\b",RegexOptions.IgnoreCase))).ToArray();
                Print(new{sample="reports",chars=input.Text.Length,han=Han.Matches(input.Text).Count,lines=numbers.Length,ordered=numbers.Count(x=>x),window_ms=timer.ElapsedMilliseconds,route=d.LastRoute});
                File.WriteAllText("bin/reports-turbo.txt",output.Text,Utf8);
            }
            var languages=new[]{"zh","en","fr","es"};
            var examples=new[]{"图书馆将在明天早上开放。","The library will open tomorrow morning.","La bibliothèque ouvrira demain matin.","La biblioteca abrirá mañana por la mañana."};
            for(int i=0;i<4;i++)for(int j=0;j<4;j++){
                if(i==j || !Turbo.Supports(languages[i],languages[j]))continue;
                input.Text=examples[i];
                from.SelectedIndex=i+1; to.SelectedIndex=j;
                await d.WarmTask;
                await d.Translate();
                Print(new{pair=languages[i]+"-"+languages[j],route=d.LastRoute,result=output.Text});
                Assert(!String.IsNullOrWhiteSpace(output.Text)&&d.LastRoute!=null,status.Text);
            }
            var token=new CancellationTokenSource();
            token.Cancel();
            using(var service=new Turbo()){
                try{service.Request("zh","en","你好",token.Token);throw new Exception("missed cancellation");}
                catch(OperationCanceledException){}
            }
        }
    }
}
