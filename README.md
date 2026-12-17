<div align="center">

# LinguaJet · 轻译

**读论文，改一句，听一遍。从此不必再打开 DeepL。**

**Read the paper. Refine one sentence. Hear it aloud. All on your PC.**

[**下载 Windows x64 · Download v1.1.0**](https://github.com/pimlphm/LinguaJet/releases/download/v1.1.0/LinguaJet-1.1.0-windows-x64.zip)　·　[安装 / Setup](#setup)　·　[实测 / Benchmarks](#speed)　·　[案例 / Gallery](#gallery)　·　[语音 / Voice](#voice)

</div>

在 PDF 里选中一句，按住 **Ctrl 连按两次 C**。轻译带着这句话打开。改掉左侧一个术语，右边只更新对应的句子。想听译文，点一下朗读，再点暂停。

Select a sentence in your PDF reader, hold **Ctrl and tap C twice**. LinguaJet opens with the translation. Edit a term on the left and only the affected sentence changes on the right. Click once to listen and again to pause.

![热传导论文摘要中译英实测，公式、引文和单位均可对照。A translated abstract with equations, units and a citation.](docs/academic.png)

*同一段摘要里，模型保留了 `q = kΔT/L`、`[1]`、`40 mm → 80 mm` 和 `20 W/m² → 10 W/m²`。上图为本地 HY-MT 1.8B 的原始输出。*<br>
*The formula, reference and units survived the translation. The screenshot shows the unedited output from a local HY-MT 1.8B model.*

<a id="speed"></a>

## 十万汉字，改一行要等多久？ · How long does one edit take?

**342 毫秒。** 在一篇 2,964 行的长文中替换正中间的一行，只有新句送进模型。其余 **2,963 行**与修改前逐行一致。计时包含输入停顿。[查看编辑测试](docs/live-v11.txt)

**342 ms**, including the typing delay. After replacing the middle line of a 2,964-line text, the app sent one new sentence to the model. All 2,963 other lines compared equal to the previous translation.

| 本机测试 · On this laptop | 轮数 · Runs | 最快至最慢 · Range | 中位数 · Median |
| --- | ---: | ---: | ---: |
| [一万汉字，自动翻译 · 10k Han, live](docs/live-10000.csv) | 10 | 493–762 ms | 600 ms |
| [十万汉字，首组 · 100k Han, series A](docs/volume.csv) | 10 | 1.948–2.174 s | 2.023 s |
| [十万汉字，复测 · 100k Han, series B](docs/volume-live.csv) | 10 | 1.927–2.002 s | 1.945 s |

**测量条件**　Windows x64，RTX 3050 Laptop 6 GB，极速中译英，模型已就绪。计时从给左栏赋值到读出完整译文并更新窗口布局，未复用整篇译文。十万字每组包含 5 次自动、5 次手动。另一组有负载竞争的测试仅 [6/10 次低于 3 秒](docs/volume-load.csv)。冷启动、学术模式、其他设备、文件处理和外部 API 用时另计。

**Conditions**　Warm local Chinese-to-English drafts on an RTX 3050 Laptop 6 GB. Timing includes assigning the source text, translation, full output readback and a WPF layout pass. Each 100k series alternates five live and five manual runs. Under contention only [6 of 10](docs/volume-load.csv) finished under three seconds. Academic models, cold starts, files and other devices can take longer.

[复测方法与质量数据 · Reproduce the benchmarks](docs/validation.md)　·　[四语测试 · Multilingual results](docs/performance-v11.csv)

### 一次放入十万汉字 · A single 100,000-character submission

| 首屏 · First screen | 翻到最后 · Last screen |
| --- | --- |
| [![十万汉字开头 First lines](docs/volume-start.png)](docs/volume-start.png) | [![同一次翻译的结尾 Last lines](docs/volume-end.png)](docs/volume-end.png) |

原样本共 128,413 个 UTF-16 单元，含 100,000 个汉字，2,964 行互不重复。两张图来自同一次翻译。点击放大。<br>
The input contains exactly 100,000 Han characters across 2,964 distinct lines. Both captures come from one translation. Click either to zoom.

<a id="gallery"></a>

## 从唐诗读到法语歌 · From Tang poetry to a French song

### 白居易《赋得古原草送别》节选 · Bai Juyi, *Grass on the Ancient Plain*

“野火烧不尽，春风吹又生。” 这四行一起交给学术模式，让模型看见前后的枯荣。<br>
The four lines go to the local model together so the image of spring follows the fire in context.

![唐诗中译英，简体中文界面。Tang dynasty verse in the Chinese interface.](docs/poem.png)

### 《论语·学而》 · The Analects

三句相连的反问，听听译文是否保住节奏。下图用西班牙语界面阅读中英对照。<br>
Three rhetorical questions in sequence. Read the Chinese and English side by side in the Spanish interface.

![古文中译英，西班牙语界面。Classical Chinese, Spanish interface.](docs/prose.png)

### 原创法语歌词 · An original French verse

*Le dernier train traverse la nuit. Je garde le soleil dans ma poche.*<br>
末班车穿过夜色，我把太阳收进口袋。下图是极速模式给出的英文译文。<br>
The last train crosses the night. The French interface shows the English draft from Fast mode.

![法语歌词译为英语，法语界面。French lyrics to English.](docs/song.png)

## 整份 PDF，带着图表一起读 · Translate the page around the figures

拖入一个 **PDF 或 UTF-8 TXT**，或按 **Ctrl + O**。译本和原件放在一起，例如 `paper.zh.pdf`。重名自动编号，取消时不会覆盖原件。

Drop a **PDF or UTF-8 TXT** onto the window, or press **Ctrl + O**. The app writes a separate file beside the original and adds a number if the name is taken.

| 原件 · Source | 本地 HY-MT 译本 · Local translation |
| --- | --- |
| ![双栏、彩色表头与图表](docs/pdf-original.png) | ![Translated table, headings and chart](docs/pdf-english.png) |

轻译按页分批提取文本块，译文尽量回填原位置。这个两页样例保留了栏位、色块、表格、图表和链接。测试还覆盖 [50 页文字 PDF 与单页扫描件](docs/files.csv)。没有固定页数上限。过长的译文可能转入附页，扫描质量、特殊字体、公式和复杂表格会影响结果。加密或签名文件请先准备可编辑副本。

The PDF worker places translated blocks back into the original page geometry. It processes pages in batches without a fixed page limit. Long translations may flow into an appendix. Check formulas, tables and scanned pages. Use an unsigned, unencrypted copy. [PDF tests](tests/pdf_layout.py)

<a id="voice"></a>

## 说一句，听一句 · Voice and Computer Use

| 操作 · Action | 实际行为 · What happens |
| --- | --- |
| **Ctrl + C C** | 保持轻译运行，选中文字，600 ms 内连按两次 C。普通复制不受影响。 / Double-copy a selection within 600 ms. Single copy stays unchanged. |
| **右键 · Right-click** | 选中一句后右击，选择是否朗读。使用 Windows UI Automation，保留原菜单。 / Right-click a selection to listen. The original menu stays available. |
| **朗读 · Listen** | 点击任一栏的朗读键可播放、暂停、继续。选中时只读选区。 / One control plays, pauses and resumes the selected passage. |
| **F6** | 单句听写，停顿后自动结束。识别完成才翻译。 / Dictate a sentence. A pause ends the utterance and the final transcript is translated. |
| **Esc** | 停止语音或取消当前翻译。 / Stop speech or cancel a translation. |

### Skydive 的哪些交互用在了这里？ · What did we take from Skydive?

通过 [REA](https://github.com/morluto/rea) 阅读 [Open Skydive](https://github.com/Valen-Team/open-skydive) 的语音会话代码后，轻译在 [Windows 本地语音层](src/Voice.cs) 独立实现了相同思路。每次听写有独立编号，迟到的识别结果不会覆盖新的一句。普通停顿 550 ms 后断句，语义未完时等待 850 ms。朗读按标点停顿，疑问句调整音高，感叹句加重音。实际听感随语音包而异。

We studied the community Open Skydive implementation with REA. LinguaJet implements session IDs, separate preview and final transcripts, and cancellation with Windows speech APIs. Silence ends a phrase after 550 ms, or 850 ms when ambiguous. SSML adds pauses, question intonation and emphasis. Computer Use here means user-triggered selection and speech. No Skydive service or account is required.

**[10 轮语音验证 · 10 voice runs](docs/voice-verification.txt)**　四语短句生成 WAV 用时 67–119 ms，中文合成音频回环识别 405–455 ms。未使用麦克风，未测试真人识别准确率。法语与西班牙语朗读使用可选 [eSpeak NG](docs/voice.md)。<br>
Short WAV synthesis took 67–119 ms across four languages. Chinese recognition took 405–455 ms on a synthetic audio loopback. Live microphone accuracy was not measured.

**定制声音 · Personal voice (experimental)**　安装可选的 [Qwen3-TTS 0.6B](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base) 后，进入「设置 → 定制声音」导入本人或获授权的 1–30 秒 PCM WAV，可附录音原文帮助模仿语调。参考音频只在本次会话中使用。已测试接口与播放控制，尚未验证完整权重的实际合成和音色相似度。<br>
Import an authorized 1–30 second PCM WAV and an optional transcript in Settings. The reference stays local for this session. The protocol and playback controls have been tested. Full model synthesis and voice similarity remain unverified.

<a id="setup"></a>

## 开始使用 · Setup

**Windows x64 · .NET Framework 4.8**　[下载 ZIP](https://github.com/pimlphm/LinguaJet/releases/download/v1.1.0/LinguaJet-1.1.0-windows-x64.zip) · [校验 SHA-256](https://github.com/pimlphm/LinguaJet/releases/download/v1.1.0/SHA256SUMS) · [双语速查表](docs/QUICKSTART.txt)

解压到可写目录。主程序约 184 KiB，未签名，不捆绑模型。已有 [Ollama](https://ollama.com/) 时可直接运行 `bin\LinguaJet.exe`，在设置里选已下载的本机模型。没有模型时，先运行下面第一条命令。其余组件按需安装。

Extract into a writable folder. The unsigned app is about 184 KiB. Bring an installed Ollama model or run the first command with Ollama running. Install only the optional components you want. Launch `bin\LinguaJet.exe`.

```powershell
# Local academic model / 本地 HY-MT 1.8B
.\setup-small.ps1

# Optional fast translation / 可选四语极速模型，需 NVIDIA 和 CUDA 12
.\setup-turbo.ps1 -AllLanguages

# Optional PDF and OCR / 纯文本 PDF 可省略 -Ocr
.\setup-pdf.ps1 -Ocr

# Optional personal voice / 需要 Python 3.11 或 3.12 x64，预留约 5 GB
.\setup-voice.ps1
```

| 需求 · Use case | 选择 · Configuration |
| --- | --- |
| 论文精读 · Academic writing | 点顶部「极速」切换「学术」，选择本机 `linguajet-hymt:1.8b` 或自部署模型。按 **Ctrl + Enter** 用完整上下文重译短文。 / Choose Academic and your local model. Press **Ctrl + Enter** for a fresh pass over a short passage. |
| 长文速读 · First pass | 极速组件安装后优先使用专用本地模型。中英法西互译，非英语之间经英语中转。 / Installed Fast models run locally. Non-English pairs use English as a pivot. |
| 自建服务 · Self-hosting | 选择 OpenAI-compatible，填写模型名和兼容 Chat Completions 的基础地址，如 `http://127.0.0.1:8000/v1`。远程地址使用 HTTPS。 / Supply a model name and a compatible base URL. Use HTTPS for remote servers. |
| 可选服务 · Optional API | 支持 DeepL 官方 API。外部接口默认手动发送，启用实时翻译后会发送后续编辑。密钥仅当前会话有效。 / External services receive text and may charge you. Live sending requires opt-in. Keys stay in memory. |

切换界面语言可选 **简体中文 · English · Français · Español**。系统听写需要对应的 Windows 桌面识别包。密码框、图片和未提供辅助功能选区的应用可能不支持划词。编辑框上限为 200,000 个 UTF-16 单元，更长的内容可走文件翻译。

Choose any of the four interface languages above. Dictation requires an installed Windows recognizer. Some custom controls and protected fields cannot expose selections. For more than 200,000 UTF-16 units, use file translation.

[构建与测试 · Build and test](docs/validation.md)　·　[技术来源 · Upstream research](docs/upstream.md)　·　[社区趋势 · Community research](docs/discovery.md)　·　[反馈 · Issues](https://github.com/pimlphm/LinguaJet/issues)

**联系 · Contact**　[weikun.deng@cityu-dg.edu.cn](mailto:weikun.deng@cityu-dg.edu.cn)

独立项目，与 DeepL 及所引用的上游项目无隶属关系。 / Independent project. No affiliation with DeepL or the referenced upstream projects.
