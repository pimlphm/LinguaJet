using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;

namespace LinguaJet {
    // Local, session-only reference audio. The translation provider never
    // sees the sample, transcript or generated audio.
    internal sealed class VoiceProfile : IDisposable {
        static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice-model");
        static readonly string Exe=Path.Combine(Root,"Scripts","python.exe");
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        readonly string sample,transcript;
        readonly object state=new object(),serial=new object();
        readonly Timer idle;
        bool closed;
        Process worker;
        public sealed class AudioReply {
            public bool ok {get;set;}
            public string wav {get;set;}
        }
        public static bool Installed {get{return File.Exists(Exe) && File.Exists(Path.Combine(Root,"voice_worker.py"));}}
        public VoiceProfile(string path,string text){
            using(var clip=File.OpenRead(path)){
                if(clip.Length<44 || clip.Length>20*1024*1024)throw new InvalidDataException();
                var r=new BinaryReader(clip);
                if(r.ReadUInt32()!=0x46464952 || r.ReadUInt32()>clip.Length-8 || r.ReadUInt32()!=0x45564157)
                    throw new InvalidDataException();
                clip.Position=0;
                sample=Convert.ToBase64String(r.ReadBytes((int)clip.Length));
            }
            transcript=text.Trim();
            idle=new Timer(s=>Release(),null,Timeout.Infinite,Timeout.Infinite);
        }
        public void Release(){
            lock(state){
                var p=worker;worker=null;
                if(p==null)return;
                try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                p.Dispose();
            }
        }
        public void Dispose(){lock(state){closed=true;idle.Dispose();Release();}}
        public byte[] Synthesize(string text,string language,int rate){
            lock(serial){
                Process p;
                lock(state){
                    if(closed)throw new ObjectDisposedException("voice");
                    idle.Change(240000,Timeout.Infinite);
                    if(worker==null || worker.HasExited){
                        Release();
                        var info=new ProcessStartInfo(Exe,"-I -B -X utf8 -u voice_worker.py"){
                            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Root,
                            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                            StandardOutputEncoding=Utf8
                        };
                        info.EnvironmentVariables["HF_HUB_OFFLINE"]="1";
                        info.EnvironmentVariables["TRANSFORMERS_OFFLINE"]="1";
                        worker=Process.Start(info);
                        worker.BeginErrorReadLine();
                    }
                    p=worker;
                }
                try{
                    var json=new JavaScriptSerializer{MaxJsonLength=64*1024*1024};
                    var packet=Utf8.GetBytes(json.Serialize(new{text=text,language=language,rate=rate,audio=sample,transcript=transcript})+"\n");
                    var channel=p.StandardInput.BaseStream;
                    channel.Write(packet,0,packet.Length);channel.Flush();
                    string line=p.StandardOutput.ReadLine();
                    if(line==null)throw new IOException();
                    var result=json.Deserialize<AudioReply>(line);
                    if(result==null||!result.ok||String.IsNullOrEmpty(result.wav))throw new InvalidDataException();
                    return Convert.FromBase64String(result.wav);
                }catch{Release();throw;}
                finally{lock(state){if(!closed)idle.Change(60000,Timeout.Infinite);}}
            }
        }
    }

    internal sealed partial class Desktop {
        VoiceProfile personal;
        void AudioSettings(Window owner){
            var win=new Window{Owner=owner,Title=L("定制声音|Personal voice|Voix personnalisée|Voz personalizada"),
                Width=465,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ResizeMode=ResizeMode.NoResize,Background=Brushes.White,FontSize=14,FontFamily=View.FontFamily,ShowInTaskbar=false};
            var list=new StackPanel{Margin=new Thickness(22)};
            win.Content=list;
            var details=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=L("选择 1–30 秒清晰的 WAV 录音。可填入录音原文，让模型参考语气和节奏。仅本次运行有效。|Choose a clear 1–30 s WAV. A matching transcript helps reproduce the delivery. Session only.|Choisissez un WAV de 1 à 30 s. La transcription aide à reproduire le rythme. Session en cours uniquement.|Elige un WAV de 1 a 30 s. La transcripción ayuda a reproducir la entonación. Solo esta sesión.")};
            list.Children.Add(details);
            string path=null;
            var choose=new Button{Content=L("选择录音|Choose recording|Choisir un fichier|Elegir audio"),Margin=new Thickness(0,12,0,8),Padding=new Thickness(6)};
            var words=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=80,MaxLength=1200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6)};
            var confirm=new CheckBox{Content=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=L("我有权使用这份录音和声音进行语音合成。|I have permission to synthesize this voice using this recording.|J’ai le droit de synthétiser cette voix avec cet enregistrement.|Tengo permiso para sintetizar esta voz con esta grabación.")},Margin=new Thickness(0,12,0,10)};
            var note=new TextBlock{Foreground=Brushes.Teal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
            var use=new Button{IsEnabled=false,Content=L("使用定制声音|Use personal voice|Utiliser cette voix|Usar esta voz"),Padding=new Thickness(10,6,10,6)};
            var reset=new Button{Content=L("恢复系统声音|Reset to system|Voix du système|Voz del sistema"),Margin=new Thickness(0,0,8,0),Padding=new Thickness(10,6,10,6)};
            var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            if(!VoiceProfile.Installed)note.Text=L("请先安装可选组件|Install optional support|Installez le module|Instala el módulo")+"  ·  setup-voice.ps1";
            Action enable=delegate{use.IsEnabled=path!=null && confirm.IsChecked==true && VoiceProfile.Installed;};
            confirm.Click+=delegate{enable();};
            choose.Click+=delegate{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="WAV|*.wav"};
                if(picker.ShowDialog(win)!=true)return;
                path=picker.FileName;choose.Content=Path.GetFileName(path);
                confirm.IsChecked=false;enable();
            };
            Action<VoiceProfile> install=preset=>{
                voice.Stop();
                if(personal!=null)personal.Dispose();
                personal=preset;
                voice.CustomWave=null;
                if(preset!=null)voice.CustomWave=preset.Synthesize;
                win.Close();
            };
            use.Click+=delegate{
                if(!use.IsEnabled)return;
                try{install(new VoiceProfile(path,words.Text));}
                catch(Exception){note.Text=L("请选择有效的 WAV（最大 20 MB）|Use a valid WAV up to 20 MB|WAV valide de 20 Mo maximum|WAV válido de hasta 20 MB");}
            };
            reset.Click+=delegate{install(null);};
            bar.Children.Add(reset);bar.Children.Add(use);
            foreach(var control in new UIElement[]{choose,words,confirm,note,bar})list.Children.Add(control);
            win.ShowDialog();
        }
    }
}
