#!/usr/bin/env python3
"""Stream Kaikki English JSONL on stdin -> slim cache JSONL on stdout.

  curl -sL https://kaikki.org/dictionary/English/kaikki.org-dictionary-English.jsonl \
    | python3 slim_kaikki.py > kaikki_slim.jsonl
  # parallel: byte range [START,END] (curl -r START-1-(END+8MB)), chunk outputs are concatenated;
  # duplicate (word,pos) rows at chunk borders are merged by build_dictionary_seed.py.
  curl -sL -r $((START-1))-$((END+8000000)) URL | python3 slim_kaikki.py START END >> chunk.jsonl

Source: English Wiktionary via kaikki.org (CC BY-SA 4.0 / GFDL). Never stores the raw dump.
One output row per (word, pos); consecutive same-word entries are merged.
"""
import json, re, sys

WORD = re.compile(r"^[a-z][a-z'-]{0,19}$")
POS = {"noun": "noun", "verb": "verb", "adj": "adjective", "adv": "adverb", "prep": "preposition",
       "conj": "conjunction", "intj": "interjection", "pron": "pronoun", "det": "determiner",
       "num": "numeral", "article": "article", "particle": "particle"}
IPA_TAG = {"Received-Pronunciation": "UK", "UK": "UK", "General-American": "US", "US": "US"}
BAD_SENSE = {"obsolete", "archaic", "dialectal", "rare", "dated", "nonstandard", "vulgar", "slur", "offensive"}
BAD_FORM = {"romanization", "table-tags", "inflection-template", "class"}


def ipas(sounds):
    out = {}  # tag -> ipa ; '' = untagged
    for s in sounds or []:
        ipa = (s.get("ipa") or "").strip()
        if not (len(ipa) > 2 and ipa[0] == "/" and ipa[-1] == "/") or "//" in ipa or "," in ipa or " " in ipa:
            continue
        tags = {IPA_TAG[t] for t in s.get("tags", []) if t in IPA_TAG}
        for t in tags or {""}:
            out.setdefault(t, ipa)
    res = []
    for t in ("UK", "US"):
        if t in out:
            for r in res:
                if r["ipa"] == out[t]:
                    r["tags"].append(t); break
            else:
                res.append({"ipa": out[t], "tags": [t]})
    if not res and "" in out:
        res.append({"ipa": out[""], "tags": []})
    return res[:2]


def short(g):
    if len(g) > 160:
        g = g.split("; ")[0].split(" (")[0]
    return g[:200].rstrip()


def slim(e):
    pos = POS.get(e.get("pos"))
    if not pos:
        return None
    senses = []
    for s in e.get("senses", []):
        g = [short(x) for x in s.get("glosses", [])[-1:] if x]  # last gloss = most specific
        if not g or set(s.get("tags", [])) & BAD_SENSE:
            continue
        ex = [{"text": x["text"][:200]} for x in s.get("examples", []) if x.get("text") and not x.get("type") == "quotation"][:2]
        senses.append({"glosses": g, "examples": ex})
    if not senses:
        return None
    vi = []
    for t in e.get("translations", []):
        if t.get("lang_code") == "vi" and t.get("word") and t["word"] not in vi:
            vi.append(t["word"])
    forms, seen = [], set()
    for f in e.get("forms", []):
        w = f.get("form", "")
        if w and w not in seen and w != e["word"] and not (set(f.get("tags", [])) & BAD_FORM) and len(w) < 40:
            seen.add(w); forms.append({"form": w, "tags": f.get("tags", [])[:3]})
    return {"word": e["word"], "pos": pos, "sounds": ipas(e.get("sounds")), "senses": senses[:5],
            "translations": [{"code": "vi", "lang": "Vietnamese", "word": w} for w in vi[:3]], "forms": forms[:6]}


def merge(a, b):
    a["senses"] = (a["senses"] + b["senses"])[:5]
    a["sounds"] = a["sounds"] or b["sounds"]
    for k, n in (("translations", 3), ("forms", 6)):
        a[k] = (a[k] + [x for x in b[k] if x not in a[k]])[:n]


def main():
    cur, rows, n = None, {}, 0
    def flush():
        for r in rows.values():
            sys.stdout.write(json.dumps(r, ensure_ascii=False, separators=(",", ":")) + "\n")
        rows.clear()
    start = int(sys.argv[1]) if len(sys.argv) > 2 else 0
    end = int(sys.argv[2]) if len(sys.argv) > 2 else None
    pos = max(start - 1, 0)  # absolute offset of the next line to be read
    first = start > 0
    for raw in sys.stdin.buffer:
        here, pos = pos, pos + len(raw)
        if first:  # partial/previous-chunk line
            first = False
            continue
        if end is not None and here > end:
            break
        n += 1
        line = raw.decode("utf-8", "replace")
        try:
            e = json.loads(line)
        except ValueError:
            continue
        w = e.get("word", "")
        if not WORD.match(w):
            continue
        if w != cur:
            flush(); cur = w
        r = slim(e)
        if r:
            if r["pos"] in rows:
                merge(rows[r["pos"]], r)
            else:
                rows[r["pos"]] = r
    flush()
    print(f"read {n} lines", file=sys.stderr)


if __name__ == "__main__":
    main()
