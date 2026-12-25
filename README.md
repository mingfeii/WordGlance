# WordGlance

面向英文 PDF、FPGA/RTL 技术文档的轻量 Windows 离线查词与 OCR 工具，支持可选在线段落翻译。

## 下载与使用

在 [GitHub Releases](https://github.com/mingfeii/WordGlance/releases) 下载 Windows x64 ZIP，解压整个目录后双击 `WordGlance.exe`。正式公开版包含 .NET 运行时和内置技术词典，无需安装 .NET；通用英汉词库与 Tesseract 需自行准备（参见 [快速使用指南](RELEASE-START.md)）。个人本地完整便携包可使用下方打包脚本生成。

- `Alt+Q` 划词查词；`Alt+W` 截图 OCR（需要 Tesseract）。
- 支持 ECDICT CSV 导入、自定义词典和可选 OpenAI 兼容翻译 API。
- 默认离线；在线翻译仅在用户主动触发时联网。

### 自动发布

`main` 分支和 Pull Request 会执行 Windows 编译和测试；推送 `v*` 版本标签（如 `v0.1.0`）会在测试通过后生成 Windows x64 自包含 ZIP、SHA256 校验文件，并创建 GitHub Release。公开打包使用 `scripts/Build-Release.ps1`，不包含本地 ECDICT、OCR 安装文件或个人数据。

## 里程碑 3c / 4a：日常使用与便携版

- 常用设置自动保存：划词 / OCR 快捷键、启用状态、手动选择的 OCR 路径、启动到托盘、普通弹窗停留时间（3–60 秒）。从托盘退出不会改变下次启动的启用状态。
- 弹窗保留原来的不抢焦点特性，长释义可滚动、鼠标悬停暂停自动关闭，可主动复制释义或关闭。在线翻译仍只在主动点击时发送原文。
- 自定义词条可在词库设置中新建、编辑、删除，优先级为自定义词条 > FPGA 专业词条 > 通用词库，持久化为 `custom-words.json`。
- 同一 Windows 登录会话中只允许运行一个实例，避免全局快捷键竞争。
- 普通构建的数据目录为 `%LOCALAPPDATA%\WordGlance`；便携版凭 `portable.flag` 将个人数据写入程序旁 `UserData`。两种模式数据独立，备份时可复制 UserData；API Key 使用 Windows DPAPI，换电脑需重新配置。

### 构建 Windows x64 便携版

在安装 .NET 10 SDK 和匹配版本 Desktop Runtime 的开发电脑上运行：

```powershell
dotnet restore
.\scripts\Build-Portable.ps1
```

上面的基础包内置私有 .NET Runtime，但不自动打包第三方词库或 OCR。个人本地使用可选择附带已安装的 OCR 与已导入的数据库：

```powershell
.\scripts\Build-Portable.ps1 -OcrDirectory 'C:\Program Files\Tesseract-OCR' -DictionaryPath .\.dictionary-source\lexicon.db
```

产物位于忽略 Git 的 `dist/WordGlance-portable-win-x64-日期时间/` 及同名 ZIP。解压完整目录后双击 `WordGlance.exe` 即可，勿单独复制 EXE。采用 .NET apphost 的相对路径搜索设置，运行时来自包内 `Runtime`；打包脚本检查 apphost 启动、SQLite、实际 OCR（如附带）并保留 host trace。运行目录需可写，无需管理员权限。新便携包默认不拷贝原电脑的个人偏好或密钥。

完整本地包与公开发布包应区分：ECDICT 数据来源许可仍需确认，Tesseract、训练模型及其 DLL 的再分发义务也需梳理后才能进行 GitHub Release。项目本身不提交 `dist`、词库或个人数据。

## 里程碑 3b：可选在线段落翻译

1. 展开主窗口「在线翻译（可选）」，填写 OpenAI 兼容服务的 Base URL（一般以 `/v1` 结尾，也支持完整 `/chat/completions` 地址）、Model Name 和 API Key。
2. 点击「测试连接」会向所填服务发送固定的英文测试句子，不会发送剪贴板或文档内容。测试成功后勾选「启用在线翻译按钮」并保存配置。
3. Alt+Q 划选文本或 Alt+W 截图 OCR 后，先显示原有离线结果。需要翻译整句或整段时，主动点击「在线翻译原文」。独立窗口显示完整原文和译文，支持取消、重试、复制译文及滚动阅读。

- 默认关闭在线翻译；不会自动上传单词或段落。只发送本次选中的文本及翻译提示词，不发送截图图像、词库或剪贴板历史。
- 支持自定义翻译提示词，默认面向技术文档英译中，保留 RTL、FPGA、FIFO 等术语。
- Base URL 远程服务要求 HTTPS，仅本机服务允许 HTTP；不自动跟随重定向。每次请求最多 12,000 字符，超时 60 秒。
- 配置保存在 `%LOCALAPPDATA%\WordGlance\translation.json`，API Key 使用 Windows DPAPI 当前用户加密；不会写入仓库，换电脑需重新配置。在线服务可能产生费用，请勿向未经批准的第三方服务发送敏感文档。
- 已通过 HTTP 模拟测试（请求、返回格式、认证错误、取消、关闭状态不发请求等），真实服务连通性及交互需配置后手动验证。

## 里程碑 3a：离线英汉词库

- 内置 127 条 FPGA/RTL 专业词条，通用词库支持用户自行导入 ECDICT CSV，划词与 OCR 共用同一查询入口。
- 推荐 [ECDICT 基础版](https://github.com/skywind3000/ECDICT/blob/master/ecdict.csv)，下载原始 `ecdict.csv`，在主窗口点击「导入英汉词库 CSV」，选择文件即可。导入完成后无需联网，也不再需要原始 CSV。
- 导入后的数据库位于 `%LOCALAPPDATA%\WordGlance\lexicon.db`；也可在程序目录 `Data/lexicon.db` 放置预生成的数据库（个人词库优先）。使用 Windows 自带 SQLite，无新增 NuGet 依赖。
- 查询优先使用专业词条、通用词精确匹配，再通过词形索引及有限规则回退；支持音标、多行释义和部分不规则词形，不进行整句机器翻译。
- 导入支持取消，先写临时数据库，成功才切换；词库文件、原始 CSV 均不提交 Git。ECDICT 仓库采用 MIT 许可，但数据汇集自多个来源，公开捆绑分发前仍需确认词条来源许可。
- 2026-12-25 完整基础版实测：768,333 个词条、58,615 个词形映射，数据库约 48 MB；导入约 6 秒（本机测试），34 项自动测试通过。当前优先保证用户现有显示分辨率下使用正常，不扩大 DPI 测试范围。

开发者可直接生成词库：

```powershell
dotnet run --project tests/WordGlance.Tests -- --import ecdict.csv .dictionary-source/lexicon.db
```

目标目录应事先创建，且目标数据库文件不存在。

轻量、无广告的 Windows 离线划词工具，面向阅读英文 PDF 和 FPGA 技术手册。

## 里程碑 2 · 截图 OCR

- 默认 Alt+W 打开当前鼠标所在显示器的冻结截图层；拖动选择图像、松开即识别。
- 设置中的「开始截图」和托盘菜单可直接触发，不依赖热键。截图时设置窗口隐藏。
- Esc、右键或再次按 OCR 热键取消；Esc 热键仅在截图窗口存续时注册，无法注册时仍支持窗口内 Esc。
- 框选层透明输入背景、独立顶层窗口；即使初次前台激活失败也不会立即取消。
- 从冻结原图裁剪而非截取遮罩；小区域放大 2 倍后交给 Tesseract；图像通过 stdin 传入，识别结果从 stdout 返回，不写临时图片。
- OCR 与划词分别注册 Alt+W、Alt+Q，可分别选择组合；全局暂停释放两组热键。
- OCR 使用本地 Tesseract 5 和 eng.traineddata。安装后自动检测标准安装位置、PATH，或在设置中手动选择 tesseract.exe。
- 当前仅支持单显示器内的框选（以触发时鼠标所在显示器为准），完整词库及便携发布仍留给里程碑 3。

### OCR 环境

普通 PowerShell 安装（确保安装英文语言模型）：

```powershell
winget install --id tesseract-ocr.tesseract --exact
```

测试：

```powershell
dotnet run --project tests/WordGlance.Tests -- tests/ocr-sample.png
```

也可以在 Edge 打开 `tests/ocr-sample.png` 或 `tests/lookup-sample.pdf`，按 Alt+W，拖框单词或多行。若旧程序仍在托盘，先从菜单退出后再构建/启动新版本。

### 里程碑 2 验证记录（2026-12-25）

- 构建成功（0 错误、0 警告），21 项自动测试通过，其中坐标换算覆盖 100%、125%、150%、反向拖拽、边界裁剪和空选区。
- Tesseract 5.5.6、eng 模型已实际验证，样本 PNG 内五个单词/短语均正确识别。
- 修复窗口立即失焦取消及 Grid 不接收鼠标的潜在问题；新版 Edge 按 Alt+W 显示冻结全屏框选层，实际拖选 latency 后正确显示中文释义。
- 连续第二次框选多行，四个已收录词/短语返回释义；OCR 原文有一个额外字符，实际识别准确率仍受屏幕内容、光标、字体和选区影响。
- 真实 Windows 125%/150% 桌面缩放切换、跨显示器框选、离线断网测试、各取消入口与空白区域尚未完整实测。

## 里程碑 1

- 默认全局快捷键 Alt+Q，支持暂停、托盘驻留、退出，以及 6 种预设组合。
- PDF 阅读器保持前台，释放快捷键后发送 Ctrl+C。
- 只接收本次剪贴板序号变化后的文本；复制超时、空文本、未收录及热键冲突有明确提示。
- 原文与中文释义在鼠标附近显示，约 6 秒后自动关闭；不主动激活窗口。
- 本地 21 条手写 JSON 词条，支持大小写、首尾标点及连续空白归一化。
- 完整词库、词形回退、持续化配置和发布包尚未实现。

## 环境及启动

Windows 10/11，.NET 10 SDK（包含 Windows Desktop 开发组件）。没有第三方 NuGet 包。

在仓库根目录 PowerShell 中：

```powershell
dotnet --list-sdks
dotnet build
dotnet run --project src/WordGlance
```

若 SDK 已安装但命令找不到，先重新打开 PowerShell，或使用安装路径：

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' build
& 'C:\Program Files\dotnet\dotnet.exe' run --project src/WordGlance
```

也可直接运行已构建的 `src/WordGlance/bin/Debug/net10.0-windows/WordGlance.exe`。

### 自动测试

```powershell
dotnet run --project tests/WordGlance.Tests
```

不使用额外测试框架，检查词典加载、已收录数据、大小写、标点、短语、空白、未收录及连续查询。

### Edge 手动验收

1. 启动 WordGlance，确认设置窗显示快捷键已启用；点击隐藏到托盘。
2. 在 Edge 打开可选中文字的英文 PDF（仓库内提供 `tests/lookup-sample.pdf`），选择一个词并释放鼠标，再按 Alt+Q。
3. 测试 latency、throughput、coefficient、rising edge，查看鼠标附近释义以及阅读器焦点。
4. 取消文本选中，再按快捷键：应出现未取得文本或超时，而不是上一次词条。
5. 选中未收录的单词：显示原文和暂无释义。
6. 连续两次查相同词：应每次取得新的复制结果。
7. 先在另一应用复制一段纯文本，然后查询 PDF，再粘贴查看旧内容是否恢复；应用不会恢复富文本、图片等复杂格式。若查询过程中发生新的剪贴板操作，将跳过检测到的新剪贴板变化之后的恢复。
8. 在另一个实例中选用已经被占用的热键：应提示注册失败，并可切换到其他组合。测试结束后退出额外实例。
9. 托盘菜单暂停后快捷键不应触发；退出后释放热键。

### 剪贴板与边界

WordGlance 不预先清空剪贴板。通过 Win32 剪贴板序号避免直接读取旧值；在等待过程中如果前台窗口变化，会取消查询。对于空剪贴板或仅包含标准文本格式的旧剪贴板，尝试备份并恢复；恢复时持有剪贴板锁，并再次核对读取结果时的序号，避免覆盖之后已经发生的复制。原剪贴板含富文本、自定义格式、图片或恢复失败时，保留复制后的剪贴板。Windows 不提供复制事件的可靠来源标识，并发程序在复制等待期间更新剪贴板仍可能被误判，因此查词时避免同时在其他工具进行复制。高权限阅读器可能拒绝普通权限应用模拟按键。所有查询均在本机，无联网、无文本持久化。

## 2026-12-25 验证记录

- .NET SDK 10.0.405；Windows Desktop Runtime 10.0.16。
- 解决方案构建成功：0 警告、0 错误。词典自动测试 9/9 通过。
- Windows 实际启动成功，Alt+Q 注册成功。
- Edge 打开仓库内样例 PDF，实际观察到 latency、throughput、coefficient、rising edge 的中文浮窗，选区保留；同一单词连续触发可显示释义。
- 无文本选择时设置界面报告复制超时；unlistedword 显示原文及暂无释义。
- 第二实例注册 Alt+Q 报错 1409，切换 Alt+W 注册成功，随后正常退出。
- 查询状态报告已恢复原文本剪贴板；未独立通过粘贴核对每种剪贴板格式，也未验证多显示器、高 DPI、并发复制竞争或其他阅读器。
- 由于自动化环境限制访问用户 NuGet 配置，构建时使用了仓库内被 Git 忽略的临时 CLI/NuGet 目录；项目本身无第三方依赖。
