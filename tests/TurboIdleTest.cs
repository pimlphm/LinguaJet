using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LinguaJet {
    // Standalone idle lifecycle test. Wait for the actual production timer.
    static class TurboIdleTest {
        [STAThread] public static int Main(string[] args){
            bool pin=Array.IndexOf(args,"--pin")>=0;
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desktop(true,Turbo.TestModel,pin);
            var w=d.View;
            w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            var frame=new DispatcherFrame(); int rc=1;
            w.Show();w.UpdateLayout();
            w.Dispatcher.BeginInvoke(new Action(async delegate{
                try{
                    var status=(TextBlock)w.FindName("Status");
                    await d.WarmTask;
                    if(!d.FastReady)throw new Exception(status.Text);
                    var input=(TextBox)w.FindName("Input");
                    var output=(TextBox)w.FindName("Output");
                    input.Text="午后，小船缓缓离开码头。\r\n船上有 23 名乘客。";
                    await d.Translate();
                    if(d.LastRoute!="zh-en")throw new Exception(status.Text);
                    Console.WriteLine(output.Text);
                    w.UpdateLayout();
                    var view=(FrameworkElement)w.Content;
                    var image=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                    image.Render(view);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                    using(var file=File.Create(pin?"bin/gpu-pin.png":"bin/gpu.png"))encoder.Save(file);
                    Console.WriteLine("Idle start: "+DateTime.Now.ToString("s"));
                    await Task.Delay(122000);
                    if(pin){
                        if(!d.FastReady)throw new Exception("Pin expired: "+status.Text);
                        Console.WriteLine("Still warm: "+DateTime.Now.ToString("s"));
                    }else{
                        if(d.FastReady || !status.Text.Contains("显存已释放"))throw new Exception(status.Text);
                        Console.WriteLine("Released: "+DateTime.Now.ToString("s"));
                    }
                    input.Text="图书馆将在明天早上开放。";
                    await d.WarmTask;
                    if(!d.FastReady)throw new Exception(status.Text);
                    await d.Translate();
                    if(!output.Text.ToLowerInvariant().Contains("library"))throw new Exception(status.Text);
                    Console.WriteLine("Next translation: "+output.Text);
                    rc=0;
                }catch(Exception ex){Console.Error.WriteLine(ex);}
                finally{w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);app.Shutdown();return rc;
        }
    }
}
