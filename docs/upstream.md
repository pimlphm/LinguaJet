# 语音交互与翻译接口的上游分析

本次用 [REA 7.1.0](https://www.npmjs.com/package/rea-agents/v/7.1.0) 的 [JavaScript 静态分析命令](https://github.com/morluto/rea/blob/ca0c6b8400e37238ea2369989c14e8347bf0dd60/docs/getting-started/cli.md) 分析了两个开源项目的指定文件，再按语义图给出的行号核对源码。REA 只在研究阶段使用，运行翻译器无需安装 REA。

| 固定版本 | 用途 | 解析文件数 | 语法树节点数 | 语义图节点数 | 解析失败数 |
| --- | --- | ---: | ---: | ---: | ---: |
| [Open Skydive · cc2df15](https://github.com/Valen-Team/open-skydive/tree/cc2df15feb91a208e3a26856192dd4387dd3fad4) · Apache-2.0 | 语音会话与断句 | 4 | 2,671 | 1,798 | 0 |
| [DeepL Node.js SDK · bbc1420](https://github.com/DeepLcom/deepl-node/tree/bbc14203567ceec385545021d83cb843019c0ee5) · MIT | 文本翻译请求和结果 | 7 | 24,078 | 13,271 | 0 |

## 语音何时触发翻译

1. [SpeechPool](https://github.com/Valen-Team/open-skydive/blob/cc2df15feb91a208e3a26856192dd4387dd3fad4/desktop/speech-pool.mjs#L4-L86) 在开始时创建工作线程。停止时立即使旧会话失效，空闲 45 秒后关闭线程。[runSpeechWorker](https://github.com/Valen-Team/open-skydive/blob/cc2df15feb91a208e3a26856192dd4387dd3fad4/desktop/speech-worker.mjs#L4-L40) 按会话编号过滤迟到的消息。这能防止上一段识别结果覆盖新输入。
2. [SpeechLead 和 endpointSilence](https://github.com/Valen-Team/open-skydive/blob/cc2df15feb91a208e3a26856192dd4387dd3fad4/desktop/speech.mjs#L24-L64) 在连续模式保留起音前最多 160 毫秒的音频。快速和普通模式的尾部静音阈值分别为 400 和 550 毫秒。
3. [Speech](https://github.com/Valen-Team/open-skydive/blob/cc2df15feb91a208e3a26856192dd4387dd3fad4/desktop/speech.mjs#L129-L198) 采用 16 kHz 采样、两个 CPU 线程，分开报告暂定和最终文本。翻译场景可等一句话结束后再请求模型，减少反复重译。

LinguaJet 在 [Voice.cs](../src/Voice.cs) 中用 Windows System.Speech 实现了会话编号隔离、预览和最终结果分离，以及 550 毫秒的常规断句阈值。语义不明确时等待 850 毫秒。识别和朗读依赖本机已安装的语音包，无需加载 Open Skydive 的 Electron 外壳或语音模型。Open Skydive 是社区独立项目，与 OpenAI 的 Skydive 产品分开维护。

## 文本怎样交给翻译服务

- [buildTranslationBody](https://github.com/DeepLcom/deepl-node/blob/bbc14203567ceec385545021d83cb843019c0ee5/src/utils.ts#L311-L371) 规范化语言代码。目标语言必须提供，自动检测时省略源语言。[setTextsAndReturnIsSingular](https://github.com/DeepLcom/deepl-node/blob/bbc14203567ceec385545021d83cb843019c0ee5/src/utils.ts#L438-L453) 把单条输入也转为数组并检查空字符串。
- [translateText](https://github.com/DeepLcom/deepl-node/blob/bbc14203567ceec385545021d83cb843019c0ee5/src/deeplClient.ts#L484-L513) 向 `/v2/translate` 发出 POST 请求并检查响应状态。[parseTextResultArray](https://github.com/DeepLcom/deepl-node/blob/bbc14203567ceec385545021d83cb843019c0ee5/src/parsing.ts#L882-L900) 按响应数组顺序提取译文和检测到的源语言。分段翻译时要保留段落索引，保证拼接顺序。
- [DeepL 文本翻译接口文档](https://developers.deepl.com/api-reference/translate) 说明了鉴权和请求参数。上游分析只涉及官方 SDK 公开代码。没有执行待分析源码、分析专有客户端、访问私有协议或调用付费服务。静态解析无法验证服务可用性，REA 也提示 SDK 的关系图覆盖不全。

## 复现方法

在空目录中使用 PowerShell 7、Node.js 24.22.3、curl 和 tar。下面脚本使用固定版本的 [REA](https://github.com/morluto/rea)（MIT），校验发布包后直接运行其中的 CLI。原始 JSON 含本机路径，保留在本地即可。

```powershell
$ErrorActionPreference = 'Stop'
function Get-ResearchFile([string] $Url, [string] $File) {
    curl.exe -fsSL --retry 4 --retry-all-errors -o $File $Url
    if ($LASTEXITCODE) { throw "Download failed $File" }
}
Get-ResearchFile 'https://registry.npmjs.org/rea-agents/-/rea-agents-7.1.0.tgz' 'rea-agents.tgz'
$sha = (Get-FileHash -Algorithm SHA512 'rea-agents.tgz').Hash
$sri = [Convert]::ToBase64String([Convert]::FromHexString($sha))
if ($sri -cne 'hUVnKHWF5V2E6S8qFzNsCb80Zy4agVynuv1+4ZzHV0Wt8vVZx2M3OESjrOKORLi5fPYysCnWhAoz4mh+obBkFg==') {
    throw 'REA integrity check failed'
}
New-Item -ItemType Directory -Path rea-agents | Out-Null
tar.exe xf rea-agents.tgz --strip-components=1 -C rea-agents
if ($LASTEXITCODE) { throw 'Unpack failed' }

$inputs = @(
    @('openskydive','Valen-Team/open-skydive','cc2df15feb91a208e3a26856192dd4387dd3fad4','desktop',
        'speech.mjs','voice-intent.mjs','speech-pool.mjs','speech-worker.mjs'),
    @('deepl-node','DeepLcom/deepl-node','bbc14203567ceec385545021d83cb843019c0ee5','src',
        'deeplClient.ts','client.ts','parsing.ts','types.ts','utils.ts','errors.ts','glossaryEntries.ts')
)
foreach ($entry in $inputs) {
    $folder,$repo,$rev,$prefix,$files = $entry
    $target = "targets/$folder/$prefix"
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    foreach ($file in $files) {
        Get-ResearchFile "https://raw.githubusercontent.com/$repo/$rev/$prefix/$file" "$target/$file"
    }
    $path = (Resolve-Path "./targets/$folder").Path
    node ./rea-agents/scripts/rea.mjs analyze-javascript-application $path --detail complete --json > "./$folder.json"
    if ($LASTEXITCODE) { throw "REA failed $folder" }
    node -e "const r=require('./$folder.json').normalized_result; console.log(r.root_artifact_sha256, r.statistics, r.semantic_graph.nodes.length)"
}
```

本次两组输入的 `root_artifact_sha256` 分别为

- Open Skydive · `6155078feb3ccd33532fe6b36e2f29622d6cf0b953f8a130bfb9db304c63efac`
- DeepL SDK · `5869a62219eb6ed8393f56d43a3b3d9929832541a7399b82f526210dc40c19fa`
