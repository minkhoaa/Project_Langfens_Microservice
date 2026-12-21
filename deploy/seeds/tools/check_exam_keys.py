#!/usr/bin/env python3
"""Answer-key checker for exam-db seeds (no pip installs: shells out to `psql`).

Usage:
  check_exam_keys.py [--dsn DSN | --host H --port P --user U --dbname D] [--fe-public DIR] PREFIX [PREFIX ...]

  PREFIX is a leading part of the exam id, e.g. 40000000-0000-4000-8101  (reading pack) or
  40000000-0000-4000-8102 (micro-bank). Password comes from --password or $PGPASSWORD.
  Example (disposable DB):
    PGPASSWORD=x python3 check_exam_keys.py --port 5551 --user postgres --dbname examtest \
        40000000-0000-4000-8101 40000000-0000-4000-8102
  Example (live, read-only):
    PGPASSWORD=exam python3 check_exam_keys.py --port 5433 --user exam --dbname exam-db 40000000-0000-4000-8101

Checks every key shape against attempt-service Grader.cs / QuestionGraderRegistration.cs:
  single-choice (MCQ single/image, TFNG, YNNG) -> exactly 1 correct option
  MULTIPLE_CHOICE_MULTIPLE -> >=2 correct (and not all)
  completion/label (SUMMARY/TABLE/NOTE/FORM/SENTENCE_COMPLETION, DIAGRAM_LABEL, MAP_LABEL)
      -> BlankAcceptTexts keys == [n] placeholders in PromptMd, no empty arrays, no regex-only keys
  matching (HEADING/INFORMATION/FEATURES/ENDINGS + CLASSIFICATION, all graded by MatchingHeadingGrader)
      -> MatchPairs {"<n>": [gradingKey, displayText]}, gradingKey == key of one option, prompt has "<n>. stem"
  SHORT_ANSWER -> non-empty ShortAnswerAcceptTexts; FLOW_CHART -> >=2 distinct OrderCorrects
  group StartIdx/EndIdx == min/max member Idx, Idx paper-wide 1..N, >=1 section, media files exist.
Exit status 1 on any failure.
"""
import argparse, json, os, re, subprocess, sys
from collections import Counter, defaultdict

TYPES = ("CLASSIFICATION DIAGRAM_LABEL FLOW_CHART FORM_COMPLETION MAP_LABEL MATCHING_ENDINGS MATCHING_FEATURES "
         "MATCHING_HEADING MATCHING_INFORMATION MULTIPLE_CHOICE_MULTIPLE MULTIPLE_CHOICE_SINGLE "
         "MULTIPLE_CHOICE_SINGLE_IMAGE NOTE_COMPLETION SENTENCE_COMPLETION SHORT_ANSWER SUMMARY_COMPLETION "
         "TABLE_COMPLETION TRUE_FALSE_NOT_GIVEN YES_NO_NOT_GIVEN").split()
SINGLE = {"MULTIPLE_CHOICE_SINGLE", "MULTIPLE_CHOICE_SINGLE_IMAGE", "TRUE_FALSE_NOT_GIVEN", "YES_NO_NOT_GIVEN"}
COMPLETION = {"SUMMARY_COMPLETION", "TABLE_COMPLETION", "NOTE_COMPLETION", "FORM_COMPLETION", "SENTENCE_COMPLETION",
              "DIAGRAM_LABEL", "MAP_LABEL"}
MATCHING = {"MATCHING_HEADING", "MATCHING_INFORMATION", "MATCHING_FEATURES", "MATCHING_ENDINGS", "CLASSIFICATION"}
KC_PREFIXES = ("gram.", "phon.", "qtype.", "lex.")
OPT_KEY = re.compile(r"^\[([a-z0-9]+)\](?=$|\s)|^([a-z0-9]+)(?:\s+[—–]\s*|[.)\-:—–]\s*|$)", re.I)  # = FE parseChoiceKeyAndLabel


def psql_json(args, sql):
    cmd = [args.psql, "-X", "-At", "-v", "ON_ERROR_STOP=1"]
    cmd += [args.dsn] if args.dsn else ["-h", args.host, "-p", str(args.port), "-U", args.user, "-d", args.dbname]
    cmd += ["-c", sql]
    env = dict(os.environ)
    if args.password:
        env["PGPASSWORD"] = args.password
    r = subprocess.run(cmd, capture_output=True, text=True, env=env)
    if r.returncode:
        sys.exit(f"psql failed: {r.stderr.strip()}")
    return [json.loads(l) for l in r.stdout.splitlines() if l.strip()]


def norm_node(s):  # = FlowChartGrader.NormNode
    s = re.sub(r"[^a-z0-9\s]", " ", (s or "").lower().replace("-", " "))
    return re.sub(r"\s+", " ", s).strip()


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("prefixes", nargs="+")
    ap.add_argument("--dsn"), ap.add_argument("--host", default="localhost"), ap.add_argument("--port", default=5433)
    ap.add_argument("--user", default="exam"), ap.add_argument("--dbname", default="exam-db")
    ap.add_argument("--password"), ap.add_argument("--psql", default="psql")
    here = os.path.dirname(os.path.abspath(__file__))
    ap.add_argument("--fe-public", default=os.path.normpath(os.path.join(here, "../../../../langfens-fe-app/public")))
    args = ap.parse_args()
    for p in args.prefixes:
        if not re.fullmatch(r"[0-9a-fA-F-]+", p):
            sys.exit(f"bad prefix {p!r}")
    anyp = "ARRAY[" + ",".join(f"'{p}%'" for p in args.prefixes) + "]"
    exams = psql_json(args, f'select row_to_json(e) from exams e where e."Id"::text like any({anyp}) order by e."Id"')
    secs = psql_json(args, f'select row_to_json(s) from exam_sections s where s."ExamId"::text like any({anyp}) order by s."ExamId", s."Idx"')
    ids = "(select \"Id\" from exam_sections where \"ExamId\"::text like any(" + anyp + "))"
    grps = psql_json(args, f'select row_to_json(g) from exam_question_groups g where g."SectionId" in {ids}')
    qs = psql_json(args, f'select row_to_json(q) from exam_questions q where q."SectionId" in {ids}')
    opts = psql_json(args, f'select row_to_json(o) from exam_options o where o."QuestionId" in '
                           f'(select "Id" from exam_questions where "SectionId" in {ids}) order by o."QuestionId", o."Idx"')
    fails, matrix = [], defaultdict(Counter)

    def fail(where, msg):
        fails.append(f"{where}: {msg}")

    def media(where, url):
        if url and not (url.startswith("/") and os.path.isfile(os.path.join(args.fe_public, url.lstrip("/")))):
            fail(where, f"media file not found under {args.fe_public}: {url}")

    if not exams:
        sys.exit("no exams matched the given prefixes")
    osec, ogrp, oq, oopt = (defaultdict(list) for _ in range(4))
    for s in secs: osec[s["ExamId"]].append(s)
    for g in grps: ogrp[g["SectionId"]].append(g)
    for q in qs: oq[q["SectionId"]].append(q)
    for o in opts: oopt[o["QuestionId"]].append(o)

    for e in exams:
        ew = f"exam {e['Id']} ({e['Slug']})"
        media(ew, e.get("ImageUrl"))
        if e["Status"] != "PUBLISHED": fail(ew, f"Status is {e['Status']}")
        sl = sorted(osec[e["Id"]], key=lambda s: s["Idx"])
        if not sl: fail(ew, "no sections"); continue
        paper = 0
        for s in sl:
            sw = f"{ew} section {s['Idx']}"
            media(sw, s.get("AudioUrl"))
            sq_ = sorted(oq[s["Id"]], key=lambda q: q["Idx"])
            if not sq_: fail(sw, "no questions")
            gl = {g["Id"]: g for g in ogrp[s["Id"]]}
            if not gl: fail(sw, "no question groups")
            for q in sq_:
                paper += 1
                if q["Idx"] != paper: fail(f"{sw} Q{q['Idx']}", f"Idx should be paper-wide {paper}")
                if q["GroupId"] not in gl: fail(f"{sw} Q{q['Idx']}", "question has no group in its section")
            for g in gl.values():
                mem = [q["Idx"] for q in sq_ if q["GroupId"] == g["Id"]]
                if not mem: fail(f"{sw} group {g['Idx']}", "empty group")
                elif (g["StartIdx"], g["EndIdx"]) != (min(mem), max(mem)) or sorted(mem) != list(range(min(mem), max(mem) + 1)):
                    fail(f"{sw} group {g['Idx']}", f"Start/EndIdx {g['StartIdx']}-{g['EndIdx']} != members {min(mem)}-{max(mem)}")
            for q in sq_:
                w, t = f"{ew} Q{q['Idx']} [{q['Type']}]", q["Type"]
                matrix[t][e["Slug"]] += 1
                os_ = sorted(oopt[q["Id"]], key=lambda o: o["Idx"])
                correct = [o for o in os_ if o["IsCorrect"]]
                prompt, bt, br = q["PromptMd"] or "", q["BlankAcceptTexts"], q["BlankAcceptRegex"]
                media(w, q.get("ImageUrl"))
                for o in os_: media(w + f" option {o['Idx']}", o.get("ImageUrl"))
                if t not in TYPES: fail(w, "unknown type"); continue
                if not prompt.strip(): fail(w, "empty PromptMd")
                if not (q["ExplanationMd"] or "").strip(): fail(w, "empty ExplanationMd")
                if not (q["KcTag"] or "").startswith(KC_PREFIXES): fail(w, f"bad KcTag {q['KcTag']!r}")
                if not q["Skill"]: fail(w, "empty Skill")
                if (q["ShortAnswerAcceptRegex"] and not q["ShortAnswerAcceptTexts"]) or \
                        (br and any(not (bt or {}).get(k) for k in br)):
                    fail(w, "regex-only key (every regex needs a plain accept text)")
                if t in SINGLE:
                    if len(os_) < 2 or len(correct) != 1: fail(w, f"needs >=2 options and exactly 1 correct (got {len(os_)}/{len(correct)})")
                    labels = {o["ContentMd"].strip().upper() for o in os_}
                    if t == "TRUE_FALSE_NOT_GIVEN" and labels != {"TRUE", "FALSE", "NOT GIVEN"}: fail(w, f"TFNG options {labels}")
                    if t == "YES_NO_NOT_GIVEN" and labels != {"YES", "NO", "NOT GIVEN"}: fail(w, f"YNNG options {labels}")
                    if t == "MULTIPLE_CHOICE_SINGLE_IMAGE" and any(not o.get("ImageUrl") for o in os_): fail(w, "option without ImageUrl")
                elif t == "MULTIPLE_CHOICE_MULTIPLE":
                    if len(correct) < 2 or len(correct) >= len(os_): fail(w, f"needs >=2 correct and at least one wrong ({len(correct)}/{len(os_)})")
                elif t in COMPLETION:
                    ph = set(re.findall(r"\[(\d+)\]", prompt))
                    if not ph: fail(w, "no [n] placeholder in PromptMd")
                    if not bt or set(bt) != ph: fail(w, f"BlankAcceptTexts keys {sorted(bt or {})} != placeholders {sorted(ph)}")
                    for k, v in (bt or {}).items():
                        if not v or any(not (x or "").strip() for x in v): fail(w, f"blank {k}: empty accept list/entry")
                    if t in ("DIAGRAM_LABEL", "MAP_LABEL") and not q.get("ImageUrl"): fail(w, "label question without ImageUrl")
                    for x in q["WordList"] or []:
                        if not (x or "").strip(): fail(w, "empty WordList entry")  # plain words/letters (DIAGRAM/MAP) or 'A. word' (summary banks) both grade
                elif t in MATCHING:
                    mp = q["MatchPairs"] or {}
                    okeys = {(OPT_KEY.match(o["ContentMd"].strip()) or [None, None, None])[1] or
                             (OPT_KEY.match(o["ContentMd"].strip()) or [None, None, None])[2] for o in os_}
                    okeys = {k.lower() for k in okeys if k}
                    stems = set(re.findall(r"(?m)^(\d+)[.)]\s+\S", prompt.replace("\\n", "\n")))
                    if not mp: fail(w, "empty MatchPairs"); continue
                    if len(os_) < 2: fail(w, "needs >=2 options")
                    if stems and stems != set(mp): fail(w, f"MatchPairs keys {sorted(mp)} != numbered stems {sorted(stems)}")
                    for k, v in mp.items():
                        if not v or not (v[0] or "").strip() or (t != "CLASSIFICATION" and (len(v) != 2 or not (v[1] or "").strip())):  # Grader reads [0] only; CLASSIFICATION may be ["B"]
                            fail(w, f"pair {k} must be [gradingKey, displayText], got {v}")
                        elif len(v) > 1 and v[0].strip() == v[1].strip(): fail(w, f"pair {k} has identical key/text (corruption signature)")
                        elif v[0].strip().lower() not in okeys: fail(w, f"pair {k} gradingKey {v[0]!r} is not an option key {sorted(okeys)}")
                    if correct: fail(w, "matching questions must not use IsCorrect (grader reads MatchPairs)")
                elif t == "SHORT_ANSWER":
                    sa = q["ShortAnswerAcceptTexts"]
                    if not sa or any(not x.strip() for x in sa): fail(w, "empty ShortAnswerAcceptTexts")
                elif t == "FLOW_CHART":
                    oc = q["OrderCorrects"] or []
                    nn = [norm_node(x) for x in oc]
                    if len(oc) < 2 or any(not x for x in nn) or len(set(nn)) != len(nn): fail(w, "OrderCorrects needs >=2 distinct non-empty steps")
                    elif sorted(oc) == oc: fail(w, "OrderCorrects already alphabetical = trivially solved (delivered sorted)")
                    if bt and set(bt) != set(re.findall(r"\[(\d+)\]", prompt)): fail(w, "flow-chart BlankAcceptTexts keys != placeholders")

    types_seen = Counter()
    print(f"{'type':30}" + "".join(f"{i+1:>3}" for i in range(len(exams))) + "  total  (exam order below)")
    for t in TYPES:
        row = [matrix[t].get(e["Slug"], 0) for e in exams]
        types_seen[t] = sum(row)
        print(f"{t:30}" + "".join(f"{c or '.':>3}" for c in row) + f"  {sum(row)}")
    for i, e in enumerate(exams):
        print(f"  {i+1:>2} {e['Id']} {e['Slug']}")
    nq = sum(len(v) for v in oq.values())
    print(f"\nexams={len(exams)} sections={len(secs)} groups={len(grps)} questions={nq} options={len(opts)}")
    if fails:
        print(f"\nFAIL: {len(fails)} problem(s)")
        for f in fails: print("  -", f)
        sys.exit(1)
    print("OK: all key shapes valid")


if __name__ == "__main__":
    main()
