
## 下载

需要 macOS 15 或更高版本，支持 Apple 芯片和 Intel。两个版本功能相同，选一个下载：

| | 普通版 | 离线版 |
|---|---|---|
| 文件 | `IELTS-Expert-{VERSION}.dmg` | `IELTS-Expert-Offline-{VERSION}.dmg` 和 `IELTS-Expert-Offline-{VERSION}.002.dmgpart`，**两个都要下载** |
| 大小 | 约 4 MB | 约 2.8 GB |
| 题库 | 打开哪套题就下载哪套，也可以一次全部下载 | 已内置，不联网也能用 |

## 安装

1. 双击 `.dmg` 文件，把 IELTS Expert 拖入“应用程序”。离线版的两个文件要放在同一个文件夹，不要改名。
2. 首次打开会被 macOS 拦截，因为软件没有 Apple 开发者签名：到“系统设置 → 隐私与安全性”，点“仍要打开”。
3. 普通版第一次启动时，选“使用在线题库”。

更新时直接替换即可，两个版本之间也可以互相替换，做题记录会保留。

**在 macOS 15 上安装离线版**：双击会提示“无法打开”，这是系统的限制。请打开“终端”，运行下面的命令（按实际位置修改路径），再从 Finder 边栏打开 IELTS Expert 磁盘：

```sh
hdiutil attach ~/Downloads/IELTS-Expert-Offline-{VERSION}.dmg
```

离线版超过 GitHub 单个文件 2 GiB 的上限，所以分成两个文件。`SHA256SUMS.txt` 可用来核对下载的文件，不下载也不影响安装。
