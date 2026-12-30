
## 下载

普通版和离线版功能相同。普通版打开哪套题就下载哪套，也可以一次全部下载；离线版内置完整题库，不联网也能用。

| | 普通版 | 离线版 |
|---|---|---|
| macOS | `IELTS-Expert-{VERSION}.dmg`，约 12 MB | `IELTS-Expert-Offline-{VERSION}.dmg` 和 `IELTS-Expert-Offline-{VERSION}.002.dmgpart`，**两个都要下载**，共约 2.8 GB |
| Windows | `IELTS-Expert-{VERSION}-Setup.exe`，约 110 MB | 同一个 `Setup.exe`，再加名字以 `.ieltspack.001` 和 `.ieltspack.002` 结尾的两个文件，**三个都要下载**，共约 3.4 GB |

macOS 版需要 macOS 15 或更高版本，支持 Apple 芯片和 Intel。Windows 版需要 Windows 10 2004 或更高版本，支持 x64 和 ARM64。

## 在 Windows 上安装

1. 离线版的三个文件要放在同一个文件夹，不要改名。
2. 打开 `Setup.exe`。软件没有代码签名证书，Windows 会提示“已保护你的电脑”：点“更多信息”，再点“仍要运行”。
3. 普通版第一次启动时，选“在线题库”。

如果“Windows 安全中心 → 应用和浏览器控制 → 智能应用控制”是开启的，没有签名的软件无法运行，也没有放行按钮。

1.0.3 和更早的 Windows 版还需要手动运行一次新版 `Setup.exe`。之后可在 App 内检查更新，下载验证后点「重启并更新」，也可以在「设置 → 通用」开启退出时自动安装。已有题库和做题记录都会保留。无需手动下载 `windows-update.json`。

## 在 macOS 上安装

1. 双击 `.dmg` 文件，把 IELTS Expert 拖入“应用程序”。离线版的两个文件要放在同一个文件夹，不要改名。
2. 首次打开会被 macOS 拦截，因为软件没有 Apple 开发者签名：到“系统设置 → 隐私与安全性”，点“仍要打开”。
3. 普通版第一次启动时，选“在线题库”。

1.0.2 和更早的版本还需要手动安装一次。之后可从「IELTS Expert → 检查更新…」直接更新，或在「设置 → 通用」开启退出时自动安装。更新会保留做题记录和已有离线题库。

首次安装离线版或更换离线题库，请下载上表中的两个完整离线版分卷。`appcast*.xml` 和 `IELTS-Expert-Offline-Update-{VERSION}.zip` 只供 App 自动更新使用。

**在 macOS 15 上安装离线版**：双击会提示“无法打开”，这是系统的限制。请打开“终端”，运行下面的命令（按实际位置修改路径），再从 Finder 边栏打开 IELTS Expert 磁盘：

```sh
hdiutil attach ~/Downloads/IELTS-Expert-Offline-{VERSION}.dmg
```

离线版超过 GitHub 单个文件 2 GiB 的上限，所以分成几个文件。`SHA256SUMS.txt` 和 `SHA256SUMS-Windows.txt` 可用来核对下载的文件，不下载也不影响安装。
