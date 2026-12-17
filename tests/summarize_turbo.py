"""Summarize local GPU test logs without sharing the source text."""
import statistics
import csv
import json
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from score import score

base = Path(__file__).resolve().parents[1] / 'bin'
def read(p):
    return [json.loads(x) for x in p.read_text(encoding='utf-8-sig').splitlines()]

def main():
    rows = []
    for split, name in (('devtest','turbo-test'), ('dev','holdout-test')):
        results = read(base / (name+'.jsonl'))
        print(split, results[0])
        for x in results:
            if 'sample' not in x:
                continue
            sample = x['sample']
            text = base / (('dev-' if split=='dev' else '')+sample+'.jsonl')
            if text.is_file():
                metrics = score(read(text))
                assert metrics['rows']==x['lines'] and not metrics['empty']
                x.update({k:metrics[k] for k in ('chrf2','empty','repeated')})
            x.update(split='synthetic' if sample=='reports' else split)
            rows.append(x)
    main_runs = [r['window_ms'] for r in rows if r['sample'].startswith(('han-', 'mix-'))]
    assert len(main_runs)==10
    for r in rows:
        if r['sample'].startswith(('han-', 'mix-', 'zh-en-')):
            assert r['han']==10000 and r['route']=='zh-en' and r.get('empty',0)==0
            assert r['rendered_chars']>0 and r.get('complete',True), r['sample']
    print('Ten one-wan-Han tests, min/median/max:',min(main_runs),statistics.median(main_runs),max(main_runs))
    with (base/'turbo-results.csv').open('w',newline='',encoding='utf8') as f:
        fields='split sample route first end han chars lines rendered_chars worker_ms window_ms empty repeated chrf2 warnings complete ordered'.split()
        w=csv.DictWriter(f,fieldnames=fields)
        w.writeheader()
        w.writerows(rows)
    print('Window tests under one second:',sum(x['window_ms']<1000 for x in rows),'/',len(rows))

    if '--require-1s' in sys.argv:
        failures = [r['sample'] for r in rows if r['window_ms']>=1000]
        if failures:
            raise SystemExit('1 s budget exceeded: '+', '.join(failures))

if __name__=='__main__':
    main()
