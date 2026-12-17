"""Exercise PDF layout and the full worker pipe without a model or network.

Run from the checkout with bin/turbo/py/python.exe -I -B tests/pdf_layout.py.
The OCR test also needs the English language pack from setup-pdf.ps1 -Ocr.
"""

import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

import pymupdf as pdf


ROOT = Path(__file__).resolve().parents[1]
WORKER = ROOT / "src" / "pdf_worker.py"
WORK = ROOT / ".local" / "pdfwork" / "tmp" / "pdfs"
OCR = Path(sys.executable).resolve().parent.parent / "tessdata" / "eng.traineddata"


class LayoutTests(unittest.TestCase):
    def setUp(self):
        WORK.mkdir(parents=True, exist_ok=True)
        folder = tempfile.TemporaryDirectory(dir=WORK)
        self.addCleanup(folder.cleanup)
        self.source = Path(folder.name) / "样例 document.pdf"
        self.output = self.source.with_name("résultat.pdf")

    def worker(self, *answers, source="en", target="fr", error=None):
        original = hashlib.sha256(self.source.read_bytes()).digest()
        config = dict(input=str(self.source), output=str(self.output), src=source, dst=target)
        payload = "".join(json.dumps(x, ensure_ascii=False) + "\n" for x in (config, *answers))
        result = subprocess.run(
            [sys.executable, "-I", "-B", str(WORKER)],
            input=payload.encode(), capture_output=True, timeout=60, check=False,
        )
        self.assertEqual(original, hashlib.sha256(self.source.read_bytes()).digest())
        replies = [json.loads(x) for x in result.stdout.decode().splitlines()]
        self.assertTrue(replies, result.stderr[:300])
        if error:
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(replies[-1], {"type": "error", "code": error})
            if error != "output":
                self.assertFalse(self.output.exists())
            return
        self.assertEqual(result.returncode, 0, replies[-1])
        self.assertEqual(replies[-1]["type"], "done")
        progress = [x["page"] for x in replies if x["type"] == "progress"]
        self.assertEqual(progress[-1], replies[-1]["total"])
        self.assertEqual(progress, sorted(set(progress)))
        batches = [x["texts"] for x in replies if x["type"] == "translate"]
        for batch in batches:
            self.assertLessEqual(sum(map(len, batch)), 24000)
            self.assertLessEqual(len(batch), 256)
            self.assertTrue(all("\n" not in s for s in batch))
        return batches, replies[-1]

    def single_page(self, text="Hello world", **save):
        with pdf.open() as doc:
            page = doc.new_page()
            if text:
                page.insert_text((50, 42), text, fontsize=16)
            doc.save(self.source, **save)

    def test_columns_colors_image_table_and_links(self):
        with pdf.open() as doc:
            page = doc.new_page(width=500, height=400)
            page.draw_rect((0, 0, 500, 75), fill=(.06, .16, .21), color=None)
            page.insert_text((20, 44), "City Library", fontsize=22, color=(1, 1, 1), fontname="hebo")
            page.insert_text((20, 103), "Visitor guide", fontsize=14, color=(0, .5, 0))
            page.insert_text((264, 103), "Events", fontsize=14)
            page.draw_rect((20, 160, 480, 200))
            page.draw_line((200, 160), (200, 200))
            page.insert_text((30, 182), "Opening hours")
            page.insert_text((220, 182), "08:00 - 18:00")
            icon = pdf.Pixmap(pdf.csRGB, pdf.IRect(0, 0, 30, 30), False)
            icon.clear_with(90)
            page.insert_image((24, 220, 54, 250), pixmap=icon)
            page.insert_text((20, 325), "https://example.org/")
            page.insert_text((20, 359), "Contact us")
            page.insert_link(dict(kind=pdf.LINK_URI, uri="https://example.org/",
                                  **{"from": pdf.Rect(18, 342, 130, 365)}))
            doc.save(self.source)

        target = ["Bibliothèque municipale", "Guide du visiteur", "Événements",
                  "Heures d'ouverture", "Contactez-nous"]
        batches, stats = self.worker(dict(texts=target))
        self.assertEqual(stats["warnings"], 0)
        self.assertEqual(batches, [["City Library", "Visitor guide", "Events", "Opening hours", "Contact us"]])
        with pdf.open(self.output) as doc:
            self.assertEqual(len(doc), 1)
            page = doc[0]
            content = page.get_text()
            for item in target + ["08:00 - 18:00", "https://example.org/"]:
                self.assertIn(item, content)
            self.assertNotIn("Visitor guide", content)
            self.assertEqual(page.get_links()[0]["uri"], "https://example.org/")
            self.assertEqual(len(page.get_image_info()), 1)
            self.assertGreaterEqual(len(page.get_drawings()), 3)
            self.assertLess(page.search_for(target[3])[0].x1, 200)
            self.assertGreater(page.search_for(target[2])[0].x0, 250)
            pix = page.get_pixmap()
            self.assertLess(max(pix.pixel(4, 5)), 65)
            self.assertEqual(pix.pixel(35, 234), (90, 90, 90))
            spans = [s for b in page.get_text("dict")["blocks"]
                     for line in b.get("lines", ()) for s in line["spans"]]
            title = next(s for s in spans if s["text"] == target[0])
            self.assertEqual(title["color"], 0xffffff)
            self.assertTrue(title["flags"] & pdf.TEXT_FONT_BOLD)

    def test_auto_target_and_rotation(self):
        with pdf.open() as doc:
            page = doc.new_page(width=360, height=500)
            page.insert_text((32, 56), "Visitor guide", fontsize=24)
            page.insert_text((300, 360), "Reading room", fontsize=16, rotate=90)
            page.set_rotation(90)
            doc.save(self.source)
        target = ["参观指南", "阅览室"]
        self.worker(dict(texts=target, dst="zh"), source="auto", target="en")
        with pdf.open(self.output) as doc:
            page = doc[0]
            self.assertEqual(page.rotation, 90)
            self.assertIn("参观指南", page.get_text())
            vertical = page.search_for("阅览室")[0]
            self.assertGreater(vertical.height, vertical.width)
            self.assertLess(abs(vertical.x1 - 300), 9)
            self.assertNotIn("Reading", page.get_text())

    def test_no_page_limit_and_chunk_progress(self):
        with pdf.open() as doc:
            for _ in range(31):
                page = doc.new_page()
                page.insert_text((50, 35), "Library")
            doc.save(self.source)
        batches, stats = self.worker(*(dict(texts=["Biblioteca"] * n, dst="es")
                                       for n in (12, 12, 7)), target="es")
        self.assertEqual(len(batches), 3)
        self.assertEqual(stats["total"], 31)
        with pdf.open(self.output) as doc:
            self.assertEqual(len(doc), 31)
            for page in doc:
                self.assertIn("Biblioteca", page.get_text())

    def test_overflow_is_never_silently_dropped(self):
        with pdf.open() as doc:
            page = doc.new_page(width=180, height=90)
            page.draw_rect((12, 12, 91, 33))
            page.insert_text((18, 27), "Info")
            doc.save(self.source)
        _, stats = self.worker(dict(texts=["Très bien. " * 1000 + "Conclusion."]))
        self.assertEqual(stats["warnings"], 1)
        with pdf.open(self.output) as doc:
            self.assertGreater(len(doc), 2)
            self.assertIn("[1]", doc[0].get_text())
            self.assertIn("Conclusion.", doc[-1].get_text())
            self.assertEqual(sum(p.get_text().count("Très") for p in doc), 1000)

    @unittest.skipUnless(OCR.is_file(), "English OCR data not installed")
    def test_image_only_ocr(self):
        with pdf.open() as original, pdf.open() as doc:
            page = original.new_page(width=470, height=190)
            page.insert_text((30, 95), "Please bring your library card.", fontsize=24)
            raster = page.get_pixmap(dpi=200)
            scan = doc.new_page(width=470, height=190)
            scan.insert_image(scan.rect, pixmap=raster)
            doc.save(self.source, deflate=True)
        batches, stats = self.worker(dict(texts=["请带上借书证。"], dst="zh"), target="zh")
        self.assertIn("library card", batches[0][0].lower())
        self.assertEqual(stats["ocr"], 1)
        with pdf.open(self.output) as doc:
            self.assertIn("请带上借书证。", doc[0].get_text())

    def test_does_not_overwrite_any_file(self):
        self.single_page()
        self.output.write_bytes(b"keep this")
        self.worker(error="output")
        self.assertEqual(self.output.read_bytes(), b"keep this")

    def test_refuses_encrypted(self):
        self.single_page(encryption=pdf.PDF_ENCRYPT_AES_256, owner_pw="owner", user_pw="sample")
        self.worker(error="encrypted")

    def test_refuses_blank(self):
        self.single_page("")
        self.worker(error="no_text")

    def test_refuses_bad_file(self):
        self.source.write_bytes(b"this is not a PDF")
        self.worker(error="invalid")

    def test_refuses_partial_translation(self):
        self.single_page()
        self.worker(dict(texts=[]), error="translation")

    def test_does_not_apply_unrelated_redactions(self):
        with pdf.open() as doc:
            page = doc.new_page()
            page.insert_text((32, 54), "Hello")
            page.add_redact_annot((20, 22, 75, 80))
            doc.save(self.source)
        self.worker(error="invalid")


if __name__ == "__main__":
    unittest.main(verbosity=2)
