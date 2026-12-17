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
        static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject parent) where T:FrameworkElement {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var child=VisualTreeHelper.GetChild(parent,i);
                var element=child as T;
                if(element!=null && element.IsVisible)yield return element;
                foreach(var nested in Descendants<T>(child))yield return nested;
            }
        }
        static bool Fits(Window window,params string[] names){
            var view=(FrameworkElement)window.Content;
            double next=0;
            foreach(var name in names){
                var item=(FrameworkElement)window.FindName(name);
                if(!item.IsVisible)continue;
                var point=item.TranslatePoint(new Point(),view);
                if(item.ActualWidth<1 || point.X<next-1 || point.Y<0 || point.Y+item.ActualHeight>view.ActualHeight+1)return false;
                next=point.X+item.ActualWidth;
            }
            return next<=view.ActualWidth+1;
        }
        static void CompactDesktop(){
            var d=new Desktop(true,null,false,true);
            var w=d.View;
            w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;
            w.Width=w.MinWidth;w.Height=w.MinHeight;
            w.Show();w.UpdateLayout();
            try{
                Func<string,bool> shown=name=>((FrameworkElement)w.FindName(name)).IsVisible;
                var input=(TextBox)w.FindName("Input");
                var output=(TextBox)w.FindName("Output");
                var language=(ComboBox)w.FindName("Locale");
                string[] inactive={"Live","Locale","Copy","Erase","ReadIn","ReadOut","Go","Count","Notice","Progress"};
                Check(!inactive.Any(shown) && new[]{"HintIn","HintOut","Mic","Files","Swap","Settings"}.All(shown),
                    "automatic mode starts with a quiet workspace");
                foreach(int i in new[]{1,2,3,0}){
                    language.SelectedIndex=i;
                    input.Text="图书馆开门了。";w.UpdateLayout();
                    Check(shown("ReadIn") && shown("Erase") && !shown("Copy") && !shown("ReadOut") && !shown("HintIn"),
                        "only source tools appear for input "+i);
                    output.Text="The library is open.";w.UpdateLayout();
                    Check(shown("ReadOut") && shown("Copy") && !shown("HintOut") && !shown("Go") && !shown("Count"),
                        "result tools appear only after translation "+i);
                    Check(Fits(w,"Source","Swap","Target","TurboMode","Settings") &&
                        Fits(w,"ReadIn","Mic","Files","Erase","ReadOut","Copy"),"minimum width controls "+i);
                    input.Clear();w.UpdateLayout();
                    Check(!inactive.Any(shown) && shown("HintIn") && shown("HintOut"),"empty state restored "+i);
                }
                input.Text=new string('中',10000);w.UpdateLayout();
                Check(shown("Count") && Fits(w,"ReadIn","Mic","Files","Count","Erase"),"long document counter fits");
                input.Clear();
            }finally{w.Close();}
        }
        static void CheckSettings(Window owner){
            Exception failure=null;
            owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                Window dialog=null;
                try{
                    dialog=owner.OwnedWindows.Cast<Window>().Single();
                    dialog.UpdateLayout();
                    var sections=Descendants<Expander>(dialog).ToArray();
                    var language=Descendants<ComboBox>(dialog).Single(c=>!c.IsEditable);
                    var live=Descendants<CheckBox>(dialog).Single();
                    Check(sections.Length==3 && sections.All(s=>!s.IsExpanded) &&
                        Descendants<ComboBox>(dialog).Count()==2 && !Descendants<PasswordBox>(dialog).Any(),
                        "advanced settings collapsed and local key field hidden");
                    language.SelectedIndex=1;live.IsChecked=true;
                    var save=Descendants<Button>(dialog).Single(b=>b.IsDefault);
                    save.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }catch(Exception ex){failure=ex;}
                finally{if(dialog!=null && dialog.IsVisible)dialog.Close();}
            }));
            ((Button)owner.FindName("Settings")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if(failure!=null)throw failure;
            Check(((ComboBox)owner.FindName("Locale")).SelectedIndex==1 && ((CheckBox)owner.FindName("Live")).IsChecked==true
                && !((Button)owner.FindName("Go")).IsVisible,"language and live options applied");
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
            if(!args.Contains("live"))CheckSettings(w);
            w.Close();CompactDesktop();app.Shutdown();
        }
    }
}
