<div align="center">

<img src="macOS/IELTSExpert/Resources/Assets.xcassets/AppIcon.appiconset/icon_256.png" width="128" alt="IELTS Expert 图标">

# IELTS Expert

**macOS 和 Windows 上的雅思练习与模考软件**

[![最新版本](https://img.shields.io/github/v/release/moeleak/IELTS-Expert?label=%E7%89%88%E6%9C%AC)](https://github.com/moeleak/IELTS-Expert/releases/latest)
![macOS 15+](https://img.shields.io/badge/macOS-15%2B-black?logo=apple)
![Windows 10 2004+](https://img.shields.io/badge/Windows-10%202004%2B-0078D4)
[![测试](https://github.com/moeleak/IELTS-Expert/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/moeleak/IELTS-Expert/actions/workflows/build.yml)

[**下载**](https://github.com/moeleak/IELTS-Expert/releases/latest) · [更新日志](CHANGELOG.md) · [开发文档](docs/DEVELOPMENT.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/reading-native-dark.png">
  <img src="docs/images/reading-native.png" alt="阅读练习：左侧文章，右侧题目，文章中有高亮和笔记">
</picture>

</div>

听力、阅读、写作的练习、精听、错题和全真模考都在一个原生 App 里。题库可以按需下载，也可以用内置完整题库的离线版：

| 听力 | 阅读 | 写作 | 拼写 | 机经回忆 |
|:---:|:---:|:---:|:---:|:---:|
| 340 套 | 279 套 | 376 题 | 73 套 | 121 篇 |

## 功能

### 仿照机考的做题界面

布局、配色和操作方式仿照雅思机考：底部题号导航、可拖动的分栏、Note / Highlight、笔记面板、三种配色和三档文字大小。喜欢系统风格的话，也可以在设置里换成 macOS 或 Windows 原生界面。

<img src="docs/images/reading-computer.png" alt="机考界面的阅读题，右侧是笔记面板">

| 听力 | 写作 |
|:---:|:---:|
| <img src="docs/images/listening-computer.png" alt="机考界面的听力填表题"> | <img src="docs/images/writing-computer.png" alt="机考界面的写作 Task 1"> |

### 逐题复盘

交卷后马上看到对错和解析。点“定位原文”，文章会标出答案所在的句子；听力则直接从那一句开始播放。

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/review-dark.png">
  <img src="docs/images/review.png" alt="复盘：原文定位、对错标记和解析">
</picture>

### 精听与模考

| 精听 | 全真模考 |
|:---:|:---:|
| <img src="docs/images/intensive.png" alt="精听：逐句列表和逐词高亮"> | <img src="docs/images/mock.png" alt="全真模考：选择或随机抽取试卷"> |
| 逐词高亮、单句循环、变速和听写，点句子从句首播放，点当前句中的单词从那里开始播放 | 随机抽题或自己选卷，统一计时；听力只播一遍，听力和阅读交卷后估算分数 |

### 题库与记录

按题型、Part 和完成状态筛选，搜索中英文标题。做题进度自动保存，随时可以继续；错题自动进入错题本，做对后移出。

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/library-dark.png">
  <img src="docs/images/library.png" alt="题库列表，显示题型、平均正确率和完成状态">
</picture>

还有拼写训练、机经回忆、写作草稿与历史版本、深色模式，以及简体中文和英文界面。

### Windows 版

上面是 macOS 版的截图。Windows 版功能相同，机考界面也一样，其他界面使用 Windows 原生风格：

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-reading-native-dark.png">
  <img src="docs/images/windows-reading-native.png" alt="Windows 版的阅读练习：左侧文章，右侧题目，文章中有高亮和笔记">
</picture>

| 题库 | 逐题复盘 |
|:---:|:---:|
| <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-library-dark.png"><img src="docs/images/windows-library.png" alt="Windows 版的题库列表，显示题型、平均正确率和完成状态"></picture> | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-review-dark.png"><img src="docs/images/windows-review.png" alt="Windows 版的复盘：原文定位、对错标记和解析"></picture> |

## 安装

### macOS

需要 macOS 15 或更高版本，支持 Apple 芯片和 Intel。两个版本功能相同，在[下载页](https://github.com/moeleak/IELTS-Expert/releases/latest)选一个：

| | 普通版 | 离线版 |
|---|---|---|
| 文件 | `IELTS-Expert-<版本>.dmg` | `IELTS-Expert-Offline-<版本>.dmg` 和 `….002.dmgpart` |
| 大小 | 约 12 MB | 约 2.8 GB |
| 题库 | 打开哪套题就下载哪套，也可以一次全部下载；也能打开本机的题库文件 | 已内置，不联网也能用 |

1. 下载安装包。离线版要下载**两个**文件，放在同一个文件夹，不要改名。
2. 双击 `.dmg` 文件，把 IELTS Expert 拖入“应用程序”。
3. 首次打开会被 macOS 拦截，因为软件没有 Apple 开发者签名。到“系统设置 → 隐私与安全性”，在“安全性”中点“仍要打开”。
4. 普通版第一次启动时，选“在线题库”。

> **在 macOS 15 上安装离线版**：双击分成两个文件的 `.dmg` 会提示“无法打开”，这是系统的限制，macOS 26 及更高版本没有这个问题。请打开“终端”，运行下面的命令（按实际位置和版本修改路径），再从 Finder 边栏打开 IELTS Expert 磁盘：
>
> ```sh
> hdiutil attach ~/Downloads/IELTS-Expert-Offline-1.0.1.dmg
> ```

**在 App 内更新**。从 1.0.2 或更早的版本升级时，还需要手动安装一次带有更新功能的版本。之后在侧栏点「有新版本」，或在「IELTS Expert」菜单中选「检查更新…」，按提示安装并重新启动即可。在「设置 → 通用」里开启「退出时自动安装 App 更新」后，App 会在后台下载更新，退出时安装，做题时不会强制重启。

两种版本都会保留做题记录。离线版只更新程序，继续使用已有题库。首次安装或需要更换离线题库时，请下载完整离线版。发布页里的 `appcast*.xml` 和 `Offline-Update` 压缩包由 App 使用，无需手动下载。

### Windows

需要 Windows 10 2004 或更高版本，支持 x64 和 ARM64。安装时不需要管理员权限。两个版本用同一个安装程序，在[下载页](https://github.com/moeleak/IELTS-Expert/releases/latest)选一个：

| | 普通版 | 离线版 |
|---|---|---|
| 文件 | `IELTS-Expert-<版本>-Setup.exe` | 同一个 `Setup.exe`，再加 `….ieltspack.001` 和 `….ieltspack.002` |
| 大小 | 约 110 MB | 约 3.4 GB |
| 题库 | 打开哪套题就下载哪套，也可以一次全部下载；也能打开本机的题库文件 | 已内置，不联网也能用 |

1. 下载安装程序。离线版要下载**三个**文件，放在同一个文件夹，不要改名。
2. 打开 `Setup.exe`。软件没有代码签名证书，Windows 会提示“已保护你的电脑”：点“更多信息”，再点“仍要运行”。
3. 普通版第一次启动时，选“在线题库”。

> **智能应用控制**：如果“Windows 安全中心 → 应用和浏览器控制 → 智能应用控制”是开启的，没有签名的软件无法运行，也没有放行按钮。

从 1.0.3 或更早版本升级时，还需手动运行一次新版 `Setup.exe`。以后可在「设置 → 通用」中检查更新，点「立即更新」下载并验证安装包，再点「重启并更新」。也可以开启「退出时自动安装 App 更新」，后台下载完成后，在下一次正常退出时安装。练习和模考期间不会强制重启。

两种版本都只更新程序，保留做题记录和已安装的题库。发布页中的 `windows-update.json` 由 App 自动读取。卸载时会删除下载的题库和更新缓存，做题记录仍然保留。

## 快捷键

| macOS | Windows | 作用 |
|---|---|---|
| <kbd>⌘</kbd> <kbd>[</kbd> / <kbd>]</kbd> | <kbd>Ctrl</kbd> <kbd>[</kbd> / <kbd>]</kbd> | 上一题 / 下一题 |
| <kbd>⌘</kbd> <kbd>D</kbd> | <kbd>Ctrl</kbd> <kbd>D</kbd> | 标记当前题 |
| <kbd>⌘</kbd> <kbd>P</kbd> | <kbd>Ctrl</kbd> <kbd>P</kbd> | 播放 / 暂停 |
| <kbd>空格</kbd> | <kbd>空格</kbd> | 复盘听力：播放 / 暂停 |
| <kbd>⌥</kbd> <kbd>⌘</kbd> <kbd>←</kbd> / <kbd>→</kbd> | <kbd>Alt</kbd> <kbd>←</kbd> / <kbd>→</kbd> | 后退 / 前进 5 秒 |
| <kbd>⌘</kbd> <kbd>↑</kbd> / <kbd>↓</kbd> | <kbd>Alt</kbd> <kbd>↑</kbd> / <kbd>↓</kbd> | 精听：上一句 / 下一句 |
| <kbd>⌘</kbd> <kbd>R</kbd> | <kbd>Ctrl</kbd> <kbd>R</kbd> | 精听：重听本句 |
| <kbd>⌘</kbd> <kbd>+</kbd> / <kbd>−</kbd> / <kbd>0</kbd> | <kbd>Ctrl</kbd> <kbd>+</kbd> / <kbd>−</kbd> / <kbd>0</kbd> | 放大 / 缩小 / 还原文字 |
| <kbd>⌃</kbd> <kbd>⌘</kbd> <kbd>S</kbd> | <kbd>Ctrl</kbd> <kbd>Shift</kbd> <kbd>S</kbd> | 显示 / 隐藏边栏 |
| <kbd>⌃</kbd> <kbd>⌘</kbd> <kbd>F</kbd> | <kbd>F11</kbd> | 全屏 |

## 隐私

做题记录、笔记和作文只保存在这台电脑上，不会上传。位置在 macOS 上是 `~/Library/Application Support/IELTSExpert`，在 Windows 上是 `%LOCALAPPDATA%\IELTSExpert`。App 只在检查更新和下载在线题库时联网。

## 开发

题库解析、判分、做题流程、做题记录、下载和更新都在 [`Core/`](Core) 里，用 Rust 编写，两个平台共用。界面各用系统原生的框架：macOS 版是 Swift 6 和 SwiftUI，Windows 版是 C# 和 WinUI 3。题库使用自定义的单文件格式 [`.ieltspack`](Core/FORMAT.md)，打包工具可以在 Linux 和 macOS 上运行。

构建、测试和发布的方法见[开发文档](docs/DEVELOPMENT.md)，提交代码前请先看 [AGENTS.md](AGENTS.md)。

---

<sub>截图中的题目和记录是为演示自编的。IELTS 是其所有者的注册商标；本软件是独立项目，与 IELTS 官方没有关联。估算分数仅供参考。</sub>
