# WordGlance — Windows x64

解压整个 ZIP 到可写的文件夹，双击 `WordGlance.exe` 即可运行。不需要安装 .NET SDK 或 .NET Runtime；不要单独复制 EXE。

- **Alt+Q**：先选中可复制的英文文本，再按快捷键查词。
- **Alt+W**：截图框选英文内容并识别（需下载并安装 Tesseract 5，包含 `eng.traineddata`）。可从 [Tesseract 文档](https://tesseract-ocr.github.io/tessdoc/Installation.html) 获取 Windows 安装方式。安装后在 WordGlance 设置中检测或选定 `tesseract.exe`。
- 完整英汉字典：自行下载 [ECDICT 基础版 CSV](https://github.com/skywind3000/ECDICT/blob/master/ecdict.csv)，在主窗口点「导入英汉词库 CSV」。公开包仅附带项目自行编写的技术词典。
- 在线段落翻译（可选）：输入自有 OpenAI 兼容 API 配置并启用；只在主动点击在线翻译或测试连接时联网。
- 关闭主窗口会隐藏至系统托盘，托盘菜单可重新打开或完全退出。
- 便携模式个人数据保存在 `UserData`，API Key 使用 Windows 当前用户加密，跨电脑时重新输入。保留旧目录的 `UserData` 以便备份、升级；退出 WordGlance 后再复制。

软件 MIT 许可。公开包不包含 ECDICT 数据、Tesseract 及用户私有配置。第三方组件分别遵循自己的许可。
