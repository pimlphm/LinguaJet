using System;
using System.Text;
using System.Linq;
using System.Threading;
using System.IO;
using System.Text.RegularExpressions;
using System.Diagnostics;

namespace LinguaJet {
    static class Benchmark {
        static string Sample(){
            string[] places={"河西","南山","西港","滨海","东岸","湖心","北城","山脚","林间","桥头","峡谷","新城","河口"};
            string[] events={"传感器读数恢复正常","水位比昨天略低","气温在午后回升","一辆列车提前到达","风力逐渐减弱","天空开始放晴","两台设备需要检修","空气湿度明显上升","地面仍有积水","备用电源已接通","系统已恢复运行"};
            string[] tasks={"复查记录","联系值班人员","在日落前核对数据","清理通道","检查供电线路","及时发布通知","提前准备好工具","确认最后一班车的时间","更新地图","把报告交给下一班同事","查看现场情况","通知附近的居民","重新测量","拍照存档","填写检查表","打开通风设备","等候下一次观测"};
            var sb=new StringBuilder();
            for(int i=0;sb.Length<10000;i++)
                sb.AppendFormat("第{0}次观测时，{1}站的工作人员发现{2}，于是决定{3}。\n",i+1,places[i%places.Length],events[i%events.Length],tasks[i%tasks.Length]);
            return sb.ToString(0,9999)+"。";
        }
        static void Print(Stats s){
            Console.WriteLine("first_ms={0} total_ms={1} segments={2} hits={3} requests={4} tokens={5} length={6} text={7}",s.First,s.Total,s.Segments,s.Hits,s.Requests,s.Tokens,s.Text.Length,s.Text.Substring(0,Math.Min(140,s.Text.Length)));
        }
        public static void Main(string[] args){
            Console.OutputEncoding=new UTF8Encoding(false);
            if(args.Contains("fixture")){
                File.WriteAllText("bin/benchmark-input.txt",Sample(),new UTF8Encoding(false));
                return;
            }
            var p=new Profile();
            if(args.Contains("small"))p.Model=Profile.Small;
            Console.WriteLine(DateTime.Now.ToString("s")+"  "+p.Model);
            var engine=new Engine();
            var ct=CancellationToken.None;
            if(args.Contains("long")){
                var sample=Sample();
                Console.WriteLine("input={0} unique segments={1}",sample.Length,Engine.Split(sample,460).Distinct().Count());
                File.WriteAllText("benchmark-input.txt",sample);
                var watch=Stopwatch.StartNew();
                using(var log=new StreamWriter("benchmark-output.txt",false,Encoding.UTF8)){
                    var s=engine.Run(p,sample,delta=>{log.Write(delta);},(i,n)=>{log.Flush();Console.WriteLine("segment={0}/{1} elapsed={2}",i,n,watch.ElapsedMilliseconds);},ct);
                    Print(s);
                    var again=engine.Run(p,sample,null,null,ct);Print(again);
                    if(again.Text!=s.Text || s.Hits!=0 || again.Requests>0)throw new Exception("cache mismatch");
                    var words="first second third fourth fifth sixth seventh eighth ninth tenth eleventh twelfth".Split(' ');
                    var ordinals=Regex.Matches(s.Text,@"\b(?<n>\d+)(?:st|nd|rd|th) observation|\b(?<w>"+String.Join("|",words)+") observation",RegexOptions.IgnoreCase);
                    var ids=ordinals.Cast<Match>().Select(m=>m.Groups["n"].Success?Int32.Parse(m.Groups["n"].Value):1+Array.IndexOf(words,m.Groups["w"].Value.ToLowerInvariant()));
                    Console.WriteLine("Ordered observation IDs 1..258: "+ids.SequenceEqual(Enumerable.Range(1,258))+" (other phrasings need manual review)");
                }
            }else if(args.Contains("cancel")){
                using(var stop=new CancellationTokenSource()){
                    var w=Stopwatch.StartNew();
                    try {engine.Run(p,Sample(),delta=>stop.Cancel(),null,stop.Token);throw new Exception("did not cancel");}
                    catch(OperationCanceledException){Console.WriteLine("cancel_ok_ms="+w.ElapsedMilliseconds);}
                }
            }else{
                foreach(var pair in new[]{new[]{"en","风从河面吹来，小船慢慢离开了码头。"},new[]{"zh","The meeting starts at nine tomorrow morning."},new[]{"fr","请在周五之前发送报告。"},new[]{"es","The library closes at six in the evening."}}) {
                    p.To=pair[0];
                    Print(engine.Run(p,pair[1],null,null,ct));
                    Print(engine.Run(p,pair[1],null,null,ct));
                }
            }
        }
    }
}
