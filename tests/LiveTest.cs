using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LinguaJet {
    // Exercise the real WPF events and local GPU using only private test text.
    // No Translate calls, key injection, active window or system clipboard.
    static class LiveTest {
        static int passed;
        static void Check(bool ok,string name){
            if(!ok)throw new Exception(name);
            Console.WriteLine("PASS "+name);passed++;
        }
        static async Task Until(Func<bool> ready,TextBlock status,string label){
            var timer=Stopwatch.StartNew();
            while(!ready()){
                if(timer.ElapsedMilliseconds>15000)
                    throw new TimeoutException(label+" ("+status.Text+")");
                await Task.Delay(15);
            }
        }
        static string Article(){
            var s=new StringBuilder();
            for(int i=1;i<=420;++i)
                s.Append("第").Append(i).Append("次测量显示，河岸附近的气温下降，工作人员将再次检查仪器。\r\n");
            return s.ToString();
        }
        static async Task Exercise(Desktop d){
            Window w=d.View;
            var left=(TextBox)w.FindName("Input");
            var right=(TextBox)w.FindName("Output");
            var target=(ComboBox)w.FindName("Target");
            var status=(TextBlock)w.FindName("Status");
            const string zh="图书馆将在明天早上开放。";
            const string en="The library will open tomorrow morning.";
            var updates=new List<string>();
            right.TextChanged+=delegate{
                if(!String.IsNullOrWhiteSpace(right.Text))updates.Add(right.Text);
            };
            Func<bool> running=()=>!d.AvailableForCopy();
            Func<bool> english=()=>!running() && d.LastRoute=="zh-en" &&
                right.Text.IndexOf("library",StringComparison.OrdinalIgnoreCase)>=0;
            await d.WarmTask;
            Check(d.FastReady && !running(),"ready for automatic local translation");

            // Total typing time exceeds one debounce interval, each gap is shorter.
            foreach(string part in new[]{"图书","图书馆将","图书馆将在明天","图书馆将在明天早上"}){
                left.Text=part;await Task.Delay(100);
                Check(updates.Count==0 && !running(),"no intermediate request while typing");
            }
            var timer=Stopwatch.StartNew();
            left.Text=zh;
            await Until(english,status,"input alone must trigger translation");
            Console.WriteLine("Final edit to English result: "+timer.ElapsedMilliseconds+" ms");
            Check(updates.Count==1 && right.Text.ToLowerInvariant().Contains("tomorrow"),"one result after final keystroke");

            target.SelectedIndex=2;
            await Until(()=>!running() && d.LastRoute=="zh-en + en-fr" &&
                right.Text.ToLowerInvariant().Contains("biblioth"),status,"switch to French");
            Check(right.Text.ToLowerInvariant().Contains("demain"),"target change retranslated unchanged text");
            target.SelectedIndex=1;
            await Until(english,status,"switch back to English");
            Check(left.Text==zh,"changing languages preserved the original");

            string article=Article();
            left.Text=article;
            await Until(running,status,"long translation started");
            Check(!left.IsReadOnly && left.IsEnabled,"input remains editable during inference");
            updates.Clear();
            left.Text="新的一天。";
            await Task.Delay(50);
            left.Text=zh;
            await Until(english,status,"latest revision wins");
            await Task.Delay(450);
            Check(left.Text==zh && updates.Count==0 && d.LastChanged==0 && english() && right.Text.Length<150,
                  "reverting a mid-flight edit keeps the last correct result without a redraw");

            left.Text=article;
            await Until(running,status,"second long translation started");
            updates.Clear();left.Clear();
            Check(right.Text.Length==0,"clearing input clears output immediately");
            await Until(()=>!running(),status,"cancelled job finished");
            await Task.Delay(450);
            Check(right.Text.Length==0 && updates.Count==0,"cleared text stays clear after cancellation");
            left.Text=zh;await Task.Delay(60);left.Clear();
            await Task.Delay(480);
            Check(!running() && updates.Count==0 && right.Text.Length==0,"clear cancels pending debounce");
            target.SelectedIndex=0;left.Text=en;
            await Until(()=>!running() && d.LastRoute=="en-zh" && right.Text.Contains("图书馆"),status,"English to Chinese");
            Check(right.Text.Contains("明天"),"automatic translation resumes after clearing");

            target.SelectedIndex=1;
            string first="学生们正在图书馆里读书。",middle="明天会下雨。",last="火车将在晚上到达。";
            left.Text=first+middle+last;
            await Until(()=>!running() && d.LastRoute=="zh-en" && d.LastChanged==3,status,"three initial units");
            string initial=right.Text;
            int removed=0;
            right.TextChanged+=delegate(object sender,TextChangedEventArgs e){
                foreach(var c in e.Changes)removed=Math.Max(removed,c.RemovedLength);
            };
            left.Select(first.Length,middle.Length);left.SelectedText="明天会下雪。";
            Check(right.Text==initial,"unchanged sentences stay visible while editing");
            await Until(()=>!running() && d.LastChanged==1 && right.Text!=initial,status,"one changed unit");
            Check(removed<initial.Length && right.Text.StartsWith(initial.Substring(0,10)) && right.Text.EndsWith(initial.Substring(initial.Length-9)),
                "patch retained both surrounding translated sentences");
            string changed=right.Text;
            left.Text=first+"\r\n"+"明天会下雪。"+last;
            await Until(()=>!running() && d.LastChanged==0 && right.Text.Contains("\n"),status,"move a line break");
            Check(d.LastComputeMs==0,"layout-only edits need no model call");
            left.Text=first+last;
            await Until(()=>!running() && right.Text.Length<changed.Length-2 && !right.Text.Contains("\n"),status,"delete one sentence");
            Check(d.LastChanged==0,"deletion needs no model call");
            left.Text=first+middle+last;
            await Until(()=>!running() && d.LastChanged==1 && right.Text.Length>=initial.Length-4,status,"insert one sentence");
            Check(right.Text==initial,"insertion translates only the new sentence");
            left.Text=first+middle.TrimEnd('。')+last;
            await Until(()=>!running() && right.Text!=initial,status,"merge at punctuation");
            Check(d.LastChanged==1,"punctuation updates one merged unit");
        }
        [STAThread]public static int Main(){
            Console.OutputEncoding=new UTF8Encoding(false);
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desktop(true,Turbo.TestModel,false,true);
            Window w=d.View;
            w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            var frame=new DispatcherFrame();int rc=1;
            w.Show();w.UpdateLayout();
            w.Dispatcher.BeginInvoke(new Action(async delegate{
                try{await Exercise(d);Console.WriteLine("LiveTest: "+passed+" passed");rc=0;}
                catch(Exception ex){Console.Error.WriteLine(ex);}
                finally{w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);app.Shutdown();return rc;
        }
    }
}
