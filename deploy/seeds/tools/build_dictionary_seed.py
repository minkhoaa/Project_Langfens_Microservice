#!/usr/bin/env python3
"""Build deploy/seeds/seed_dictionary_core.sql from the slim Kaikki cache (see slim_kaikki.py). Re-runnable offline.

  python3 build_dictionary_seed.py [--cache kaikki_slim.jsonl] [--out ../seed_dictionary_core.sql]
                                   [--max 5000] [--missing missing_vi.txt]

Word list (priority order, capped at --max entries): every token found in the text of deploy/seeds/*.sql (except the
dictionary seeds) incl. inflections, then NAWL 1.2, NGSL 1.2, TSL 1.2 headwords (tools/wordlists, CC BY-SA 4.0,
newgeneralservicelist.com), then their listed inflections. Entry data: English Wiktionary via kaikki.org
(CC BY-SA 4.0). Vietnamese: Wiktionary 'vi' translations, else original glosses in tools/vi_glosses.txt
("word:pos = nghia 1; nghia 2" or "word = ..."), else copied from the lemma of a form-of entry.
"""
import argparse, collections, csv, hashlib, json, pathlib, re, sys

HERE = pathlib.Path(__file__).resolve().parent
SEEDS = HERE.parent
DEFAULT_CACHE = pathlib.Path("/home/khoa/.gemini/antigravity-cli/brain/194b9ee3-d202-4a81-8934-0ded294df15d/scratch/kaikki_slim.jsonl")
SOURCE = "Wiktionary via kaikki.org (CC BY-SA 4.0)"
POS_ORDER = ["noun", "verb", "adjective", "adverb", "preposition", "conjunction", "pronoun", "determiner",
             "interjection", "numeral", "article", "particle"]
FORM_OF = re.compile(r"\b(?:of|form of) ([a-z][a-z'-]*)\.?$")
TOKEN = re.compile(r"[A-Za-z][A-Za-z'’-]*")
LITERAL = re.compile(r"'((?:[^']|'')*)'")


def load_cache(path):
    rows = {}
    for line in open(path, encoding="utf8"):
        r = json.loads(line)
        k = (r["word"], r["pos"])
        if k in rows:  # duplicate rows from parallel chunk borders
            a = rows[k]
            a["senses"] = (a["senses"] + [s for s in r["senses"] if s not in a["senses"]])[:5]
            a["sounds"] = a["sounds"] or r["sounds"]
            for f, n in (("translations", 3), ("forms", 6)):
                a[f] = (a[f] + [x for x in r[f] if x not in a[f]])[:n]
        else:
            rows[k] = r
    return rows


def seed_text_tokens():
    cnt = collections.Counter()
    for f in sorted(SEEDS.glob("*.sql")):
        if f.name.startswith("seed_dictionary"):
            continue
        for m in LITERAL.finditer(f.read_text(encoding="utf8", errors="replace")):
            for t in TOKEN.findall(m.group(1).replace("’", "'")):
                t = t.lower().strip("'-")
                if len(t) < 2:
                    continue
                cnt[t] += 1
                if t.endswith("'s"):
                    cnt[t[:-2]] += 1
    return cnt


def load_lists():
    heads, forms = {}, {}
    for name in ("NAWL", "NGSL", "TSL"):
        hs = []
        for row in csv.reader(l for l in open(HERE / "wordlists" / f"{name}_12_lemmatized_for_teaching.csv", encoding="latin-1") if not l.startswith("#")):
            row = [c.strip().lower() for c in row if re.fullmatch(r"[a-z][a-z'-]*", c.strip().lower())]
            if not row:
                continue
            hs.append(row[0])
            for f in row[1:]:
                forms.setdefault(f, row[0])
        heads[name] = hs
    return heads, forms


def load_vi():
    out = {}
    p = HERE / "vi_glosses.txt"
    if p.exists():
        for line in p.read_text(encoding="utf8").splitlines():
            if "=" in line and not line.startswith("#"):
                w, v = line.split("=", 1)
                out[w.strip()] = [x.strip() for x in v.split(";") if x.strip()]
    return out


def h(w):
    return hashlib.sha1(w.encode()).hexdigest()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cache", default=str(DEFAULT_CACHE))
    ap.add_argument("--out", default=str(SEEDS / "seed_dictionary_core.sql"))
    ap.add_argument("--max", type=int, default=5000)
    ap.add_argument("--missing", help="write 'word|pos|gloss' lines lacking Vietnamese here (to author in vi_glosses.txt)")
    a = ap.parse_args()

    cache = load_cache(a.cache)
    by_word = collections.defaultdict(list)
    for (w, p), r in cache.items():
        by_word[w].append(r)
    for rs in by_word.values():
        rs.sort(key=lambda r: (-len(r["senses"]), POS_ORDER.index(r["pos"])))

    seed_tok = seed_text_tokens()
    heads, listform = load_lists()
    listed = set(listform) | {w for hs in heads.values() for w in hs}
    by_freq = lambda ws: sorted(ws, key=lambda w: (-seed_tok[w], w))
    # 0: seed tokens that are list words or repeat; 1-2: NAWL, NGSL; 3: one-off seed tokens; 4: TSL; 5: list inflections
    tiers = [by_freq(w for w in seed_tok if w in listed or seed_tok[w] >= 2)]
    seen = set(tiers[0])
    for name in ("NAWL", "NGSL"):
        t = sorted({w for w in heads[name] if w not in seen}, key=h)
        tiers.append(t); seen.update(t)
    t = by_freq(w for w in seed_tok if w not in seen)
    tiers.append(t); seen.update(t)
    t = sorted({w for w in heads["TSL"] if w not in seen}, key=h)
    tiers.append(t); seen.update(t)
    t = sorted({w for w in listform if w not in seen}, key=h)
    tiers.append(t)

    chosen, n = [], 0
    for ti, tier in enumerate(tiers):
        for w in tier:
            rs = by_word.get(w)
            if not rs:
                continue
            # first (best-attested) pos always; a second pos only if it is a main class with >=2 senses
            take = rs[:1] + [r for r in rs[1:2] if r["pos"] in POS_ORDER[:4] and len(r["senses"]) >= 2]
            if n + len(take) > a.max:
                continue
            chosen += take; n += len(take)

    vi_auth = load_vi()
    vi_of = {}  # word -> vi terms (any pos), for form-of propagation
    for (w, p), r in cache.items():
        if r["translations"]:
            vi_of.setdefault(w, [t["word"] for t in r["translations"]])
    for w, v in vi_auth.items():
        vi_of.setdefault(w.split(":")[0], v)

    def vi_for(r):
        w = r["word"]
        if r["translations"]:
            return [t["word"] for t in r["translations"]]
        if f"{w}:{r['pos']}" in vi_auth:
            return vi_auth[f"{w}:{r['pos']}"]
        if w in vi_auth:
            return vi_auth[w]
        for lemma in lemmas(r):
            if lemma in vi_of:
                return vi_of[lemma]
        return []

    def lemmas(r):
        m = FORM_OF.search(r["senses"][0]["glosses"][0])
        return ([m.group(1)] if m else []) + ([listform[r["word"]]] if r["word"] in listform else [])

    chosen_words = {r["word"] for r in chosen}
    entries, nvi, missing = [], 0, []
    for r in chosen:
        vi = vi_for(r)
        nvi += bool(vi)
        if not vi and not any(l in chosen_words and l != r["word"] for l in lemmas(r)):
            missing.append(f'{r["word"]}|{r["pos"]}|{r["senses"][0]["glosses"][0][:90]}')
        for s in r["sounds"]:
            assert re.fullmatch(r"/[^/]+/", s["ipa"]), s
        data = {
            "word": r["word"], "pos": r["pos"], "sounds": r["sounds"],
            "translations": [{"code": "vi", "lang": "Vietnamese", "word": x} for x in vi[:3]],
            "senses": [{"id": str(i), "glosses": s["glosses"], "examples": s["examples"]} for i, s in enumerate(r["senses"], 1)],
            "forms": r["forms"], "source": SOURCE,
        }
        entries.append((r["word"], r["pos"], data))
    entries.sort(key=lambda e: (e[0], POS_ORDER.index(e[1])))

    q = lambda s: "'" + s.replace("'", "''") + "'"
    out = ["-- =============================================================================",
           "-- Core English dictionary seed (generated by tools/build_dictionary_seed.py - do not edit by hand)",
           "-- Target DB: dictionary-db. Idempotent: rows are inserted only if (WordNorm, Pos) does not exist.",
           "-- Entry data: English Wiktionary via kaikki.org, CC BY-SA 4.0 / GFDL. Word selection: NGSL/NAWL/TSL 1.2",
           "-- (CC BY-SA 4.0, newgeneralservicelist.com) + words used in the other seed files.",
           "-- Vietnamese glosses: Wiktionary translations or original glosses (tools/vi_glosses.txt).",
           f"-- Entries: {len(entries)}", "-- =============================================================================",
           "", "BEGIN;", ""]
    for i in range(0, len(entries), 500):
        vals = ",\n".join(
            f"  ({q(w.lower())}, {q(w)}, {q(p)}, {q(json.dumps(d, ensure_ascii=False, separators=(',', ':')))})"
            for w, p, d in entries[i:i + 500])
        out.append('INSERT INTO dictionary ("WordNorm", "Word", "Pos", "Data", "ImportedAt")\n'
                   "SELECT v.word_norm, v.word, v.pos, v.data::jsonb, NOW()\nFROM (VALUES\n" + vals + "\n) AS v(word_norm, word, pos, data)\n"
                   'WHERE NOT EXISTS (SELECT 1 FROM dictionary d WHERE d."WordNorm" = v.word_norm AND d."Pos" = v.pos);\n')
    out.append("COMMIT;\n")
    pathlib.Path(a.out).write_text("\n".join(out), encoding="utf8", newline="\n")
    if a.missing:
        pathlib.Path(a.missing).write_text("\n".join(missing) + "\n")

    # hit rate: lowercase alphabetic tokens >=3 chars from the other seeds' text vs exact WordNorm
    norms = {w.lower() for w, _, _ in entries}
    types = {t for t in seed_tok if len(t) >= 3 and t.isalpha()}
    occ = sum(c for t, c in seed_tok.items() if len(t) >= 3 and t.isalpha())
    hit_occ = sum(c for t, c in seed_tok.items() if len(t) >= 3 and t.isalpha() and t in norms)
    print(f"entries={len(entries)} distinct_words={len(norms)} vi_coverage={100*nvi/max(1,len(entries)):.1f}% (missing {len(missing)})")
    print(f"seed tokens (>=3 alpha): types={len(types)} hit_types={len(types & norms)} ({100*len(types & norms)/max(1,len(types)):.1f}%) "
          f"occurrences={occ} hit_occ={hit_occ} ({100*hit_occ/max(1,occ):.1f}%)")
    print("by tier (words chosen):", [sum(1 for w in t if w in by_word) for t in tiers])


if __name__ == "__main__":
    sys.exit(main())
