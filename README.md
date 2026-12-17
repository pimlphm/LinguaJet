<div align="center">

# 轻译 · LinguaJet

**选中，按 Ctrl + CC。从此不必再打开 DeepL。**<br>
Select a sentence. Tap C twice while holding Ctrl. Keep reading where you left off.

[**下载 Windows 版 · Download v1.1.1**](https://github.com/pimlphm/LinguaJet/releases/download/v1.1.1/LinguaJet-1.1.1-windows-x64.zip)　·　[图解上手 · Illustrated guide](docs/workbench.md)　·　[安装组件 · Setup](docs/QUICKSTART.txt)

简体中文　·　English　·　Français　·　Español

</div>

左栏改一句，右栏跟着改。把论文摘要放进来，试着将“导致”改为“可能导致”。看译文的语气是否变了，再听一遍。<br>
Edit a sentence on the left. Its translation updates on the right. Try changing “causes” to “may cause” in an abstract, then listen for the difference.

![论文摘要双栏对照 · A research abstract translated locally](docs/academic.png)

## 01　从一句话开始 · Start with one sentence

完整解压，打开 `bin\LinguaJet.exe`。在设置中选本机 Ollama 模型。还没有模型？按[安装指南 A](docs/QUICKSTART.txt)安装本地小模型。<br>
Extract the ZIP, run `bin\LinguaJet.exe` and choose an installed Ollama model. For a first local model, follow [option A](docs/QUICKSTART.txt).

| 你想做什么 · Task | 怎么做 · Action |
| --- | --- |
| 跨应用翻译 · Translate a selection | 按住 **Ctrl**，600 毫秒内按两次 **C** · Hold **Ctrl** and tap **C** twice within 600 ms |
| 听这一句 · Listen | 在支持的应用中右击选区，选 **朗读** · Right-click the selection and choose **Read** in supported apps |
| 边想边说 · Dictate | 按 **F6** 说一句，再按一次结束 · Press **F6**, speak a sentence and press again to finish |
| 读文档 · Translate a file | 拖入 PDF 或 TXT，或按 **Ctrl + O** · Drop a PDF or TXT, or press **Ctrl + O** |

![选区朗读、翻译或取消 · Read, translate or cancel](docs/guide-selection.png)

## 02　听一听，再改一句 · Listen and revise

同一个键，点一下朗读，再点暂停或继续。<br>
One button starts, pauses and resumes playback.

| 朗读中 · Playing | 已暂停 · Paused |
| --- | --- |
| [![点此暂停 · Click to pause](docs/guide-reading.png)](docs/guide-reading.png) | [![点此继续 · Click to resume](docs/guide-paused.png)](docs/guide-paused.png) |

[调整语速、导入授权录音或连接自己的模型 · Voice and model settings](docs/workbench.md#settings)

## 03　从一页到整份文档 · Translate a document

安装 [PDF 组件 C](docs/QUICKSTART.txt) 后，把文件拖进窗口。轻译把译本另存到原件旁，尽量保留原排版。扫描件需 OCR，复杂表格、公式和换行请复核。<br>
Install [PDF support with option C](docs/QUICKSTART.txt), then drop a file into the window. LinguaJet saves a translated copy beside the original. Scans need OCR. Check tables, equations and line breaks.

| 原件 · Original | 译本 · Translation |
| --- | --- |
| [![图书馆参观指南原件](docs/pdf-original.png)](docs/pdf-original.png) | [![Library visitor guide in English](docs/pdf-english.png)](docs/pdf-english.png) |

## 04　一次放入十万汉字 · 100,000 Chinese characters

| 学术首译开头 · First screen | 学术首译结尾 · Last screen |
| --- | --- |
| [![十万字学术测试开头](docs/study-start.png)](docs/study-start.png) | [![十万字学术测试结尾](docs/study-end.png)](docs/study-end.png) |

上图回放本机开发版第一轮中译英结果。每轮重新生成全文，测试材料由学术例句组合而成。<br>
These screenshots replay the first local development run. Each run translated synthetic research text in full.

| 中译英测试 · Chinese → English | 1 万汉字 · 10k | 10 万汉字 · 100k |
| --- | ---: | ---: |
| 学术首译 · Academic, local preview | 25.14–31.74 s | 228.74–239.10 s |
| 极速草稿 · Fast draft, v1.1.1 | 0.51–0.85 s | 1.89–2.02 s |

两组数据来自 RTX 3050 Laptop，使用不同模型和测试文本。极速数据来自预热后的草稿模式。**学术首译尚未达到 1 秒和 3 秒的目标，正式版仍为 v1.1.1。**<br>
Both tests ran on an RTX 3050 Laptop with different models and inputs. Fast draft timings start after warm-up. **Academic translation missed both targets. The current release is v1.1.1.**

[十轮学术实测 · Academic runs](docs/academic-runs.csv)　·　[20 句译文对读 · Compare translations](docs/academic-quality.md)　·　[极速草稿实测 · Draft runs](docs/desktop-1.1.1.csv)

**长文校改**　十万字首译结束后，在 10 个位置依次改动引文编号。每次只重新生成 1 句，其余 2,804 句保持原样。单次等待 [0.66–0.85 秒](docs/academic-live.csv)。<br>
**Revising the document**　After full translation, ten consecutive citation edits each regenerated one sentence in 0.66–0.85 s. All 2,804 other sentences stayed unchanged on each edit.

<details>
<summary>本机工作台预览 · Local preview — F8, voice commands and Computer Use</summary>

本机开发版增加 F8 双栏复核和语音操控。说“朗读译文”，或按 Ctrl + Shift + F6 输入指令。跨窗口操作需要逐次确认。以下功能尚未包含在 v1.1.1 中。<br>
The local preview pairs flagged sentences with **F8**. Say “read translation” or type a command with **Ctrl + Shift + F6**. Each cross-window action needs confirmation. These additions are pending release.

[![工作台指令入口 · Command entry](docs/guide-command.png)](docs/workbench.md#preview)

[看一次真实的组号误译，了解本地模型怎样处理指令 · Inspect a real numbering error and explore local commands](docs/workbench.md#preview)

</details>

## 05　换一种文体 · Beyond research

| 白居易 · Tang poetry | 《论语》 · Classical Chinese | 原创法语歌词 · Original French lyrics |
| --- | --- | --- |
| [![赋得古原草送别](docs/poem.png)](docs/poem.png) | [![学而](docs/prose.png)](docs/prose.png) | [![Le dernier train traverse la nuit](docs/song.png)](docs/song.png) |

## 鸣谢 · Acknowledgements

[REA](https://github.com/morluto/rea) · [Open Skydive](https://github.com/Valen-Team/open-skydive) · [CTranslate2](https://github.com/OpenNMT/CTranslate2) · [Ollama](https://ollama.com/) · [HY-MT](https://github.com/Tencent-Hunyuan/Hy-MT) · [DeepL SDK](https://github.com/DeepLcom/deepl-node)

[weikun.deng@cityu-dg.edu.cn](mailto:weikun.deng@cityu-dg.edu.cn)　·　[反馈 · Issues](https://github.com/pimlphm/LinguaJet/issues)　·　[更新记录 · Releases](https://github.com/pimlphm/LinguaJet/releases)
