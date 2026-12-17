<div align="center">

# 轻译 · LinguaJet

**选中，按 Ctrl + CC。从此不必再打开 DeepL。**<br>
Select a sentence. Hold Ctrl and press C twice.

[**下载 Windows 版 · Download**](https://github.com/pimlphm/LinguaJet/releases/download/v1.1.1/LinguaJet-1.1.1-windows-x64.zip)　·　[安装指南 · Setup](docs/QUICKSTART.txt)　·　[更新记录 · Releases](https://github.com/pimlphm/LinguaJet/releases)

</div>

左边改一句，右边只更新这一句。点一下朗读，再点暂停。<br>
Edit one sentence and only its translation changes. Click to listen, click again to pause.

![论文摘要，原文与译文并排显示 · A research abstract translated locally](docs/academic.png)

<a id="setup"></a>

## 开始使用 · Get started

解压后运行 `bin\LinguaJet.exe`，在设置里选择本机 Ollama 模型。支持中文、English、Français 和 Español。<br>
Extract the ZIP, open `bin\LinguaJet.exe` and choose your local Ollama model in Settings.

| 操作 · Action | 用法 · How |
| --- | --- |
| 划词翻译 · Translate | 选中文字，按住 **Ctrl** 连按两次 **C** · Hold **Ctrl** and tap **C** twice |
| 朗读 · Listen | 右击选区，或点任一栏的朗读键 · Right-click a selection or click Listen |
| 听写 · Dictate | 点麦克风或按 **F6** · Click the microphone or press **F6** |
| 文件 · Documents | 拖入 PDF、TXT，或按 **Ctrl + O** · Drop a PDF or TXT, or press **Ctrl + O** |

[安装本地模型、PDF 组件或接入自建服务 · Models, PDF and self-hosting](docs/QUICKSTART.txt)

## 十万汉字，一次翻译 · 100,000 characters in one pass

| 开头 · First screen | 结尾 · Last screen |
| --- | --- |
| [![长文开头 · First lines](docs/volume-start.png)](docs/volume-start.png) | [![长文结尾 · Last lines](docs/volume-end.png)](docs/volume-end.png) |

**万字 0.51–0.85 秒，十万字 1.89–2.02 秒。** RTX 3050 Laptop 预热后，极速模式中译英实测。其他任务占用显卡时可能超过 3 秒。<br>
**10k in 0.51–0.85 s, 100k in 1.89–2.02 s.** Warm Chinese-to-English drafts on an RTX 3050 Laptop. Competing workloads can take longer. [测试数据 · Benchmarks](docs/desktop-1.1.1.csv)

## 试读 · Gallery

| 唐诗 · Bai Juyi | 古文 · The Analects | 原创法语歌词 · French verse |
| --- | --- | --- |
| [![白居易《赋得古原草送别》](docs/poem.png)](docs/poem.png) | [![《论语·学而》](docs/prose.png)](docs/prose.png) | [![Le dernier train traverse la nuit](docs/song.png)](docs/song.png) |

<details>
<summary>查看 PDF 排版对照 · Compare the original and translated PDF</summary>

| 原件 · Original | 译本 · Translation |
| --- | --- |
| ![图书馆参观指南](docs/pdf-original.png) | ![Library visitor guide](docs/pdf-english.png) |

译本另存到原件旁。扫描件需要 OCR，复杂表格和公式建议复核。<br>
The translation is saved beside the original. Scans need OCR. Review complex tables and equations.

</details>

## 鸣谢 · Acknowledgements

感谢以下项目的开发者与贡献者。 · Thanks to the teams behind these projects.
[REA](https://github.com/morluto/rea) · [Open Skydive](https://github.com/Valen-Team/open-skydive) · [CTranslate2](https://github.com/OpenNMT/CTranslate2) · [Ollama](https://ollama.com/) · [HY-MT](https://github.com/Tencent-Hunyuan/Hy-MT) · [DeepL SDK](https://github.com/DeepLcom/deepl-node)

[weikun.deng@cityu-dg.edu.cn](mailto:weikun.deng@cityu-dg.edu.cn)　·　[反馈 · Issues](https://github.com/pimlphm/LinguaJet/issues)
