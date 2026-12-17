"""Build a 100,000-Han test, one unique source record per line.

Run tests/fetch_corpus.py and tests/fetch_holdout.py first. The two
FLORES-200 splits (Meta AI / NLLB Team) are supplemented with consecutive
Simplified Chinese encyclopedia sentences from UD Chinese GSDSimp r2.15
(Peng Qi, Koichi Yasuoka and upstream contributors). No text is bundled.
The local test fixture is trimmed, deduplicated, joined with CRLF and
adjusted by skipping whole records at the end to hit the exact count.
Both sources and the combined local fixture are CC BY-SA 4.0.
https://github.com/facebookresearch/flores/tree/main/flores200
https://github.com/UniversalDependencies/UD_Chinese-GSDSimp/tree/r2.15
https://creativecommons.org/licenses/by-sa/4.0/
"""
import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import sys
from urllib.request import urlopen

DATA = Path(__file__).resolve().parents[1] / '.local' / 'eval'
URL = ('https://raw.githubusercontent.com/UniversalDependencies/'
       'UD_Chinese-GSDSimp/r2.15/zh_gsdsimp-ud-train.conllu')
DIGEST = '9074cc5dc86dc2a65d8c135a7feac97170321e4f73e629ef261f6b9fabd358da'
HAN = re.compile(r'[\u3400-\u4dbf\u4e00-\u9fff]')


def corpus():
    for filename in ('zh-en.jsonl', 'holdout.jsonl'):
        for line in (DATA / filename).read_text('utf8').splitlines():
            yield json.loads(line)['zh'].strip()
    path = DATA / 'zh-gsdsimp-train.conllu'
    if path.is_file():
        raw = path.read_bytes()
    else:
        with urlopen(URL, timeout=90) as response:
            raw = response.read(10_000_000)
    if sha256(raw).hexdigest() != DIGEST:
        raise ValueError('Unexpected UD Chinese GSDSimp digest')
    if not path.exists():
        path.write_bytes(raw)
    for line in raw.decode('utf8').splitlines():
        if line.startswith('# text = '):
            yield line[9:].strip()


def check_worker(text):
    # Worker timing excludes startup, IPC, UI and scoring. VolumeTest covers
    # the end-to-end path. No source or output text is logged here.
    folder = DATA.parents[1] / 'bin' / 'turbo'
    marker = folder / 'cuda-path.txt'
    if marker.is_file():
        os.environ['LINGUAJET_CUDA'] = marker.read_text('utf-8-sig').strip()
    sys.path[:0] = [str(folder), str(Path(__file__).resolve().parent)]
    from turbo import request
    from score import score
    request(dict(src='zh', dst='en', warm=True))
    reply = request(dict(src='zh', dst='en', text=text))
    result = reply.pop('text')
    pairs = dict(zip(text.splitlines(), result.splitlines(), strict=True))
    if any(not output.strip() or output == src for src, output in pairs.items()):
        raise ValueError('Empty or copied output line')
    print(json.dumps(dict(reply, lines=len(pairs), output_chars=len(result))))
    # Only FLORES has paired English references. Leave the UD rows unscored.
    both = []
    for filename in ('zh-en.jsonl', 'holdout.jsonl'):
        rows = []
        for line in (DATA / filename).read_text('utf8').splitlines():
            row = json.loads(line)
            src = row['zh'].strip()
            rows.append(dict(src=src, ref=row['en'], hyp=pairs[src]))
        print(filename, json.dumps(score(rows)))
        both.extend(rows)
    print('FLORES combined', json.dumps(score(both)))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check-worker', action='store_true',
                        help='Run with bin/turbo/py/python.exe to score the installed GPU worker.')
    args = parser.parse_args()
    seen = set()
    lines = []
    left = 100_000
    for line in corpus():
        if line in seen:
            continue
        seen.add(line)
        n = len(HAN.findall(line))
        if n and (n == left or left - n >= 10):
            lines.append(line)
            left -= n
            if not left:
                break
    text = '\r\n'.join(lines)
    if len(HAN.findall(text)) != 100_000 or len(set(lines)) != len(lines):
        raise ValueError('Incorrect Han count or non-unique input')
    raw = text.encode('utf8')
    if sha256(raw).hexdigest() != '03a088dc53be8ce4294271950b78e571cb0724155c0c0a024e5f4236893b7bcf':
        raise ValueError('Unexpected 100k fixture digest')
    (DATA / 'large-zh.txt').write_bytes(raw)
    print('100,000 Han, %d unique lines, %d UTF-16 units, sha256 %s' %
          (len(lines), len(text.encode('utf-16-le')) // 2, sha256(raw).hexdigest()))
    if args.check_worker:
        check_worker(text)


if __name__ == '__main__':
    main()
