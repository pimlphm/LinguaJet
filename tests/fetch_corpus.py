"""Fetch the aligned Simplified Chinese / English FLORES-200 devtest split.

Run with Python 3.11+. Uses only the standard library. The local JSONL is
excluded from Git. Changes to the source are whitespace stripping, alignment
by published row order and JSON serialization. No filtering by sentence length.
FLORES-200, Meta AI / NLLB Team, CC BY-SA 4.0. See the original attribution:
https://github.com/facebookresearch/flores/tree/main/flores200
https://creativecommons.org/licenses/by-sa/4.0/
Mirror: https://huggingface.co/datasets/DGME/FLORES-200
"""

from hashlib import sha256
import json
from pathlib import Path
from urllib.request import urlopen

REVISION = "8a8758a392e429432f6e95fcac1445550a4d3ccd"
BASE = f"https://huggingface.co/datasets/DGME/FLORES-200/resolve/{REVISION}/devtest/"
OUTPUT = Path(__file__).resolve().parents[1] / ".local" / "eval" / "zh-en.jsonl"


def fetch(code: str, expected_hash: str) -> list[str]:
    with urlopen(f"{BASE}{code}.devtest", timeout=40) as response:
        raw = response.read(256_000)
    if sha256(raw).hexdigest() != expected_hash:
        raise ValueError(f"SHA-256 mismatch for {code}")
    rows = [line.strip() for line in raw.decode("utf-8").split("\n")]
    if rows and not rows[-1]:
        rows.pop()
    if len(rows) != 1012 or not all(rows) or len(set(rows)) != len(rows):
        raise ValueError(f"Expected 1012 distinct nonblank sentences for {code}")
    return rows


def main() -> None:
    zh = fetch("zho_Hans", "b30158b1b76f7cee08530d8127a9769f4512597c7eefe97ae1ccf630d5b6e7fd")
    en = fetch("eng_Latn", "612e9fbe87997617c0fa8fa8929654a4f49b728d96738112c2b86ef6a1d78d88")
    rows = (json.dumps({"zh": x, "en": y}, ensure_ascii=False, separators=(",", ":"))
            for x, y in zip(zh, en, strict=True))
    data = ("\n".join(rows) + "\n").encode("utf-8")
    if sha256(data).hexdigest() != "a461808f9fc3aaa1ccea363cdcfb60f9eb318ec10910fd4a515ae805fb3264b3":
        raise ValueError("Unexpected JSONL output")
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    tmp = OUTPUT.with_suffix(".tmp")
    tmp.write_bytes(data)
    tmp.replace(OUTPUT)
    print(f"{len(zh)} pairs, {sum(map(len, zh))} Chinese-side characters: {OUTPUT}")


if __name__ == "__main__":
    main()
