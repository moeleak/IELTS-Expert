# IELTS Expert

macOS 上的雅思做题软件，题库存放在单个 `.ieltspack` 文件中。需要 macOS 15 或更高版本。

- **练习**：听力、阅读、写作，自动保存，交卷后逐题看解析并定位原文
- **训练**：精听（逐词高亮、单句循环、听写）、拼写、机经回忆
- **考试**：全真模考，听力只播一遍，听力和阅读估算分数段
- **记录**：历史、错题本
- **语言**：简体中文和英文界面，默认跟随系统，可在设置中选择

## 两个版本

| | 普通版 | 离线版 |
|---|---|---|
| 安装包 | 只含程序 | 约 3.4 GB，内置完整题库 |
| 题库 | 可选择本地的 `.ieltspack` 文件，或使用在线题库：按需下载，也可一次下载全部 | 固定使用内置题库，不能更换 |
| 题库更新 | 在线题库在 App 内更新 | 随 App 更新 |
| 发布位置 | GitHub Release | 存储桶 |

两个版本是同一份程序：App 内有题库包时按离线版运行，否则按普通版运行。在线题库的地址写在 App 里，用户不能修改。做题记录保存在 `~/Library/Application Support/IELTSExpert`，互相替换安装不会丢失。

## 目录

```
data/    原始题库，只读，不进仓库
Pack/    .ieltspack 格式、解析器和打包工具（见 Pack/FORMAT.md）
App/     macOS App
build/   所有产物，可随时删除
```

## 构建

| 命令 | 作用 | 需要 |
|---|---|---|
| `make pack` | 由 `data/` 生成题库包和 `latest.json` | Swift 6，Linux 或 Mac |
| `make sample` | 生成自编内容的小样例包，没有 `data/` 时用于开发和测试 | Swift 6，Linux 或 Mac |
| `make test` | 运行测试；在 Mac 上包含 App 单元测试和界面测试 | Mac 部分需要 Xcode 26 和已登录的桌面 |
| `make offline` | 生成离线版 DMG | Mac、Xcode 26、`build/` 中的题库包 |
| `make standard` | 生成普通版 DMG；没有设置存储桶地址时，只能打开本地题库包 | Mac、Xcode 26 |
| `make release` | 生成普通版 DMG，并创建 GitHub Release 草稿 | 推送版本标签时由 GitHub Actions 自动运行 |

### Nix 开发环境

装了 Nix（启用 flakes）的机器可以运行 `nix develop` 进入开发环境；用 direnv 的话，运行一次 `direnv allow`，之后进入目录时自动启用。

Nix 提供 make、Python 和 gh，版本由 `flake.lock` 固定。Apple 的许可不允许由 Nix 提供 Xcode，所以 Mac 上要先从 App Store 安装 Xcode 并打开一次；环境会自动找到它，不需要运行 `xcode-select`。Linux 上还需要自行安装 Swift 6。

界面测试（`make test-ui`）会控制鼠标和键盘，运行时不要使用这台 Mac。开发版和正式版的标识与数据目录不同，测试不会影响已安装的 App、做题记录和设置。

没有 Xcode 的 Mac 也能打包：从 GitHub Actions 下载 `IELTS-Expert-app` 并解压，再运行 `make offline APP="<路径>/IELTS Expert.app"`。

每次推送到 `main`，GitHub Actions 都会编译并运行全部测试。题库不在仓库中，界面测试使用 `make sample` 生成的样例包。

存储桶地址和 GitHub 仓库名在 `App/Config.xcconfig` 中设置，两者都会写入 App，不要在其中放任何密钥。

## 参与开发

提交说明、代码注释和界面文字的约定见 [AGENTS.md](AGENTS.md)。

## 发布

1. 在 `App/Config.xcconfig` 中修改 `MARKETING_VERSION`，并在 `CHANGELOG.md` 中写好同名小节。
2. 题库有变化时运行 `make pack`。
3. 推送标签 `v<版本>`。GitHub Actions 会生成普通版 DMG 并创建 Release 草稿。
4. 在有题库包的 Mac 上运行 `make offline`。
5. 向存储桶上传题库包和离线版 DMG，**最后**上传 `latest.json`。已有文件不要覆盖。
6. 在 GitHub 检查草稿，然后正式发布。用户的 App 会在 24 小时内检测到新版本。

存储桶需要公开可读、支持 HTTPS 和 Range 请求；`latest.json` 建议设置 `Cache-Control: no-cache`。

App 使用 ad-hoc 签名，用户首次打开时需要在“系统设置 → 隐私与安全性”中允许，说明已放在 DMG 里。
