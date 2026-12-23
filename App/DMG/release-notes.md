
## 安装

需要 macOS 15 或更高版本，支持 Apple 芯片和 Intel。

1. 下载下面的**两个**文件，放在同一个文件夹里，不要改名：
   - `IELTS-Expert-Offline-{VERSION}.dmg`
   - `IELTS-Expert-Offline-{VERSION}.002.dmgpart`
2. 双击 `.dmg` 文件，把 IELTS Expert 拖入“应用程序”。只需要打开这一个文件，另一个会自动读取。
3. 首次打开会被 macOS 拦截，因为软件没有 Apple 开发者签名：到“系统设置 → 隐私与安全性”，点“仍要打开”。

**macOS 15 用户**：双击会提示“无法打开”，这是系统的限制。请打开“终端”，运行下面的命令（按实际位置修改路径），再从 Finder 边栏打开 IELTS Expert 磁盘：

```sh
hdiutil attach ~/Downloads/IELTS-Expert-Offline-{VERSION}.dmg
```

离线版内置完整题库，超过 GitHub 单个文件 2 GiB 的上限，所以分成两个文件。更新时直接替换即可，做题记录会保留。

`SHA256SUMS.txt` 可用来核对下载的文件，不下载也不影响安装。
