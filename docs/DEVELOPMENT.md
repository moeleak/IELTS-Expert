# 开发文档

## 目录

```
Core/     两个 App 共用的核心库和打包工具（Rust），.ieltspack 格式见 Core/FORMAT.md
macOS/    macOS App 的界面（Swift、SwiftUI）
Windows/  Windows App 的界面（C#、WinUI 3）
Shared/   两个平台共用的版本号、地址、翻译、图标原图和下载说明
docs/     文档和 README 的截图
data/     原始题库，只读，不进仓库
build/    所有产物，可随时删除
```

题库、判分、练习、记录、下载和更新的规则都写在 `Core/` 里，App 只负责界面。只有一个平台用到的文件放在那个平台的目录里，两个平台都用的文字、图标和设置放在 `Shared/`。

`Shared/Icon.svg` 是图标的原图，编译时不会用到。修改后要重新生成 `macOS/IELTSExpert/Resources/Assets.xcassets` 里的 PNG 和 `Windows/App/Assets/AppIcon.ico`。

## 两个版本

| | 离线版 | 普通版 |
|---|---|---|
| 安装包 | 内置完整题库，约 2.8 GB | 只含程序 |
| 题库 | 固定使用内置题库，不能更换 | 可选择本地的 `.ieltspack` 文件，或使用在线题库：按需下载，也可一次下载全部 |
| 题库更新 | 安装完整离线版时更换，App 内更新只更新程序 | 在线题库在 App 内更新 |

两个版本使用同一份程序。Mac 离线版首次安装时内置题库，应用内更新后通过 `IELTSOfflineUpdate` 标记继续使用已保留的题库。Windows 上题库包放在程序目录里。在线题库的地址写在 App 里，用户不能修改；没有设置地址时，普通版只能打开本地题库包。两个版本共用做题记录，互相替换安装不会丢失。

## 构建

| 命令 | 作用 | 需要 |
|---|---|---|
| `make pack` | 由 `data/` 生成题库包和 `latest.json` | Rust，Linux 或 Mac |
| `make sample` | 生成自编内容的小样例包，没有 `data/` 时用于开发和测试 | Rust，Linux 或 Mac |
| `make core` | 编译 Mac 版用的核心库，并生成调用它的 Swift 代码 | Rust，Linux 或 Mac |
| `make test-core` | 测试核心库和打包工具 | Rust，Linux 或 Mac |
| `make test-mac-core` | 测试核心库和 Mac 界面之间的 Swift 类 | Rust、Swift 6，Linux 或 Mac |
| `make test-windows-core` | 测试核心库和 Windows 界面之间的 C# 类 | Rust、.NET 10、Python，任何系统 |
| `make test` | 运行 `test-core` 和 `test-mac-core`；在 Mac 上还有 App 单元测试和界面测试 | 同上；Mac 部分需要 Xcode 26 或更新版本和已登录的桌面 |
| `make offline` | 生成离线版 DMG | Mac、Xcode、Rust、`build/` 中的题库包 |
| `make standard` | 生成普通版 DMG | Mac、Xcode、Rust |
| `make release-files` | 生成安装包、离线分卷、签名更新清单和校验文件，放在 `build/release/` | 同 `make offline`，另需 Python 3 和发布用钥匙串 |
| `make release` | 同上，并创建 GitHub Release 草稿 | 另需登录 `gh` |
| `make release-files-windows` | 从 GitHub Actions 下载 Windows 安装程序，并分割题库包，放在 `build/release-windows/` | Linux、已登录的 `gh`、`build/` 中的题库包 |
| `make release-windows` | 同上，并加到 `make release` 创建的草稿里 | 同上 |

Rust 用 [rustup](https://rustup.rs) 安装，版本写在 `Core/rust-toolchain.toml` 里，会自动下载。Linux 上还需要 C 编译器。

存储桶地址和 GitHub 仓库名在 `Shared/Config.xcconfig` 中设置，两者都会写入 App，不要在其中放任何密钥。

没有 Xcode 和 Rust 的 Mac 也能打包：从 GitHub Actions 下载 `IELTS-Expert-app` 并解压，再运行 `make offline APP="<路径>/IELTS Expert.app"`。

### Nix 开发环境

装了 Nix（启用 flakes）的机器可以运行 `nix develop` 进入开发环境；用 direnv 的话，运行一次 `direnv allow`，之后进入目录时自动启用。

Nix 提供 make、Python、gh、.NET 10 和 Rust，版本由 `flake.lock` 固定；Mac 上提供的是 rustup，Rust 的版本仍由 `Core/rust-toolchain.toml` 决定。Apple 的许可不允许由 Nix 提供 Xcode，所以 Mac 上要先从 App Store 安装 Xcode 并打开一次；环境会自动找到它，不需要运行 `xcode-select`。Linux 上还需要自行安装 C 编译器；只有 `make test-mac-core` 需要 Swift 6。

### 核心库

```
Core/
  ielts-core/  核心库：题库格式、判分、练习、记录、下载和更新
  ieltspack/   打包工具
  bindgen/     生成调用核心库的 Swift 和 C# 代码
```

- 接口用 [UniFFI](https://mozilla.github.io/uniffi-rs/) 导出。生成的 Swift 和 C# 代码是编译产物，不进仓库；两种语言里的名称在 `Core/ielts-core/uniffi.toml` 中调整。
- 核心库用带锁的对象保存状态，任何线程都可以调用。两个 App 各有一层很薄的类：调用之后读取新状态，只把变了的属性通知界面。规则不要写在这一层。
- 判分、估分、字数、听写等规则的期望值在 `Core/ielts-core/tests/vectors/`，那里还有 1.0.0 留下的记录和下载，用来保证旧文件仍能使用。
- 用真实题库包测试：在 `Core/` 中运行 `PACK_PATH=<题库包的完整路径> cargo test -p ielts-core --test real_pack -- --ignored`。
- 提交前在 `Core/` 中运行 `cargo fmt --all` 和 `cargo clippy --workspace --all-targets -- -D warnings`，GitHub Actions 也会检查。

### macOS 版

```
macOS/
  IELTSExpert.xcodeproj/  Xcode 项目，引用 macOS/Core/ 和 Shared/
  Core/                   核心库和界面之间的 Swift 类，以及它们的测试
  IELTSExpert/            界面，以及声音、代理等只有 Mac 需要的部分
  IELTSExpertTests/       单元测试
  IELTSExpertUITests/     界面测试
  DMG/                    随 DMG 附上的打开说明
```

- 用 Xcode 打开项目之前，先运行一次 `make core`；改动 `Core/` 之后也要再运行。`make` 的其他命令会自动编译核心库。在 Xcode 里编译 Release 版之前，要先运行 `make core-release`，它同时支持 Apple 芯片和 Intel。
- 做题记录保存在 `Records.sqlite`。早先的版本用 SwiftData 保存在 `Records.store`，App 首次启动时会导入，原文件不会改动；换回旧版后又新增的记录，会在下次启动新版时导入。`macOS/IELTSExpert/Storage/EarlierRecords.swift` 里的模型描述的是旧文件，不要修改。

### Windows 版

```
Windows/
  Bridge/        核心库和界面之间的 C# 类，编译时会一起编译核心库
  Bridge.Tests/  它们的测试，在 Linux、macOS 和 Windows 上都能运行
  App/           WinUI 3 界面
  UITests/       界面测试
  Installer/     安装程序和它的测试
```

- 翻译和 Mac 版共用 `Shared/Strings/` 中的文件；Windows 独有的文字放在 `Windows/Bridge/Resources/Windows.xcstrings`。
- 界面只能在 Windows 上编译和运行：`dotnet build Windows/App -p:Platform=x64`（或 `ARM64`）。除了 .NET 10，还需要 Rust 和 Visual Studio 的 C++ 生成工具；编译 ARM64 版时，还要安装其中的 Clang。没有 Windows 电脑时，推送后从 GitHub Actions 下载 `IELTS-Expert-Preview-x64` 或 `IELTS-Expert-Preview-arm64`，解压后运行 `IELTSExpert.exe`。
- 预览版的数据放在单独的 `%LOCALAPPDATA%\IELTSExpert-Preview`，并接受测试用的启动参数，例如 `-PackPath sample.ieltspack -Language en`。正式版不接受这些参数。

### 测试

界面测试（`make test-ui`）会控制鼠标和键盘，运行时不要使用这台 Mac。开发版和正式版的标识与数据目录不同，测试不会影响已安装的 App、做题记录和设置。Windows 的界面测试在 GitHub Actions 上运行，截图可以在那里下载。

每次推送到 `main`，GitHub Actions 都会编译并测试 macOS 版；`Windows/`、`Core/` 或 `Shared/` 有改动时，也会编译并测试 Windows 版。题库不在仓库中，界面测试使用 `make sample` 生成的样例包。

### macOS 应用内更新

Mac 版的更新检查沿用核心库的 GitHub 检查结果，启动后和每隔 24 小时检查一次。用户也可以手动检查。App 内安装使用 [Sparkle](https://sparkle-project.org/) 的标准界面，后台下载和退出安装需要用户开启。调试版不允许替换为正式版。

- `macOS/Info.plist` 的 `SUPublicEDKey` 是验签公钥。对应的 Ed25519 私钥只在发布用 Mac 的登录钥匙串里，账户名为 `com.ieltsexpert.IELTSExpert`。签名工具可能要求授权访问钥匙串。不要把私钥放进源代码、构建参数、CI 日志或 Release。换机前要按照 [Sparkle 的密钥管理说明](https://sparkle-project.org/documentation/#eddsa-ed25519-signatures) 安排安全迁移，不能用新密钥直接替换旧密钥。
- Xcode 通过 Swift Package Manager 固定 Sparkle 版本。`macOS/Updates/sign.py` 优先用同一包里的工具。打包 GitHub Actions 编译的 App 时，如果本机没有这份依赖，脚本会下载并校验同版本工具。升级 Sparkle 时需要同步更新脚本里的版本和校验值。
- 普通版使用 `appcast.xml` 和普通版 DMG。离线版使用 `appcast-offline.xml` 和只含程序的 `IELTS-Expert-Offline-Update-<版本>.zip`。首次应用内更新前，离线版将题库保存在当前用户的 `~/Library/Application Support/IELTSExpert/Offline/IELTS-Expert.ieltspack`，复制失败就取消更新。其他用户首次使用离线版时需要完整离线安装包。普通版始终忽略这份副本。
- 两份清单都使用 GitHub 的 `releases/latest/download/` 固定地址，清单内的附件链接指向对应版本标签。更新清单和目标文件都要签名，签名后不要编辑或重打包。必须把它们与普通版及离线版的首次安装文件一起发布。用 `make release-files` 可在本地验证打包和签名，不会创建 GitHub Release。

### Windows 应用内更新

正式版的侧栏和设置共用一次下载。用户开启自动安装后，App 在空闲时准备更新，正常退出时再安装。切换语言、Windows 结束会话和另一个安装程序关闭 App 时不会触发自动安装。预览版只提供手动下载。

- 发布用 Mac 使用同一把钥匙串签名密钥，通过 Sparkle 的 `sign_update` 签署 Windows 安装程序的文件名、长度和 SHA-256。Windows 端只保存公开验签密钥的 SHA-256 指纹（`Shared/WindowsUpdateSigner.sha256`）。清单签名与 Windows 的 Authenticode 代码签名相互独立。
- Rust 核心库只从配置的仓库和目标版本标签下载 `windows-update.json` 和对应安装程序。它检查签名、版本、长度及文件摘要，保持经验证的文件只读直至启动 Setup。更新缓存在 `%LOCALAPPDATA%\IELTSExpert\Updates`，新版本启动时清理旧安装程序。
- `make release` 会从当前提交的 Windows 工作流中下载安装程序。已有该次构建产物时可指定 `WINDOWS_SETUP=<安装程序路径>`。若分开打包，须使用 `make release-files WINDOWS_SETUP=<安装程序路径>` 生成清单。签名后不要重新生成或修改安装程序。

## 发布

1. 在 `Shared/Config.xcconfig` 中修改 `MARKETING_VERSION` 并递增 `CURRENT_PROJECT_VERSION`（Sparkle 用它比较版本），并在 `CHANGELOG.md` 中写好同名小节，提交并推送。
2. 题库有变化时运行 `make pack`。
3. 等 GitHub Actions 的两个工作流都通过。如果这次提交没有启动 Windows 的工作流，运行 `gh workflow run windows.yml` 手动启动。
4. 在有题库包和签名私钥的 Mac 上运行 `make release`，它会打包、签名、验签并创建 Release 草稿。
5. 在有同一个题库包的 Linux 上，切换到同一个提交，运行 `make release-windows`，把 Windows 的文件加到草稿里。
6. 在 GitHub 检查草稿，然后正式发布。用户的 App 会在 24 小时内检测到新版本。

每个 Release 都必须同时有两个平台的文件，因为 App 只在最新的 Release 里找自己的安装包。

### 题库未变化时在 GitHub 内上传大文件

如果本机上传离线分卷很慢，可以从 GitHub Actions 手动运行 `Upload offline release files`。它只处理草稿，不会发布版本。流程使用 GitHub 自带的令牌，需要读取构建产物和写入发布附件的权限。Sparkle 私钥留在发布用 Mac 上。

1. 在本地照常生成发布文件。先上传普通版 DMG、离线版更新 ZIP、两份已签名的 XML 清单、Windows 安装程序、`windows-update.json` 和两份校验文件到同一个草稿。草稿的目标必须是发布提交的完整 SHA。停止本地正在上传的离线分卷。
2. 选择 `main`，在 `build_run` 填写发布提交的 `Build and test` 工作流运行编号。该次构建必须来自对 `main` 的推送且已通过。
3. 流程会比对上一版题库分卷与本次 Windows 校验文件，下载该次构建的通用版 App，重新制作并挂载检查离线版 DMG，然后上传四个分卷并更新 `SHA256SUMS.txt`。题库不同会停止。重新制作的 DMG 和本机生成的 DMG 校验值可能不同，请以草稿中的文件和新校验表为准。
4. 确认两个平台的测试均已通过，核对草稿附件后再发布。首次安装分卷和应用内更新文件都要保留。

GitHub 的单个文件不能超过 2 GiB，所以离线版 DMG 由 `hdiutil segment` 分成 `.dmg` 和 `.002.dmgpart` 两个文件。macOS 26 和 27 可以直接双击打开；macOS 15 的 Finder 打不开，只能用 `hdiutil attach`。Windows 的离线版是普通安装程序加上分成 `.001` 和 `.002` 的题库包，安装时合并成一个文件；安装程序会先核对总大小，缺一份就不安装。

使用在线题库时，还要在发布前把题库包传到存储桶，**最后**上传 `latest.json`；已有文件不要覆盖。存储桶需要公开可读、支持 HTTPS 和 Range 请求；`latest.json` 建议设置 `Cache-Control: no-cache`。设置了存储桶地址后，`make release` 会同时附上普通版。

App 使用 ad-hoc 签名，用户首次打开时需要在“系统设置 → 隐私与安全性”中允许，说明已放在 DMG 里。Windows 安装程序没有签名，用户要在提示中点“更多信息 → 仍要运行”；开启了智能应用控制的电脑无法运行。
