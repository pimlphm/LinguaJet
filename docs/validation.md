# LinguaJet 1.1 · 复测手册 / Reproduction guide

2026-12-17 · Windows x64 · RTX 3050 Laptop 6 GB · 16 logical processors · .NET Framework 4.8

## 测了什么 · What the numbers measure

| Run | 计时与结果 · Scope and result |
| --- | --- |
| [10k live](live-10000.csv) | 10 次自动翻译，每次包含 10,000 个汉字。从设置左侧文本到整段译文可读并完成一次窗口布局，492.71–762.07 ms。 / Full text assignment, live dispatch and layout. All ten under one second. |
| [10k manual](performance-v11.csv) | `han-a`、`han-b`、`mix-1` 至 `mix-8`，556.44–729.21 ms。额外样本测试连续文本、保序和独立语料。 / Manual timing begins at the translate call. Other rows vary by language and unit of length. |
| [100k A](volume.csv) · [100k B](volume-live.csv) | 两组各 10 轮，每轮从 2,964 个唯一行的不同偏移开始。每组 5 次自动、5 次手动，全部 20 次读到 2,964 个非空输出行。 / The same corpus was rotated by 251 lines per trial. All 20 runs finished under 3 seconds. |
| [Contended](volume-load.csv) | 另一个本机模型同时使用显卡时，前 4 轮耗时 3.32–4.53 秒，随后 6 轮在 3 秒内完成。 / Another local inference process was observed. Only six of ten runs met the target. An earlier development run also reached 6.39 s under contention. |
| [Edit](live-v11.txt) | 输入停顿计入 342、358 ms 两次单行更新时间。其余行逐行不变，检查最大删除范围。 / Single-line edits include debounce. The test checks both the unchanged lines and the largest WPF removal. |
| [Files](files.csv) | 2 页图文、50 页各两行、1 页英文扫描件、100,000 汉字 TXT。 / Timed from file handling to the final save. The 50-page sample is sparse. Time grows with page density, scans and layout complexity. |

计时在不抢焦点的 WPF 窗口运行，包含输入赋值、句子切分、模型调用、进程通信、输出文本读回及布局。测试未模拟真实按键，不包含从其他程序复制、显示器刷新、下载模型、安装组件或冷启动。两次万字手动测试进程的初次就绪耗时为 978、947 ms。

The hidden WPF test window runs real application code. Timings exclude the system clipboard, physical screen presentation, setup and warmup. The first two readiness measurements in the manual suite were 978 and 947 ms. Translation is recomputed on each full trial. No answer file is loaded into the translator.

## 如何做到 · Implementation

- [Revision.cs](../src/Revision.cs) 比较新旧句序列。保留相同前缀与后缀，复用中间未变的句子，按顺序拼接。窗口只替换发生变化的字符区间，沿用选区和滚动位置。切换方向或服务时作废当前双语快照。 / A window-local bilingual snapshot supports sentence reuse. Only the changed range is patched. The generation check rejects stale results.
- [turbo.py](../src/turbo.py) 按句和分句切分。中英长文使用本地 FP16 专用模型、三线程分词、贪心解码与按长度分批，批次上限 768。短文本使用更宽的搜索。 / The long Chinese-to-English path trades beam search for throughput. It checks for empty or truncated outputs.
- 实时输入通常等待约 300 ms。大段粘贴提前调度。编辑器采用 WPF Ideal 文本排版，避免输出后重复滚动和测量。 / Large pastes take a short dispatch path. The editor skips redundant scroll work after a full live replacement.
- 数量按 U+3400–4DBF 和 U+4E00–9FFF 计算。十万字样本共 128,413 个 UTF-16 单元，SHA-256 为 `03a088dc53be8ce4294271950b78e571cb0724155c0c0a024e5f4236893b7bcf`。 / The fixture is aligned, trimmed, deduplicated and joined with CRLF.
- [质量检查](quality-v11.txt) 中 2,009 个有参考译文的句子合并 chrF₂ 为 51.634，另有 955 行没有参考译文。单次全量测试出现 313 个数字写法提示，其中也包括数字转单词。草译要人工核对数值、术语和引文。 / chrF₂ measures character n-gram agreement, not the percentage of correct sentences. Numeric flags include benign changes in number formatting. The tests establish output coverage, not publication readiness.

## 复现 · Reproduce

使用 64 位 Windows。前四行脚本中的语料下载与文件样例生成使用常规 Python 3.11+，样例还需要 ReportLab、Pillow 和 Arial 字体。极速模式需要相应的 NVIDIA 驱动与 CUDA 12 库。 / Use a normal 64-bit Python 3.11+ interpreter for fixture preparation. Document fixtures require ReportLab, Pillow and Arial. Run from the repository root.

```powershell
.\build.ps1 -Test
.\setup-turbo.ps1 -AllLanguages
.\setup-pdf.ps1 -Ocr

python tests/fetch_corpus.py
python tests/fetch_holdout.py
python tests/speed100.py
python tests/document_fixture.py

.\build.ps1 -VolumeTest
.\build.ps1 -TurboTest
.\bin\TurboTest.exe --holdout
.\bin\turbo\py\python.exe -I -B -X utf8 tests/summarize_turbo.py --require-1s
.\bin\turbo\py\python.exe -I -B -X utf8 tests/speed100.py --check-worker
.\build.ps1 -PdfTest
.\bin\turbo\py\python.exe -I -B -X utf8 tests/pdf_layout.py
.\bin\turbo\py\python.exe -I -B -X utf8 tests/voice_pipe.py
.\release.ps1
```

单独安装 PDF 组件时，解释器可能在 `bin\pdf\py`。`-Showcase` 需要额外安装 HY-MT，并会重写画廊截图。`-VolumeTest` 未达到时间目标时返回失败。 / A standalone PDF installation may use `bin\pdf\py` instead. The optional `-Showcase` switch requires HY-MT and replaces local gallery images. `-VolumeTest` fails if a time limit is missed.

## 文件、语音和数据 · Files, voice and data

- [PDF worker](../src/pdf_worker.py) and [PDF tests](../tests/pdf_layout.py) cover links, rotations, overflow, tables, OCR, cancellation through the desktop harness and failure cases. The worker exchanges UTF-8 JSON over private pipes. Each batch contains at most 12 pages, 256 items or 24,000 characters. The PDF document itself remains open until saved. Memory and output size depend on content. Review OCR and the saved PDF before relying on it.
- [Voice checks](voice-verification.txt) exercise system synthesis, a silent playback device and a synthetic recognition loopback. [Voice adapter tests](../tests/voice_pipe.py) use substitute audio and models. The optional voice model was not fully downloaded or evaluated. A protocol test cannot establish likeness.
- [FLORES-200](https://github.com/facebookresearch/flores/tree/main/flores200) by Meta AI / NLLB Team and [UD Chinese GSDSimp r2.15](https://github.com/UniversalDependencies/UD_Chinese-GSDSimp/tree/r2.15) by Peng Qi, Koichi Yasuoka and upstream contributors supply the benchmark text. Excerpts and machine translations in the two long-text screenshots are adaptations shared under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The French sample was written for this demonstration. The academic sample illustrates one-dimensional conduction using [University Physics Vol. 2, section 1.6](https://openstax.org/books/university-physics-volume-2/pages/1-6-mechanisms-of-heat-transfer).
- Third-party model files and runtimes are separate downloads. Review [translation model sources](turbo.md), [PyMuPDF 1.28.2 and its AGPL/commercial options](https://pypi.org/project/pymupdf/1.28.2/), [Tesseract language data](https://github.com/tesseract-ocr/tessdata_fast), [eSpeak NG](voice.md) and [Qwen3-TTS](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base) before installing or redistributing these components.
