# GlassReader

一个透明、悬浮、无边框的 Windows 本地阅读器，用来读 TXT 和 EPUB。鼠标移上去才出现工具栏，移开只剩正文。

单个 exe，不用安装，不联网。Win10 / Win11 自带它需要的 .NET Framework 4.8。

![界面预览](docs/preview.png)

## 功能

- **TXT 和 EPUB**：拖进窗口就能读。TXT 自动识别 UTF-8、UTF-16、GBK/GB18030 编码；EPUB 只显示文字。
- **目录**：EPUB 用书里自带的目录；TXT 自动识别“第 X 章 / 回 / 卷”、序章、楔子、番外、Chapter 1 等章节标题。
- **外观**：字体、字号、文字颜色、背景颜色任意调，背景不透明度 0–100%（0 为全透明），内置几个一键主题。
- **悬停显示**：工具栏和进度条只在鼠标移到窗口上时出现。
- **不占任务栏**：运行时只在右下角托盘里有一个图标，点它隐藏 / 显示窗口，按 Esc 也能一键藏起来。
- **鼠标移开也能翻页**：阅读窗口是当前窗口时，鼠标在哪儿滚轮都是翻页；也可以设成始终接管滚轮。
- **滚轮和按键可自定义**：每格滚几行或整页翻页；上下滚动、翻页、上一章 / 下一章的按键都能改。
- **自动记住**：窗口位置和大小、全部设置、最近 12 个文件各自读到的位置。
- **大文件**：只排版当前可见的段落，几十 MB 的小说也能很快打开。

详细用法和快捷键见 [使用说明.txt](使用说明.txt)。

## 下载

直接下载仓库里的 [GlassReader.exe](GlassReader.exe) 双击运行；或者到 [Releases](../../releases) 下载 `GlassReader.zip`。

第一次运行如果弹出“Windows 已保护你的电脑”，点“更多信息”→“仍要运行”——exe 没有数字签名。不放心可以自己从源码编译，见下一节。

## 从源码编译

不需要 Visual Studio，也不需要装任何 SDK：双击 `build.bat`，它会用 Windows 自带的 C# 编译器（`csc.exe`）把 `src` 目录编译成 `GlassReader.exe`。

因为用的是系统自带的老编译器，源码只能用 C# 5 的语法。

每次推送，GitHub Actions 都会在 Windows 上跑一遍同样的编译；在 GitHub 上发布一个带 `v1.2` 这类标签的 Release 时，会自动把编译好的 `GlassReader.zip` 传上去。

## 源码结构

| 文件 | 内容 |
| --- | --- |
| `src/Program.cs` | 入口、DPI 设置 |
| `src/MainWindow.cs` | 窗口、工具栏、悬停显示 / 隐藏、打开文件、滚轮和按键 |
| `src/MainWindow.Panels.cs` | 设置、目录、最近文件三个弹出面板 |
| `src/MainWindow.Tray.cs` | 托盘图标、隐藏到托盘、只运行一份 |
| `src/Controls.cs` | 滑块、开关、分段选择、色块、调色板、列表等自绘控件 |
| `src/TextView.cs` | 正文排版与滚动 |
| `src/TextLoader.cs` | 读纯文本：编码识别与分段 |
| `src/EpubLoader.cs` | 读 EPUB：解压、抽取正文、读取书里的目录 |
| `src/Chapters.cs` | TXT 的章节识别 |
| `src/WheelHook.cs` | 鼠标移开后仍能收到滚轮 |
| `src/Settings.cs` | 设置的读写 |

界面是 WPF，全部用代码写成，没有 XAML。设置保存在 exe 同目录的 `GlassReader.ini`（目录不可写时保存到 `%AppData%\GlassReader`），删掉就恢复默认。

## 已知限制

- 不支持 PDF、DOCX、MOBI、AZW3。
- EPUB 不显示图片，也不使用书里自带的字体和版式；带 DRM 加密的书、纯图片的漫画和扫描版、版式固定的图文书读不了，打开时会提示。
- 以管理员身份运行的程序窗口上，Windows 不允许接管滚轮。

## 许可证

[MIT](LICENSE)
