using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LinguaJet {
    // Render real desktop controls after translation. No clipboard, global
    // hooks, saved preferences, prewritten translations or image overlays.
    static class Showcase {
        const string Poem = "离离原上草，\r\n一岁一枯荣。\r\n野火烧不尽，\r\n春风吹又生。";
        const string Prose = "学而时习之，不亦说乎？\r\n有朋自远方来，不亦乐乎？\r\n人不知而不愠，不亦君子乎？";
        const string Song = "Le dernier train traverse la nuit.\r\nJe garde le soleil dans ma poche.\r\nSi tu te perds, écoute la mer.\r\nElle connaît le chemin du retour.";
        // Original worked example, steady one-dimensional conduction.
        // Ling, Moebs and Sanny, University Physics Volume 2, section 1.6.
        // https://openstax.org/books/university-physics-volume-2/pages/1-6-mechanisms-of-heat-transfer
        const string Academic = "摘要\r\n本文研究保温层厚度对稳态热流密度的影响。" +
            "根据傅里叶定律 [1]，一维导热模型为 q = kΔT/L。\r\n" +
            "当导热系数为 0.04 W/(m·K)、温差为 20 K 时，将厚度从 40 mm 增至 80 mm，" +
            "热流密度由 20 W/m² 降至 10 W/m²。\r\n[1] Ling et al. (2016), University Physics, Vol. 2, §1.6.";

        static async Task Capture(Window window,string name){
            var root=(FrameworkElement)window.Content;
            window.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            root.UpdateLayout();
            // The hidden host is transparent. Its opaque client area is the
            // visual being captured, at double resolution for high-DPI displays.
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(2*root.ActualWidth),
                (int)Math.Ceiling(2*root.ActualHeight),192,192,PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine("docs",name+".png")))png.Save(file);
        }

        static async Task Example(Desktop d,int locale,int from,string source,string name){
            var w=d.View;
            var input=(TextBox)w.FindName("Input");
            var output=(TextBox)w.FindName("Output");
            var progress=(TextBlock)w.FindName("Progress");
            var status=(TextBlock)w.FindName("Status");
            bool large=name=="volume";
            bool academic=name=="academic";
            // Submit poetry and classical prose as complete passages so
            // the local model can use context across line breaks.
            bool live=large||academic||name=="song";
            ((CheckBox)w.FindName("Live")).IsChecked=live;
            w.Width=large||academic?1170:1050;
            w.Height=academic?705:large?610:555;
            input.Clear();
            ((ComboBox)w.FindName("Locale")).SelectedIndex=locale;
            ((ComboBox)w.FindName("Source")).SelectedIndex=from;
            ((ComboBox)w.FindName("Target")).SelectedIndex=1;
            await d.WarmTask;
            var started=Stopwatch.StartNew();
            input.Text=source;
            if(!live)await d.Translate();
            while((progress.Text.Length==0 || !d.AvailableForCopy()) && started.ElapsedMilliseconds<90000)
                await Task.Delay(15);
            if(input.Text!=source || output.Text.Length==0 || !progress.Text.EndsWith(" ms") || !d.AvailableForCopy())
                throw new InvalidOperationException(name+" failed: "+status.Text);
            Console.WriteLine(name+" "+progress.Text+" "+status.Text);
            input.ScrollToHome();
            output.ScrollToHome();
            if(!large){
                Console.WriteLine(output.Text);
                await Capture(w,name);
                return;
            }
            var lines=Regex.Split(output.Text,@"\r?\n");
            if(d.LastRoute!="zh-en" || lines.Length!=source.Split('\n').Length ||
               lines.Any(String.IsNullOrWhiteSpace) || output.Text.Length<150000)
                throw new InvalidOperationException("Incomplete volume output");
            await Capture(w,"volume-start");
            input.ScrollToEnd();
            output.ScrollToEnd();
            await Capture(w,"volume-end");
            if(input.VerticalOffset==0 || output.VerticalOffset==0)
                throw new InvalidOperationException("The editors did not scroll");
        }

        static async Task Run(string model){
            var d=new Desktop(true,model,false,true);
            var w=d.View;
            w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            w.Show();w.UpdateLayout();
            try {
                await d.WarmTask;
                if(model==Profile.Small){
                    await Example(d,0,1,Poem,"poem");
                    await Example(d,3,1,Prose,"prose");
                    await Example(d,0,1,Academic,"academic");
                    return;
                }
                if(!d.FastReady)throw new InvalidOperationException("GPU worker did not start.");
                // Use the same rotation as VolumeTest round 8 for travel excerpts.
                string[] rows=File.ReadAllLines(".local/eval/large-zh.txt",Encoding.UTF8);
                const int offset=7*251;
                string source=String.Join("\r\n",rows.Skip(offset).Concat(rows.Take(offset)));
                if(Regex.Matches(source,@"[\u3400-\u4dbf\u4e00-\u9fff]").Count!=100000)
                    throw new InvalidOperationException("Run tests/speed100.py first.");
                await Example(d,1,1,source,"volume");
                await Example(d,2,3,Song,"song");
            }finally{w.Close();}
        }

        [STAThread]static int Main(string[] args){
            Console.OutputEncoding=new UTF8Encoding(false);
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var frame=new DispatcherFrame();
            int rc=1;
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                try{
                    Directory.CreateDirectory("docs");
                    if(!args.Contains("--academic-only"))await Run(Turbo.TestModel);
                    await Run(Profile.Small);
                    rc=0;
                }
                catch(Exception ex){Console.Error.WriteLine(ex);}
                finally{frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);
            app.Shutdown();
            return rc;
        }
    }
}
