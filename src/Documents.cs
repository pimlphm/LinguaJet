using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace LinguaJet {
    internal sealed class DocumentResult {
        public int Pages,Warnings,Ocr,Numbers,Blocks;
        public string Path,From,To;
    }
    internal sealed partial class Desktop {
        bool fileBusy;
        static bool Accepts(string path){
            string ext=Path.GetExtension(path).ToLowerInvariant();
            return ext==".pdf"||ext==".txt";
        }
        static string FileFrom(IDataObject handle){
            var files=handle.GetData(DataFormats.FileDrop,false) as string[];
            return files!=null && files.Length==1 && Accepts(files[0]) ? files[0]:null;
        }
        void WireDocuments(){
            View.AllowDrop=true;
            DragEventHandler drag=(s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;e.Effects=AvailableForCopy() && FileFrom(e.Data)!=null?DragDropEffects.Copy:DragDropEffects.None;
            };
            View.PreviewDragEnter+=drag;View.PreviewDragOver+=drag;
            View.PreviewDrop+=async (s,e)=>{
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                e.Handled=true;
                string file=FileFrom(e.Data);
                if(file!=null && AvailableForCopy())await Import(file);
            };
            B("Files").Click+=async delegate{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="PDF / TXT|*.pdf;*.txt",CheckFileExists=true,Multiselect=false};
                if(picker.ShowDialog(View)==true && AvailableForCopy())await Import(picker.FileName);
            };
            View.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control && AvailableForCopy() && !e.IsRepeat){
                    e.Handled=true;B("Files").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
        }
        string Problem(string code){
            switch(code){
                case "dependency":return L("请先安装 PDF 组件|Install PDF support first|Installez le module PDF|Instala el módulo PDF")+"  ·  setup-pdf.ps1";
                case "encrypted": case "signed":return L("请选择无密码、无签名的副本|Use an unsigned, unencrypted copy|Utilisez une copie sans protection ni signature|Usa una copia sin firma ni cifrado");
                case "ocr":return L("扫描件需要 OCR 组件|Scans require OCR|OCR requis pour les scans|Se necesita OCR para escaneos")+"  ·  setup-pdf.ps1 -Ocr";
                case "no_text":return L("未识别出文字|No readable text|Aucun texte lisible|Sin texto legible");
                case "invalid":return L("请选择有效的 PDF 或 UTF-8 文本|Choose a valid PDF or UTF-8 text file|Choisissez un PDF ou du texte UTF-8|Elige un PDF o texto UTF-8 válido");
                case "output":return L("无法保存，请检查目录权限和空间|Check folder permissions and free space|Vérifiez l’espace et les droits du dossier|Comprueba el espacio y los permisos");
                default:return L("文件翻译未完成，请检查模型、语言和原文件|Check the model, language and file|Vérifiez le modèle, la langue et le fichier|Comprueba el modelo, idioma y archivo");
            }
        }
        async Task Import(string path){
            if(!AvailableForCopy())return;
            if(profile.Provider!="Ollama" && MessageBox.Show(View,L("将整份文件的文字发送到以下地址进行翻译？可能计费。|Send all extracted text to this service? Charges may apply.|Envoyer tout le texte à ce service potentiellement payant ?|¿Enviar el texto completo a este servicio? Puede tener un coste.")+"\n"+new Uri(profile.Endpoint).Host,
                "LinguaJet",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var clock=Stopwatch.StartNew();
            try{
                var result=await TranslateFile(path);
                if(closing)return;
                string report=String.Format(L("已另存  ·  {0:F2} 秒|Saved  ·  {0:F2} s|Enregistré  ·  {0:F2} s|Guardado  ·  {0:F2} s"),clock.Elapsed.TotalSeconds)
                    +"  ·  "+result.From+" → "+result.To;
                if(result.Warnings>0 || result.Numbers>0)
                    report+="\n"+L("请检查排版、OCR 和数字|Review layout, OCR and numbers|Vérifiez la mise en page, l’OCR et les chiffres|Revisa el diseño, OCR y cifras")+" ("+(result.Warnings+result.Numbers)+")";
                Message(Path.GetFileName(result.Path));
                MessageBox.Show(View,report+"\n\n"+result.Path,"LinguaJet",MessageBoxButton.OK,MessageBoxImage.Information);
            }catch(OperationCanceledException){if(!closing)Message(L("已取消|Canceled|Annulé|Cancelado"));}
            catch(Exception ex){
                if(closing)return;
                string why=Problem(ex is DecoderFallbackException?"invalid":ex is UnauthorizedAccessException?"output":ex.Message);
                Message(why);MessageBox.Show(View,why,"LinguaJet",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        internal async Task<DocumentResult> TranslateFile(string path){
            if(!AvailableForCopy()||!Accepts(path))throw new InvalidOperationException();
            var p=new Profile{Provider=profile.Provider,Endpoint=profile.Endpoint,Key=profile.Key,Model=profile.Model,From=Source,To=Target};
            p.Validate();
            var local=CanAccelerate;
            path=Path.GetFullPath(path);
            string ext=Path.GetExtension(path);
            string root=Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path));
            string tmp=Path.Combine(Path.GetDirectoryName(path),"."+Guid.NewGuid().ToString("N")+ext);
            var data=new DocumentResult{To=p.To};
            using(var cancel=new CancellationTokenSource()){
                var token=cancel.Token;
                fileBusy=true;job=cancel;generation++;
                voice.Stop();expiry.Stop();debounce.Stop();UpdateButton();
                Message(Path.GetFileName(path));T("Progress").Text="…";
                Action<int,int> update=(i,n)=>View.Dispatcher.BeginInvoke(new Action(delegate{
                    if(!closing && job==cancel)T("Progress").Text=i+" / "+n;
                }));
                try{
                    await Task.Run(()=>{
                        Func<string,string> run=text=>{
                            token.ThrowIfCancellationRequested();
                            if(String.IsNullOrWhiteSpace(text))return text;
                            if(data.From==null){
                                data.From=p.From=="auto"?Voice.GuessLanguage(text):p.From;
                                if(data.From==p.To && p.From=="auto")data.To=p.To=p.To=="zh"?"en":"zh";
                            }
                            if(local && Turbo.Supports(data.From,p.To)){
                                var ret=turbo.Request(data.From,p.To,text,token);
                                data.Numbers+=ret.warnings;
                                return ret.text;
                            }
                            return engine.Run(p,text,null,null,token).Text;
                        };
                        if(ext.Equals(".pdf",StringComparison.OrdinalIgnoreCase)){
                            Func<string[],string[]> batch=rows=>{
                                data.Blocks+=rows.Length;
                                if(local){
                                    string detected=data.From??(p.From=="auto"?Voice.GuessLanguage(String.Join("\n",rows)):p.From);
                                    string dst=(detected==p.To && p.From=="auto")?(p.To=="zh"?"en":"zh"):p.To;
                                    if(Turbo.Supports(detected,dst)){
                                        var parts=run(String.Join("\n",rows)).Split('\n');
                                        if(parts.Length==rows.Length)return parts;
                                        throw new InvalidDataException("translation");
                                    }
                                }
                                return rows.Select(run).ToArray();
                            };
                            PdfPipe.Run(path,tmp,p.From,p.To,batch,()=>p.To,update,token,out data.Pages,out data.Warnings,out data.Ocr);
                        }else{
                            using(var reader=new StreamReader(path,new UTF8Encoding(false,true),true))
                            using(var writer=new StreamWriter(new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false))){
                                var buf=new char[160000];
                                string carry="";
                                for(;;){
                                    token.ThrowIfCancellationRequested();
                                    int n=reader.ReadBlock(buf,0,buf.Length);
                                    string text=carry+new string(buf,0,n);
                                    if(text.Length==0)break;
                                    int cut=text.Length;
                                    if(!reader.EndOfStream){
                                        int stop=text.LastIndexOf('\n');
                                        if(stop>text.Length/2)cut=stop+1;
                                        if(Char.IsHighSurrogate(text[cut-1])||text[cut-1]=='\r')cut--;
                                    }
                                    carry=text.Substring(cut);
                                    writer.Write(run(text.Substring(0,cut)));
                                    data.Blocks++;
                                    update((int)(100.0*reader.BaseStream.Position/Math.Max(1,reader.BaseStream.Length)),100);
                                }
                            }
                            if(data.From==null)throw new InvalidDataException("no_text");
                        }
                        token.ThrowIfCancellationRequested();
                        string stem=root+"."+data.To;
                        string target=stem+ext;
                        for(int i=2;File.Exists(target);i++)target=stem+" ("+i+")"+ext;
                        try{File.Move(tmp,target);}catch(IOException){throw new InvalidDataException("output");}
                        data.Path=target;
                    });
                    return data;
                }finally{
                    try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
                    fileBusy=false;job=null;
                    if(!closing){
                        T("Progress").Text="";UpdateButton();
                        if(turbo.Running)SetExpiry();
                    }
                }
            }
        }
    }
}
