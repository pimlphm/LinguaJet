# Windows 本地翻译工具的检索用语

2026 年 12 月 17 日 09:25 至 09:27（北京时间）采集。以下记录面向检索项目的开发者和用户。榜单、仓库计数和讨论分数随时间变化。

## 推荐的仓库介绍

> 受 Skydive 和 Computer Use 启发的 Windows 本地语音翻译器。Ctrl+CC 划词翻译，右键朗读。预热后万汉字中译英草译实测低于 1 秒（RTX 3050 Laptop）。Local-first AI translator with speech-to-text, read-aloud, CTranslate2, Ollama, HY-MT and optional DeepL or OpenAI-compatible APIs.

建议优先选用与现有功能对应的 GitHub Topics。

| 用户要找的功能 | 建议标签 |
| --- | --- |
| 离线翻译与桌面工具 | `translator` `translation` `offline-translation` `windows` `wpf` |
| 口述原文、听取译文 | `speech-translation` `speech-to-text` `text-to-speech` |
| 本地运行与服务选择 | `ollama` `local-llm` `hunyuan` `gguf` `openai-compatible` `deepl` |

中文介绍可以使用“划词翻译”“语音翻译”“本地模型”“离线翻译”和“译文朗读”。英文对应 selected-text translation、speech translation、local LLM、offline translation 和 read-aloud。使用本地模式前需备好模型和相应的系统语音包。提及 Skydive 时应同时说明[具体参考的交互](upstream.md)。整机自动操作、会议同传和未经验证的速度承诺不适合作为本项目标签或卖点。

## GitHub 的相关项目与主题

下面是 [GitHub 仓库 API](https://docs.github.com/en/rest/repos/repos#get-a-repository) 的 `stargazers_count` 快照，按用途分组。星标为累计值。

| 项目 | 星标 | 相关用语及功能范围 |
| --- | ---: | --- |
| [Pot](https://github.com/pot-app/pot-desktop) | 19,274 | 中文简介直接写“划词翻译”，还提供 OCR。这里仅参考划词场景。 |
| [Sokuji](https://github.com/kizuna-ai-lab/sokuji) | 1,582 | 双向语音翻译，使用 `speech-translation`、`stt` 和 `tts` 等标签。 |
| [Tencent Hy-MT](https://github.com/Tencent-Hunyuan/Hy-MT) | 853 | 翻译模型家族，模型名可帮助需要本地推理的用户找到桌面客户端。 |
| [LocalDive](https://github.com/EschatiaLabs/localdive) | 316 | 本地语音输入、朗读和桌面操作可独立启用，使用 `local-llm`、`ollama` 等标签。 |
| [Open Skydive](https://github.com/Valen-Team/open-skydive) | 184 | 语音或文字控制桌面，本地识别和确认操作，标记为 `computer-use`。 |

同日直接查看 GitHub Topics 页面，记录各主题下公开仓库数量。一个仓库可出现在多个主题中。数字反映标签覆盖范围，无法据此推算搜索量或用户人数。

| 主题领域 | 公开仓库数 |
| --- | --- |
| 翻译 | [speech-translation](https://github.com/topics/speech-translation) 303 · [offline-translation](https://github.com/topics/offline-translation) 183 |
| 语音 | [speech-to-text](https://github.com/topics/speech-to-text) 18,491 · [text-to-speech](https://github.com/topics/text-to-speech) 16,229 |
| 模型与接口 | [local-llm](https://github.com/topics/local-llm) 15,040 · [openai-compatible](https://github.com/topics/openai-compatible) 8,836 |
| 桌面交互参考 | [computer-use](https://github.com/topics/computer-use) 3,227 · [skydive](https://github.com/topics/skydive) 143 |

## 近期榜单和网络讨论

[GitHub Trending 全球日榜](https://github.com/trending)在采集时共显示 12 项。第 1 名为 [openai/plugins](https://github.com/openai/plugins)，当日新增 620 个星标。榜内未见以语音翻译为主要用途的项目。[全球周榜](https://github.com/trending?since=weekly)第 6 名是本地推理引擎 [Magnitude](https://github.com/magnitudedev/magnitude)，该周新增 6,972 个星标。名次采用网页显示顺序，不按星标数重新排序。

[OpenAI 在 12 月 14 日发布 Skydive](https://openai.com/zh-Hans-CN/index/meet-skydive/)，展示了通过文字或语音操作电脑、随时中止会话的交互方式。[IT 之家次日报道](https://www.ithome.com/1/041/825.htm)使用了“语音操控电脑”的说法。[Hacker News 对应讨论](https://news.ycombinator.com/item?id=50895017)在采集时有 1,689 分、1,476 条评论，数据来自[该帖公开 API](https://hacker-news.firebaseio.com/v0/item/50895017.json)。这些记录说明了“语音交互”和 computer use 近期的讨论背景。未取得跨平台关键词搜索排行。
