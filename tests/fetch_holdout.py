"""Create a local, aligned four-language FLORES-200 dev evaluation file.

Use Python 3.11+. The dev split is separate from the devtest split used for
initial benchmarking. Choosing a separate split cannot rule out pretraining
overlap. Keep .local/eval/holdout.jsonl out of version control.

FLORES-200, Meta AI / NLLB Team, CC BY-SA 4.0
https://github.com/facebookresearch/flores/tree/main/flores200
https://creativecommons.org/licenses/by-sa/4.0/
Mirror: https://huggingface.co/datasets/DGME/FLORES-200
Changes: trim whitespace and join by published row order as UTF-8 JSONL.
No sentence selection or filtering.
"""

from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
from pathlib import Path
from urllib.request import urlopen

REVISION = "8a8758a392e429432f6e95fcac1445550a4d3ccd"
BASE = f"https://huggingface.co/datasets/DGME/FLORES-200/resolve/{REVISION}/dev/"
OUTPUT = Path(__file__).resolve().parents[1] / ".local" / "eval" / "holdout.jsonl"
LANGUAGES = {
    "zh": ("zho_Hans", "ae677073476a27d6d11db642df5c18b86ca5dfcbbeefeba7d99ec93b7f5bd177"),
    "en": ("eng_Latn", "51a25f527fd81f428b6933d85a2f5e5544af92aa82042c7fbf0c4120327fba0a"),
    "fr": ("fra_Latn", "7c1e1043b9d8cc6cb6fd4388ce068060f36518fd3597357a381cfdbe8ce5ab00"),
    "es": ("spa_Latn", "9a99ddc459542da2d980b21cc049e799172545938cb02a5e7c92ebd8234b2121"),
}
DIGEST = "f1efb4a8386e289af9a42a364c6c8ee79cfc7fc0c59268af361e719ca860e75b"


def fetch(language: str) -> list[str]:
    code, digest = LANGUAGES[language]
    with urlopen(f"{BASE}{code}.dev", timeout=40) as response:
        raw = response.read(256_000)
    if sha256(raw).hexdigest() != digest:
        raise ValueError(f"SHA-256 mismatch for {code}")
    lines = [line.strip() for line in raw.decode("utf-8").split("\n")]
    if lines and not lines[-1]:
        lines.pop()
    if len(lines) != 997 or not all(lines) or len(set(lines)) != 997:
        raise ValueError(f"Expected 997 distinct nonblank sentences for {code}")
    return lines


def main() -> None:
    with ThreadPoolExecutor(max_workers=4) as pool:
        columns = list(pool.map(fetch, LANGUAGES))
    rows = (
        json.dumps(dict(zip(LANGUAGES, row, strict=True)), ensure_ascii=False, separators=(",", ":"))
        for row in zip(*columns, strict=True)
    )
    data = ("\n".join(rows) + "\n").encode("utf-8")
    if sha256(data).hexdigest() != DIGEST:
        raise ValueError("Unexpected JSONL output")
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    tmp = OUTPUT.with_suffix(".tmp")
    tmp.write_bytes(data)
    tmp.replace(OUTPUT)
    print(f"{len(columns[0])} aligned rows written to {OUTPUT}")
    for language, column in zip(LANGUAGES, columns, strict=True):
        print(language, sum(map(len, column)), "characters")


if __name__ == "__main__":
    main()
