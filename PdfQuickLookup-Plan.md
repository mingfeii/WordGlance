# PdfQuickLookup 开发计划

项目名暂定为 PdfQuickLookup。目标是在 Windows 上阅读英文 PDF 时，按快捷键就能查单词或短语。优先用 Edge 打开 FPGA 英文手册验证，之后再用其他 PDF 阅读器试用。

## 最终使用方式

| 场景 | 操作 | 结果 |
| --- | --- | --- |
| PDF 文字能选中 | 在阅读器里先选中文字，再按查词快捷键 | 鼠标旁显示原词和中文释义 |
| 扫描版 PDF、图中的文字 | 先按 OCR 快捷键，再拖框，松手确认 | 识别框内英文，在同一个浮窗里显示原文和可查到的释义 |
| 想取消 | 框选时按 Esc | 关闭截图层，回到阅读器 |

快捷键暂用 `Alt+Q` 和 `Alt+W`。默认组合需要在实际 Windows 环境里验证。注册失败时在界面提示，并允许换一个组合。程序在空闲时只接收已注册的快捷键，截图层只处理打开期间的鼠标拖拽。

发布目标是一个轻量、无广告的 Windows 桌面工具。查词和截图识别均在本地完成。扫描版的多行 OCR 可以展示识别出的英文。离线词典负责单词和收录短语的释义。整句翻译留作后续功能。

## 工具栈和 Windows 环境

| 部分 | 选型 |
| --- | --- |
| 应用和界面 | C#、.NET 10 LTS、WPF |
| 系统交互 | Win32 `RegisterHotKey`、`SendInput`，配合 WPF 剪贴板和浮窗 |
| 离线查词 | 用少量自编 JSON 词条验证流程，选定可分发的词库后再决定是否用 SQLite |
| 离线 OCR | Tesseract 5，先用 `tessdata_fast` 的英文识别模型 `eng.traineddata` |
| 开发和验证 | Windows、PowerShell、现有的 VS Code 和本地 Codex |

先在自己的 Windows 电脑上运行：

```powershell
winget install --id Microsoft.DotNet.SDK.10 --exact
```

如果已经装了 .NET 10 SDK，可以直接新开一个 PowerShell 验证：

```powershell
dotnet --list-sdks
```

列表里看到 `10.0.x` 即可开始。在 VS Code 或本地 Codex 打开准备用于新项目的目录。Codex 从该目录创建项目、运行 `dotnet build`，再用 `dotnet run` 启动程序。已有项目时先检查目录和 Git 状态，再继续开发。OCR 的引擎和词库等对应阶段再准备。

官方参考：[Windows 安装 .NET](https://learn.microsoft.com/dotnet/core/install/windows)、[WPF 入门](https://learn.microsoft.com/dotnet/desktop/wpf/get-started/create-app-visual-studio)、[Tesseract 语言模型](https://tesseract-ocr.github.io/tessdoc/Data-Files.html)。

## 开发顺序和验收

### 里程碑 1 · 划词查词

1. 创建一个能在 Windows 上运行的 WPF 项目。实现启用与退出、注册查词快捷键和结果浮窗。
2. PDF 阅读器保有焦点时触发复制。等待剪贴板产生本次复制的文本，并为失败和超时提供简短提示，避免拿到旧文本。记录和验证剪贴板行为，保留用户原有内容时需避免覆盖随后发生的新复制。
3. 用少量自编词条跑通流程，例如 `latency`、`throughput`、`coefficient` 和 `rising edge`。支持大小写归一和去掉首尾标点。查无释义时显示原文和提示。
4. 在 Edge 里用一份英文 PDF 实测。正常选词、没有选中内容、未收录词、连续两次查同一个词、快捷键冲突都要有明确结果。选词后按键，浮窗出现在鼠标附近，并尽量保留阅读器的焦点。

### 里程碑 2 · 截图框选和离线 OCR

1. 快捷键打开框选层，拖拽确定区域，Esc 取消。采集画面时保证遮罩和选框边线不进入待识别图像。
2. 将选区交给 Tesseract，识别到的文字走里程碑 1 的查询和浮窗。验收单词、短语、空白选区和连续框选，并试一次 Windows 缩放为 125% 或 150% 时的截图位置。
3. 用扫描页或实际图像中的词验证，然后断开网络复测查询和 OCR。

### 里程碑 3 · 词库和分发

1. 选定许可和来源清楚的英汉词库，再增加常见词形回退，例如 `coefficients` 查不到时尝试 `coefficient`。补充 FPGA 常用术语。
2. 产出 Windows x64 发布包，包含所需的 OCR 运行文件和模型。在干净的 Windows 用户环境中验证启动、退出和两条查询流程。记录运行依赖与命令。

## 可直接发给本地 Codex 的提示词

```text
我要做一个暂名 PdfQuickLookup 的 Windows 桌面工具，用来读英文 PDF 和 FPGA 手册时快速查单词与短语。请在当前目录检查环境和已有项目，阅读同目录的 PdfQuickLookup-Plan.md（如果存在），直接实现并验证里程碑 1。

最终交互有两条。可选中文本由 PDF 阅读器处理鼠标选取，先选中，再按查词快捷键，在鼠标旁弹出中文释义。扫描版 PDF 先按另一快捷键打开截图层，再拖框，松手后用本地 OCR 识别并复用查词浮窗。空闲时只注册全局快捷键，鼠标拖拽只在截图层打开期间处理。默认快捷键先试 Alt+Q 与 Alt+W，有冲突时提示并允许更换。初版支持离线查单词和已收录的短语，长句翻译后续再考虑。产品保持轻量、无广告，查询内容和截图留在本机。

技术栈用 C# + .NET 10 LTS + WPF。Win32 RegisterHotKey 接收热键，按键触发后在前台 PDF 阅读器里执行复制。用少量自编 JSON 词条起步，例如 latency、throughput、coefficient 和 rising edge。将来截图 OCR 接 Tesseract 5 英文模型。

本次交付要达到「在 Edge 的英文 PDF 里选词 → 按快捷键 → 鼠标旁显示中文释义」。处理剪贴板旧数据、复制超时、未收录词和热键冲突。使窗口尽量不抢占焦点。请先运行 dotnet --list-sdks，已有项目就沿用，空目录就创建一个简单的 WPF 项目。完成后运行 dotnet build，能启动时尝试 dotnet run。给出启动命令和一组简短的 Edge 实测步骤，明确哪些交互已实际测过。OCR、完整词库和发布打包留给后续里程碑。
```

回家后，把这个文件放到项目目录即可。打开本地 Codex 后，复制上面的提示词，或者发送下面这一句：

> 阅读当前目录的 PdfQuickLookup-Plan.md，按末尾的提示词直接开始里程碑 1。
