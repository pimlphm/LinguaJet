"""Single-reference chrF2, character orders 1..6, case-sensitive, no whitespace.

Usage: python tests/score.py predictions.jsonl [--rows]
Each UTF-8 line must be an object with string keys src, ref and hyp. Empty
hypotheses count as zero. The corpus score aggregates clipped counts per row
before computing chrF. The mean sentence score gives all rows equal weight.
Adjacent repeats are a heuristic only, not a translation quality judgment.
Reference: https://aclanthology.org/W15-3049/
"""

import argparse
from collections import Counter
import json
from pathlib import Path
import re


def counts(hyp, ref):
    h, r = "".join(hyp.split()), "".join(ref.split())
    for n in range(1, 7):
        a = Counter(h[i:i + n] for i in range(len(h) + 1 - n))
        b = Counter(r[i:i + n] for i in range(len(r) + 1 - n))
        yield a.total() if b else 0, b.total(), (a & b).total()


def chrf2(stats):
    pairs = [(c / a, c / b) for a, b, c in stats if a and b]
    if not pairs:
        return 0.0
    precision, recall = (sum(column) / len(pairs) for column in zip(*pairs))
    return 500 * precision * recall / (4 * precision + recall) if precision else 0.0


def repetition(hyp):
    """Two adjacent identical spans of 2..12 words or three identical words."""
    words = re.findall(r"\w+", hyp.casefold())
    if any(a == b == c for a, b, c in zip(words, words[1:], words[2:])):
        return True
    return any(words[i:i + n] == words[i + n:i + 2 * n]
               for n in range(2, 13) for i in range(len(words) + 1 - 2 * n))


def score(rows, show_rows=False):
    totals = [[0, 0, 0] for _ in range(6)]
    size = empty = repeats = source_chars = 0
    sentences = 0.0
    for size, row in enumerate(rows, 1):
        if not isinstance(row, dict) or not all(isinstance(row.get(k), str) for k in ("src", "ref", "hyp")):
            raise ValueError(f"Expected string src, ref and hyp in row {size}")
        src, ref, hyp = row["src"], row["ref"], row["hyp"]
        if not ref.strip() or not src.strip():
            raise ValueError(f"Empty reference or source in row {size}")
        source_chars += len(src)
        pairs = list(counts(hyp, ref))
        for total, pair in zip(totals, pairs):
            for i, value in enumerate(pair):
                total[i] += value
        sentence = chrf2(pairs)
        sentences += sentence
        blank, repeated = not hyp.strip(), repetition(hyp)
        empty += blank
        repeats += repeated
        if show_rows:
            print(json.dumps(dict(row=size, chrf2=round(sentence, 3), empty=blank, repeated=repeated)))
    if not size:
        raise ValueError("No evaluation rows")
    return dict(rows=size, source_chars=source_chars, chrf2=round(chrf2(totals), 3),
                mean_sentence_chrf2=round(sentences / size, 3), empty=empty, repeated=repeats)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("predictions", type=Path)
    parser.add_argument("--rows", action="store_true", help="Print per-sentence JSON before totals")
    args = parser.parse_args()
    with args.predictions.open(encoding="utf-8-sig") as lines:
        print(json.dumps(score((json.loads(line) for line in lines), args.rows)))
