import csv
import json
import socket
import subprocess
import sys
from pathlib import Path

import pytest

from app.eval.golden_dataset import GOLDEN_DATASET
from app.schemas import WritingGradeResponse

SERVICE_ROOT = Path(__file__).resolve().parents[1]


@pytest.fixture(autouse=True)
def forbid_network(monkeypatch):
    def unexpected_connection(*args, **kwargs):
        pytest.fail("Writing eval tests must not open a network connection")

    for method in ("connect", "connect_ex"):
        monkeypatch.setattr(socket.socket, method, unexpected_connection)
    monkeypatch.setattr(socket, "getaddrinfo", unexpected_connection)


def _writing_record(record_id, chunk_type, criterion, text, **metadata):
    return {
        "id": record_id,
        "text": text,
        "metadata": {
            "topic": "Lighthouse foghorn testing schedule",
            "prompt": "Should the harbour publish a schedule for testing its lighthouse foghorn?",
            "parent_id": "harbour-reference",
            "chunk_type": chunk_type,
            "criterion": criterion,
            "task_type": "TASK_2",
            "band_overall": 6.5,
            **metadata,
        },
    }


def _write_jsonl(path, records):
    with path.open("w", encoding="utf-8") as stream:
        for record in records:
            stream.write(json.dumps(record) + "\n")


@pytest.fixture
def corpus(tmp_path, monkeypatch):
    from app.eval import eval_writing

    directory = tmp_path / "corpus"
    directory.mkdir()
    writing = directory / "writing_samples.jsonl"
    _write_jsonl(writing, [
        _writing_record("harbour-intro", "intro", "ta", "Harbour officers test their brass foghorn at noon."),
        _writing_record("harbour-first", "body1", "cc", "The schedule helps fishermen plan radio checks."),
        _writing_record("harbour-second", "body2", "lr", "A notice board also alerts nearby boatyards."),
        _writing_record("harbour-end", "conclusion", "gr", "The test should be announced a week in advance."),
    ])
    _write_jsonl(directory / "grammar_knowledge.jsonl", [
        {"id": "fixture-kb-rule", "text": "Use the past simple with a finished time marker.", "metadata": {"category": "tense"}},
    ])
    monkeypatch.setattr(eval_writing, "RAG_DIR", directory)
    return writing


@pytest.mark.parametrize("args", [
    ("-m", "app.eval.eval_writing"),
    ("-m", "app.eval.harness"),
    (str(SERVICE_ROOT / "app/eval/eval_writing.py"),),
    (str(SERVICE_ROOT / "app/eval/harness.py"),),
])
def test_entrypoints_expose_the_same_cli(args, tmp_path):
    module = args[0] == "-m"
    result = subprocess.run(
        [sys.executable, *args, "--help"],
        cwd=SERVICE_ROOT if module else tmp_path,
        capture_output=True,
        text=True,
        timeout=5,
    )

    assert result.returncode == 0, result.stderr
    assert "--mode {mock,live}" in result.stdout
    assert "--limit" in result.stdout
    assert "--out-dir" in result.stdout


@pytest.mark.parametrize("limit", ["0", "-1"])
def test_cli_rejects_nonpositive_limits(limit, capsys):
    from app.eval import eval_writing

    with pytest.raises(SystemExit) as exc:
        eval_writing.main(["--limit", limit])

    assert exc.value.code != 0
    assert "positive" in capsys.readouterr().err


def test_cli_defaults_offline_and_exports_production_grading(corpus, tmp_path):
    from app.eval import eval_writing

    out_dir = tmp_path / "reports"
    assert eval_writing.main(["--limit", "1", "--out-dir", str(out_dir)]) == 0

    result = json.loads((out_dir / "writing_eval_results.json").read_text(encoding="utf-8"))
    assert result["mode"] == "mock"
    assert result["anti_leakage"]["golden_checked"] == 35
    assert result["metrics"]["completed"] == result["metrics"]["attempted"] == 1
    essay, = result["results"]
    # The model fixture overestimates TA and reports a 9 overall; the actual
    # grader clamps TA to estimate + 1 and recomputes the overall band.
    assert essay["predicted_bands"] == {"overall": 6.5, "ta": 7.5, "cc": 6.5, "lr": 6, "gr": 5}
    assert essay["reference_bands"]["ta"] == 6.0
    evidence = {entry["id"]: entry for entry in essay["evidence"]}
    assert evidence["harbour-reference"]["source"] == "writing_samples"
    assert "notice board" in evidence["harbour-reference"]["text"]
    assert evidence["fixture-kb-rule"]["source"] == "grammar_knowledge"
    assert [criterion["evidence_ids"] for criterion in essay["criteria"]] == [
        [],
        [],
        [],
        [],
    ]
    assert result["metrics"]["citations"]["retrieved_resolved"] == 0
    assert result["metrics"]["citations"]["total"] == 0

    markdown = (out_dir / "WRITING_EVAL_REPORT.md").read_text(encoding="utf-8")
    assert "not evidence of grading quality" in markdown
    assert "0/0" in markdown
    assert "1/1" in markdown

    with (out_dir / "writing_human_review.csv").open(encoding="utf-8", newline="") as stream:
        review, = csv.DictReader(stream)
    assert review["essay_id"] == "band6_education_01"
    assert "predicted_ta" not in review and "reference_overall" not in review
    assert review["essay_text"] == GOLDEN_DATASET[0].essay_text
    assert "fixture-kb-rule" in review["evidence"]
    assert review["holistic_band"] == review["citation_faithfulness_1_to_5"] == ""
    assert review["correctness_1_to_5"] == review["clarity_1_to_5"] == review["usefulness_1_to_5"] == ""


def test_live_option_records_partial_failure_without_leaking_provider_details(corpus, tmp_path, monkeypatch):
    from app.eval import eval_writing
    from app.services import llm_service, search_service

    scores = iter([{"ob": 5, **{key: {"b": 5} for key in ("ta", "cc", "lr", "gr")}}])

    async def llm_boundary(*args, model_size="large", **kwargs):
        if model_size == "xlarge":
            return {"band": 5}
        if (score := next(scores, None)) is None:
            raise ConnectionError("upstream body must not be written to an eval report")
        return score

    async def no_retrieval(*args, **kwargs):
        return []

    monkeypatch.setattr(llm_service, "generate", llm_boundary)
    monkeypatch.setattr(search_service, "search", no_retrieval)
    monkeypatch.setattr(search_service, "search_and_reassemble", no_retrieval)

    out_dir = tmp_path / "live-shaped-report"
    exit_code = eval_writing.main(["--mode", "live", "--limit", "2", "--out-dir", str(out_dir)])

    assert exit_code == 1
    raw_report = (out_dir / "writing_eval_results.json").read_text(encoding="utf-8")
    report = json.loads(raw_report)
    success, failure = report["results"]
    assert report["metrics"]["completion_pct"] == 50
    assert success["predicted_bands"]["overall"] == 5
    assert failure["predicted_bands"] is None
    assert failure["error"] == "HTTP 503"
    assert "upstream body" not in raw_report


@pytest.mark.parametrize(("field", "label"), [("prompt", ""), ("topic", ""), ("topic", "New heading：")])
def test_limited_cli_rejects_a_normalized_prompt_from_the_twentieth_essay(field, label, corpus, tmp_path, capsys):
    from app.eval import eval_writing

    twentieth = GOLDEN_DATASET[19]
    prompt = label + twentieth.topic.partition(":")[2].upper().replace(" ", "\u2003").replace(".", "!")
    _write_jsonl(corpus, [_writing_record(
        "duplicated-prompt", "intro", "ta", "This unrelated passage does not appear in any golden essay.",
        **{field: prompt},
    )])

    with pytest.raises(SystemExit) as exc:
        eval_writing.main(["--limit", "1", "--out-dir", str(tmp_path / "reports")])

    assert exc.value.code != 0
    diagnostic = capsys.readouterr().err
    assert twentieth.essay_id in diagnostic
    assert "duplicated-prompt" in diagnostic
    assert not (tmp_path / "reports").exists()


@pytest.mark.parametrize("distributed", [False, True], ids=["within-chunk", "across-chunks"])
def test_limited_cli_rejects_a_contiguous_passage_from_a_late_essay(distributed, corpus, tmp_path, capsys):
    from app.eval import eval_writing

    passage = GOLDEN_DATASET[-1].essay_text.upper().split()[70:90]
    if distributed:
        records = [
            _writing_record("leaked-end", "body2", "lr", "  ".join(passage[10:]) + " Unrelated ending."),
            _writing_record("leaked-start", "body1", "cc", "Unrelated start. " + "  ".join(passage[:10])),
        ]
    else:
        records = [_writing_record("leaked-passage", "body1", "cc", "  ".join(passage))]
    _write_jsonl(corpus, records)

    with pytest.raises(SystemExit) as exc:
        eval_writing.main(["--limit", "1", "--out-dir", str(tmp_path / "reports")])

    assert exc.value.code != 0
    diagnostic = capsys.readouterr().err
    assert GOLDEN_DATASET[-1].essay_id in diagnostic
    assert ("harbour-reference" if distributed else "leaked-passage") in diagnostic
    assert not (tmp_path / "reports").exists()


def test_limited_cli_does_not_pass_an_empty_reference_corpus(corpus, tmp_path, capsys):
    from app.eval import eval_writing

    _write_jsonl(corpus, [])
    with pytest.raises(SystemExit) as exc:
        eval_writing.main(["--limit", "1", "--out-dir", str(tmp_path / "reports")])

    assert exc.value.code != 0
    assert "writing_samples.jsonl" in capsys.readouterr().err
    assert not (tmp_path / "reports").exists()


def _grade(overall, ta, cc, lr, gr, envelope=None):
    return WritingGradeResponse(
        ob=overall,
        ta={"b": ta, "c": "Responds directly to the task."},
        cc={"b": cc, "c": "Use clearer links between paragraphs."},
        lr={"b": lr, "c": "Use more precise topic words."},
        gr={"b": gr, "c": "Check agreement in long sentences."},
        envelope=envelope,
    )


def test_metrics_match_independent_references_and_keep_failed_attempts_in_denominators():
    from app.eval.eval_writing import EssayResult, summarize
    from app.eval.golden_dataset import BandBreakdown, GoldenEssay

    essay = GoldenEssay("sample", "Test topic", "opinion", "Essay", 6, BandBreakdown(4.5, 6, 7, 6.5))
    envelope = {
        "item_id": "sample",
        "domain": "writing",
        "criteria": [
            {"name": "task_response", "band": 7.5, "comment": "Comment", "evidence_ids": ["essay-ref", "missing", "blank"]},
            {"name": "coherence", "band": 7, "comment": "Comment"},
            {"name": "lexical_resource", "band": 5.5, "comment": "Comment"},
            {"name": "grammatical_range", "band": 6, "comment": "Comment", "evidence_ids": ["essay-ref", "fallback"]},
        ],
        "evidence": [
            {"id": "essay-ref", "text": "A reference passage.", "source": "writing_samples", "relevance": 0.9},
            {"id": "fallback", "text": "A local rule.", "source": "builtin_fallback", "relevance": 0.0},
            {"id": "blank", "text": " ", "source": "grammar_knowledge", "relevance": 0.8},
            {"id": "unused", "text": "An uncited rule.", "source": "grammar_knowledge", "relevance": 0.8},
        ],
    }
    metrics = summarize([
        EssayResult(essay, 10, response=_grade(6.5, 7.5, 7, 5.5, 6, envelope)),
        EssayResult(essay, 20, response=_grade(7, 6.5, 5, 7, 8)),
        EssayResult(essay, 30, response=_grade(7.5, 8.5, 6.5, 5.5, 7.5)),
        EssayResult(essay, 100, error="HTTP 503"),
    ])

    assert metrics["overall_mae"] == 1.0
    assert metrics["criterion_mae"] == pytest.approx({"ta": 1.0, "cc": 5 / 6, "lr": 1.5, "gr": 5 / 6})
    assert metrics["within_half_band"] == {"count": 1, "total": 3, "pct": pytest.approx(100 / 3)}
    assert metrics["within_one_band"] == {"count": 2, "total": 3, "pct": pytest.approx(200 / 3)}
    assert (metrics["completed"], metrics["attempted"], metrics["completion_pct"]) == (3, 4, 75)
    assert metrics["latency_ms"] == {"count": 4, "p50": 25, "p95": pytest.approx(89.5)}
    assert metrics["citations"] == {
        "total": 5, "resolved": 3, "retrieved_resolved": 2, "fallback_resolved": 1,
        "resolution_pct": 60, "retrieved_resolution_pct": 40,
        "criteria_with_citations": 2, "criteria_total": 12,
    }


def test_failed_run_reports_undefined_score_and_citation_rates():
    from app.eval.eval_writing import EssayResult, summarize

    metrics = summarize([EssayResult(GOLDEN_DATASET[0], 100, error="HTTP 503")])

    assert metrics["overall_mae"] is None
    assert metrics["criterion_mae"] == {"ta": None, "cc": None, "lr": None, "gr": None}
    assert metrics["within_half_band"] == {"count": 0, "total": 0, "pct": None}
    assert metrics["completion_pct"] == 0
    assert metrics["latency_ms"] == {"count": 1, "p50": 100, "p95": 100}
    assert metrics["citations"]["resolution_pct"] is None
    assert metrics["citations"]["total"] == 0


def test_live_rate_limit_retries_and_pacing_recover_from_429(corpus, tmp_path, monkeypatch):
    from fastapi import HTTPException
    from app.eval import eval_writing
    from app.services import grade_service

    sleeps: list[float] = []

    async def fake_sleep(seconds: float) -> None:
        sleeps.append(seconds)

    calls = 0

    async def flaky_grade(request):
        nonlocal calls
        calls += 1
        if calls == 1:
            raise HTTPException(status_code=429, detail="rate limited", headers={"Retry-After": "7"})
        return _grade(6.5, 6.5, 6.5, 6.5, 6.5)

    monkeypatch.setattr(eval_writing.asyncio, "sleep", fake_sleep)
    monkeypatch.setattr(grade_service, "grade_writing", flaky_grade)

    out_dir = tmp_path / "rate-limit-report"
    exit_code = eval_writing.main([
        "--mode", "live",
        "--limit", "2",
        "--pacing-seconds", "1.5",
        "--rate-limit-retries", "1",
        "--out-dir", str(out_dir),
    ])

    assert exit_code == 0
    assert calls == 3  # essay 1 hit 429 -> slept 7s -> succeeded; essay 2 slept 1.5s pacing -> succeeded
    assert sleeps == [7.0, 1.5]

