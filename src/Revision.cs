using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Threading;
using System.Diagnostics;
using System.Threading.Tasks;

namespace LinguaJet {
    // One committed bilingual snapshot per window. Each row owns its preceding
    // whitespace. Matching uses both ends, so repeated sentences keep their order.
    sealed class Revision {
        internal sealed class Unit {
            public string Before, Text, Value;

        }
        static readonly Regex Sentence = new Regex(@"(?:[。！？!?]+[”’」』»""]*|(?<!\d)\.(?=\s+[A-ZÀ-Ý]|$)|[\r\n]+)",RegexOptions.Compiled);
        internal readonly List<Unit> Rows=new List<Unit>();
        internal string Key, Rendered, Tail;
        internal int Left, Right;
        internal Revision(string raw,string key,string dst,Revision old){
            Key=key;
            int last=0,cut=0;
            Action<int> add=end=>{
                int a=cut,b=end;
                cut=end;
                while(a<b && Char.IsWhiteSpace(raw[a]))a++;
                while(b>a && Char.IsWhiteSpace(raw[b-1]))b--;
                if(a==b)return;
                string sep=raw.Substring(last,a-last);
                if(last>0 && sep.Length==0 && dst!="zh" && dst!="ja")sep=" ";
                Rows.Add(new Unit{Before=sep,Text=raw.Substring(a,b-a)});
                last=b;
            };
            foreach(Match m in Sentence.Matches(raw))add(m.Index+m.Length);
            add(raw.Length);
            Tail=raw.Substring(last);
            Right=Rows.Count;
            if(old==null || old.Key!=Key)return;
            int back=old.Rows.Count;
            while(Left<Right && Left<back && Rows[Left].Text==old.Rows[Left].Text){
                Rows[Left].Value=old.Rows[Left].Value;Left++;
            }
            while(Right>Left && back>Left && Rows[Right-1].Text==old.Rows[back-1].Text)
                Rows[--Right].Value=old.Rows[--back].Value;
            // Multiple disjoint edits in the same typing burst.
            if(Left>0 || Right<Rows.Count){
                var pool=new Dictionary<string,string>();
                for(int j=Left;j<back;j++)pool[old.Rows[j].Text]=old.Rows[j].Value;
                for(int j=Left;j<Right;j++)pool.TryGetValue(Rows[j].Text,out Rows[j].Value);
            }
        }
        internal void Render(){
            var b=new StringBuilder();
            foreach(var r in Rows){b.Append(r.Before);b.Append(r.Value);}
            Rendered=b.Append(Tail).ToString();
        }
        public static void Apply(TextBox box,string next){
            string old=box.Text;
            if(old==next)return;
            if(old.Length==0){box.Text=next;return;}
            int a=0,n=Math.Min(old.Length,next.Length),tail=0;
            while(a<n && old[a]==next[a])a++;
            if(a>0 && (Char.IsHighSurrogate(old[a-1])||old[a-1]=='\r'))a--;
            while(tail<n-a && old[old.Length-tail-1]==next[next.Length-tail-1])tail++;
            if(tail>0 && (Char.IsLowSurrogate(next[next.Length-tail])||next[next.Length-tail]=='\n'))tail--;
            if(a==0 && tail==0){box.Text=next;box.ScrollToHome();return;}
            int start=box.SelectionStart, length=box.SelectionLength;
            double offset=box.VerticalOffset;
            int end=old.Length-tail;
            box.BeginChange();
            try{
                box.Select(a,end-a);
                box.SelectedText=next.Substring(a,next.Length-tail-a);
                if(start>=end)start+=next.Length-old.Length;
                else if(start+length>a){start=a;length=0;}
                box.Select(Math.Min(start,box.Text.Length),length);
            }finally{box.EndChange();}
            box.ScrollToVerticalOffset(offset);
        }
    }

    internal sealed partial class Desktop {
        Revision snapshot;
        internal int LastChanged;
        void ResetSnapshot(){snapshot=null;output.Clear();}
        // UI invokes this only for automatic edits. Full manual requests always
        // re-run the model. No result reuse crosses language or provider changes.
        async Task Revise(string text,Profile p,bool fast,string src,int version,CancellationToken token,Stopwatch timer){
            string id=(fast?"fast":"regular")+":"+p.Provider+":"+p.Model+":"+p.Endpoint+":"+p.From+":"+src+":"+p.To;
            var old=snapshot;
            int changed=0,warn=0;
            double compute=0;
            string route=null;

            var plan=await Task.Run(()=>{
                var doc=new Revision(text,id,p.To,old);
                var work=doc.Rows.Where(r=>r.Value==null).ToArray();
                changed=work.Length;

                if(fast){
                    // Newlines preserve the association between independent sentences.
                    for(int i=0;i<work.Length;){
                        int j=i, budget=0;
                        while(j<work.Length && budget+work[j].Text.Length<=200000)
                            budget+=work[j++].Text.Length+1;
                        if(j==i)throw new ArgumentException("Text too long.");
                        string request=String.Join("\n",work.Skip(i).Take(j-i).Select(r=>r.Text));
                        var result=turbo.Request(src,p.To,request,token);
                        route=String.Join(" + ",result.route);
                        string[] parts=result.text.Split('\n');
                        if(parts.Length!=j-i || parts.Any(String.IsNullOrWhiteSpace))
                            throw new System.IO.IOException("Incomplete translation.");
                        compute+=result.elapsed;warn+=result.warnings;
                        foreach(var s in parts)work[i++].Value=s.TrimEnd('\r');
                    }
                }else{
                    foreach(var row in work){
                        token.ThrowIfCancellationRequested();
                        row.Value=engine.Run(p,row.Text,null,null,token).Text.Trim();
                        if(row.Value.Length==0)throw new System.IO.IOException("Incomplete translation.");
                    }
                }
                doc.Render();
                return doc;
            });
            token.ThrowIfCancellationRequested();
            if(closing || version!=revision)return;
            Revision.Apply(output,plan.Rendered);
            snapshot=plan;LastWarnings=warn;LastComputeMs=compute;LastChanged=changed;
            if(fast){
                hotRoute=src+"-"+p.To;hot=true;TurboLabel();
                LastRoute=route??(src=="en"||p.To=="en"?hotRoute:src+"-en + en-"+p.To);
            }
            output.UpdateLayout();
            T("Progress").Text=timer.ElapsedMilliseconds+" ms";
            Message(String.Format(L("更新 {0} / {1} 句|Updated {0} of {1} sentences|{0} phrases sur {1} mises à jour|{0} de {1} frases actualizadas"),changed,plan.Rows.Count)
                +(warn>0?L("  ·  请核对数字|  ·  Check numbers|  ·  Vérifiez les chiffres|  ·  Revisa cifras"):""));
        }
    }
}
