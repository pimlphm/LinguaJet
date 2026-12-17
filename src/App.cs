using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Web.Script.Serialization;
using System.Reflection;

namespace LinguaJet {
    internal sealed class Preferences {
        public int Language {get;set;}
        public int Speed {get;set;}
        public bool Fast {get;set;}
        public bool KeepHot {get;set;}
        public bool Outside {get;set;}
        public bool DoubleCopy {get;set;}
        public bool Live {get;set;}
        public string Local {get;set;}
        public Preferences(){ Outside=true; DoubleCopy=true; Live=true; Fast=true; Local=Profile.Small; }
        static string FileName {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinguaJet","preferences.json");}}
        public static Preferences Read(){
            try{
                var p=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(FileName));
                if(p.Language>=0 && p.Language<4 && !String.IsNullOrWhiteSpace(p.Local)) return p;
            }catch(Exception){}
            return new Preferences();
        }
        public void Save(){
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            File.WriteAllText(FileName,new JavaScriptSerializer().Serialize(this));
        }
    }
    internal sealed partial class Desktop {
        internal readonly Window View;
        readonly Preferences options;
        readonly Engine engine=new Engine();
        readonly Voice voice;
        readonly Turbo turbo=new Turbo();
        readonly DispatcherTimer expiry=new DispatcherTimer{Interval=TimeSpan.FromMinutes(2)};
        readonly DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        int generation,revision;
        bool gpuBusy;
        CheckBox Live {get{return C<CheckBox>("Live");}}
        bool hot;
        string hotRoute;
        internal Task WarmTask=Task.FromResult(0);
        internal bool FastReady {get{return hot && turbo.Running && hotRoute==ResolveSource(input.Text)+"-"+Target;}}
        internal string LastRoute;
        internal int LastWarnings;
        internal double LastComputeMs;
        readonly ComboBox from,to,locale;
        readonly TextBox input,output;
        readonly TextBlock status;
        readonly Button go;
        SelectionReader reader;
        CopyShortcut shortcut;
        readonly bool testing;
        CancellationTokenSource job;
        bool listening, closing, changing, settingsOpen;
        Profile profile;
        string[] models=new[]{Profile.DefaultModel,Profile.Small};
        string[] codes={"auto","zh","en","fr","es","de","ja","ko","it","pt","ru"};
        T C<T>(string name) where T:class {return (T)View.FindName(name);}
        Button B(string name){return C<Button>(name);}
        TextBlock T(string name){return C<TextBlock>(name);}
        string L(string terms){return terms.Split('|')[options.Language];}
        string Source {get{return codes[Math.Max(0,from.SelectedIndex)];}}
        string Target {get{return codes[Math.Max(0,to.SelectedIndex+1)];}}
        void Message(string s){s=Localized(s);status.Text=s;status.ToolTip=s;}
        TextBox playback;
        void AudioLabels(){
            foreach(var box in new[]{input,output}){
                string label=playback==box && voice.Speaking?
                    (voice.Paused?L("▷  继续|▷  Resume|▷  Reprendre|▷  Seguir"):L("Ⅱ  暂停|Ⅱ  Pause|Ⅱ  Pause|Ⅱ  Pausa")):
                    L("▷  朗读|▷  Listen|▷  Écouter|▷  Escuchar");
                B(box==input?"ReadIn":"ReadOut").Content=label;
            }
        }
        void Read(TextBox box){
            if(playback==box && voice.Speaking){voice.TogglePause();return;}
            playback=box;
            voice.Speak(box.SelectionLength==0?box.Text:box.SelectedText, box==input?Source:Target, options.Speed);
        }
        void Menu(TextBox box){
            var menu=new ContextMenu();
            var say=new MenuItem{Header=L("朗读选中文字|Read selection aloud|Lire la sélection|Leer selección"),FontWeight=FontWeights.SemiBold};
            menu.Items.Add(say);menu.Items.Add(new Separator());
            say.Click+=delegate{if(box.SelectionLength>0){playback=null;Read(box);}};
            if(box==input)menu.Items.Add(new MenuItem{Command=ApplicationCommands.Cut,CommandTarget=box});
            menu.Items.Add(new MenuItem{Command=ApplicationCommands.Copy,CommandTarget=box});
            if(box==input)menu.Items.Add(new MenuItem{Command=ApplicationCommands.Paste,CommandTarget=box});
            menu.Items.Add(new MenuItem{Command=ApplicationCommands.SelectAll,CommandTarget=box});
            menu.Opened+=delegate{
                say.Visibility=box.SelectionLength>0?Visibility.Visible:Visibility.Collapsed;
                ((Separator)menu.Items[1]).Visibility=say.Visibility;
            };
            box.ContextMenu=menu;
        }
        internal async void OnExternalText(string selected){await FromSelection(selected,false);}
        internal Task TranslateCopied(string text){return FromSelection(text,true);}
        internal bool AvailableForCopy(){return !closing && !settingsOpen && !listening && job==null && View.IsEnabled;}
        internal static int CopyTarget(string detected,string target,int current){
            return detected==target?(detected=="zh"?1:0):current;
        }
        async Task FromSelection(string selected,bool direct){
            if(closing||settingsOpen||String.IsNullOrWhiteSpace(selected))return;
            if(direct && (!AvailableForCopy() || selected.Length>FreshCopy.Limit))return;
            if(View.WindowState==WindowState.Minimized)View.WindowState=WindowState.Normal;
            if(!testing && !View.Activate() && !View.Topmost){
                View.Topmost=true;View.Topmost=false;
            }
            if(listening || job!=null){
                Message(L("请先结束当前任务，再重新划词。|Finish the current task first.|Terminez d’abord la tâche.|Termina la tarea actual."));return;
            }
            if(!direct && input.Text.Length>0 && input.Text!=selected &&
                MessageBox.Show(View,L("用选中文字替换当前原文？|Replace the current text with the selection?|Remplacer le texte par la sélection ?|¿Reemplazar el texto por la selección?"),
                    "LinguaJet",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            debounce.Stop();
            changing=true;
            try{
                if(input.Text!=selected){
                    if(direct){input.SelectAll();input.SelectedText=selected;input.Select(0,0);}
                    else input.Text=selected;
                }
                from.SelectedIndex=0;
                to.SelectedIndex=CopyTarget(Voice.GuessLanguage(selected),Target,to.SelectedIndex);
                ResetSnapshot();T("Progress").Text="";input.ScrollToHome();
            }finally{changing=false;}
            if(direct)input.Focus();
            TurboLabel();
            if(profile.Provider=="Ollama")await Translate(Live.IsChecked==true);
            else Message(L("请核对选区，点击翻译后将发送至 |Confirm translation to send to |Confirmez l’envoi vers |Confirma el envío a ")+new Uri(profile.Endpoint).Host);
        }
        void OnSelection(){
            if(shortcut!=null){shortcut.Dispose();shortcut=null;}
            if(options.DoubleCopy && !testing)try{
                shortcut=new CopyShortcut(TranslateCopied,AvailableForCopy);
                shortcut.Start();
            }catch(Exception){
                if(shortcut!=null)shortcut.Dispose();
                shortcut=null;
                Message(L("快捷键启用失败，请在设置中重新开启。|Cannot enable Ctrl+CC.|Raccourci indisponible.|Atajo no disponible."));
            }
            if(reader!=null){reader.Dispose();reader=null;}
            if(options.Outside)try{
                reader=new SelectionReader(s=>{playback=input;voice.Speak(s,"auto",options.Speed);},OnExternalText,options.Language);
                reader.Start();
            }catch(Exception){if(reader!=null)reader.Dispose();reader=null;Message("无法开启跨应用右键朗读，窗口内仍可用。");}
            var hints=new List<string>();
            if(shortcut!=null)hints.Add(L("Ctrl + C C  划词翻译|Ctrl + C C  Translate|Ctrl + C C  Traduire|Ctrl + C C  Traducir"));
            if(reader!=null)hints.Add(L("右键朗读|Right-click to listen|Lecture au clic droit|Leer con clic derecho"));
            T("SelectionState").Text=hints.Count>0?"●  "+String.Join("    ·    ",hints):"";
            T("SelectionState").ToolTip=shortcut!=null?L("选中文字，按住 Ctrl 连按两次 C，唤醒轻译。|Select text, hold Ctrl and press C twice.|Sélectionnez du texte et appuyez deux fois sur C avec Ctrl.|Selecciona texto y pulsa C dos veces con Ctrl."):"";
        }
        void Save(){try{options.Save();}catch(Exception){Message("设置仅在当前会话生效。");}}
        void Labels(){
            changing=true;
            int oldFrom=from.SelectedIndex, oldTo=to.SelectedIndex;
            var languages=new[]{
                "自动识别|Auto-detect|Automatique|Detectar idioma","简体中文|Chinese|Chinois|Chino","英语|English|Anglais|Inglés",
                "法语|French|Français|Francés","西班牙语|Spanish|Espagnol|Español","德语|German|Allemand|Alemán",
                "日语|Japanese|Japonais|Japonés","韩语|Korean|Coréen|Coreano","意大利语|Italian|Italien|Italiano",
                "葡萄牙语|Portuguese|Portugais|Portugués","俄语|Russian|Russe|Ruso"}.Select(x=>L(x)).ToArray();
            from.ItemsSource=languages;to.ItemsSource=languages.Skip(1).ToArray();
            from.SelectedIndex=oldFrom<0?0:oldFrom;
            to.SelectedIndex=oldTo<0?1:oldTo;
            B("Files").Content=L("翻译文件|Translate file|Traduire un fichier|Traducir archivo");
            B("Files").ToolTip=L("拖入 PDF 或 TXT，也可按 Ctrl + O|Drop a PDF or TXT, or press Ctrl + O|Déposez un PDF ou TXT, ou Ctrl + O|Suelta PDF o TXT, o pulsa Ctrl + O");
            B("Settings").Content=L("设置|Settings|Réglages|Ajustes");
            B("Swap").ToolTip=L("互换语言与译文|Swap languages|Inverser les langues|Intercambiar idiomas");
            AudioLabels();
            B("Erase").Content=L("清空|Clear|Effacer|Borrar");
            B("Copy").Content=L("复制译文|Copy|Copier|Copiar");

            T("HintIn").Text=L("输入、粘贴或口述原文…|Type, paste or dictate…|Écrivez, collez ou dictez…|Escribe, pega o dicta…");
            T("HintOut").Text=L("译文|Translation|Traduction|Traducción");
            AutomationProperties.SetName(input,T("HintIn").Text);
            AutomationProperties.SetName(output,T("HintOut").Text);
            AutomationProperties.SetName(from,L("原文语言|Source|Langue source|Idioma de origen"));
            AutomationProperties.SetName(to,L("目标语言|Target|Langue cible|Idioma de destino"));
            Live.Content=L("实时翻译|Live translation|Traduction en direct|Traducción en vivo");
            Live.ToolTip=profile.Provider=="Ollama"?L("停止输入约 0.3 秒后翻译最新原文|Translate after a short pause|Traduire après une pause|Traducir tras una pausa"):
                L("开启后会自动发送编辑内容至 |Send edits automatically to |Envoyer les modifications à |Enviar los cambios a ")+new Uri(profile.Endpoint).Host;
            MicLabel(); UpdateButton();
            Menu(input); Menu(output);
            Badge();
            changing=false;
        }
        bool CanAccelerate {get{return options.Fast && profile.Provider=="Ollama" && Turbo.Installed;}}
        string ResolveSource(string text){
            if(Source!="auto")return Source;
            if(String.IsNullOrWhiteSpace(text))return Target=="en"?"zh":"en";
            var sample=text.Substring(0,Math.Min(1200,text.Length));
            if(System.Text.RegularExpressions.Regex.IsMatch(sample,@"[\u3040-\u30ff\uac00-\ud7af\u0400-\u04ff]"))return "other";
            return Voice.GuessLanguage(text);
        }
        void TurboLabel(){
            var b=B("TurboMode");
            b.Visibility=Turbo.Installed && profile.Provider=="Ollama"?Visibility.Visible:Visibility.Collapsed;
            b.Content=CanAccelerate?L("极速|Fast|Rapide|Rápido"):L("学术|Academic|Académique|Académico");
            b.ToolTip=L("切换极速与学术翻译|Switch between fast and academic translation|Changer de mode de traduction|Cambiar modo de traducción");
            b.Background=CanAccelerate?Brushes.Teal:Brushes.White;
            b.Foreground=CanAccelerate?Brushes.White:Brushes.Teal;
            if(CanAccelerate){
                string src=ResolveSource(input.Text);
                bool ok=Turbo.Supports(src,Target);
                T("Backend").Text=ok?(hot && hotRoute==src+"-"+Target?"●  ":"")+src.ToUpperInvariant()+" → "+
                    (src!="en" && Target!="en"?"EN → ":"")+Target.ToUpperInvariant():"Ollama  ·  "+profile.Model;
                B("Badge").ToolTip=ok?"CTranslate2 · FP16 · "+L("快速草译，请核对数字和专名|Fast draft. Check names and numbers.|Vérifiez les noms et chiffres.|Revisa nombres y cifras."):profile.Model;
            }
        }
        void SetExpiry(){
            expiry.Stop();
            if(!options.KeepHot || !CanAccelerate || !hot)expiry.Start();
        }
        internal async Task Warm(){
            int id=++generation;
            expiry.Stop();
            hot=false;
            TurboLabel();
            if(!CanAccelerate || closing)return;
            string src=ResolveSource(input.Text),dst=Target;
            if(!Turbo.Supports(src,dst)){
                if(turbo.Running)SetExpiry();
                Message(L("此方向将使用 Ollama。|Ollama for this direction.|Traduction par Ollama.|Se usará Ollama."));
                return;
            }
            Message(L("准备中…|Getting ready…|Préparation…|Preparando…"));
            try{
                await Task.Run(()=>turbo.Request(src,dst,null,CancellationToken.None));
                if(id!=generation || closing || job!=null)return;
                if(src!=ResolveSource(input.Text) || dst!=Target){
                    await Warm();
                    return;
                }
                hotRoute=src+"-"+dst;hot=true;
                Message(L("拖入 PDF 或 TXT 即可翻译|Drop a PDF or TXT to translate|Déposez un PDF ou TXT à traduire|Suelta un PDF o TXT para traducir"));
            }catch(Exception){
                if(id!=generation || closing || job!=null)return;
                Message(L("请关闭极速模式重试。|Turn off Fast mode and retry.|Désactivez le mode rapide.|Desactiva el modo rápido."));
            }
            SetExpiry();TurboLabel();
        }
        void Badge(){
            bool local=profile.Provider=="Ollama";
            T("Backend").Text=(local?L("本地|Local|Local|Local"):profile.Provider)+"  ·  "+(profile.Provider=="DeepL"?new Uri(profile.Endpoint).Host:profile.Model);
            B("Badge").ToolTip=profile.Endpoint;
            B("Badge").Visibility=local?Visibility.Collapsed:Visibility.Visible;
            TurboLabel();
            Message(local?L("本机处理  ·  按需加载模型|On-device · Model loads on demand|Traitement local à la demande|Procesamiento local bajo demanda"):
                L("原文将发送至 |Text goes to |Texte envoyé à |Texto enviado a ")+new Uri(profile.Endpoint).Host);
        }
        void MicLabel(){B("Mic").Content=listening?L("结束听写|Finish|Terminer|Terminar"):L("语音输入   F6|Dictate   F6|Dicter   F6|Dictar   F6");}
        void Edited(bool force=false){
            if(changing || closing || fileBusy)return;
            ++revision;
            debounce.Stop();
            if(job!=null && !gpuBusy)job.Cancel();
            if(force || Live.IsChecked!=true || String.IsNullOrWhiteSpace(input.Text) || snapshot==null)ResetSnapshot();
            T("Progress").Text="";
            if(String.IsNullOrWhiteSpace(input.Text)){
                Message(T("HintIn").Text);
                return;
            }
            if(Live.IsChecked==true){
                Message(profile.Provider=="Ollama"?L("等待输入完成…|Waiting for input…|En attente…|Esperando…"):
                    L("自动发送至 |Auto-send to |Envoi automatique vers |Envío automático a ")+new Uri(profile.Endpoint).Host);
                debounce.Start();
            }
        }
        async void RunLive(object sender,EventArgs args){
            if(job!=null || listening || settingsOpen)return;
            debounce.Stop();
            if(closing || Live.IsChecked!=true || String.IsNullOrWhiteSpace(input.Text))return;
            if(Source=="auto" && ResolveSource(input.Text)==Target){
                changing=true;
                to.SelectedIndex=Target=="zh"?1:0;
                changing=false;
                TurboLabel();
            }
            await Translate(true);
        }
        void UpdateButton(){
            bool busy=job!=null;
            go.Content=busy?L("取消翻译|Cancel|Annuler|Cancelar"):L("翻译   Ctrl ↵|Translate   Ctrl ↵|Traduire   Ctrl ↵|Traducir   Ctrl ↵");
            foreach(string n in new[]{"Settings","Badge","Swap","TurboMode"})B(n).IsEnabled=!busy;
            locale.IsEnabled=!busy;
            input.IsReadOnly=fileBusy;
            B("Files").IsEnabled=!busy&&!listening;
            Live.IsEnabled=from.IsEnabled=to.IsEnabled=B("Erase").IsEnabled=!fileBusy;
            go.Visibility=busy||Live.IsChecked!=true?Visibility.Visible:Visibility.Collapsed;
            B("Mic").IsEnabled=!busy;
            go.IsEnabled=!listening;
        }
        internal Desktop(bool test=false, string testModel=null, bool keepHot=false, bool live=false){
            testing=test;
            options=test?new Preferences{Outside=false,DoubleCopy=false,Live=live,KeepHot=keepHot,Fast=testModel==Turbo.TestModel,Local=testModel??Profile.DefaultModel}:Preferences.Read();
            profile=new Profile{Model=options.Local};
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                View=(Window)XamlReader.Load(stream);
            from=C<ComboBox>("Source");to=C<ComboBox>("Target");locale=C<ComboBox>("Locale");
            input=C<TextBox>("Input");output=C<TextBox>("Output");go=B("Go");status=T("Status");
            voice=new Voice(Message,s=>T("Preview").Text=s, s=>{
                if(job!=null || closing)return;
                input.AppendText((input.Text.Length>0?" ":"")+s);input.CaretIndex=input.Text.Length;input.ScrollToEnd();
            },record=>{listening=record;MicLabel();UpdateButton();});
            voice.StateChanged+=AudioLabels;
            WireDocuments();
            locale.ItemsSource=new[]{"简体中文","English","Français","Español"};
            locale.SelectedIndex=options.Language;
            Live.IsChecked=options.Live;
            debounce.Tick+=RunLive;
            Live.Click+=delegate{
                if(profile.Provider=="Ollama"){
                    options.Live=Live.IsChecked==true;
                    if(!testing)Save();
                }
                UpdateButton();if(Live.IsChecked==true)Edited();
                else {debounce.Stop();snapshot=null;}
            };
            Labels();OnSelection();
            locale.SelectionChanged+=delegate{
                if(locale.SelectedIndex<0)return;options.Language=locale.SelectedIndex;Labels();OnSelection();if(!test)Save();
            };
            T("Count").Text="0";
            input.TextChanged+=delegate(object sender,TextChangedEventArgs e){
                debounce.Interval=TimeSpan.FromMilliseconds(e.Changes.Any(x=>x.AddedLength>=4000)?25:300);
                T("HintIn").Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                T("Count").Text=input.Text.Length.ToString("N0");
                if(input.Text.Length>=10000){
                    int count=0;foreach(char c in input.Text)if(c>='\u3400' && c<='\u4dbf' || c>='\u4e00' && c<='\u9fff')count++;
                    if(count>0)T("Count").Text=count.ToString("N0")+L(" 汉字| Han| Han| Han");
                }
                if(CanAccelerate && !changing && job==null){
                    TurboLabel();
                    if(FastReady)SetExpiry();
                    else if(input.Text.Length>0 && WarmTask.IsCompleted &&
                        Turbo.Supports(ResolveSource(input.Text),Target))WarmTask=Warm();
                }
                Edited();
                if(!changing && debounce.IsEnabled && debounce.Interval.TotalMilliseconds==25){
                    int edit=revision;
                    View.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{
                        if(revision==edit && debounce.IsEnabled)RunLive(null,EventArgs.Empty);
                    }));
                }
            };
            output.TextChanged+=delegate{ T("HintOut").Visibility=output.Text.Length==0?Visibility.Visible:Visibility.Collapsed; };
            SelectionChangedEventHandler reset=delegate{if(!changing){Edited(true);if(job==null && CanAccelerate)WarmTask=Warm();}};
            from.SelectionChanged+=reset;to.SelectionChanged+=reset;
            B("ReadIn").Click+=delegate{Read(input);};B("ReadOut").Click+=delegate{Read(output);};
            B("Mic").Click+=delegate{voice.ToggleMic(Source);};
            B("Erase").Click+=delegate{voice.Stop();input.Clear();input.IsUndoEnabled=false;input.IsUndoEnabled=true;output.Clear();T("Progress").Text="";engine.Clear();Badge();input.Focus();};
            B("Copy").Click+=delegate{
                if(output.Text.Length==0)return;
                try{Clipboard.SetText(output.Text);Message(L("译文已复制|Copied|Copié|Copiado"));}
                catch(Exception){Message("剪贴板忙，请重试。");}
            };
            B("Swap").Click+=delegate{
                snapshot=null;
                int previous=from.SelectedIndex;
                if(previous==0){
                    if(input.Text.Length==0){from.SelectedIndex=to.SelectedIndex+1;to.SelectedIndex=from.SelectedIndex==1?1:0;return;}
                    previous=Array.IndexOf(codes,Voice.GuessLanguage(input.Text));
                }
                if(previous==to.SelectedIndex+1){Message(L("请手动选择原文语言|Select the source language|Choisissez la langue source|Elige el idioma de origen"));return;}
                debounce.Stop();changing=true;
                from.SelectedIndex=to.SelectedIndex+1;to.SelectedIndex=previous-1;
                if(output.Text.Length>0){string old=input.Text;input.Text=output.Text;output.Text=old;}
                changing=false;T("Progress").Text="";if(CanAccelerate)WarmTask=Warm();
                if(output.Text.Length==0)Edited();
            };
            B("TurboMode").Click+=delegate{
                options.Fast=!options.Fast;
                if(!test)Save();
                generation++;expiry.Stop();hot=false;Badge();Edited(true);
                if(CanAccelerate)WarmTask=Warm();
                else turbo.Release();
            };
            expiry.Tick+=delegate{
                expiry.Stop(); if(job!=null || closing)return;
                generation++;turbo.Release();hot=false;TurboLabel();

            };
            B("Settings").Click+=delegate{Settings();}; B("Badge").Click+=delegate{Settings();};
            go.Click+=async delegate{await Translate();};
            View.PreviewKeyDown+=async (s,e)=>{
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control && !listening){
                    e.Handled=true;if(job==null) await Translate();
                }else if(e.Key==Key.Escape){debounce.Stop();if(job!=null)job.Cancel();voice.Stop();if(personal!=null)personal.Release();}
                else if(e.Key==Key.F6 && job==null && !e.IsRepeat){e.Handled=true;voice.ToggleMic(Source);}
            };
            View.Closed+=delegate{closing=true;generation++;revision++;debounce.Stop();expiry.Stop();if(job!=null)job.Cancel();turbo.Dispose();if(shortcut!=null)shortcut.Dispose();if(reader!=null)reader.Dispose();voice.Dispose();if(personal!=null)personal.Dispose();};
            if(testing){
                View.IsHitTestVisible=false;
                View.PreviewTextInput+=(s,e)=>e.Handled=true;
                View.PreviewKeyDown+=(s,e)=>e.Handled=true;
            }
            View.Loaded+=delegate{if(!testing)input.Focus();if(CanAccelerate)WarmTask=Warm();};
        }
        internal async Task Translate(bool automatic=false){
            var total=Stopwatch.StartNew();
            if(job!=null){job.Cancel();return;}
            debounce.Stop();
            int initial=revision;
            if(listening)return;
            var p=profile;
            p.From=Source;p.To=Target;
            string text=input.Text;
            if(String.IsNullOrWhiteSpace(text)){input.Focus();Message(T("HintIn").Text);return;}
            try{p.Validate();}catch(Exception ex){Message(ex.Message);return;}
            voice.Stop();
            string resolved=ResolveSource(text);
            bool useTurbo=CanAccelerate && Turbo.Supports(resolved,p.To);
            generation++;expiry.Stop();LastRoute=null;LastWarnings=0;LastComputeMs=0;
            using(var source=new CancellationTokenSource()){
                job=source;gpuBusy=useTurbo;UpdateButton();
                if(!automatic)ResetSnapshot();
                var buffer=new StringBuilder();
                var sync=new object();
                var watch=Stopwatch.StartNew();
                string current="";
                Action flush=delegate{
                    if(initial!=revision || closing)return;
                    string delta;
                    lock(sync){delta=buffer.ToString();buffer.Clear();}
                    if(delta.Length>0){
                        bool follow=output.SelectionLength==0 && output.VerticalOffset+output.ViewportHeight+40>=output.ExtentHeight;
                        output.AppendText(delta);if(follow)output.ScrollToEnd();
                    }
                };
                var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
                clock.Tick+=delegate{if(initial!=revision || closing)return;flush();T("Progress").Text=current+"   "+watch.Elapsed.TotalSeconds.ToString("F1")+" s";};
                clock.Start();
                Message((p.Provider=="Ollama"?L("正在本机翻译，首次加载可能需要几秒钟…|Translating locally…|Traduction locale…|Traduciendo localmente…"):new Uri(p.Endpoint).Host));
                try{
                    if(automatic){
                        await Revise(text,p,useTurbo,resolved,initial,source.Token,total);
                        return;
                    }
                    if(useTurbo){
                        Message(FastReady?L("翻译中…|Translating…|Traduction…|Traduciendo…"):L("正在加载本地极速模型…|Loading GPU model…|Chargement du modèle…|Cargando modelo…"));
                        var data=await Task.Run(()=>turbo.Request(resolved,p.To,text,source.Token));
                        source.Token.ThrowIfCancellationRequested();
                        if(initial!=revision || closing)return;
                        output.Text=data.text;
                        output.ScrollToHome();
                        hotRoute=resolved+"-"+p.To;hot=true;TurboLabel();
                        LastRoute=String.Join(" + ",data.route);
                        LastWarnings=data.warnings;
                        LastComputeMs=data.elapsed;
                        output.UpdateLayout();
                        T("Progress").Text=total.ElapsedMilliseconds+" ms";
                        Message(LastRoute+"  ·  "+data.counts[0][0]+L(" 段| segments| segments| segmentos")+
                            (data.warnings>0?L("  ·  部分数字写法有变化，请核对|  ·  Check numbers|  ·  Vérifiez les chiffres|  ·  Revisa cifras"):
                            L("  ·  草译完成，请核对专名|  ·  Draft complete|  ·  Brouillon terminé|  ·  Borrador listo")));
                        return;
                    }
                    if(p.Provider=="Ollama" && !await Task.Run(()=>Engine.LocalModels().Any(n=>n.Equals(p.Model,StringComparison.OrdinalIgnoreCase) || n.Equals(p.Model+":latest",StringComparison.OrdinalIgnoreCase))))
                        throw new IOException(L("本机未找到该模型，请点设置选择已下载的 Ollama 模型。|Choose an installed Ollama model in Settings.|Choisissez un modèle Ollama installé.|Elige un modelo local de Ollama en Ajustes."));
                    if(initial!=revision || closing)return;
                    var result=await Task.Run(()=>engine.Run(p,text,s=>{lock(sync)buffer.Append(s);},
                        (i,n)=>current=i+" / "+n,source.Token));
                    if(initial!=revision || closing)return;
                    flush();if(output.SelectionLength==0)output.ScrollToHome();
                    T("Progress").Text=result.Total+" ms";
                    Message(String.Format(L("已完成  ·  首字 {0} ms  ·  缓存 {1}/{2} 段|Done  ·  First text {0} ms  ·  Cache {1}/{2}|Terminé  ·  Début {0} ms  ·  Cache {1}/{2}|Listo  ·  Inicio {0} ms  ·  Caché {1}/{2}"),result.First,result.Hits,result.Segments));
                }catch(Exception ex){
                    if(initial!=revision || closing)return;
                    flush();
                    T("Progress").Text=L("未完成|Incomplete|Incomplet|Incompleto");
                    Message(source.IsCancellationRequested?L("翻译已取消|Canceled|Annulé|Cancelado"):
                        (ex is IOException||ex is ArgumentException?ex.Message:L("翻译失败，请检查设置和服务返回格式。|Check service settings and response format.|Vérifiez le service.|Verifica el servicio.")));
                }finally{
                    clock.Stop();job=null;gpuBusy=false;
                    if(!closing){
                        UpdateButton();
                        if(turbo.Running)SetExpiry();
                        else if(hot){hot=false;TurboLabel();}
                    }
                }
            }
        }
        void Settings(){
            var dlg=new Window{Owner=View,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=B("Settings").Content.ToString(),
                FontFamily=View.FontFamily,FontSize=14,Foreground=View.Foreground,Width=535,SizeToContent=SizeToContent.Height,
                ResizeMode=ResizeMode.NoResize,Background=Brushes.White,ShowInTaskbar=false};
            var stack=new StackPanel{Margin=new Thickness(24,8,24,24)};
            dlg.MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-40);
            dlg.Content=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Action<string> label=s=>stack.Children.Add(new TextBlock{Text=L(s),Margin=new Thickness(0,12,0,6),TextWrapping=TextWrapping.Wrap});
            label("翻译服务|Translation provider|Service de traduction|Servicio de traducción");
            var providers=new[]{"Ollama","OpenAI","DeepL"};
            var service=new ComboBox{ItemsSource=new[]{"Ollama  ·  "+L("本地模型|Local model|Modèle local|Modelo local"),"OpenAI-compatible  ·  Chat Completions","DeepL API  ·  Free / Pro"},SelectedIndex=Array.IndexOf(providers,profile.Provider)};
            stack.Children.Add(service);
            label("模型名称|Model name|Nom du modèle|Nombre del modelo");
            var model=new ComboBox{IsEditable=true,IsTextSearchEnabled=false};
            stack.Children.Add(model);
            label("API 基础地址|API base URL|URL de base|URL base");
            var url=new TextBox{Padding=new Thickness(6),FontFamily=new FontFamily("Segoe UI")};
            stack.Children.Add(url);
            label("API 密钥（仅本次运行）|API key (session only)|Clé API (cette session)|Clave API (solo esta sesión)");
            var key=new PasswordBox{Padding=new Thickness(6)};
            stack.Children.Add(key);
            var note=new TextBlock{Margin=new Thickness(0,8,0,0),FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Teal};
            stack.Children.Add(note);
            Action show=delegate{
                int i=service.SelectedIndex;
                bool same=profile.Provider==providers[i];
                model.ItemsSource=i==0?models:null;model.IsEnabled=i!=2;
                model.Text=same?profile.Model:(i==0?options.Local:"");
                url.IsEnabled=i!=0;
                url.Text=same?profile.Endpoint:new[]{"http://127.0.0.1:11434","https://api.openai.com/v1","https://api-free.deepl.com"}[i];
                key.IsEnabled=i!=0;key.Password=same?profile.Key:"";
                note.Text=i==0?L("1.8B 权重约 1.1 GB，9B 约 5.6 GB。首次翻译时加载。|On demand. 1.8B uses less memory than 9B.|À la demande. 1.8B est plus léger que 9B.|Bajo demanda. 1.8B usa menos memoria que 9B."):
                    L("外部接口默认手动发送。勾选“实时翻译”后自动发送编辑内容，可能计费。|Text is sent to this server. Restart returns to local mode.|Texte envoyé à ce serveur. Redémarrage en mode local.|El texto se envía a este servidor. Reinicio en modo local.");
            };
            service.SelectionChanged+=delegate{show();};show();
            url.TextChanged+=delegate{key.Clear();};
            dlg.Loaded+=async delegate{
                try{
                    var list=await Task.Run(()=>Engine.LocalModels());
                    if(list.Length==0)return;
                    models=list;
                    if(service.SelectedIndex==0){string prev=model.Text;model.ItemsSource=list;model.Text=prev;}
                }catch(Exception){if(service.SelectedIndex==0)note.Text=Localized("Ollama 未响应，可手动填写已安装的模型名称。");}
            };
            label("朗读语速    −5 … +5|Reading speed|Vitesse de lecture|Velocidad de lectura");
            var speed=new Slider{Minimum=-5,Maximum=5,TickFrequency=1,IsSnapToTickEnabled=true,Value=options.Speed,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft};
            stack.Children.Add(speed);
            var sound=new Button{Content=L("定制声音  ·  导入 WAV|Personal voice  ·  Import WAV|Voix personnalisée  ·  Importer WAV|Voz personalizada  ·  Importar WAV"),Margin=new Thickness(0,12,0,0),Style=(Style)View.FindResource(typeof(Button)),Foreground=Brushes.Teal,Background=Brushes.White};
            sound.Click+=delegate{AudioSettings(dlg);};
            stack.Children.Add(sound);
            var quick=new CheckBox{Content=L("Ctrl + C C  唤醒并翻译选中文字（按住 Ctrl 连按两次 C）|Ctrl + C C  Translate selection from any app|Ctrl + C C  Traduire le texte sélectionné|Ctrl + C C  Traducir el texto seleccionado"),IsChecked=options.DoubleCopy,Margin=new Thickness(0,14,0,0)};
            stack.Children.Add(quick);
            var outside=new CheckBox{Content=L("在其他应用中右键选区时，询问是否朗读|Offer reading on right-click in other apps|Proposer la lecture au clic droit dans les autres applis|Ofrecer lectura con clic derecho en otras aplicaciones"),IsChecked=options.Outside,Margin=new Thickness(0,14,0,16)};
            stack.Children.Add(outside);
            var keep=new CheckBox{Content=L("保持快速响应|Stay ready|Rester prêt|Mantener la respuesta rápida"),IsChecked=options.KeepHot,Margin=new Thickness(0,0,0,16)};
            if(Turbo.Installed)stack.Children.Add(keep);
            var save=new Button{Content=L("保存设置|Save|Enregistrer|Guardar"),Background=Brushes.Teal,Foreground=Brushes.White,Style=(Style)View.FindResource(typeof(Button)),IsDefault=true};
            stack.Children.Add(save);
            save.Click+=delegate{
                var temp=new Profile{Provider=providers[service.SelectedIndex],Model=model.Text.Trim(),Endpoint=url.Text.Trim().TrimEnd('/'),Key=key.Password.Trim()};
                try{temp.Validate();}catch(Exception e){note.Text=Localized(e.Message);return;}
                debounce.Stop();
                profile=temp;
                Live.IsChecked=profile.Provider=="Ollama" && options.Live;
                Live.ToolTip=profile.Provider=="Ollama"?L("停止输入约 0.3 秒后自动翻译|Translate after a short pause|Traduire après une pause|Traducir tras una pausa"):
                    L("开启后会自动发送编辑内容至 |Send edits automatically to |Envoyer les modifications à |Enviar los cambios a ")+new Uri(profile.Endpoint).Host;
                if(profile.Provider=="Ollama")options.Local=temp.Model;
                UpdateButton();
                options.Speed=(int)speed.Value;options.Outside=outside.IsChecked==true;options.DoubleCopy=quick.IsChecked==true;options.KeepHot=keep.IsChecked==true;
                engine.Clear();ResetSnapshot();T("Progress").Text="";Badge();OnSelection();Save();dlg.Close();
                if(CanAccelerate)WarmTask=Warm();else{generation++;expiry.Stop();hot=false;turbo.Release();}
            };
            dlg.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)dlg.Close();};
            settingsOpen=true;
            try{dlg.ShowDialog();}finally{settingsOpen=false;}
        }
    }

    class Program {
        [STAThread] static void Main(string[] args){
            bool created;
            using(var mutex=new Mutex(true,@"Local\LinguaJet.Desktop.1",out created)){
                if(!created){MessageBox.Show(new[]{"轻译已在运行，请从任务栏打开。","Open LinguaJet from the taskbar.","Ouvrez LinguaJet dans la barre des tâches.","Abre LinguaJet en la barra de tareas."}[Preferences.Read().Language],"LinguaJet");return;}
                RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                var application=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                try{
                    var desktop=new Desktop();
                    if(args.Contains("--minimized")){
                        desktop.View.ShowActivated=false;
                        desktop.View.WindowState=WindowState.Minimized;
                    }
                    application.Run(desktop.View);
                }
                catch(Exception error){MessageBox.Show(error.Message,"LinguaJet");}
            }
        }
    }
}