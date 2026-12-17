# LinguaJet 轻译

[下载 Windows x64 版](https://github.com/pimlphm/LinguaJet/releases/download/v1.0.0/LinguaJet-1.0.0-windows-x64.zip) · [版本说明和校验值](https://github.com/pimlphm/LinguaJet/releases/tag/v1.0.0) · [性能实测](docs/turbo.md)

**选中文字，按住 Ctrl 连按两次 C，唤醒轻译并直接翻译。左侧改原文，右侧自动更新，右键选区可以听原文。** LinguaJet 是受 Skydive 和 Computer Use 启发的 Windows 本地语音翻译器。读外文时不用来回切换窗口，写邮件时可以先口述，再核对文字并翻译。

Windows 上的本地 GPU 模式在 RTX 3050 Laptop 6 GB 预热后，10 轮各 **10,000 个汉字**的中译英草译用时 **595–734 毫秒**。每一轮重新推理，数字和专名请复核。[本次复测](docs/live-bench.csv) · [测试方法与适用范围](docs/turbo.md)

A local-first AI translator for Windows. Hold Ctrl and tap C twice to translate selected text. Read it aloud, dictate a sentence or translate on device with CTranslate2, Ollama or HY-MT. Optional DeepL and OpenAI-compatible APIs.

![轻译的双栏工作区](docs/gpu.png)

## 第一次使用

**下载版**解压后运行 `bin\LinguaJet.exe`，选择本机 Ollama 模型即可使用。需要 GPU 极速模式时，先关闭轻译，在解压目录打开 PowerShell，执行 `.\setup-turbo.ps1 -AllLanguages`。发行包未签名，不含第三方模型和 CUDA 运行库。

**从源码构建**

1. 在安装了 .NET Framework 4.8 的 64 位 Windows 上，打开 PowerShell，在项目目录运行 `.\build.ps1`。装有 NVIDIA 显卡和 CUDA 12 运行库时，运行 `.\setup-turbo.ps1 -AllLanguages` 安装四语模型。仅需中译英可省略 `-AllLanguages`。脚本可复用 [Ollama](https://ollama.com/) 附带的 CUDA 12 库。
2. 打开 `bin\LinguaJet.exe`，确认“极速 ✓”开启，等顶部出现“● GPU”。默认空闲两分钟后释放显存，连续使用时可在设置中勾选“保持极速就绪”。再次点“极速”可切回本地 Ollama。未安装极速组件时，使用本机已有的 Ollama 模型，默认配置为 `deepseek-v4-pro-qwen3.5:9b`。如需 HY-MT，可以先执行 `.\setup-small.ps1`，然后选 `linguajet-hymt:1.8b`。
3. 本地模式默认开启 **实时翻译**。左侧输入、粘贴或修改原文，停顿约 300 毫秒后，译文会自动更新。切换语言时也会重译。按 **Ctrl + Enter** 可立即翻译。按 **F6** 开始或结束单句听写，确认文字后再翻译。可用 **Esc** 停止语音或正在进行的翻译。

| 使用场景 | 操作 |
| --- | --- |
| 边改边译 | 翻译过程中可继续编辑。每次编辑立即清除过时的译文，只显示最后一版。清空原文时右侧同步清空。点击“实时翻译”可切换手动模式。详见[14 项界面测试](docs/live-test.txt)。 |
| 跨应用翻译 | 保持轻译运行或最小化。在其他应用中选中文字，按住 **Ctrl**，在 600 毫秒内按两次 **C**。轻译会恢复窗口并自动翻译。原文会被替换，在原文框按 **Ctrl + Z** 可撤销。 |
| 只想听一句话 | 保持轻译运行，在支持 Windows 辅助功能的程序里划选文字并在选区上右击，出现“朗读这段文字？”后点“朗读”。也可在轻译的任意一栏右击选中文字。 |
| 翻译其他窗口里的选区 | 在浮层点“翻译”。本地模式下会将文字带回轻译并翻译。当前原文已有内容时会询问是否替换。使用外部服务时还需在主窗口确认发送。 |
| 听读长文 | 点任意一栏的“朗读”。有选区时仅读所选部分。设置里可调节语速或关闭跨应用提示。 |
| 对照译文 | 左栏顶部的箭头可互换语言和内容。自动识别时的语言推断可能出错，可手动指定语种。 |

### Ctrl + C C 与右键朗读

- **双击复制**默认开启，能在设置里单独关闭。也可以运行 `bin\LinguaJet.exe --minimized` 直接最小化启动。关闭主窗口即退出，不会安装开机自启服务。
- 通过 Windows Raw Input 识别同一前台窗口里的两次独立 Ctrl+C。正常复制照常进行，程序不记录键入内容、不模拟按键、不改写剪贴板。匹配成功后才短暂尝试读取本次复制的 Unicode 文本。要求剪贴板序号已更新、内容稳定且所有者与前台进程一致。纯图片、未复制成功、跨进程代管剪贴板或超过 200,000 个 UTF-16 单元时会跳过。普通复制以及长按 C 不会触发翻译。若其他翻译工具也注册了双击复制，请只保留一个。
- 本地模式立即翻译，原文自动识别。目标语言和检测到的原文相同时，中文转英语，其他语言转中文。正在翻译、听写或修改设置时忽略快捷键。外部 API 模式下，划词导入先展示文字和地址。默认手动发送。在主窗口勾选“实时翻译”后，当前原文和之后的编辑会自动发送到所选接口，可能计费。切换服务或重启会重置外部实时翻译授权。
- **右键朗读**通过 Windows Raw Input 观察右键，用 UI Automation 读取点击位置的单个选区，保留原菜单，不读取剪贴板，不截图。浮层默认启用，约 7 秒后关闭。密码框、图片、部分自绘控件和权限更高的应用可能无法读取。选区上限为 65,536 个 UTF-16 单元。
- `.\build.ps1 -Test` 覆盖键盘和鼠标注册、手势时序、过期复制、撤销替换与远程确认。`.\bin\ShortcutTest.exe --gpu` 可继续验证窗口恢复和本地双向翻译。测试用隔离样本模拟按键时序和剪贴板数据，不改动系统剪贴板。详见[快捷键测试记录](docs/shortcut-test.txt)。

## 多语言及后端

- 主界面和浮层可切换中文、English、Français、Español。部分诊断信息保留中文。文字翻译还可选日语、德语、韩语、意大利语、葡萄牙语和俄语，实际质量取决于所选模型。
- 语音输入和朗读优先采用 Windows 桌面语音包。法语和西班牙语也可使用[可选的 eSpeak NG 离线朗读](docs/voice.md)。听写时“自动识别”优先用系统语言。识别预览和最终文字分开，句末停顿自动结束。听写最多 30 秒，不会把口述当成电脑命令。
- **本地 GPU 极速草译** 使用小型 OPUS-MT、Argos 模型和 CTranslate2，按句并行。中、英、法、西四语互译，非英语之间经英语中转。推理不联网，不缓存译文。其他语种仍使用所选后端。遇到专名、复杂长句或重要数值时，建议关闭极速模式，选另一个模型对照。
- **本地 Ollama** 连接 `127.0.0.1:11434`。启动时不加载模型。首次翻译时加载，使用单路流式生成、4 个推理线程和 2,048 上下文，空闲 60 秒后请求释放。翻译内容仅在进程内缓存，最多 384 个分段。点击“清空”也会清除翻译缓存。
- **HY-MT** 脚本下载 [腾讯 HY-MT1.5-1.8B Q4_K_M](https://huggingface.co/tencent/HY-MT1.5-1.8B-GGUF) 并校验 SHA-256，下载量约 1.13 GB。导入过程中需约 2.3 GB 空间。模型权重不在仓库内，使用前请查阅上游模型许可。
- **OpenAI-compatible** 填写服务的基础地址（包含需要的版本路径，如 `https://api.openai.com/v1`）、模型名和服务密钥。适配 Chat Completions 文本结果。远程服务要求 HTTPS，本机也可使用 HTTP。
- **DeepL API** 免费版选 `https://api-free.deepl.com`，专业版填 `https://api.deepl.com`，需要自己的官方 API 密钥。引擎使用 [DeepL v2 翻译接口](https://developers.deepl.com/api-reference/translate)。
- 外部服务将收到待译文字，可能计费。密钥和远端服务选择只在当前进程有效，切换地址时会清空密钥。重启后回到本机模式。界面语言、语速、选区开关、极速偏好和本地模型名保存在 `%LOCALAPPDATA%\LinguaJet\preferences.json`。

## 实测与项目来源

新版 [GPU 测试](docs/turbo.md) 记录了 10 轮万汉字中译英、另 3 组不同语料和四语 12 个方向的窗口计时。预热本身约 1.1 秒，未计入翻译耗时。冷启动、其他设备和不同文本不保证在一秒内完成。早先的 [Ollama 测试](docs/performance.md) 保留作对照。

通过 [REA](https://github.com/morluto/rea) 读取 [Open Skydive](https://github.com/Valen-Team/open-skydive) 和 [DeepL 开源 SDK](https://github.com/DeepLcom/deepl-node) 的代码结构，在 WPF 中独立实现语音预览、断句、取消和官方接口适配。Computer Use 在这里指用户主动触发的桌面选区交互。软件不代替用户操作其他窗口，也未接入 DeepL 私有协议。

- [上游分析与复现命令](docs/upstream.md)
- [GitHub 热门主题和近期讨论依据](docs/discovery.md)
- [10 轮调参原始译文和耗时](docs/trials.jsonl)

本项目独立开发，与 DeepL、OpenAI 和腾讯无隶属关系。
