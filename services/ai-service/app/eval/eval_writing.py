"""Evaluate the production IELTS writing grader; offline mock mode is the default."""

import argparse
import asyncio
import csv
import json
import re
import sys
from collections import defaultdict
from collections.abc import Iterable, Iterator, Sequence
from contextlib import closing, contextmanager, nullcontext
from dataclasses import dataclass
from hashlib import sha256
from pathlib import Path
from statistics import fmean
from time import perf_counter
from typing import TYPE_CHECKING, Literal
from unicodedata import normalize
from unittest.mock import patch
from uuid import NAMESPACE_URL, uuid5

from pydantic import BaseModel, Field, ValidationError

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from app.eval.golden_dataset import GOLDEN_DATASET, GoldenEssay

if TYPE_CHECKING:
    from app.schemas import WritingGradeResponse

RAG_DIR = Path(__file__).resolve().parents[2] / "data" / "rag"
DEFAULT_OUT_DIR = Path(__file__).resolve().parents[4] / "research" / "eval-reports"
WRITING_CORPUS = "writing_samples.jsonl"
MIN_SHARED_WORDS = 12
WORD_PATTERN = re.compile(r"[^\W_]+")
# Default task type when an essay record does not specify one; the golden set includes Task 1 and Task 2.
TASK_TYPE = "TASK_2"
CRITERIA = {"ta": "task_response", "cc": "coherence", "lr": "vocabulary", "gr": "grammar"}
RETRIEVED_SOURCES = {"writing_samples", "grammar_knowledge"}
MODE_NOTES = {
    "mock": "Offline pipeline self-check; stub scores, retrieval rankings, and timings are not evidence of grading quality.",
    "live": "Production grader measurements for 35 IELTS Writing essays (15 Task 1 and 20 Task 2) using the configured retrieval and model services.",
}


class CorpusRecord(BaseModel):
    id: str = Field(min_length=1)
    text: str = Field(min_length=1)
    metadata: dict


@dataclass(frozen=True)
class EssayResult:
    essay: GoldenEssay
    latency_ms: float
    response: "WritingGradeResponse | None" = None
    error: str | None = None


def _load_jsonl(path: Path) -> tuple[list[CorpusRecord], str]:
    records = []
    digest = sha256()
    with path.open("rb") as stream:
        for line_number, line in enumerate(stream, 1):
            digest.update(line)
            if not line.strip():
                continue
            try:
                records.append(CorpusRecord.model_validate_json(line))
            except ValidationError as exc:
                raise ValueError(f"Invalid RAG record in {path.name}:{line_number}") from exc
    if not records:
        raise ValueError(f"No records in {path.name}")
    return records, digest.hexdigest()


def _normalize(text: str) -> str:
    return normalize("NFKC", text).casefold()


def _prompt_keys(text: str) -> Iterator[str]:
    normalized = _normalize(text)
    # The golden data prepends a broad category to each prompt (e.g. Education:).
    for candidate in (normalized, normalized.partition(":")[2]):
        if key := " ".join(WORD_PATTERN.findall(candidate)):
            yield key


def _spans(text: str) -> Iterator[tuple[str, ...]]:
    words = WORD_PATTERN.findall(_normalize(text))
    for offset in range(len(words) - MIN_SHARED_WORDS + 1):
        yield tuple(words[offset:offset + MIN_SHARED_WORDS])


def assert_no_leakage(essays: Sequence[GoldenEssay], records: Sequence[CorpusRecord]) -> None:
    """Reject normalized prompt matches and shared passages in chunks or reassembled essays."""
    from app.services.search_service import CHUNK_ORDER

    prompts = {key: essay.essay_id for essay in essays for key in _prompt_keys(essay.topic)}
    spans = {span: essay.essay_id for essay in essays for span in _spans(essay.essay_text)}
    chunks_by_parent = defaultdict(dict)

    def check_text(record_id: str, text: str) -> None:
        for span in _spans(text):
            if span in spans:
                raise ValueError(f"Writing corpus text overlap: {record_id} matches golden essay {spans[span]}")

    for record in records:
        fields = (record.metadata.get("topic"), record.metadata.get("prompt"))
        keys = (key for text in fields if isinstance(text, str) for key in _prompt_keys(text))
        for key in keys:
            if key in prompts:
                raise ValueError(f"Writing corpus prompt/topic overlap: {record.id} matches golden essay {prompts[key]}")
        check_text(record.id, record.text)
        parent = record.metadata.get("parent_id")
        chunk = record.metadata.get("chunk_type")
        if parent and chunk in CHUNK_ORDER:
            chunks_by_parent[parent][chunk] = record.text

    for parent, chunks in chunks_by_parent.items():
        check_text(parent, "\n\n".join(chunks[key] for key in CHUNK_ORDER if key in chunks))


async def _mock_llm(*args, model_size: str = "large", **kwargs) -> dict:
    if model_size == "xlarge":
        return {"band": 6.5, "reason": "Offline estimator fixture."}
    return {
        "ob": 9,
        "ta": {"b": 8.5, "c": "Develop the main position.", "evidence_ids": ["unresolved-model-id"]},
        "cc": {"b": 6.5, "c": "Link supporting points to the main argument."},
        "lr": {"b": 6, "c": "Choose more precise examples and vocabulary."},
        "gr": {"b": 5, "c": "Check agreement in longer sentences."},
        "s": ["Explain how each example supports your point."],
    }


@contextmanager
def _mock_network(writing: list[CorpusRecord]) -> Iterator[None]:
    from qdrant_client import QdrantClient, models

    from app.config import settings
    from app.services import llm_service, search_service

    grammar, _ = _load_jsonl(RAG_DIR / "grammar_knowledge.jsonl")
    vector = [1.0]

    async def embed_locally(_query: str) -> list[float]:
        return vector

    collections = ((settings.qdrant_collection_writing, writing), (settings.qdrant_collection_grammar, grammar))
    with closing(QdrantClient(location=":memory:")) as client:
        for name, records in collections:
            client.create_collection(
                name, vectors_config=models.VectorParams(size=len(vector), distance=models.Distance.COSINE),
            )
            client.upsert(name, points=[
                models.PointStruct(
                    id=str(uuid5(NAMESPACE_URL, record.id)),
                    vector=vector,
                    payload={**record.metadata, "doc_id": record.id, "text": record.text},
                )
                for record in records
            ])
        with (
            patch.object(llm_service, "groq_generate", _mock_llm),
            patch.object(search_service, "embed_query", embed_locally),
            patch.object(search_service, "get_qdrant_client", lambda: client),
            patch.object(search_service.cache_service, "_get_redis", lambda: None),
        ):
            yield


async def _grade_essay(essay: GoldenEssay, *, rate_limit_retries: int = 0) -> EssayResult:
    from fastapi import HTTPException

    from app.schemas import WritingGradeRequest
    from app.services import grade_service

    start = perf_counter()
    request = WritingGradeRequest(
        task=essay.topic,
        answer=essay.essay_text,
        task_type=essay.task_type,
        word_count=len(essay.essay_text.split()),
        chart_description=essay.chart_description,
    )
    attempts = 0
    while True:
        try:
            response = await grade_service.grade_writing(request)
        except HTTPException as exc:
            if exc.status_code == 429 and attempts < rate_limit_retries:
                attempts += 1
                raw_ra = (exc.headers or {}).get("Retry-After")
                try:
                    wait_s = min(90.0, max(2.0, float(raw_ra))) if raw_ra else 15.0
                except (TypeError, ValueError):
                    wait_s = 15.0
                await asyncio.sleep(wait_s)
                continue
            error = f"HTTP {exc.status_code}"
        except (AttributeError, KeyError, OverflowError, TypeError, ValueError) as exc:
            # Keep provider payloads out of the report, including when validation fails.
            error = type(exc).__name__
        else:
            return EssayResult(essay, (perf_counter() - start) * 1000, response=response)
        return EssayResult(essay, (perf_counter() - start) * 1000, error=error)


def _pct(count: int, total: int) -> float | None:
    return 100 * count / total if total else None


def _percentile(ordered: list[float], fraction: float) -> float | None:
    if not ordered:
        return None
    index = (len(ordered) - 1) * fraction
    lower = int(index)
    upper = min(lower + 1, len(ordered) - 1)
    return ordered[lower] + (index - lower) * (ordered[upper] - ordered[lower])


def _citation_metrics(responses: Iterable["WritingGradeResponse"]) -> dict:
    total = resolved = retrieved = fallback = covered_criteria = criteria_total = 0
    for response in responses:
        criteria_total += len(CRITERIA)
        if response.envelope is None:
            continue
        sources = {
            entry.id: entry.source for entry in response.envelope.evidence
            if entry.id.strip() and entry.text.strip() and entry.source.strip()
        }
        for criterion in response.envelope.criteria:
            total += len(criterion.evidence_ids)
            covered_criteria += bool(criterion.evidence_ids)
            for evidence_id in criterion.evidence_ids:
                if source := sources.get(evidence_id):
                    resolved += 1
                    retrieved += source in RETRIEVED_SOURCES
                    fallback += source == "builtin_fallback"
    return {
        "total": total,
        "resolved": resolved,
        "retrieved_resolved": retrieved,
        "fallback_resolved": fallback,
        "resolution_pct": _pct(resolved, total),
        "retrieved_resolution_pct": _pct(retrieved, total),
        "criteria_with_citations": covered_criteria,
        "criteria_total": criteria_total,
    }


def summarize(results: Sequence[EssayResult]) -> dict:
    successes = [(row.essay, row.response) for row in results if row.response is not None]
    overall_errors = [abs(response.ob - essay.overall_band) for essay, response in successes]
    completed = len(successes)
    latencies = sorted(row.latency_ms for row in results)

    def within(band: float) -> dict:
        count = sum(error <= band for error in overall_errors)
        return {"count": count, "total": completed, "pct": _pct(count, completed)}

    return {
        "attempted": len(results),
        "completed": completed,
        "completion_pct": _pct(completed, len(results)),
        "overall_mae": fmean(overall_errors) if completed else None,
        "criterion_mae": {
            code: fmean(
                abs(getattr(response, code).b - getattr(essay.breakdown, label))
                for essay, response in successes
            ) if completed else None
            for code, label in CRITERIA.items()
        },
        "within_half_band": within(0.5),
        "within_one_band": within(1.0),
        "latency_ms": {
            "count": len(latencies), "p50": _percentile(latencies, 0.50), "p95": _percentile(latencies, 0.95),
        },
        "citations": _citation_metrics(response for _, response in successes),
    }


def _result_payload(result: EssayResult) -> dict:
    essay, response = result.essay, result.response
    envelope = response.envelope if response else None
    return {
        "essay_id": essay.essay_id,
        "task_type": essay.task_type,
        "topic": essay.topic,
        "essay_text": essay.essay_text,
        "reference_bands": {"overall": essay.overall_band, **{code: getattr(essay.breakdown, label) for code, label in CRITERIA.items()}},
        "predicted_bands": {"overall": response.ob, **{code: getattr(response, code).b for code in CRITERIA}} if response else None,
        "criteria": [item.model_dump() for item in envelope.criteria] if envelope else [],
        "evidence": [item.model_dump() for item in envelope.evidence] if envelope else [],
        "feedback": {
            "comments": {code: getattr(response, code).c for code in CRITERIA},
            "suggestions": response.s,
            "improved_paragraph": response.p,
            "grammar_errors": response.grammar_errors,
        } if response else None,
        "latency_ms": result.latency_ms,
        "error": result.error,
    }


async def run_evaluation(
    *,
    mode: Literal["mock", "live"] = "mock",
    limit: int | None = None,
    pacing_seconds: float = 0.0,
    rate_limit_retries: int = 0,
) -> dict:
    if mode not in MODE_NOTES:
        raise ValueError(f"Invalid evaluation mode: {mode}")
    if limit is not None and limit < 1:
        raise ValueError("The essay limit must be positive")
    if pacing_seconds < 0:
        raise ValueError("Pacing seconds must be non-negative")
    if rate_limit_retries < 0:
        raise ValueError("Rate-limit retries must be non-negative")

    records, corpus_digest = _load_jsonl(RAG_DIR / WRITING_CORPUS)
    assert_no_leakage(GOLDEN_DATASET, records)
    selected = GOLDEN_DATASET if limit is None else GOLDEN_DATASET[:limit]
    results: list[EssayResult] = []
    with _mock_network(records) if mode == "mock" else nullcontext():
        for idx, essay in enumerate(selected):
            if idx > 0 and mode == "live" and pacing_seconds > 0:
                await asyncio.sleep(pacing_seconds)
            results.append(await _grade_essay(essay, rate_limit_retries=rate_limit_retries))
    return {
        "mode": mode,
        "note": MODE_NOTES[mode],
        "anti_leakage": {
            "golden_checked": len(GOLDEN_DATASET),
            "chunks_checked": len(records),
            "writing_corpus_sha256": corpus_digest,
            "min_shared_words": MIN_SHARED_WORDS,
        },
        "metrics": summarize(results),
        "results": [_result_payload(result) for result in results],
    }


def _display(value: float | None, unit: str = "") -> str:
    return "n/a" if value is None else f"{value:.2f}{unit}"


def _markdown(report: dict) -> str:
    metrics = report["metrics"]
    citations = metrics["citations"]
    latency = metrics["latency_ms"]
    leakage = report["anti_leakage"]
    completed = metrics["completed"]
    lines = [
        "# Writing evaluation report", "", f"Mode: **{report['mode']}**. {report['note']}", "",
        f"Local anti-leakage check passed for {leakage['golden_checked']} golden essays against "
        f"{leakage['chunks_checked']} writing corpus chunks before limiting. The check compares normalized prompt/topic "
        f"strings and contiguous spans of {leakage['min_shared_words']} words in chunks and reassembled essays. "
        "It does not detect paraphrases or verify the contents of a live index.", "",
        "| Metric | Value | Denominator |", "|---|---:|---:|",
        f"| Completion | {_display(metrics['completion_pct'], '%')} | {completed}/{metrics['attempted']} |",
        f"| Overall MAE | {_display(metrics['overall_mae'])} | {completed} completed |",
    ]
    for code, mae in metrics["criterion_mae"].items():
        lines.append(f"| {code} MAE | {_display(mae)} | {completed} completed |")
    for label, key in (("Within 0.5 band", "within_half_band"), ("Within 1 band", "within_one_band")):
        rate = metrics[key]
        lines.append(f"| {label} | {_display(rate['pct'], '%')} | {rate['count']}/{rate['total']} |")
    criteria_cov_pct = _pct(citations["criteria_with_citations"], citations["criteria_total"])
    lines.extend([
        f"| P50 latency | {_display(latency['p50'], ' ms')} | {latency['count']} attempted |",
        f"| P95 latency | {_display(latency['p95'], ' ms')} | {latency['count']} attempted |",
        f"| Citation resolution | {_display(citations['resolution_pct'], '%')} | {citations['resolved']}/{citations['total']} |",
        f"| Resolution to retrieved evidence | {_display(citations['retrieved_resolution_pct'], '%')} | "
        f"{citations['retrieved_resolved']}/{citations['total']} |",
        f"| Criteria with citations | {_display(criteria_cov_pct, '%')} | {citations['criteria_with_citations']}/{citations['criteria_total']} |", "",
        "Band errors use the matching golden band for each score and include only completed grades. "
        "Latency includes failed attempts and uses linear interpolation.", "",
        "Citation denominators count references emitted by the production response, not distinct IDs. "
        f"There were {citations['fallback_resolved']} links to built-in fallback evidence. "
        "A resolved link does not establish relevance or feedback quality.", "",
        "Use `writing_human_review.csv` to rate feedback correctness, clarity, and usefulness from 1 (poor) to 5 (strong). "
        "Leave ratings blank for failed grades.", "",
    ])
    return "\n".join(lines)


def _review_row(mode: str, row: dict) -> dict:
    # Blinded human review export: strip reference_* and predicted_* gold/model scores
    # so raters evaluate holistic band & citation faithfulness without anchoring bias.
    return {
        "mode": mode,
        **{key: row[key] for key in ("essay_id", "task_type", "topic", "essay_text")},
        **{key: json.dumps(row[key], ensure_ascii=False) for key in ("feedback", "criteria", "evidence")},
        "error": row["error"],
        "reviewer_id": "",
        "holistic_band": "",
        "citation_faithfulness_1_to_5": "",
        "correctness_1_to_5": "",
        "clarity_1_to_5": "",
        "usefulness_1_to_5": "",
        "review_notes": "",
    }


def _write_reports(out_dir: Path, report: dict) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "WRITING_EVAL_REPORT.md").write_text(_markdown(report), encoding="utf-8")
    (out_dir / "writing_eval_results.json").write_text(
        json.dumps(report, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8",
    )
    with (out_dir / "writing_human_review.csv").open("w", encoding="utf-8", newline="") as stream:
        rows = (_review_row(report["mode"], row) for row in report["results"])
        first = next(rows)
        writer = csv.DictWriter(stream, fieldnames=first.keys())
        writer.writeheader()
        writer.writerow(first)
        writer.writerows(rows)


def _positive_int(value: str) -> int:
    number = int(value)
    if number < 1:
        raise argparse.ArgumentTypeError("must be positive")
    return number


def _nonnegative_float(value: str) -> float:
    number = float(value)
    if number < 0:
        raise argparse.ArgumentTypeError("must be non-negative")
    return number


def _nonnegative_int(value: str) -> int:
    number = int(value)
    if number < 0:
        raise argparse.ArgumentTypeError("must be non-negative")
    return number


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode", choices=tuple(MODE_NOTES), default="mock", help="Use offline stubs (default) or opt in to live services.")
    parser.add_argument("--limit", type=_positive_int, help="Grade only the first N essays after checking the full golden set for leakage.")
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR, help="Report output directory (default: research/eval-reports).")
    parser.add_argument("--pacing-seconds", type=_nonnegative_float, default=0.0, help="Delay in seconds between live essays to avoid TPM bursts (default: 0).")
    parser.add_argument("--rate-limit-retries", type=_nonnegative_int, default=0, help="Additional outer retries on HTTP 429 honoring Retry-After (default: 0).")
    args = parser.parse_args(argv)
    try:
        report = asyncio.run(
            run_evaluation(
                mode=args.mode,
                limit=args.limit,
                pacing_seconds=args.pacing_seconds,
                rate_limit_retries=args.rate_limit_retries,
            )
        )
        _write_reports(args.out_dir, report)
    except (OSError, ValueError) as exc:
        parser.error(str(exc))

    metrics = report["metrics"]
    print(f"Writing evaluation ({args.mode}): {metrics['completed']}/{metrics['attempted']} completed; reports in {args.out_dir}")
    return int(metrics["completed"] != metrics["attempted"])


if __name__ == "__main__":
    raise SystemExit(main())
