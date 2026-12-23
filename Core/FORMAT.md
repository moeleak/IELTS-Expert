# The `.ieltspack` format, version 1

A read-only container in a single file. `ielts-core/src/format/` reads and writes it. All integers are little-endian, all text is UTF-8, and all checksums are CRC-32 (IEEE 802.3, the same as zlib).

```
┌─────────────┬─────────────────────────────────┬───────────────┬─────────┐
│ Header      │ Media, transcripts, questions   │ catalog.json  │ Index   │
│ 64 bytes    │ and all other entries           │ manifest.json │         │
└─────────────┴─────────────────────────────────┴───────────────┴─────────┘
                                                ↑ tailOffset    ↑ indexOffset
```

A reader first reads the header, then everything from `tailOffset` to the end of the file. That gives it the catalog and the whole index. All other entries are read when they are needed. This works the same way for a local file and for a server that supports HTTP Range requests.

## Header

| Offset | Type | Field | Description |
|---|---|---|---|
| 0 | 8 bytes | magic | `IELTSPAK` |
| 8 | u16 | major | Major version, currently 1. Readers reject any other value |
| 10 | u16 | minor | Minor version, currently 0. Readers ignore unknown content in higher versions |
| 12 | u32 | flags | Reserved, 0 |
| 16 | u64 | indexOffset | Start of the index |
| 24 | u64 | indexLength | Length of the index, at most 64 MiB |
| 32 | u64 | fileLength | Length of the file, equal to `indexOffset + indexLength` |
| 40 | u32 | indexCRC | CRC of the index |
| 44 | u32 | entryCount | Number of entries |
| 48 | u64 | tailOffset | Start of the tail |
| 56 | u32 | — | Reserved, 0 |
| 60 | u32 | headerCRC | CRC of the first 60 bytes |

## Index

The records are sorted by path in ascending UTF-8 byte order and follow each other without padding:

| Type | Field | Description |
|---|---|---|
| u8 | kind | 0 JSON, 1 audio, 2 image, 255 other |
| u8 | encoding | 0 means stored as is; other values are reserved |
| u16 | pathLength | Length of the path in bytes, at most 1024 |
| u32 | crc | CRC of the content |
| u64 | offset | Counted from the start of the file, aligned to 16 bytes |
| u64 | length | Length of the content |
| … | path | Relative path without empty parts, `.`, `..`, backslashes or null characters |

Entries must not overlap each other, the header or the index. Readers must check these conditions and the CRCs.

The content is not compressed. MP3 files make up 97% of it, so compressing the text would save almost no space and would make random access more complex.

## Entries

| Path | Content | Type in `ielts-core/src/model/` |
|---|---|---|
| `manifest.json` | Pack ID, version and counts | `PackManifest` |
| `catalog.json` | Collections and unit summaries | `Catalog` |
| `units/<id>.json` | One listening or reading unit with answers and explanations | `ExamUnit` |
| `transcripts/<id>.json` | Listening transcript with the timing of each word | `Transcript` |
| `writing/<id>.json` | Writing task | `WritingTask` |
| `spelling/<id>.json` | Spelling exercise | `SpellingSet` |
| `recall/<id>.json` | Recalled exam questions | `RecallDocument` |
| `media/<category>/<owner id>/<file>` | MP3, PNG and JPEG files | — |

The JSON files have sorted keys and leave out empty optional fields, so the same content always gives the same bytes. A reader ignores unknown fields, but a missing required field is an error.

`packID` stays the same when a pack is rebuilt, because practice records refer to it. `contentVersion` increases with every release.

### Rich text

Inline content is an array of objects:

```json
[{"text": "Cost: £", "style": 1}, {"blank": 4}, {"break": true}]
```

`style` is a bit mask: 1 bold, 2 italic, 4 underline. The value of `blank` is the question number. There are three kinds of blocks:

- `{"text": {"inlines": […], "centered": false, "indent": 0, "bullet": "•"}}`
- `{"table": {"bordered": true, "rows": [[{"blocks": […], "isHeader": true, "columnSpan": 1, "rowSpan": 1}]]}}`
- `{"box": […]}`, a bordered box of a flow chart

### Question groups

`groups[].body.type` sets how the questions are answered:

| type | Description | Answers |
|---|---|---|
| `completion` | Type text into the blanks in `content`; may have an `image` | Any of the listed spellings |
| `singleChoice` | Each question has its own options; `judgement` marks TRUE / FALSE / NOT GIVEN and similar | Option label |
| `multiChoice` | The questions share `stem` and `options`; each question number takes one answer, in any order | Option label |
| `matching` | Put `options` into the blanks in `content`; `headings` marks matching headings to paragraphs. All fields are inside a `matching` object | Option label |
| `labelling` | With an `image`, label a map or diagram; without one, find the paragraph that contains the information | Option label |

`evidence` holds the first and last index, inclusive, of the sentences with the answer. It refers to the `index` of the sentences in the reading `passage` or in the listening transcript. All times are in milliseconds. Words are written as `["text", start, end]`.

## Update manifest `latest.json`

This file is in the same bucket as the pack:

```json
{
  "packID": "ielts-expert.main",
  "version": "2026.12.22",
  "file": "IELTS-Expert-2026.12.22.ieltspack",
  "size": 3457052506,
  "minimumAppVersion": "1.0.0"
}
```

`file` can only be a file name. A published pack is never changed: an update gets a new file name, and `latest.json` is replaced last.
