# `.ieltspack` 格式 v1

单文件只读容器。所有整数为小端序，所有文本为 UTF-8，所有 CRC 为 CRC-32（IEEE 802.3，与 zlib 相同）。

```
┌────────────┬───────────────────────────────┬──────────────────────────┬───────┐
│ 文件头 64B │ 媒体、原文、试题等条目        │ catalog.json             │ 索引  │
│            │                               │ manifest.json            │       │
└────────────┴───────────────────────────────┴──────────────────────────┴───────┘
                                              ↑ tailOffset               ↑ indexOffset
```

读取方先取文件头，再取 `tailOffset` 到文件尾，就得到目录和全部索引。本地文件和支持 HTTP Range 的服务器用法相同，其他条目用到时再读。

## 文件头

| 偏移 | 类型 | 字段 | 说明 |
|---|---|---|---|
| 0 | 8 字节 | magic | `IELTSPAK` |
| 8 | u16 | major | 主版本，当前为 1；不同则拒绝打开 |
| 10 | u16 | minor | 次版本，当前为 0；更高时忽略未知内容 |
| 12 | u32 | flags | 保留，为 0 |
| 16 | u64 | indexOffset | 索引起点 |
| 24 | u64 | indexLength | 索引长度，不超过 64 MiB |
| 32 | u64 | fileLength | 文件总长，等于 `indexOffset + indexLength` |
| 40 | u32 | indexCRC | 索引的 CRC |
| 44 | u32 | entryCount | 条目数 |
| 48 | u64 | tailOffset | 文件尾起点 |
| 56 | u32 | — | 保留，为 0 |
| 60 | u32 | headerCRC | 前 60 字节的 CRC |

## 索引

条目按路径的 UTF-8 字节序升序排列，首尾相接，没有填充：

| 类型 | 字段 | 说明 |
|---|---|---|
| u8 | kind | 0 JSON，1 音频，2 图片，255 其他 |
| u8 | encoding | 0 为原样存放，其他值保留 |
| u16 | pathLength | 路径字节数 |
| u32 | crc | 内容的 CRC |
| u64 | offset | 从文件开头算起，按 16 字节对齐 |
| u64 | length | 内容长度 |
| … | path | 相对路径，不含空段、`.`、`..` 和反斜杠 |

条目不能重叠，也不能越过文件头和索引。读取方必须检查这些条件和 CRC。

内容不压缩：97% 是 mp3，压缩文本几乎不省空间，却会让随机读取变复杂。

## 条目

| 路径 | 内容 | Swift 类型 |
|---|---|---|
| `manifest.json` | 包 ID、版本、数量 | `PackManifest` |
| `catalog.json` | 合集与单元摘要 | `Catalog` |
| `units/<id>.json` | 一套听力或阅读，含答案和解析 | `ExamUnit` |
| `transcripts/<id>.json` | 听力原文与逐词时间轴 | `Transcript` |
| `writing/<id>.json` | 写作题 | `WritingTask` |
| `spelling/<id>.json` | 拼写练习 | `SpellingSet` |
| `recall/<id>.json` | 机经 | `RecallDocument` |
| `media/<类别>/<所属 id>/<文件>` | mp3、png、jpg | — |

`packID` 在重新打包后保持不变，做题记录靠它关联；`contentVersion` 每次发布递增。

### 富文本

行内内容是对象数组：

```json
[{"text": "Cost: £", "style": 1}, {"blank": 4}, {"break": true}]
```

`style` 按位组合：1 粗体，2 斜体，4 下划线。`blank` 的值是题号。块级内容有三种：

- `{"text": {"inlines": […], "centered": false, "indent": 0, "bullet": "•"}}`
- `{"table": {"bordered": true, "rows": [[{"blocks": […], "isHeader": true, "columnSpan": 1, "rowSpan": 1}]]}}`
- `{"box": […]}`，流程图里带边框的一格

### 题组

`groups[].body.type` 决定作答方式：

| type | 说明 | 答案 |
|---|---|---|
| `completion` | 在 `content` 的填空位输入文字，可带 `image` | 任一写法即可 |
| `singleChoice` | 选项在各题中；`judgement` 表示 TRUE / FALSE / NOT GIVEN 一类 | 选项标签 |
| `multiChoice` | 共用 `stem` 和 `options`，每个题号占一个答案，次序不限 | 选项标签 |
| `matching` | 把 `options` 放进 `content` 的空位；`headings` 表示段落标题配对 | 选项标签 |
| `labelling` | 有 `image` 为地图题，没有则为段落定位题 | 选项标签 |

`evidence` 是答案句的首尾索引（含两端），对应阅读 `passage` 或听力原文中句子的 `index`。时间单位均为毫秒，词写作 `["text", start, end]`。

## 更新清单 `latest.json`

与题库包一起放在存储桶中：

```json
{
  "packID": "ielts-expert.main",
  "version": "2026.12.22",
  "file": "IELTS-Expert-2026.12.22.ieltspack",
  "size": 3457052506,
  "minimumAppVersion": "1.0.0"
}
```

`file` 只能是文件名。已发布的包不再修改；更新时换新文件名，最后替换 `latest.json`。
