using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace LinguaJet {
    internal sealed partial class Desktop {
        // Edit a draft. Closing the dialog without saving leaves the active
        // language, current translation and remote sending policy unchanged.
        void Settings(){
            var dlg=new Window{
                Owner=View,Title=L("设置|Settings|Réglages|Ajustes"),ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
                Width=464,SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(360,SystemParameters.WorkArea.Height-48),
                Background=Brushes.White,Foreground=View.Foreground,FontFamily=View.FontFamily,FontSize=14
            };
            if(testing){dlg.Opacity=0;dlg.ShowActivated=false;dlg.IsHitTestVisible=false;}
            var shell=new DockPanel{Margin=new Thickness(24,16,24,20)};
            var stack=new StackPanel{Margin=new Thickness(0,0,6,0)};
            var footer=new StackPanel{Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);
            shell.Children.Add(footer);
            shell.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            dlg.Content=shell;
            var buttonStyle=(Style)View.FindResource(typeof(Button));
            Func<string,Control,StackPanel> field=(title,control)=>{
                var group=new StackPanel{Margin=new Thickness(0,0,0,12)};
                group.Children.Add(new Label{Target=control,Content=L(title),Foreground=View.Foreground,Padding=new Thickness(0,0,0,5)});
                control.MinHeight=33;
                control.VerticalContentAlignment=VerticalAlignment.Center;
                group.Children.Add(control);
                return group;
            };
            Func<string,bool,CheckBox> toggle=(title,on)=>new CheckBox{
                Content=new TextBlock{Text=L(title),TextWrapping=TextWrapping.Wrap},
                IsChecked=on,Margin=new Thickness(0,3,0,11),VerticalContentAlignment=VerticalAlignment.Center
            };
            Func<string,StackPanel,Expander> section=(title,body)=>{
                body.Margin=new Thickness(6,12,4,0);
                var header=new Expander{Header=L(title),Content=body,Padding=new Thickness(0,9,0,9),Foreground=View.Foreground};
                stack.Children.Add(new Border{Child=header,BorderThickness=new Thickness(0,1,0,0),
                    BorderBrush=new SolidColorBrush(Color.FromRgb(229,236,234)),Padding=new Thickness(0,7,0,7)});
                return header;
            };

            var language=new ComboBox{ItemsSource=locale.ItemsSource,SelectedIndex=locale.SelectedIndex,IsSynchronizedWithCurrentItem=false};
            stack.Children.Add(field("界面语言|Interface language|Langue de l’interface|Idioma de la interfaz",language));
            var live=toggle("实时翻译|Live translation|Traduction en direct|Traducción en vivo",Live.IsChecked==true);
            stack.Children.Add(live);
            var destination=new TextBlock{FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Teal,Margin=new Thickness(0,0,0,12)};
            stack.Children.Add(destination);
            var model=new ComboBox{IsEditable=true,IsTextSearchEnabled=false};
            var modelGroup=field("翻译模型|Translation model|Modèle de traduction|Modelo de traducción",model);
            stack.Children.Add(modelGroup);

            var backend=new StackPanel();
            var providers=new[]{"Ollama","OpenAI","DeepL"};
            var service=new ComboBox{ItemsSource=new[]{"Ollama  ·  "+L("本地|Local|Local|Local"),"OpenAI-compatible","DeepL API"},
                SelectedIndex=Array.IndexOf(providers,profile.Provider)};
            backend.Children.Add(field("翻译服务|Provider|Service|Servicio",service));
            var url=new TextBox{Padding=new Thickness(5,2,5,2)};
            var key=new PasswordBox{Padding=new Thickness(5,2,5,2)};
            var remote=new StackPanel();
            remote.Children.Add(field("API 地址|API base URL|URL de l’API|URL de la API",url));
            remote.Children.Add(field("密钥（本次运行）|API key (this session)|Clé API (cette session)|Clave API (esta sesión)",key));
            backend.Children.Add(remote);
            var keep=toggle("保持快速响应|Stay ready|Rester prêt|Mantener la respuesta rápida",options.KeepHot);
            backend.Children.Add(keep);
            var connection=section("服务与连接|Connection|Connexion|Conexión",backend);
            connection.IsExpanded=profile.Provider!="Ollama";

            var speech=new StackPanel();
            var speed=new Slider{Minimum=-5,Maximum=5,TickFrequency=1,IsSnapToTickEnabled=true,Value=options.Speed,
                AutoToolTipPlacement=AutoToolTipPlacement.TopLeft};
            speech.Children.Add(field("朗读语速|Reading speed|Vitesse de lecture|Velocidad de lectura",speed));
            var sound=new Button{Content=L("定制声音  ·  WAV|Personal voice  ·  WAV|Voix personnalisée  ·  WAV|Voz personalizada  ·  WAV"),
                Style=buttonStyle,Foreground=Brushes.Teal,Background=Brushes.White,HorizontalAlignment=HorizontalAlignment.Left};
            sound.Click+=delegate{AudioSettings(dlg);};
            speech.Children.Add(sound);
            var outside=toggle("右键朗读选中文字|Right-click to read a selection|Lecture de la sélection au clic droit|Leer la selección con el botón derecho",options.Outside);
            var quick=toggle("Ctrl + CC  划词翻译|Ctrl + CC  Translate selection|Ctrl + CC  Traduire la sélection|Ctrl + CC  Traducir selección",options.DoubleCopy);
            var gestures=new StackPanel();
            gestures.Children.Add(quick);gestures.Children.Add(outside);
            section("语音|Voice|Voix|Voz",speech);
            section("快捷操作|Shortcuts|Raccourcis|Atajos",gestures);

            var note=new TextBlock{Visibility=Visibility.Collapsed,FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Sienna,
                Margin=new Thickness(0,0,0,10)};
            var save=new Button{Content=L("保存|Save|Enregistrer|Guardar"),Background=Brushes.Teal,Foreground=Brushes.White,
                Style=buttonStyle,MinHeight=36,IsDefault=true};
            footer.Children.Add(note);footer.Children.Add(save);
            Action explain=delegate{
                Uri address;
                string host=Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out address) && !String.IsNullOrEmpty(address.Host)
                    ?address.Authority:L("所选服务|the selected server|ce service|el servidor elegido");
                destination.Text=String.Format(L("开启后，编辑内容将发送至 {0}，可能计费。|Live edits go to {0}. Charges may apply.|Les modifications seront envoyées à {0}. Des frais sont possibles.|Los cambios se enviarán a {0}. Puede haber cargos."),host);
            };
            Action show=delegate{
                int i=service.SelectedIndex;
                bool local=i==0,same=profile.Provider==providers[i];
                modelGroup.Visibility=i==2?Visibility.Collapsed:Visibility.Visible;
                keep.Visibility=local && Turbo.Installed?Visibility.Visible:Visibility.Collapsed;
                remote.Visibility=destination.Visibility=local?Visibility.Collapsed:Visibility.Visible;
                model.ItemsSource=local?models:null;
                model.Text=same?profile.Model:(local?options.Local:"");
                url.Text=same?profile.Endpoint:new[]{"http://127.0.0.1:11434","https://api.openai.com/v1","https://api-free.deepl.com"}[i];
                key.Password=same?profile.Key:"";
                live.IsChecked=local && options.Live;
                note.Visibility=Visibility.Collapsed;
                explain();
            };
            show();
            live.IsChecked=Live.IsChecked==true;
            service.SelectionChanged+=delegate{show();};
            url.TextChanged+=delegate{key.Clear();live.IsChecked=false;explain();};
            key.PasswordChanged+=delegate{if(service.SelectedIndex!=0)live.IsChecked=false;};
            model.AddHandler(TextBoxBase.TextChangedEvent,new TextChangedEventHandler(delegate{
                if(service.SelectedIndex!=0)live.IsChecked=false;
            }));
            dlg.Loaded+=async delegate{
                try{
                    var list=await Task.Run(()=>Engine.LocalModels());
                    if(!dlg.IsVisible || list.Length==0)return;
                    models=list;
                    if(service.SelectedIndex==0){string previous=model.Text;model.ItemsSource=list;model.Text=previous;}
                }catch(Exception){
                    if(dlg.IsVisible && service.SelectedIndex==0)
                        model.ToolTip=Localized("Ollama 未响应，可手动填写已安装的模型名称。");
                }
            };

            bool translateLocal=false;
            save.Click+=delegate{
                var next=new Profile{Provider=providers[service.SelectedIndex],Model=model.Text.Trim(),
                    Endpoint=url.Text.Trim().TrimEnd('/'),Key=key.Password.Trim()};
                try{next.Validate();}catch(ArgumentException e){
                    connection.IsExpanded=true;
                    note.Text=Localized(e.Message);note.Visibility=Visibility.Visible;return;
                }
                bool local=next.Provider=="Ollama";
                bool switched=next.Provider!=profile.Provider || next.Model!=profile.Model ||
                    next.Endpoint!=profile.Endpoint || next.Key!=profile.Key;
                bool automatic=live.IsChecked==true;
                bool languageChanged=locale.SelectedIndex!=language.SelectedIndex;
                bool hooksChanged=options.Outside!=(outside.IsChecked==true) || options.DoubleCopy!=(quick.IsChecked==true);
                translateLocal=local && automatic && (switched || Live.IsChecked!=true) && !String.IsNullOrWhiteSpace(input.Text);
                if(switched || !automatic || Live.IsChecked!=true)debounce.Stop();
                if(switched){
                    profile=next;
                    engine.Clear();ResetSnapshot();T("Progress").Text="";
                    generation++;expiry.Stop();hot=false;
                }
                Live.IsChecked=automatic;
                if(local){options.Local=next.Model;options.Live=automatic;}
                options.Speed=(int)speed.Value;options.Outside=outside.IsChecked==true;
                options.DoubleCopy=quick.IsChecked==true;options.KeepHot=keep.IsChecked==true;
                if(languageChanged)locale.SelectedIndex=language.SelectedIndex;
                else{
                    if(switched)Labels();
                    else UpdateButton();
                    if(hooksChanged)OnSelection();
                    if(!testing)Save();
                }
                if(switched){
                    if(CanAccelerate)WarmTask=Warm();
                    else turbo.Release();
                }else if(turbo.Running)SetExpiry();
                dlg.Close();
            };
            dlg.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)dlg.Close();};
            settingsOpen=true;
            try{dlg.ShowDialog();}finally{settingsOpen=false;}
            if(translateLocal && !closing)Edited();
        }
    }
}
