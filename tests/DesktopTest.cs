using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using System.Linq;

namespace LinguaJet {
    static class DesktopTest {
        static void Check(bool ok,string test){
            if(!ok)throw new Exception(test);
            Console.WriteLine("PASS "+test);
        }
        [STAThread]
        static void Main(string[] args){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desktop(true,args.Contains("live")?Profile.Small:null);
            var w=d.View;
            w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;
            w.Show();w.UpdateLayout();
            var box=(TextBox)w.FindName("Input");
            var result=(TextBox)w.FindName("Output");
            var locale=(ComboBox)w.FindName("Locale");
            var target=(ComboBox)w.FindName("Target");
            var source=(ComboBox)w.FindName("Source");
            Check(source.SelectedIndex==0 && target.SelectedIndex==1,"auto -> English");
            Check(result.IsReadOnly && !result.IsUndoEnabled,"read-only result");
            Check(box.ActualWidth>250 && box.ActualHeight>160,"both editors have room");
            foreach(int i in new[]{1,2,3,0}){
                locale.SelectedIndex=i;w.UpdateLayout();
                Check(source.Items.Count==11 && target.Items.Count==10,"language list "+i);
            }
            box.Text="今天天气很好。";box.Select(2,4);
            box.ContextMenu.PlacementTarget=box;
            box.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            Check(((MenuItem)box.ContextMenu.Items[0]).Visibility==Visibility.Visible && box.SelectedText=="天气很好","read selected only");
            box.Select(0,0);box.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            Check(((MenuItem)box.ContextMenu.Items[0]).Visibility==Visibility.Collapsed,"no selection no read prompt");
            result.Text="The weather is nice today.";
            ((Button)w.FindName("Swap")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(box.Text=="The weather is nice today." && result.Text=="今天天气很好。" && target.SelectedIndex==0 && source.SelectedIndex==2,"swap both panes");
            if(args.Contains("render")){
                w.UpdateLayout();
                var view=(FrameworkElement)w.Content;
                var image=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                image.Render(view);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                using(var file=File.Create("bin/layout.png"))encoder.Save(file);
            }
            ((Button)w.FindName("Erase")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(box.Text=="" && result.Text=="","clear all");
            if(args.Contains("live")){
                Console.OutputEncoding=new System.Text.UTF8Encoding(false);
                Check(Engine.LocalModels().Contains(Profile.Small),"Ollama model picker");
                var frame=new DispatcherFrame();
                Exception failure=null;
                w.Dispatcher.BeginInvoke(new Action(async delegate{
                    try{
                        var series=new[]{new[]{"请在周五之前发送报告。","fr","vendredi"},new[]{"La biblioteca abre mañana.","en","library"},
                            new[]{"The library is closed today.","es","biblioteca"},new[]{"Le train est arrivé.","zh","车"}};
                        foreach(var row in series){
                            source.SelectedIndex=0;
                            target.SelectedIndex=Array.IndexOf(new[]{"zh","en","fr","es"},row[1]);
                            box.Text=row[0];
                            var elapsed=System.Diagnostics.Stopwatch.StartNew();await d.Translate();
                            Console.WriteLine("{0} {1} ms {2} [{3}]",row[1],elapsed.ElapsedMilliseconds,result.Text,((TextBlock)w.FindName("Status")).Text);
                            Check(result.Text.ToLowerInvariant().Contains(row[2]),"visible "+row[1]+" translation");
                            var prior=result.Text;
                            await d.Translate();
                            Check(result.Text==prior && ((TextBlock)w.FindName("Status")).Text.Contains("1/1"),"cached result");
                        }
                    }catch(Exception ex){failure=ex;}finally{frame.Continue=false;}
                }));
                Dispatcher.PushFrame(frame);if(failure!=null)throw failure;
            }
            w.Close();app.Shutdown();
        }
    }
}
