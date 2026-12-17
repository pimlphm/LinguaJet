"""Local CT2 worker. A private stdio pipe, one process, no sockets or translation cache."""
import json
import os
from pathlib import Path
import re
import sys
import time
from collections import OrderedDict, Counter

ROOT = Path(__file__).resolve().parent
os.environ.update(OPENBLAS_NUM_THREADS='1', OMP_NUM_THREADS='1')
if sys.platform == "win32":
    cuda = os.environ.get('LINGUAJET_CUDA')
    if cuda:
        dll_handle = os.add_dll_directory(cuda)
        os.environ['PATH'] = cuda + os.pathsep + os.environ['PATH']
import ctranslate2 as ct
import sentencepiece as sp

# Preserve exact separators between paragraphs. Give the model full sentences
# when possible, then break very long sentences at natural clause boundaries.
BREAK = re.compile(r'(?:[。！？!?]+[”’」』»"]*|(?<!\d)\.(?=\s+[A-ZÀ-Ý]|$)|[\r\n]+)')
CLAUSE = re.compile(r'[、，；：,;:\s]')
WORDS = re.compile(r'[^\W\d_]', re.UNICODE)
PAIRS = frozenset({'zh-en', 'en-zh', 'fr-en', 'en-fr', 'es-en', 'en-es'})

def segments(text, limit):
    start = 0
    for match in BREAK.finditer(text):
        end = match.end()
        # Keep a final question mark or quote, detach line separators.
        if match[0][0] in '\r\n':
            end = match.start()
        if end > start:
            yield from bounded(text[start:end], limit)
        start = match.end()
        if start > end:
            yield text[end:start]
    if start < len(text):
        yield from bounded(text[start:], limit)

def bounded(text, limit):
    while len(text) > limit:
        cut = max((m.end() for m in CLAUSE.finditer(text, limit // 2, limit)), default=limit)
        yield text[:cut]
        text = text[cut:]
    if text:
        yield text

ORDINAL = re.compile(r'\b([0-9]+)(st|nd|rd|th)\b', re.I)
NUMBER = re.compile(r'[0-9]+')

CLOCK = re.compile(r'(?<![0-9])([01]?[0-9]|2[0-3])\s*点\s*([0-5]?[0-9])\s*分(?!钟)')
PERCENT = re.compile(r'(?<![\d.,])([0-9]+(?:\.[0-9]+)?)\s*[%％]')
DIGIT_CLOCK = re.compile(r'(?<![0-9])(?:[01]?[0-9]|2[0-3])[:：][0-5][0-9](?![0-9])')

def normalize_clock(s):
    return CLOCK.sub(lambda m: m[1]+':'+m[2].zfill(2), s)

def protect_values(source, rendered):
    # Single percentages are unambiguous even if unrelated numbers coexist.
    # Avoid replacing an explicit unit conversion or rearranging multiple values.
    left, right = PERCENT.findall(source), list(PERCENT.finditer(rendered))
    if len(left) == len(right) == 1 and left[0] != right[0][1] and rendered.count('%') == 1:
        rendered = rendered[:right[0].start(1)] + left[0] + rendered[right[0].end(1):]
    clocks = DIGIT_CLOCK.findall(source)
    if len(clocks)==1 and len(DIGIT_CLOCK.findall(rendered))==1 and not re.search(r'\b[ap]\.?m\.?\b', rendered, re.I):
        rendered = DIGIT_CLOCK.sub(clocks[0], rendered, count=1)
    return preserve_ordinal(source, rendered)

def numeric_difference(src,dst):
    if not any(c.isdigit() for c in src):
        return 0
    a = Counter(NUMBER.findall(src))
    b = Counter(NUMBER.findall(re.sub(r'(?<=\d),(?=\d{3}\b)', '', dst)))
    return int(bool(a-b))

def preserve_ordinal(source, rendered):
    # Only resolve an unambiguous, single Chinese ordinal mapped to one
    # English ordinal. Do not rewrite measurements, dates or cardinal values.
    ids = NUMBER.findall(source)
    if len(ids)!=1 or '第'+ids[0] not in source or len(NUMBER.findall(rendered))!=1:
        return rendered
    match = ORDINAL.search(rendered)
    if not match or match[1] == ids[0]:
        return rendered
    n = int(ids[0])
    suffix = 'th' if 10 <= n % 100 <= 20 else {1:'st', 2:'nd', 3:'rd'}.get(n%10, 'th')
    return rendered[:match.start()] + ids[0]+suffix + rendered[match.end():]

class Model:
    def __init__(self, pair):
        if pair not in PAIRS:
            raise ValueError('unsupported direction')
        folder = ROOT / 'models' / pair
        self.tiny = (folder / 'source.spm').is_file()
        path = folder if self.tiny else folder / 'model'
        self.spm = sp.SentencePieceProcessor(model_file=str(folder / ('source.spm' if self.tiny else 'sentencepiece.model')))
        self.add_end = not json.loads((path / 'config.json').read_bytes())['add_source_eos']
        self.engine = ct.Translator(str(path), device='cuda', compute_type='float16',
                                    intra_threads=1, inter_threads=1)
        self.pair = pair
        self.target = pair.split('-')[1]

    def run(self, sources, beam):
        # Long Chinese articles benefit from larger, length-sorted batches and
        # greedy decoding. Keep the more expensive search for short requests.
        long_form = self.pair == 'zh-en' and self.tiny and sum(map(len, sources)) >= 26000
        if long_form:
            beam = 1
        encoded = self.spm.encode(sources, out_type=str, num_threads=3 if long_form else 1)
        if self.add_end:
            for row in encoded:
                row.append('</s>')
        if any(len(x) > 220 for x in encoded):
            raise ValueError('overlong input')
        # No truncation. Bound the padded input footprint for irregular batches.
        width, budget = (768, 100000) if long_form else (384, 36000)
        batch = min(width, max(48, budget // max(1, max(map(len, encoded)))))
        result = self.engine.translate_batch(
            encoded, beam_size=beam, max_batch_size=batch,
            max_decoding_length=236, max_input_length=0, no_repeat_ngram_size=4,
            replace_unknowns=True)
        outputs = []
        token_count = 0
        for item in result:
            tokens = item.hypotheses[0]
            token_count += len(tokens)
            if len(tokens) >= 236:
                raise ValueError('unfinished translation')
            rendered = ''.join(tokens).replace('▁', ' ').strip()
            if not rendered or '<unk>' in rendered:
                raise ValueError('empty or unknown token')
            if self.pair=='zh-en':
                rendered = protect_values(sources[len(outputs)], rendered)
            outputs.append(rendered)
        if len(outputs) != len(sources):
            raise ValueError('incomplete batch')
        return outputs, token_count

    def translate(self, text, beam):
        pieces = []
        sources = []
        limit = 132 if self.target == 'en' else 198
        last = False
        for raw in segments(text, limit):
            content = raw.strip()
            if not content or not WORDS.search(content):
                pieces.append(raw)
                last = False
                continue
            lead = raw[:len(raw)-len(raw.lstrip())]
            tail = raw[len(raw.rstrip()):]
            if last and not lead and self.target != 'zh':
                lead = ' '
            pieces.extend((lead, len(sources), tail))
            sources.append(normalize_clock(content) if self.pair == 'zh-en' else content)
            last = not tail
        if not sources:
            return text, 0, 0, 0
        values, count = self.run(sources, beam if self.tiny else 1)
        warnings = sum(numeric_difference(a,b) for a,b in zip(sources, values))
        return ''.join(values[x] if type(x) is int else x for x in pieces), len(sources), count, warnings

models = OrderedDict()
def get_model(pair):
    if pair not in models:
        if len(models) >= 2:
            models.popitem(last=False)
        models[pair] = Model(pair)
    models.move_to_end(pair)
    return models[pair]

def request(q):
    began = time.perf_counter()
    src, dst = q['src'], q['dst']
    route = [src+'-'+dst] if 'en' in (src,dst) else [src+'-en','en-'+dst]
    if src == dst or any(p not in PAIRS for p in route):
        raise ValueError('invalid language')
    warm = q.get('warm', False)
    text = q.get('text','')
    if not isinstance(text, str) or len(text) > 200000 or (not text.strip() and not warm):
        raise ValueError('invalid input')
    counts = []
    mismatches = 0
    for direction in route:
        model = get_model(direction)
        if warm:
            example = {'zh':'欢迎使用本地翻译。','en':'Hello, world.','fr':'Bonjour.','es':'Hola.'}[direction[:2]]
            model.run([example], 1)
        else:
            text, n, tokens, changes = model.translate(text, 2 if len(route)==1 and direction=='zh-en' else 1)
            mismatches += changes
            counts.append([n,tokens])
    return dict(ok=True, text=text, route=route, counts=counts, warnings=mismatches,
                elapsed=round(1000*(time.perf_counter()-began), 2))

def main():
    for raw in sys.stdin.buffer:
        try:
            answer = request(json.loads(raw))
        except Exception as e:
            # Never echo an exception containing the original text to logs.
            answer = dict(ok=False, code=type(e).__name__)
        sys.stdout.buffer.write(json.dumps(answer, ensure_ascii=False).encode('utf8')+b'\n')
        sys.stdout.buffer.flush()
        del raw, answer

if __name__ == '__main__':
    main()
