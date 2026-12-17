using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace LinguaJet {
    // No synthetic key input and no access to the system clipboard. The
    // listener registration is real. The two-copy data source is isolated.
    static class ShortcutTest {
        static int checks;
        static readonly IntPtr A=new IntPtr(12),B=new IntPtr(15);
        const int C=CopyGesture.C;
        static void Check(bool success,string message){
            if(!success)throw new Exception(message);
            Console.WriteLine("PASS "+message);checks++;
        }
        static bool Tap(CopyGesture g,uint tick,IntPtr window,uint seq,bool ctrl=true,bool other=false){
            bool result=g.Feed(C,false,ctrl,other,tick,window,seq);
            g.Feed(C,true,ctrl,other,tick+15,window,seq);
            return result;
        }
        static void Events(){
            var g=new CopyGesture();
            Check(!Tap(g,20,A,10),"single copy");
            Check(Tap(g,620,A,12) && g.Baseline==10,"600 ms inclusive, first counter retained");
            Check(!Tap(g,800,A,14),"third tap ignored");
            Check(!Tap(g,1400,A,16) && Tap(g,1700,A,18),"new double copy after cooldown");
            g=new CopyGesture();
            Check(!Tap(g,1,A,4) && !Tap(g,602,A,6),"expired after 600 ms");
            Check(!Tap(g,650,B,7),"same foreground window required");
            g=new CopyGesture();
            Check(!g.Feed(C,false,true,false,1,A,2) && !g.Feed(C,false,true,false,200,A,3),"holding C is one press");
            g=new CopyGesture();Tap(g,1,A,4);
            Check(!Tap(g,54,A,5,false),"plain C");
            Tap(g,60,A,5);Check(!Tap(g,80,A,7,true,true),"shift/alt/windows modifier");
            Tap(g,90,A,8);g.Feed(0x56,false,true,false,100,A,9);
            Check(!Tap(g,110,A,10),"intervening key");
            g=new CopyGesture();Tap(g,1,A,12);g.Feed(0x11,true,false,false,45,A,13);
            g.Feed(0x11,false,true,false,99,A,13);
            Check(Tap(g,135,A,13),"two complete Ctrl+C strokes");
            g=new CopyGesture();Tap(g,uint.MaxValue-220,A,20);
            Check(Tap(g,32,A,23),"message clock wraparound");
            g=new CopyGesture();
            Check(!Tap(g,1,IntPtr.Zero,4) && !Tap(g,44,IntPtr.Zero,5),"missing foreground");
            var json=new JavaScriptSerializer();
            Check(json.Deserialize<Preferences>("{\"Outside\":false}").DoubleCopy,"existing preferences default on");
            Check(!json.Deserialize<Preferences>(json.Serialize(new Preferences{DoubleCopy=false})).DoubleCopy,"disable persists independently");
            Check(Desktop.CopyTarget("en","en",1)==0 && Desktop.CopyTarget("zh","zh",0)==1,"English / Chinese toggle");
            Check(Desktop.CopyTarget("fr","es",3)==3 && Desktop.CopyTarget("es","es",3)==0,"honor target unless identical");
        }
        [StructLayout(LayoutKind.Sequential)] struct Device{public ushort Page,Usage;public uint Flags;public IntPtr Window;}
        [DllImport("user32.dll")]static extern uint GetRegisteredRawInputDevices([Out] Device[] data,ref uint count,uint size);
        static bool Registered(ushort usage){
            uint size=(uint)Marshal.SizeOf(typeof(Device)),count=0;
            GetRegisteredRawInputDevices(null,ref count,size);
            if(count==0)return false;
            Device[] list=new Device[count];
            if(GetRegisteredRawInputDevices(list,ref count,size)==uint.MaxValue)throw new Exception("device query failed");
            return list.Any(x=>x.Page==1 && x.Usage==usage && x.Window!=IntPtr.Zero);
        }
        static async Task Trial(Desktop d,bool live){
            var view=d.View;
            var input=(TextBox)view.FindName("Input");var output=(TextBox)view.FindName("Output");
            uint seq=7;IntPtr front=A;int reads=0,delivered=0;bool active=true;
            string payload="图书馆将在明天早上开放。";
            var clip=new FreshCopy(()=>front,()=>seq,p=>{reads++;return payload;});
            using(var mouse=new SelectionReader(x=>{}))
            using(var listener=new CopyShortcut(x=>Task.FromResult(0),()=>false,clip)){
                mouse.Start();listener.Start();listener.Start();
                Check(Registered(2)&&Registered(6),"Windows raw keyboard and mouse registrations coexist");
                listener.Dispose();
                Check(!Registered(6) && Registered(2),"turning off Ctrl+CC leaves mouse registered");
            }
            Check(!Registered(2),"mouse unregister");
            Check(clip.TryRead(A,7)==null && reads==0,"unchanged clipboard never read");
            Check(clip.TryRead(B,6)==null && reads==0,"other foreground never read");
            Check(clip.TryRead(A,0)==null && reads==0,"missing counter");
            Check(new FreshCopy(()=>A,()=>seq,p=>{seq++;return payload;}).TryRead(A,1)==null,"write during read");
            Check(new FreshCopy(()=>front,()=>seq,p=>{front=B;return payload;}).TryRead(A,1)==null,"foreground change during read");
            front=A;
            foreach(string bad in new[]{null," \r\n",new string('X',200001)}){
                Check(new FreshCopy(()=>front,()=>seq,p=>bad).TryRead(A,1)==null,"ignore missing, blank or overlong text");
            }
            var device=new CopyShortcut(s=>{delivered++;return d.TranslateCopied(s);},()=>active&&d.AvailableForCopy(),clip);
            using(device){
                active=false;await device.Deliver(A,4);
                Check(delivered==0&&reads==0,"disabled shortcut");
                active=true;
                var pending=device.Deliver(A,4);front=B;await pending;front=A;
                Check(delivered==0&&reads==0,"abort when focus moves");
                await device.Deliver(A,seq);
                Check(delivered==0&&reads==0,"stale clipboard times out");
                var profile=(Profile)typeof(Desktop).GetField("profile",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(d);
                if(live){
                    await d.WarmTask;Check(d.FastReady,"GPU ready");
                }else{
                    profile.Provider="OpenAI";profile.Endpoint="https://example.invalid/v1";
                }
                view.WindowState=WindowState.Minimized;
                input.Text="保留这段之前的原文。";
                var g=new CopyGesture();
                Tap(g,10,A,seq);Check(Tap(g,220,A,seq),"two distinct C presses");
                var timer=Stopwatch.StartNew();
                pending=device.Deliver(A,g.Baseline);
                await Task.Delay(55);seq++;
                await pending;view.UpdateLayout();
                Check(delivered==1 && reads==1 && input.Text==payload,"late copy accepted once and replaces prior draft");
                Check(view.WindowState==WindowState.Normal,"restored minimized window");
                if(live){
                    Console.WriteLine("Ctrl+CC fixture to window: "+timer.ElapsedMilliseconds+" ms. "+output.Text);
                    Check(d.LastRoute=="zh-en"&&output.Text.ToLowerInvariant().Contains("library"),"automatic local translation");
                    payload="The library will open tomorrow morning.";seq++;
                    await device.Deliver(A,seq-1);
                    Check(d.LastRoute=="en-zh" && output.Text.Contains("图书馆"),"reverse direction on next gesture");
                }else{
                    Check(output.Text=="" && ((TextBlock)view.FindName("Status")).Text.Contains("example.invalid"),"remote preview requires explicit send");
                    input.Undo();Check(input.Text=="保留这段之前的原文。","undo restores prior draft");
                }
                int prior=delivered;
                pending=device.Deliver(A,1);device.Dispose();await pending;
                Check(prior==delivered,"disposal cancels in-flight gesture");
            }
        }
        [STAThread]public static int Main(string[] args){
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            bool live=args.Contains("--gpu");
            var d=new Desktop(true,live?Turbo.TestModel:null);
            var w=d.View;w.Opacity=0;w.ShowActivated=false;w.ShowInTaskbar=false;
            var frame=new DispatcherFrame();int rc=1;
            w.Show();w.UpdateLayout();
            w.Dispatcher.BeginInvoke(new Action(async delegate{
                try{Events();await Trial(d,live);Console.WriteLine("ShortcutTest: "+checks+" passed");rc=0;}
                catch(Exception e){Console.Error.WriteLine(e);}
                finally{w.Close();frame.Continue=false;}
            }));
            Dispatcher.PushFrame(frame);app.Shutdown();return rc;
        }
    }
}
