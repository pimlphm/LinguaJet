# 本机语音与可选的法语、西班牙语朗读

朗读优先使用 Windows 桌面语音。法语或西班牙语声音缺失时，应用会在可执行文件旁的 `voice` 子目录查找 [eSpeak NG 1.52.0](https://github.com/espeak-ng/espeak-ng/releases/tag/1.52.0)。仅本机配置了可选程序。独立 EXE 和源码均不含该程序、动态库或语音数据。其[源代码和许可证](https://github.com/espeak-ng/espeak-ng/tree/1.52.0)采用 GPL-3.0-or-later。该独立进程用标准输入接收 UTF-8 文本，标准输出提供 WAV 音频，音频不写入文件。此项只提供朗读，听写仍需 Windows 对应语言的桌面识别器。

## 可选的本地配置

1. 下载 [官方 espeak-ng.msi](https://github.com/espeak-ng/espeak-ng/releases/download/1.52.0/espeak-ng.msi)，用 PowerShell 的 `Get-FileHash` 对照下表。此 MSI 未签名，表内 MSI 哈希为本机下载后计算值。
2. 下载并解压 [lessmsi v2.12.10](https://github.com/activescott/lessmsi/releases/tag/v2.12.10)，在临时目录执行 `lessmsi.exe x espeak-ng.msi` 静态提取，无需运行安装包。
3. 将提取目录 `espeak-ng\SourceDir\eSpeak NG` 中的两个二进制文件复制到 `bin\voice`，并从其 `espeak-ng-data` 目录复制 `phondata`、`phontab`、`phonindex`、`intonations`、`fr_dict`、`es_dict`、`en_dict` 以及 `lang`、`voices` 子目录到 `bin\voice\espeak-ng-data`。这个子集约占 1.45 MiB。
4. 每次启动子进程都会核对 EXE 和 DLL 的 SHA-256。运行 `build.ps1 -Test` 可测试离线 WAV 合成。移除可选功能只需移走 `voice` 目录。

| 文件 | SHA-256 |
| --- | --- |
| espeak-ng.msi | `7F673C709EA5DD579D3B5EBB98688CC575328A6AB7438D2BC405B88CEDAEAFB9` |
| lessmsi-v2.12.10.zip | `B4848A10DDD66EF34310D1266B69A4CC96B77ABA7C35297C490A34EA52B17016` |
| espeak-ng.exe | `3080EC3822C1B266EF557C710BC79A97D20A7AB133A34BAC308B81AB0AFC733E` |
| libespeak-ng.dll | `E737572DF0A35A32B7BD444537C661C1C916B13B0B91351030C7F1D531307BEB` |
