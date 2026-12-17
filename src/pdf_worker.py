"""Offline PDF reflow worker. Only UTF-8 JSON Lines travel over the private pipe."""

from dataclasses import dataclass, field
from functools import lru_cache
import json
import math
import os
from pathlib import Path
import re
import sys
import tempfile

LANG = {"zh": "chi_sim", "en": "eng", "fr": "fra", "es": "spa"}
CJK = re.compile(r"[\u3000-\u9fff\uf900-\ufaff\uff00-\uffef\U00020000-\U000323AF]")
ADDRESS = re.compile(r"(?i)(?:(?:https?://|www\.|mailto:)\S+|\S+@\S+\.\S+)")
MAX_CHARS = 24000
MAX_ITEMS = 256
MAX_PAGES_PER_BATCH = 12


class Failure(Exception):
    pass


def send(kind, **values):
    msg = json.dumps(dict(type=kind, **values), ensure_ascii=False, separators=(",", ":"))
    sys.stdout.buffer.write(msg.encode("utf-8") + b"\n")
    sys.stdout.buffer.flush()


def receive():
    try:
        data = json.loads(sys.stdin.buffer.readline())
        if isinstance(data, dict):
            return data
    except (ValueError, UnicodeError):
        pass
    raise Failure("protocol")


def clean(s):
    return " ".join(s.replace("\x00", "").split())


@dataclass
class Block:
    text: str
    boxes: list
    rect: object
    size: float
    flags: int
    color: int
    angle: int
    result: list = field(default_factory=list)


def make_line(spans, angle):
    main = max(spans, key=lambda s: len(s["text"].strip()))
    rect = pdf.Rect(spans[0]["bbox"])
    parts = []
    for span in spans:
        box = pdf.Rect(span["bbox"])
        if parts and angle == 0 and box.x0 - rect.x1 > main["size"] * .2:
            parts.append(" ")
        parts.append(span["text"])
        rect |= box
    return Block(clean("".join(parts)), [rect], pdf.Rect(rect), main["size"],
                 main["flags"], main["color"], angle)


def lines(group):
    for line in group.get("lines", []):
        dx, dy = line["dir"]
        angle = round(math.degrees(math.atan2(-dy, dx))) % 360
        spans = []
        for span in line["spans"]:
            if not span["text"] or span["size"] <= 0 or pdf.Rect(span["bbox"]).is_empty:
                continue
            if spans and angle == 0 and span["bbox"][0] - spans[-1]["bbox"][2] > span["size"]:
                yield make_line(spans, angle)
                spans = []
            spans.append(span)
        if spans:
            yield make_line(spans, angle)


def can_join(prev, nxt):
    # The extractor can put every cell of a table row in one "block".
    if not prev or prev.angle or nxt.angle or abs(nxt.size - prev.size) > .15 * prev.size:
        return False
    last = prev.boxes[-1]
    return (abs(last.x0 - nxt.rect.x0) <= prev.size * 1.2
            and -.25 * prev.size <= nxt.rect.y0 - last.y1 <= .68 * prev.size
            and not re.match(r"^(?:[•·▪-]|\d+[.)、])", nxt.text)
            and prev.color == nxt.color and not ADDRESS.fullmatch(nxt.text)
            and not ADDRESS.fullmatch(prev.text))


def paragraphs(page, textpage=None):
    flags = pdf.TEXTFLAGS_DICT & ~pdf.TEXT_PRESERVE_IMAGES
    data = page.get_text("dict", flags=flags, textpage=textpage)
    blocks = []
    for group in data["blocks"]:
        prev = None
        for line in lines(group):
            if not line.text:
                continue
            if can_join(prev, line):
                if prev.text.endswith("-") and line.text[0].islower():
                    prev.text = prev.text[:-1] + line.text
                else:
                    space = "" if CJK.match(prev.text[-1]) and CJK.match(line.text[0]) else " "
                    prev.text += space + line.text
                prev.boxes.extend(line.boxes)
                prev.rect |= line.rect
            else:
                blocks.append(line)
                prev = line
    return blocks


def readable(text):
    return any(ch.isalpha() for ch in text) and not ADDRESS.fullmatch(text)


def recognize(page, src):
    directory = Path(sys.executable).resolve().parent.parent / "tessdata"
    if not directory.is_dir():
        directory = Path(__file__).resolve().parent / "tessdata"
    choices = [LANG[src]] if src in LANG else ["eng", "chi_sim", "fra", "spa"]
    packs = [s for s in choices if (directory / (s + ".traineddata")).is_file()]
    if not packs:
        raise Failure("ocr")
    area = max(1, page.rect.get_area())
    dpi = min(200, int(72 * math.sqrt(12_000_000 / area)))
    if dpi < 1:
        raise Failure("ocr")
    try:
        tp = page.get_textpage_ocr(language="+".join(packs), full=True,
                                   tessdata=str(directory), dpi=dpi)
        return paragraphs(page, tp)
    except Exception:
        raise Failure("ocr") from None


def obstacles(page, images):
    # Respect lines and fills, including borders of otherwise empty cells.
    result = [pdf.Rect(i["bbox"]) for i in images]
    for path in page.get_cdrawings():
        for op in path["items"]:
            if op[0] == "re":
                r = pdf.Rect(op[1])
                result += [pdf.Rect(r.x0, r.y0, r.x0, r.y1), pdf.Rect(r.x1, r.y0, r.x1, r.y1),
                           pdf.Rect(r.x0, r.y0, r.x1, r.y0), pdf.Rect(r.x0, r.y1, r.x1, r.y1)]
            elif op[0] == "l":
                a, b = op[1:3]
                if abs(a[0] - b[0]) < 1 or abs(a[1] - b[1]) < 1:
                    result.append(pdf.Rect(*a, *b).normalize())
    return result


def room(block, bounds, walls):
    # Work in the baseline's coordinate system, including rotated labels.
    matrix = pdf.Matrix(block.angle)
    start = block.rect * matrix
    edge = bounds * matrix
    pad = min(4, block.size * .25)
    right, bottom = edge.x1 - pad, edge.y1 - pad
    coords = [w * matrix for w in walls] if block.angle else walls
    for w in coords:
        if w.x0 >= start.x1 - .1 and w.y0 < start.y1 and w.y1 > start.y0:
            right = min(right, w.x0 - pad)
    right = max(start.x1, right)
    for w in coords:
        if w.y0 >= start.y1 - .1 and w.x0 < right and w.x1 > start.x0:
            bottom = min(bottom, w.y0 - pad)
    return pdf.Rect(start.x0, start.y0, right, max(bottom, start.y1))


@lru_cache(maxsize=16)
def font(name):
    return pdf.Font(name)


def choose_font(text, flags):
    if any(ord(ch) > 255 for ch in text):
        return "china-s"
    style = bool(flags & 16) + 2 * bool(flags & 2)
    if flags & 8:
        return ("cour", "cobo", "coit", "cobi")[style]
    if flags & 4:
        return ("tiro", "tibo", "tiit", "tibi")[style]
    return ("helv", "hebo", "heit", "hebi")[style]


@lru_cache(maxsize=16384)
def advance(name, token):
    return font(name).text_length(token, fontsize=1)


def wrap(text, name, width):
    tokens = re.findall(r"[\u3000-\u9fff\uf900-\ufaff\uff00-\uffef]|[^\s\u3000-\u9fff\uf900-\ufaff\uff00-\uffef]+", text)
    result = []
    line = ""
    used = 0
    gap = advance(name, " ")
    # Keep word spaces in mixed-script strings, without adding spaces to CJK.
    pos = 0
    for token in tokens:
        spaced = pos < len(text) and text[pos] == " "
        pos += len(token) + int(spaced)
        size = advance(name, token)
        if line and used + size + gap * spaced > width:
            result.append(line)
            line, used = "", 0
        if size > width:
            for ch in token:
                size = advance(name, ch)
                if line and used + size > width:
                    result.append(line)
                    line, used = "", 0
                line += ch
                used += size
        else:
            if spaced and line:
                line += " "
                used += gap
            line += token
            used += size
    if line:
        result.append(line)
    return result


def fit(text, name, size, rect):
    def attempt(pt):
        rows = wrap(text, name, rect.width / pt)
        if ((len(rows) * 1.18 - .13) * pt <= rect.height + .1
                and all(advance(name, row) * pt <= rect.width + .1 for row in rows)):
            return rows
        return None

    rows = attempt(size)
    if rows:
        return size, rows
    lo, hi = min(6, size * .75), size
    rows = attempt(lo)
    if not rows:
        return None
    for _ in range(7):
        mid = (hi + lo) * .5
        trial = attempt(mid)
        if trial:
            lo, rows = mid, trial
        else:
            hi = mid
    return lo, rows


@lru_cache(maxsize=1)
def cjk_bytes():
    return font("china-s").buffer


def cjk_alias(page):
    # A translated source can already contain an embedded subset with the
    # same alias. Avoid reusing it for glyphs not present in the subset.
    used = {f[4] for f in page.get_fonts()}
    alias = "LJcjk"
    while alias in used:
        alias += "x"
    page.insert_font(fontname=alias, fontbuffer=cjk_bytes())
    return alias


def draw(shape, rect, angle, name, pt, rows, color, alias):
    if name == "china-s":
        name = alias
    origin = pdf.Point(rect.x0, rect.y0 + .84 * pt) * ~pdf.Matrix(angle)
    if shape.insert_text(origin, rows, fontsize=pt, fontname=name, color=color,
                         lineheight=1.18, rotate=angle) != len(rows):
        raise Failure("render")


def restore_links(page, links):
    remaining = {link["xref"] for link in page.get_links()}
    for link in links:
        if link["xref"] not in remaining and link["kind"] in (pdf.LINK_URI, pdf.LINK_GOTO):
            link.pop("xref", None)
            link.pop("id", None)
            page.insert_link(link)


def paint(page, blocks, images, scanned, overflow):
    bounds = pdf.Rect(0, 0, page.cropbox.width, page.cropbox.height)
    walls = obstacles(page, images)
    walls.extend(b.rect for b in blocks)
    writes = []
    bad = 0
    links = page.get_links()
    for b in blocks:
        text = clean(" ".join(b.result))
        if not text or text == b.text:
            continue
        if b.angle not in (0, 90, 180, 270):
            bad += 1
            overflow.append((page.number + 1, text))
            continue
        rect = room(b, bounds, walls)
        name = choose_font(text, b.flags)
        fitted = fit(text, name, b.size, rect)
        if not fitted:
            overflow.append((page.number + 1, text))
            bad += 1
            name = "helv"
            marker = "[%d]" % len(overflow)
            fitted = min(b.size, rect.height * .85, rect.width / advance(name, marker)), [marker]
        pt, rows = fitted
        occupied = pdf.Rect(rect.x0, rect.y0, rect.x0 + max(advance(name, r) for r in rows) * pt,
                            rect.y0 + pt * (len(rows) * 1.18 - .13))
        walls.append(occupied * ~pdf.Matrix(b.angle))
        for source in b.boxes:
            if scanned:
                mask = source + (-.9, -1.1, .9, 1.1)
            elif b.angle in (90, 270):
                mask = source + (source.width * .25, 0, -source.width * .25, 0)
            else:
                mask = source + (0, source.height * .25, 0, -source.height * .25)
            page.add_redact_annot(mask, fill=(1, 1, 1) if scanned else False, cross_out=False)
        writes.append((rect, b.angle, name, pt, rows, pdf.sRGB_to_pdf(b.color)))
    if writes:
        if not page.apply_redactions(images=0, graphics=0, text=0):
            raise Failure("render")
        restore_links(page, links)
        shape = page.new_shape()
        alias = cjk_alias(page) if any(row[2] == "china-s" for row in writes) else None
        for args in writes:
            draw(shape, *args, alias)
        shape.commit()
    return bad


def append_overflow(doc, overflow):
    y = 900
    for i, (page_no, text) in enumerate(overflow, 1):
        name = choose_font(text, 0)
        rows = wrap(text, name, 503 / 11)
        while rows:
            if y > 740:
                page = doc.new_page(width=595, height=842)
                y = 46
                alias = None
            if name == "china-s" and alias is None:
                alias = cjk_alias(page)
            shape = page.new_shape()
            area = pdf.Rect(46, y, 549, 796)
            label = "[%d]   /   %d" % (i, page_no)
            draw(shape, area, 0, "hebo", 10, [label], (.08, .35, .5), alias)
            area.y0 += 18
            count = int(area.height // 13)
            draw(shape, area, 0, name, 11, rows[:count], (0, 0, 0), alias)
            shape.commit()
            y = area.y0 + min(count, len(rows)) * 13 + 18
            rows = rows[count:]



def request(chunks, total, dst):
    texts = [s for _, _, s in chunks]
    send("translate", page=chunks[0][0], total=total, texts=texts)
    reply = receive()
    values = reply.get("texts")
    target = reply.get("dst", dst)
    if (not isinstance(values, list) or len(values) != len(texts)
            or target not in LANG or any(not isinstance(s, str) or not clean(s) for s in values)):
        raise Failure("translation")
    for (_, block, _), value in zip(chunks, values):
        block.result.append(clean(value))
    return target


def chunks_of(text):
    while len(text) > 8000:
        boundary = max(text.rfind(c, 4000, 8000) for c in " 。？！.?!")
        stop = boundary + 1 if boundary >= 0 else 8000
        yield text[:stop].strip()
        text = text[stop:].strip()
    if text:
        yield text


def process(doc, src, dst):
    total = len(doc)
    warnings = ocr = translated = 0
    overflow = []
    for first in range(0, total, MAX_PAGES_PER_BATCH):
        end = min(first + MAX_PAGES_PER_BATCH, total)
        pages = []
        pending = []
        chars = 0
        for i in range(first, end):
            page = doc[i]
            if page.first_annot and any(page.annots(types=(pdf.PDF_ANNOT_REDACT,))):
                raise Failure("invalid")
            if any(w.field_type == pdf.PDF_WIDGET_TYPE_SIGNATURE and w.is_signed for w in page.widgets()):
                raise Failure("signed")
            images = page.get_image_info()
            blocks = paragraphs(page)
            scanned = False
            if not any(readable(b.text) for b in blocks) and images:
                blocks = recognize(page, src)
                scanned = True
                ocr += 1
                if not any(readable(b.text) for b in blocks):
                    warnings += 1
            pages.append((i, blocks, images, scanned))
            for block in blocks:
                if not readable(block.text) or (src == "zh" and not CJK.search(block.text)):
                    continue
                for piece in chunks_of(block.text):
                    if pending and (chars + len(piece) > MAX_CHARS or len(pending) >= MAX_ITEMS):
                        dst = request(pending, total, dst)
                        chars = 0
                        pending = []
                    pending.append((i + 1, block, piece))
                    chars += len(piece)
                    translated += 1
        if pending:
            dst = request(pending, total, dst)
        for i, blocks, images, scanned in pages:
            warnings += paint(doc[i], blocks, images, scanned, overflow)
        send("progress", page=end, total=total)
        pdf.TOOLS.store_shrink(50)
    if not translated:
        raise Failure("no_text")
    append_overflow(doc, overflow)
    if cjk_bytes.cache_info().currsize:
        doc.subset_fonts()
    return dict(total=total, warnings=warnings, ocr=ocr)


def save(doc, output):
    # Save to a private sibling first. A stream with a name would be
    # reopened by the PDF library and fail on a locked Windows handle.
    try:
        with tempfile.TemporaryDirectory(dir=output.parent) as work:
            staged = Path(work) / "translated.pdf"
            doc.save(str(staged), garbage=1, deflate=True)
            if os.name == "nt":
                staged.rename(output)
            else:
                os.link(staged, output)
    except Exception:
        raise Failure("output") from None


def run():
    global pdf
    try:
        import pymupdf as pdf
    except (ImportError, OSError):
        raise Failure("dependency") from None
    pdf.TOOLS.mupdf_display_warnings(False)
    pdf.TOOLS.mupdf_display_errors(False)
    pdf.TOOLS.set_small_glyph_heights(True)
    config = receive()
    src, dst = config.get("src", "auto"), config.get("dst")
    if (src not in ("auto", *LANG) or dst not in LANG
            or not all(isinstance(config.get(k), str) for k in ("input", "output"))):
        raise Failure("protocol")
    source, output = Path(config["input"]), Path(config["output"])
    if not source.is_absolute() or not output.is_absolute():
        raise Failure("protocol")
    if output.exists():
        raise Failure("output")
    try:
        doc = pdf.open(source)
    except Exception:
        raise Failure("invalid") from None
    with doc:
        if not doc.is_pdf:
            raise Failure("invalid")
        if doc.needs_pass or doc.is_encrypted or (doc.metadata or {}).get("encryption"):
            raise Failure("encrypted")
        if len(doc) < 1:
            raise Failure("invalid")
        result = process(doc, src, dst)
        save(doc, output)
    send("done", **result)


if __name__ == "__main__":
    try:
        run()
    except Failure as err:
        send("error", code=str(err))
        sys.exit(1)
    except Exception:
        send("error", code="render")
        sys.exit(1)
