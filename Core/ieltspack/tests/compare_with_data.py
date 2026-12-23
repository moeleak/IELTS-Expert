#!/usr/bin/env python3
"""An independent check: parses the .ieltspack on its own and compares it with the raw JSON and media in data/.

Usage: compare_with_data.py <pack> <data directory>
"""
import glob, hashlib, html, json, os, re, struct, sys, zlib
from concurrent.futures import ProcessPoolExecutor

pack_path, root = sys.argv[1:3]


def read_index():
    with open(pack_path, "rb") as f:
        head = f.read(64)
        magic, major, minor, flags, ioff, ilen, flen, icrc, count, tail, _, hcrc = struct.unpack("<8sHHIQQQIIQII", head)
        assert magic == b"IELTSPAK" and major == 1
        assert zlib.crc32(head[:60]) == hcrc, "header crc"
        assert os.path.getsize(pack_path) == flen == ioff + ilen, "file length"
        f.seek(ioff)
        raw = f.read(ilen)
    assert zlib.crc32(raw) == icrc, "index crc"
    entries, pos = {}, 0
    for _ in range(count):
        kind, enc, plen, crc, off, length = struct.unpack_from("<BBHIQQ", raw, pos)
        pos += 24
        entries[raw[pos:pos + plen].decode()] = (off, length, crc)
        pos += plen
        assert off % 16 == 0
    assert pos == len(raw)
    return entries


def read(entries, path):
    off, length, crc = entries[path]
    with open(pack_path, "rb") as f:
        f.seek(off)
        data = f.read(length)
    assert zlib.crc32(data) == crc, path
    return data


def media_chunk(args):
    entries, pairs = args
    bad = []
    for path, source in pairs:
        with open(os.path.join(root, "assets", source), "rb") as f:
            if hashlib.sha256(f.read()).digest() != hashlib.sha256(read(entries, path)).digest():
                bad.append(path)
    return bad


def packed_media_path(source):
    p = source.split("/")
    return f"media/{'guidance' if p[1] == 'listening-guidance-audio' else p[1]}/{p[2]}/{p[4]}"


def letters(text):
    text = re.sub(r"[•◦▪○·●\u200b\ufeff]", "", text)
    return re.sub(r"\s+", "", text)


def html_text(source):
    source = re.sub(r"<(head|style|title)\b.*?</\1>", "", source or "", flags=re.S)
    source = re.sub(r"<input[^>]*placeholder=\"(\d+)\"[^>]*>", r"[[\1]]", source)
    return letters(html.unescape(re.sub(r"<[^>]+>", "", source)))


def inline_text(inlines):
    return "".join(i.get("text", "") if "text" in i else f"[[{i['blank']}]]" if "blank" in i else "" for i in inlines)


def block_text(blocks):
    out = ""
    for b in blocks:
        if "text" in b:
            out += inline_text(b["text"]["inlines"])
        elif "box" in b:
            out += block_text(b["box"])
        else:
            out += "".join(block_text(c["blocks"]) for row in b["table"]["rows"] for c in row)
    return letters(out)


def main():
    entries = read_index()
    load = lambda p: json.loads(read(entries, p))
    raw = lambda p: json.load(open(os.path.join(root, p), encoding="utf-8"))
    problems, checked = [], dict(exams=0, answers=0, explanations=0, sentences=0, words=0, writing=0, spelling=0, recall=0)

    def expect(ok, message):
        if not ok:
            problems.append(message)

    for path in sorted(glob.glob(os.path.join(root, "exams/*/*.json"))):
        d = json.load(open(path, encoding="utf-8"))["data"]
        part, unit = d["parts"][0], load(f"units/{d['id']}.json")
        key = {x["questionId"]: x["rightAnswer"].strip() for x in raw(f"answers/{d['id']}.json")["details"]}
        checked["exams"] += 1
        article = json.loads(part["articleJson"])
        expect(len(part["groups"]) == len(unit["groups"]), f"{d['id']} group count")
        for g, u in zip(part["groups"], unit["groups"]):
            body = u["body"]
            content = body.get("content") or body.get("matching", {}).get("content") or []
            expect(html_text(g.get("contentHtml")) == block_text(content), f"{d['id']} {g['qRange']} content text")
            expect(html_text(g["description"]) == letters(inline_text(u["instructions"])), f"{d['id']} {g['qRange']} instructions")
            options = body.get("options") or body.get("matching", {}).get("options")
            shared = g.get("options") or next((q["options"] for q in g["questions"] if q.get("options")), [])
            for q, v in zip(g["questions"], u["questions"]):
                expect((q["id"], int(q["qNumber"])) == (v["id"], v["number"]), f"{d['id']} question identity")
                mine = "|".join(v["answers"])
                same = mine == key[q["id"]] if g["type"] == "fill-in-the-blank" else mine.lower() == key[q["id"]].lower()
                expect(same, f"{d['title']} Q{q['qNumber']} answer {key[q['id']]!r} -> {mine!r}")
                theirs = (q.get("options") or shared) if g["type"] == "single-choice" else shared
                if g["type"] != "fill-in-the-blank":
                    have = v["options"] if g["type"] == "single-choice" else options
                    expect([(o["optionNum"].strip(), letters(o.get("optionContent") or "")) for o in theirs]
                           == [(o["label"], letters(o["text"])) for o in have], f"{d['id']} Q{q['qNumber']} options")
                expect([a["content"].strip() for a in q["analyses"] if a["content"].strip()] == [a["text"] for a in v["explanations"]],
                       f"{d['id']} Q{q['qNumber']} explanations")
                checked["answers"] += 1
                checked["explanations"] += len(v["explanations"])
        if d["channel"] == "reading":
            want = {s["sentence_index"]: letters(s["text"]) for seg in article["segments"] for s in seg["sentences"]}
            labels = [p["label"] for p in unit["passage"]["paragraphs"] if p.get("label")]
            have = {s["index"]: (letters(s["text"]), p.get("label") if i == 0 else None)
                    for p in unit["passage"]["paragraphs"] for i, s in enumerate(p["sentences"]) if s.get("index") is not None}
            bare = lambda t: re.sub(r"^(Section)?\(?[A-Z]\)?\.?", "", t)
            ok = set(have) <= set(want) and labels == [chr(65 + i) for i in range(len(labels))]
            for i, text in want.items():
                if i not in have:  # only a paragraph letter standing alone may be left out
                    ok = ok and bare(text) == ""
                else:
                    mine, label = have[i]
                    ok = ok and (mine == text or (label is not None and mine == bare(text)))
            expect(ok, f"{d['title']} passage sentences")
            checked["sentences"] += len(want)
        else:
            t = load(f"transcripts/{d['id']}.json")
            want = [(s["sentence_index"], letters(s["text"])) for seg in article["segments"] for s in seg["sentences"]]
            have = [(s["index"], letters(s["text"])) for seg in t["segments"] for s in seg["sentences"]]
            expect(want == have, f"{d['title']} transcript sentences")
            want = [(w["text"], round(w["start_time"] * 1000)) for seg in article["segments"] for w in seg["words"] if w["text"].strip()]
            have = [(w[0], w[1]) for seg in t["segments"] for s in seg["sentences"] for w in s["words"]]
            expect(len(want) == len(have) and all(a[0] == b[0] and abs(a[1] - b[1]) <= 1 for a, b in zip(want, have)), f"{d['title']} words")
            checked["sentences"] += len(t["segments"]) and sum(len(s["sentences"]) for s in t["segments"])
            checked["words"] += len(have)

    for path in glob.glob(os.path.join(root, "writing/units/*.json")):
        d = json.load(open(path, encoding="utf-8"))["data"]
        w = load(f"writing/{d['unit']['id']}.json")
        want = "".join(s["text"] for seg in json.loads(d["parts"][0]["articleJson"])["segments"] for s in seg["sentences"])
        expect(letters(want) == letters("".join(w["prompt"])), f"writing {w['title']} prompt")
        expect(bool(d["parts"][0].get("assets")) == bool(w.get("image")), f"writing {w['title']} image")
        checked["writing"] += 1
    for path in glob.glob(os.path.join(root, "spelling/*.json")):
        d = json.load(open(path, encoding="utf-8"))["data"]
        s = load(f"spelling/{d['unitId']}.json")
        expect([(i["questionId"], i["answerWord"], i["promptPrefix"] or "") for i in d["items"]]
               == [(i["id"], i["answers"][0], i["prefix"]) for i in s["items"]], f"spelling {s['title']}")
        expect(all(set(i["acceptedAnswers"]) <= set(j["answers"]) for i, j in zip(d["items"], s["items"])), f"spelling {s['title']} accepted")
        checked["spelling"] += 1
    for path in glob.glob(os.path.join(root, "memory_links/docs/*.txt")):
        r = load(f"recall/{os.path.basename(path)[:-4]}.json")
        have = letters("".join((e.get("english") or "") + (e.get("chinese") or "") for s in r["sections"] for e in s["entries"]))
        source = letters(open(path, encoding="utf-8").read())
        expect(0 < len(have) <= len(source) and len(source) - len(have) < 160, f"recall {r['title']} lost {len(source) - len(have)} chars")
        checked["recall"] += 1

    sources = [os.path.relpath(p, os.path.join(root, "assets")) for p in glob.glob(os.path.join(root, "assets/**/*"), recursive=True) if os.path.isfile(p)]
    pairs = [(packed_media_path(s), s) for s in sources]
    expect({p for p, _ in pairs} == {p for p in entries if p.startswith("media/")}, "media set")
    workers = 3
    with ProcessPoolExecutor(workers) as pool:
        for bad in pool.map(media_chunk, [(entries, pairs[i::workers]) for i in range(workers)]):
            problems.extend(f"media {b}" for b in bad)
    checked["media_sha256"] = len(pairs)
    print(checked)
    print("problems", len(problems))
    for p in problems[:40]:
        print("  ", p)
    sys.exit(bool(problems))


if __name__ == "__main__":
    main()
