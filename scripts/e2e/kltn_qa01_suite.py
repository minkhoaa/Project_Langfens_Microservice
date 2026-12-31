#!/usr/bin/env python3
"""Run QA-01 against an already provisioned, disposable loopback stack. See the QA-01 report for setup."""

import argparse
import base64
import hashlib
import hmac
import http.client
import json
import os
import re
import time
from collections import Counter
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "services/ai-service/data/rag/MANIFEST.json"
EXAMS = "/api-exams/admin/exam"
PUBLIC = "/api-exams/public/exam"
ATTEMPTS = "/api-attempts/attempt"
ROLEPLAY = "/api-ai/v1/speaking/roleplay"
HISTORY = "/api-speaking/speaking/roleplay/sessions"
KEY_FIELDS = {
    "acceptedtexts", "acceptedregex", "acceptedvalues", "blankaccepttexts", "blankacceptregex",
    "shortansweraccepttexts", "shortansweracceptregex", "ordercorrects", "explanationmd", "modelanswers",
    "correctoptionids", "correctanswertext", "key", "acceptablealternatives",
}


class CheckFailed(Exception):
    pass


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


def loopback_url(value):
    match = re.fullmatch(r"http://127\.0\.0\.1:([1-9][0-9]{0,4})/?", value)
    if not match or int(match[1]) > 65535:
        raise argparse.ArgumentTypeError("use http://127.0.0.1:<disposable-port> (no path, credentials or query)")
    return value.rstrip("/")


def jwt(key, subject, role, issuer, audience):
    def encode(value):
        return base64.urlsafe_b64encode(value).rstrip(b"=")

    body = {"sub": subject, "roles": [role], "iss": issuer, "aud": audience, "exp": int(time.time()) + 1800}
    unsigned = b".".join(encode(json.dumps(value).encode()) for value in ({"alg": "HS256", "typ": "JWT"}, body))
    return (unsigned + b"." + encode(hmac.digest(key.encode(), unsigned, "sha256"))).decode()


def redacted(value):
    if isinstance(value, dict):
        for name, child in value.items():
            key = name.replace("_", "").lower()
            if (key == "iscorrect" and child is not None) or (key in KEY_FIELDS and child):
                return False
            if not redacted(child):
                return False
    if isinstance(value, list):
        return all(redacted(item) for item in value)
    return True


def questions(paper):
    return [(section, q) for section in paper["sections"] for group in section["questionGroups"] for q in group["questions"]]


class QA:
    def __init__(self, args):
        self.args = args
        self.http = build_opener(ProxyHandler({}), NoRedirect())
        self.users = {name: str(uuid4()) for name in ("admin", "a", "b")}
        key = os.environ[args.jwt_key_env]
        self.tokens = {
            name: jwt(key, identity, "ADMIN" if name == "admin" else "USER", args.issuer, args.audience)
            for name, identity in self.users.items()
        }
        self.checks = []
        self.observed = {}

    def call(self, label, method, path, *, expect=(200,), user=None, body=None, headers=None, direct=False, timeout=90):
        headers = {"Accept": "application/json", **(headers or {})}
        if user:
            headers["Authorization"] = f"Bearer {self.tokens[user]}"
        if body is not None:
            headers["Content-Type"] = "application/json"
        payload = body if isinstance(body, bytes) else json.dumps(body).encode() if body is not None else None
        origin = self.args.ai_url if direct else self.args.gateway_url
        request = Request(origin + path, data=payload, headers=headers, method=method)
        start = time.perf_counter()
        status = None
        data = None
        error = None
        try:
            with self.http.open(request, timeout=timeout) as response:
                status = response.status
                raw = response.read()
                if raw and status in expect:
                    data = json.loads(raw)
        except HTTPError as exc:
            status = exc.code
            with exc:
                if status in expect and exc.headers.get_content_type() == "application/json":
                    try:
                        data = json.load(exc)
                    except (OSError, ValueError, http.client.HTTPException) as read_error:
                        error = type(read_error).__name__
        except (URLError, OSError, ValueError, http.client.HTTPException) as exc:
            error = type(exc).__name__
        self.checks.append({"check": label, "target": "ai-service" if direct else "gateway", "method": method,
                            "status": status, "expected_status": list(expect),
                            "latency_ms": round((time.perf_counter() - start) * 1000, 2),
                            "passed": status in expect and error is None, **({"error": error} if error else {})})
        if status not in expect or error:
            raise CheckFailed(label)
        return data

    def verify(self, label, passed):
        self.checks.append({"check": label, "passed": bool(passed)})
        if not passed:
            raise CheckFailed(label)

    def exam(self, domain):
        reading = domain == "reading"
        job_id = "READ-MAIN-02-arm-c" if reading else "GRAM-MAIN-01-arm-c"
        evidence = f"/api-generation/evidence/{job_id}/artifact"
        if reading:
            for who, status in ((None, 401), ("a", 403)):
                self.call(f"generation denies {who or 'anonymous'}", "GET", evidence, user=who, expect=(status,))
                self.call(f"import denies {who or 'anonymous'}", "POST", EXAMS + "/import-draft", user=who, body={}, expect=(status,))
        saved = self.call("fetch pinned artifact", "GET", evidence, user="admin")["data"]
        artifact = saved["artifact"]
        # Preserve JSON.stringify(..., null, 2) formatting for the pinned receipt hash.
        artifact_json = json.dumps(artifact, ensure_ascii=False, indent=2).encode()
        self.verify("artifact matches pinned receipt", saved["jobId"] == job_id and saved["domain"] == domain
                    and hashlib.sha256(artifact_json).hexdigest() == saved["artifactSha256"])
        meta = json.dumps({"domain": domain, "sourceRunId": job_id, "artifactSha256": saved["artifactSha256"]}).encode()
        payload = meta[:-1] + b',"artifact":' + artifact_json + b"}"
        imported = self.call("import draft", "POST", EXAMS + "/import-draft", user="admin", body=payload, expect=(200, 201))
        exam = imported["exam"]
        exam_id = exam["id"]
        self.verify("new draft created", exam["status"] == "DRAFT" and imported["alreadyImported"] is False)
        detail = f"{PUBLIC}/getby/{exam['slug']}"
        listing = PUBLIC + "/getall?page=1&pageSize=50"
        publish = EXAMS + "/update/" + exam_id
        publish_body = {**exam, "status": "PUBLISHED"}
        approve = f"{EXAMS}/{exam_id}/approve"
        if reading:
            before = self.call("public list before publish", "GET", listing, user="a")["data"]
            self.verify("draft absent from redacted list", all(item["id"] != exam_id for item in before) and redacted(before))
            self.call("public detail hides draft", "GET", detail, user="a", expect=(404,))
            repeat = self.call("repeat same import", "POST", EXAMS + "/import-draft", user="admin", body=payload)
            self.verify("import is idempotent", repeat["alreadyImported"] is True and repeat["exam"]["id"] == exam_id)
            self.call("unapproved publish blocked", "PUT", publish, user="admin", body=publish_body, expect=(409,))
        review_before = self.call("inspect revision before approval", "GET", f"{EXAMS}/{exam_id}/review-status", user="admin")
        review = self.call("approve draft", "POST", approve, user="admin", body={"expectedRevisionSha256": review_before["currentRevisionSha256"]})
        self.verify("approval matches current revision", review["isApproved"] is True and review["examId"] == exam_id
                    and review["approvedRevisionSha256"] == review["currentRevisionSha256"])
        if reading:
            [section] = self.call("get admin section", "GET", f"/api-exams/admin/section/by-exam/{exam_id}", user="admin")["data"]
            self.call("edit section", "PUT", f"/api-exams/admin/section/update/{section['id']}", user="admin",
                      body={**section, "title": section["title"] + " (QA review edit)"})
            revised = self.call("review status after edit", "GET", f"{EXAMS}/{exam_id}/review-status", user="admin")
            self.verify("edit invalidates approval", revised["isApproved"] is False
                        and review["currentRevisionSha256"] != revised["currentRevisionSha256"])
            self.call("stale approval blocks publish", "PUT", publish, user="admin", body=publish_body, expect=(409,))
            renewed = self.call("approve edited revision", "POST", approve, user="admin", body={"expectedRevisionSha256": revised["currentRevisionSha256"]})
            self.verify("edited revision approved", renewed["isApproved"] is True
                        and renewed["approvedRevisionSha256"] == revised["currentRevisionSha256"])
        self.call("publish approved revision", "PUT", publish, user="admin", body=publish_body)
        public = self.call("published public detail", "GET", detail, user="a")["data"]
        count = 13 if reading else 10
        self.verify("published public paper is redacted", public["id"] == exam_id and redacted(public)
                    and len(questions(public)) == count)
        after = self.call("public list after publish", "GET", listing, user="a")["data"]
        self.verify("published exam is in redacted list", any(item["id"] == exam_id for item in after) and redacted(after))

        started = self.call("start attempt (gRPC delivery)", "POST", ATTEMPTS + "/attempts:start", user="a",
                            body={"examId": exam_id})["data"]
        delivery = questions(started["paper"])
        self.verify("attempt paper has consecutive indices and no keys", redacted(started["paper"])
                    and [q["idx"] for _, q in delivery] == list(range(1, count + 1)))
        source = [q for _, q in questions(artifact)] if reading else artifact["items"]
        answers, expected, coverage = make_answers(source, delivery, reading)
        self.verify("exercise correct and wrong answers in each source type", len(coverage) == (3 if reading else 4)
                    and all(row["incorrect"] > 0 and row["correct"] + row["alternative"] > 0 for row in coverage.values())
                    and (reading or sum(row["alternative"] for row in coverage.values()) == 3))
        attempt = started["attemptId"]
        self.call("save answers", "POST", f"{ATTEMPTS}/autosave/{attempt}", user="a", body={"answers": answers, "clientRevision": 1})
        loaded = self.call("read saved attempt", "GET", f"{ATTEMPTS}/{attempt}", user="a")["data"]
        self.verify("all answers saved; resumed paper is redacted", redacted(loaded["paper"])
                    and {a["questionId"] for a in loaded["answers"]} == set(expected))
        submitted = self.call("submit saved answers", "POST", f"{ATTEMPTS}/submit/{attempt}", user="a")["data"]
        result = self.call("get scored attempt", "GET", f"{ATTEMPTS}/getresult/{attempt}", user="a")["data"]
        correct = sum(expected.values())
        self.observed.update({"job_id": job_id, "questions": count, "expected_correct": correct,
                              "correct": result["correct"], "score_raw": result["scoreRaw"], "answer_coverage": coverage})
        self.verify("exact .NET score and each question outcome match", submitted["awardedTotal"] == submitted["correctCount"] == correct
                    and result["scoreRaw"] == result["correct"] == correct and result["total"] == count
                    and result["status"].upper() == "GRADED"
                    and {a["questionId"]: a["isCorrect"] for a in result["answers"]} == expected)
        if not reading:
            explanations = [q["explanationMd"] for _, q in questions(result["paperWithAnswers"])]
            matched = sum(text == f"**Rule**\n\n{item['rule']}\n\n{item['explanation']}"
                          for text, item in zip(explanations, source, strict=True))
            self.observed["rule_explanations_matched"] = matched
            self.verify("all grammar rules/explanations available after submit", matched == count)

    def roleplay(self, live=False):
        mode = "live_gemini" if live else "local_text_fallback"
        self.observed.update({"mode": mode, "exchanges_completed": 0})
        start = {"user_id": self.users["a"], "scenario_slug": "library-membership"}
        self.call("anonymous roleplay start blocked", "POST", ROLEPLAY + "/start", body=start, expect=(401,))
        self.call("anonymous AI health", "GET", "/api-ai/health")
        self.call("client-supplied identity cannot override JWT", "POST", ROLEPLAY + "/start", user="a",
                  headers={"X-Authenticated-User-Id": self.users["b"]}, body={**start, "user_id": self.users["b"]}, expect=(403,))
        session = self.call("start roleplay as owner", "POST", ROLEPLAY + "/start", user="a", body=start)
        self.verify("AI session uses authenticated identity", session["user_id"] == self.users["a"])
        turns = [session["agent_message"]]
        for i, text in enumerate(("I would like a library card.", "What documents do I need?", "Can I borrow audiobooks?"), 1):
            response = self.call(f"text roleplay exchange {i} ({mode})", "POST", ROLEPLAY + "/turn", user="a",
                                 body={"session_id": session["session_id"], "user_id": self.users["a"], "utterance": text})
            reply = response["agent_message"]["text"].strip()
            fallback = reply.startswith(("Thanks for sharing that. Could you give a bit more detail about ",
                                         "Thanks for your response. Could you explain that in a bit more detail?"))
            self.verify(f"exchange {i} returns expected reply mode", bool(reply) and fallback != live)
            self.observed["exchanges_completed"] = i
            turns += [response["user_message"], response["agent_message"]]
        self.verify("three exchanges plus opening", [t["turn_index"] for t in turns] == list(range(1, 8)))
        if live:
            return
        # Fixed coaching input exercises summary aggregation; text roleplay does not return scores.
        sync_turns = [{"turnIndex": t["turn_index"], "speaker": t["speaker"], "text": t["text"], "createdAt": t["timestamp"],
                       **({"feedback": {"content": "Add a concrete detail."}, "contentScore": 0.75} if t["speaker"] == "user" else {})}
                      for t in turns]
        sync = {"externalSessionId": session["session_id"], "expectedUserId": self.users["a"],
                "scenarioSlug": session["scenario"]["slug"], "scenarioTitle": session["scenario"]["title"], "turns": sync_turns}
        session_id = self.call("sync session to speaking DB", "POST", HISTORY, user="a", body=sync)["id"]
        repeated = self.call("repeat session sync", "POST", HISTORY, user="a", body=sync)
        path = HISTORY + "/" + session_id
        self.verify("repeat sync keeps the same ID", repeated["id"] == session_id)
        completed = self.call("complete session", "POST", path + "/complete", user="a")
        listed = self.call("list persisted sessions", "GET", HISTORY, user="a")
        detail = self.call("read persisted session", "GET", path, user="a")
        report = detail["report"]
        self.verify("persisted history is complete with no duplicate turns and correct coaching summary",
                    any(s["id"] == session_id and s["turnCount"] == 3 and s["completedAt"] for s in listed)
                    and [(t["turnIndex"], t["speaker"], t["text"]) for t in detail["turns"]]
                    == [(t["turnIndex"], t["speaker"], t["text"]) for t in sync_turns]
                    and completed["report"] == report and report["status"] == "completed"
                    and report["userTurnCount"] == 3 and report["agentTurnCount"] == 4 and report["avgContentScore"] == 0.75
                    and report["focusAreas"] == [{"criterion": "Content", "note": "Add a concrete detail.", "count": 3}])
        for method, suffix in (("GET", ""), ("POST", "/complete"), ("DELETE", "")):
            self.call(f"non-owner {method} hides session", method, path + suffix, user="b", expect=(404,))
        self.call("owner deletes session", "DELETE", path, user="a", expect=(204,))
        self.call("deleted session no longer readable", "GET", path, user="a", expect=(404,))
        self.observed.update({"user_turns": 3, "agent_turns": 4, "stored_messages": 7, "coaching_input": "fixed QA fixture"})

    def kb(self):
        path = "/api/v1/kb"
        for header, label in (({}, "missing"), ({"X-Internal-Key": "invalid"}, "wrong")):
            self.call(f"{label} KB admin key rejected", "POST", path + "/reingest", headers=header, direct=True, expect=(403,))
        key = {"X-Internal-Key": os.environ[self.args.kb_key_env]}
        refreshed = self.call("reingest curated KB", "POST", path + "/reingest", headers=key, direct=True, timeout=900)
        live = self.call("read live KB status", "GET", "/api-ai/v1/kb/status", user="admin", headers=key)
        manifest = json.loads(MANIFEST.read_text())
        counts = {name: item["record_count"] for name, item in manifest["collections"].items()}
        self.observed.update({"live_counts": live["counts"], "expected_counts": counts})
        self.verify("all four live point counts match the manifest", live["qdrant_available"] is True
                    and live["manifest"] == manifest and live["counts"] == refreshed["counts"] == counts)

    def outage(self):
        key = {"X-Internal-Key": os.environ[self.args.kb_key_env]}
        status = self.call("read KB status during Qdrant outage", "GET", "/api-ai/v1/kb/status", user="admin", headers=key)
        self.verify("outage is explicit and not reported as an empty healthy index", status["qdrant_available"] is False
                    and status["counts"] == {} and status["manifest"] is not None)
        # On the offline AI process the generator is disabled too; the HTTP path must fail closed.
        feedback = self.call("grammar explanation fails closed without KB or cloud provider", "POST",
                             "/api-ai/v1/grammar/explain", user="a", expect=(502,),
                             body={"error_text": "was publish", "context": "The survey was publish in May.",
                                   "correct_form": "was published"})
        self.verify("error has no grounded citations", isinstance(feedback.get("detail"), str) and not feedback.get("citations"))
        self.observed.update({"qdrant_available": False, "http_generation_status": 502, "http_citations": 0})


def make_answers(source, delivery, reading):
    remaining = Counter(q["type"] for q in source)
    coverage = {kind: {"correct": 0, "alternative": 0, "incorrect": 0} for kind in remaining}
    answers = []
    expected = {}
    for item, (section, q) in zip(source, delivery, strict=True):
        kind = item["type"]
        remaining[kind] -= 1
        wrong = not remaining[kind]
        answer = {"questionId": q["id"], "sectionId": section["id"]}
        selected_alternative = False
        if q.get("options"):
            if reading:
                [correct_idx] = [option["idx"] for option in item["options"] if option["isCorrect"]]
            else:
                by_text = {value.casefold(): i for i, value in enumerate(item["options"], 1)}
                correct_idx = by_text[item["key"].casefold()] if item["key"].casefold() in by_text else ord(item["key"].upper()) - 64
            option = next(o for o in q["options"] if (o["idx"] == correct_idx) != wrong)
            answer["selectedOptionIds"] = [option["id"]]
        else:
            alternatives = item.get("acceptableAlternatives", [])
            selected_alternative = not wrong and bool(alternatives)
            if reading:
                answer["textAnswer"] = json.dumps({key: "QA intentional mismatch" if wrong else values[0]
                                                   for key, values in item["blankAcceptTexts"].items()})
            else:
                answer["textAnswer"] = "QA intentional mismatch" if wrong else alternatives[0] if selected_alternative else item["key"]
        coverage[kind]["incorrect" if wrong else "alternative" if selected_alternative else "correct"] += 1
        expected[q["id"]] = not wrong
        answers.append(answer)
    return answers, expected, coverage


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--gateway-url", type=loopback_url, required=True)
    parser.add_argument("--ai-url", type=loopback_url, required=True, help="Direct, loopback AI endpoint for keyed KB operations")
    parser.add_argument("--jwt-key-env", default="QA_JWT_SIGNING_KEY", help="Env var name, not the signing key itself")
    parser.add_argument("--kb-key-env", default="KB_ADMIN_KEY", help="Env var name, not the KB key itself")
    parser.add_argument("--issuer", default="kltn-qa")
    parser.add_argument("--audience", default="kltn-qa")
    parser.add_argument("--scenario", choices=("reading", "grammar", "roleplay", "kb", "outage", "roleplay-live"), action="append",
                        help="Repeat to select multiple; outage and cloud roleplay are explicit opt-ins")
    parser.add_argument("--out", type=Path, default=ROOT / "research/eval-reports/qa01_integration_results.json")
    args = parser.parse_args()
    scenarios = args.scenario or ["reading", "grammar", "roleplay", "kb"]
    if len(os.environ.get(args.jwt_key_env, "").encode()) < 32:
        parser.error("set the test JWT signing key env var (at least 32 bytes)")
    if {"kb", "outage"}.intersection(scenarios) and not os.environ.get(args.kb_key_env):
        parser.error("set the KB admin key env var")
    qa = QA(args)
    actions = {"reading": lambda: qa.exam("reading"), "grammar": lambda: qa.exam("grammar"), "roleplay": qa.roleplay,
               "kb": qa.kb, "outage": qa.outage, "roleplay-live": lambda: qa.roleplay(live=True)}
    results = {}
    for name in dict.fromkeys(scenarios):
        qa.checks, qa.observed = [], {}
        failure = None
        try:
            actions[name]()
        except CheckFailed as exc:
            failure = str(exc)  # Fixed QA check label; never capture HTTP body or headers.
        except (KeyError, IndexError, TypeError, ValueError, StopIteration) as exc:
            failure = f"Unexpected response shape ({type(exc).__name__})"
        results[name] = {"passed": failure is None, "failure": failure, "observed": qa.observed, "checks": qa.checks}
        print(f"{name}: {'PASS' if failure is None else 'FAIL — ' + failure}")
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps({"scenarios": results}, indent=2) + "\n", encoding="utf-8")
    return int(not all(row["passed"] for row in results.values()))


if __name__ == "__main__":
    raise SystemExit(main())
