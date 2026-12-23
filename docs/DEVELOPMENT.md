# 开发文档

## 目录

```
data/    原始题库，只读，不进仓库
Pack/    .ieltspack 格式、解析器和打包工具（见 Pack/FORMAT.md）
App/     macOS App
docs/    文档和 README 的截图
build/   所有产物，可随时删除
```

## 两个版本

| | 离线版 | 普通版 |
|---|---|---|
| 安装包 | 内置完整题库，约 2.8 GB | 只含程序 |
| 题库 | 固定使用内置题库，不能更换 | 可选择本地的 `.ieltspack` 文件，或使用在线题库：按需下载，也可一次下载全部 |
| 题库更新 | 随 App 更新 | 在线题库在 App 内更新 |

两个版本是同一份程序：App 内有题库包时按离线版运行，否则按普通版运行。在线题库的地址写在 App 里，用户不能修改；没有设置地址时，普通版只能打开本地题库包。两个版本共用做题记录，互相替换安装不会丢失。

## 构建

| 命令 | 作用 | 需要 |
|---|---|---|
| `make pack` | 由 `data/` 生成题库包和 `latest.json` | Swift 6，Linux 或 Mac |
| `make sample` | 生成自编内容的小样例包，没有 `data/` 时用于开发和测试 | Swift 6，Linux 或 Mac |
| `make test` | 运行测试；在 Mac 上包含 App 单元测试和界面测试 | Mac 部分需要 Xcode 26 或更新版本和已登录的桌面 |
| `make offline` | 生成离线版 DMG | Mac、Xcode、`build/` 中的题库包 |
| `make standard` | 生成普通版 DMG | Mac、Xcode |
| `make release-files` | 生成离线版 DMG，并分成 GitHub 能接受的大小，放在 `build/release/` | 同 `make offline` |
| `make release` | 同上，并创建 GitHub Release 草稿 | 另需登录 `gh` |

存储桶地址和 GitHub 仓库名在 `App/Config.xcconfig` 中设置，两者都会写入 App，不要在其中放任何密钥。

没有 Xcode 的 Mac 也能打包：从 GitHub Actions 下载 `IELTS-Expert-app` 并解压，再运行 `make offline APP="<路径>/IELTS Expert.app"`。

### Nix 开发环境

装了 Nix（启用 flakes）的机器可以运行 `nix develop` 进入开发环境；用 direnv 的话，运行一次 `direnv allow`，之后进入目录时自动启用。

Nix 提供 make、Python 和 gh，版本由 `flake.lock` 固定。Apple 的许可不允许由 Nix 提供 Xcode，所以 Mac 上要先从 App Store 安装 Xcode 并打开一次；环境会自动找到它，不需要运行 `xcode-select`。Linux 上还需要自行安装 Swift 6。

### 测试

界面测试（`make test-ui`）会控制鼠标和键盘，运行时不要使用这台 Mac。开发版和正式版的标识与数据目录不同，测试不会影响已安装的 App、做题记录和设置。

每次推送到 `main`，GitHub Actions 都会编译并运行全部测试。题库不在仓库中，界面测试使用 `make sample` 生成的样例包。

## 发布

1. 在 `App/Config.xcconfig` 中修改 `MARKETING_VERSION`，并在 `CHANGELOG.md` 中写好同名小节，提交并推送。
2. 题库有变化时运行 `make pack`。
3. 在有题库包的 Mac 上运行 `make release`，它会生成离线版 DMG 并创建 Release 草稿。
4. 在 GitHub 检查草稿，然后正式发布。用户的 App 会在 24 小时内检测到新版本。

GitHub 的单个文件不能超过 2 GiB，所以离线版 DMG 由 `hdiutil segment` 分成 `.dmg` 和 `.002.dmgpart` 两个文件。macOS 26 和 27 可以直接双击打开；macOS 15 的 Finder 打不开，只能用 `hdiutil attach`。

使用在线题库时，还要在发布前把题库包传到存储桶，**最后**上传 `latest.json`；已有文件不要覆盖。存储桶需要公开可读、支持 HTTPS 和 Range 请求；`latest.json` 建议设置 `Cache-Control: no-cache`。设置了存储桶地址后，`make release` 会同时附上普通版。

App 使用 ad-hoc 签名，用户首次打开时需要在“系统设置 → 隐私与安全性”中允许，说明已放在 DMG 里。
