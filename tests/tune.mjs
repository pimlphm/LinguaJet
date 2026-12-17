// Run with Node 20+ after importing linguajet-hymt:1.8b. Does not make remote requests.
// The first request warms the runner. Measure each configuration with new local translations.
import {performance} from 'node:perf_hooks';
import {createHash} from 'node:crypto';
const model='linguajet-hymt:1.8b';
const corpus=[
 ['English','英语','小船在午后抵达港口，船上有 23 名乘客。',/23/,/passenger/i,/ship|boat|vessel/i],
 ['Simplified Chinese','中文','We will send 17 books to the library tomorrow.',/17/,/图书馆/,/明天/],
 ['French','法语','请在周五之前把 36 份报告交给同事。',/36/,/vendredi/i,/rapport/i],
 ['Spanish','西班牙语','The library will open in 42 minutes.',/42/,/biblioteca/i,/minuto/i]
];
const trials=[
 ['baseline','en',0.2,4,1.05,512],
 ['Chinese prompts','zh',0.2,4,1.05,512],
 ['greedy','zh',0,4,1.05,512],
 ['repeat penalty off','zh',0,4,1,512],
 ['small batches','zh',0,4,1,128],
 ['two threads','zh',0,2,1,128],
 ['one thread','zh',0,1,1,128],
 ['English prompts','en',0,2,1,128],
 ['mixed prompts','mixed',0,2,1,128],
 ['mixed + sampling','mixed',0.2,2,1.05,128]
];
async function translate(trial,sample){
 const [name,prompt,temperature,num_thread,repeat_penalty,num_batch]=trial;
 const [lang,cn,text,...tests]=sample;
 const zh=prompt==='zh'||(prompt==='mixed' && (cn==='中文'||/[\u3400-\u9fff]/.test(text)));
 const q=zh?'将以下文本翻译为'+cn+'，注意只需要输出翻译后的结果，不要额外解释：':'Translate the following segment into '+lang+', without additional explanation.';
 const payload={model,messages:[{role:'user',content:q+'\n\n'+text}],think:false,stream:true,keep_alive:'60s',
     options:{num_thread,num_ctx:2048,num_batch,num_predict:1300,temperature,repeat_penalty}};
 const t=performance.now();
 const response=await fetch('http://127.0.0.1:11434/api/chat',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify(payload),signal:AbortSignal.timeout(90000)});
 if(!response.ok) throw Error(await response.text());
 let result='',first,partial='',count=0,done=false;
 for await(const block of response.body.pipeThrough(new TextDecoderStream())){
    partial+=block;
    let lines=partial.split('\n');partial=lines.pop();
    for(const line of lines){
      if(!line.trim())continue;
      const obj=JSON.parse(line);
      if(obj.error)throw Error(obj.error);
      if(obj.message.content){
         first??=Math.round(performance.now()-t);
         result+=obj.message.content;
      }
      if(obj.done){done=obj.done_reason!=='length';count=obj.eval_count;}
    }
 }
 if(!done || !result) throw Error('unfinished');
 return {lang,first,ms:Math.round(performance.now()-t),count,matched:tests.filter(x=>x.test(result)).length,result};
}
const cold=await translate(trials[0],['English','英语','天气很好。']);
console.log(JSON.stringify({start:new Date(),model,cold,digest:createHash('sha256').update(JSON.stringify(corpus)).digest('hex')}));
for(const [i,trial] of trials.entries()){
 const samples=[];
 for(const row of corpus)samples.push(await translate(trial,row));
 const sum=k=>samples.reduce((s,m)=>s+m[k],0);
 console.log(JSON.stringify({round:i+1,trial,ms:sum('ms'),meanFirst:Math.round(sum('first')/4),matched:sum('matched'),tokens:sum('count'),samples}));
}
