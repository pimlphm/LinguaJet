# 轻译图解 · LinguaJet in pictures

[下载 v1.1.1 · Download](https://github.com/pimlphm/LinguaJet/releases/tag/v1.1.1)　/　[安装 · Setup](QUICKSTART.txt)　/　[本机开发预览 · Local preview](#preview)　/　[返回首页 · Home](../README.md)

前四节介绍正式版可用的功能。配图取自本机工作台，部分设置名称可能略有不同。<br>
The first four sections cover the public release. Screenshots come from the local workbench. Some labels differ.

## 1　选一句试试 · Try a sentence

![空白工作台 · Translation workspace](guide-home.png)

打开轻译，选英语作为译入语言，粘贴下面这两句。等右栏出现译文，再把“增加”换成“降低”。<br>
Open LinguaJet, select English, and paste these sentences. Once the translation appears, replace “增加” (increase) with “降低” (decrease).

> 样品的厚度为 2 mm。温度升高可能使热阻增加。

先看右栏第一句的 **2 mm** 有没有保留，再看第二句的变化方向和“可能”有没有译出。<br>
Check **2 mm** in the first sentence, then look for both the direction of change and the uncertainty in the second.

## 2　不离开正在读的文章 · Stay with the article

在其他应用里选中文字，按住 **Ctrl**，在 600 毫秒内连按两次 **C**。用本机模型时轻译会直接翻译。只想听这一句，就右击选区。部分应用不提供选区内容。<br>
Select text in another app. Hold **Ctrl** and tap **C** twice within 600 ms for a local translation. To listen, right-click the selection. Some apps do not expose selected text.

![选区朗读提示 · Selection prompt](guide-selection.png)

| 朗读时点暂停 · Pause playback | 同一个位置继续 · Resume |
| --- | --- |
| ![朗读中](guide-reading.png) | ![已暂停](guide-paused.png) |

点麦克风或按 **F6** 听写一句。普通朗读与听写使用已安装的 Windows 桌面语音包。<br>
Click the microphone or press **F6** to dictate a sentence. Standard playback and dictation use installed Windows desktop speech packs.

<a id="settings"></a>

## 3　选声音和模型 · Choose a voice and model

| 设置 → 语音 · Voice | 设置 → 翻译模型 · Model | 设置 → 服务与连接 · Connection |
| --- | --- | --- |
| [![定制声音](guide-voice.png)](guide-voice.png) | [![本地小模型](guide-model.png)](guide-model.png) | [![自建服务](guide-service.png)](guide-service.png) |

- **朗读 · Playback**　先调语速。安装[可选组件 D](QUICKSTART.txt) 后，可导入本人或已获授权的 1–30 秒 PCM WAV，最大 20 MiB。能填录音原文时尽量填上。定制声音为实验功能。<br>
  Set the pace first. [Option D](QUICKSTART.txt) adds experimental personal voices. Use your own or an authorized PCM WAV, 1–30 seconds and up to 20 MiB. Add the transcript if available.
- **本地 · On device**　用 [Ollama](https://ollama.com/download/windows) 管理模型，在下拉框选择已下载的模型。安装命令 A 对应 `linguajet-hymt:1.8b`。<br>
  Pick an installed Ollama model. Setup option A installs the local 1.8B translation model.
- **自建服务 · Self-hosting**　选择兼容 Chat Completions 的连接，填写 API 基础地址、模型名和所需密钥。远程服务用 HTTPS。开启远程实时翻译后，编辑内容会发送到所选服务。<br>
  For a Chat Completions endpoint, enter the base URL, model name and any required key. Remote endpoints require HTTPS. Enabling remote live translation sends edits to that service.

## 4　整份文件 · Whole documents

安装 [PDF 组件 C](QUICKSTART.txt)。将 PDF 或 UTF-8 TXT 拖进窗口，或按 **Ctrl + O**。译本和原件放在一起。使用无密码、无数字签名的副本。<br>
Install [PDF support with option C](QUICKSTART.txt). Drop a PDF or UTF-8 TXT into the window or press **Ctrl + O**. Use an unencrypted, unsigned copy. Look for the translation beside the source.

| 原件 · Original | 译本 · Translation |
| --- | --- |
| [![图书馆参观指南](pdf-original.png)](pdf-original.png) | [![Library visitor guide](pdf-english.png)](pdf-english.png) |

扫描件安装时保留 `-Ocr`。核对表格、脚注和公式，特别留意译文变长后出现的换行。<br>
Keep `-Ocr` during setup for scans. Inspect tables, footnotes and equations, especially where the translation takes more space.

---

<a id="preview"></a>

## 本机工作台预览 · Local workbench preview

**下列新增功能仅在本机开发版中，公开安装包仍为 v1.1.1。**<br>
**The additions below are in local development. The public download remains v1.1.1.**

### 5　对照一个真实差错 · Find a real error

实测中，模型把“第 14159 组”译成了 “141,590th”。下图回放当时的原始输出。按 **F8** 同时定位两栏的对应句子，再按一次看下一处。<br>
In one run, the model turned group 14159 into “141,590th”. The screenshot replays the original output. **F8** selects the source and translation together. Press again for the next flagged pair.

[![F8 检查组号 · F8 flags a group-number mismatch](study-review.png)](study-review.png)

现在，只有中文组号和英文序数能唯一对应时，程序才会还原组号并继续提示复核。涉及多个数值时保留模型原文。数值、单位、限定语和公式检查仅用于提醒。<br>
The workbench now restores an unambiguous group ordinal and keeps it flagged for review. Cases with multiple values retain the model output. The checks offer cues for reviewing measurements, hedging and equations.

### 6　把指令说出来 · Voice commands

| 在设置里找到快捷键 · Shortcuts | 用键盘试一次 · Type a command |
| --- | --- |
| [![快捷操作](guide-shortcuts.png)](guide-shortcuts.png) | [![输入指令](guide-command.png)](guide-command.png) |

**Ctrl + F6** 说指令，**Ctrl + Shift + F6** 输入指令。试试「朗读译文」「暂停」「继续」。其他口令有「朗读原文」「复制译文」「翻译」「交换语言」。<br>
Press **Ctrl + F6** to speak or **Ctrl + Shift + F6** to type. Try “read translation”, “pause” or “resume”. Also available are “read source”, “copy translation”, “translate” and “swap languages”.

固定口令直接匹配。口语说法先由规则筛选，再由本机 9B 模型判断。两者一致才执行。模型只收到指令文本。翻译和交换指令仅限本地翻译模式。<br>
Built-in commands match locally. For paraphrases, the rules and a local 9B model must agree on one action. Only the command text goes to the classifier. Translation and language swapping by command require local mode.

**实测**　“麻烦把右边的译文念给我听”首次识别用时 10.86 秒，含本机模型启动。随后复制、朗读、滚动和翻页四条口语指令各用 0.86–1.19 秒。此处计时为文字指令分类，语音识别另用合成音频验证。<br>
**Measured here**　The first paraphrase took 10.86 seconds including model startup. Four subsequent requests took 0.86–1.19 seconds each. This measures text classification. Speech recognition was tested separately using synthesized audio.

<details>
<summary>在文档里翻页 · Computer Use for reading</summary>

**按标题找按钮**　例如「在 论文.docx - Word 点击 大声朗读」。窗口标题、程序路径和按钮名都要匹配，在 12 秒内点击确认。适用于部分标准安装的 Word、PowerPoint、Acrobat 和 SumatraPDF 阅读按钮。<br>
**Named controls**　Try “In Paper.docx - Word click Read Aloud”. Match the full window title and button name, then click to confirm within 12 seconds. The workbench checks the application path and looks for supported reading controls in standard installations of Word, PowerPoint, Acrobat and SumatraPDF.

**可选的本机阅读服务**　默认关闭。先在同一次启动会话为两个程序提供相同的临时端口与令牌。在阅读服务里选择区域，打开本地指令和桌面控制。轻译支持「向上滚动」「向下滚动」「上一页」「下一页」。核对并确认一次操作后，3 秒内切回目标文档。<br>
**Optional local reading service**　Off by default. Launch both apps with the same temporary port and token. Select the reading area and enable local commands and desktop control. Choose “scroll up”, “scroll down”, “page up” or “page down”. Confirm one action, then switch to the document within three seconds.

本机模型只判断操作意图。轻译通过本机接口发送四种固定动作之一。[原版 HTTP 接口的 23 项检查](reading-checks.txt)均已通过。确认和桌面动作采用模拟回调，按钮测试使用独立窗口，实际阅读软件仍待联调。<br>
The local model classifies intent. The bridge accepts one of four fixed commands. [All 23 checks](reading-checks.txt) against the upstream HTTP service passed. Tests simulated approvals and desktop actions and used an isolated window for button checks. Validation with live readers is pending.

</details>

### 7　怎样测十万字 · How the long-text test works

| 首屏 · First screen | 末屏 · Last screen |
| --- | --- |
| [![开头](study-start.png)](study-start.png) | [![结尾](study-end.png)](study-end.png) |

- **材料 · Inputs**　12 种研究例句随机组合，改变样本和引文编号。每轮每档按纯汉字凑足 10,000 或 100,000 字。句式有重复，未使用真实论文。<br>
  Twelve synthetic sentence patterns with varying identifiers and citations. Each document contains exactly 10,000 or 100,000 Han characters, excluding numbers and punctuation. Sentence structures repeat.
- **计时 · Timing**　Windows 双栏编辑器从填入文本到完整译文排版结束。RTX 3050 Laptop 6 GB，本地 HY-MT 1.8B，最多 48 句并行。关闭提示缓存与译文复用。首个万字样本包含模型启动时间。<br>
  Measured from insertion into the Windows editor to full output layout. A 6 GB RTX 3050 Laptop ran HY-MT 1.8B with up to 48 concurrent sentences. No prompt or translation reuse. The first 10k run includes startup.
- **判定 · Criteria**　每次核对输出行数和非空结果，再按 1 秒、3 秒分别判定。数据表中的 `review_flags` 为当轮原始提示数，包含格式差异。第 6 轮期间另有文件测试运行。十轮记录来自并行翻译引擎，之后进一步优化了复核和编辑流程。<br>
  Each run checks for missing or blank lines and applies the 1 s or 3 s limit. Raw review flags include formatting differences. A file test overlapped round 6. The ten runs measure the parallel engine before further review and editing refinements.

[逐轮结果 · Raw timings](academic-runs.csv)　/　[20 句学术对读 · Side-by-side review](academic-quality.md)　/　[正式版极速草稿 · Release draft timings](desktop-1.1.1.csv)

**改一句需要多久？**　[实时编辑复测](academic-live.csv)从左栏修改到右栏排版完成，含等待输入的时间。在一份已译好的十万字样本中，连续修改 10 个引文编号，每次重新生成一句，耗时 0.66–0.85 秒。其余 2,804 句逐字比对一致。测试在增加术语提示前进行。<br>
**What about a single edit?**　[The live editor test](academic-live.csv) includes the typing delay and layout. In an already translated 100k document, each of ten citation edits regenerated one sentence in 0.66–0.85 seconds. All 2,804 other sentences were checked for exact equality on each edit. This test preceded the glossary update.

### 鸣谢 · Acknowledgements

[REA](https://github.com/morluto/rea) · [Open Skydive](https://github.com/Valen-Team/open-skydive) · [更多项目 · More projects](upstream.md)
