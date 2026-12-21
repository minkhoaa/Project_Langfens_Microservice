#!/usr/bin/env python3
"""Evaluate grammar detection and explanations through the production service."""

import argparse
import asyncio
import csv
import json
import sys
from collections import Counter
from collections.abc import Iterator, Sequence
from contextlib import nullcontext
from pathlib import Path
from typing import Literal, NamedTuple, Self, TypedDict, get_args
from unittest.mock import patch

from pydantic import BaseModel, ConfigDict, Field, TypeAdapter, model_validator

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from app.prompts.grammar_detect import GRAMMAR_BATCH_DETECT_PROMPT, GRAMMAR_DETECT_PROMPT
from app.prompts.grammar_explain import GRAMMAR_BATCH_EXPLAIN_PROMPT, GRAMMAR_EXPLAIN_PROMPT
from app.schemas import (
    GrammarBatchDetectItem,
    GrammarErrorItem,
    GrammarExplainRequest,
    GrammarExplainResponse,
    SearchResult,
)
from app.services import grammar_service

DATASET_PATH = Path(__file__).with_name("grammar_eval_dataset.json")
DEFAULT_OUT_DIR = Path(__file__).resolve().parents[2].parent.parent / "research" / "eval-reports"
REPORT_FILENAME = "GRAMMAR_EVAL_REPORT.md"
RESULTS_FILENAME = "grammar_eval_results.json"
REVIEW_FILENAME = "grammar_gee_review.csv"
Category = Literal["tense", "subject-verb", "word-order", "article", "preposition", "pronoun", "collocation", "other"]
CATEGORIES = get_args(Category)
EVIDENCE_STATUSES = ("grounded", "insufficient_evidence", "kb_unavailable")
Mode = Literal["mock", "live"]


class ReferenceEdit(BaseModel):
    model_config = ConfigDict(extra="forbid", frozen=True)

    span_start: int = Field(ge=0, strict=True)
    span_end: int = Field(gt=0, strict=True)
    error_text: str = Field(min_length=1)
    correct_form: str
    category: Category


class GrammarCase(BaseModel):
    model_config = ConfigDict(extra="forbid", frozen=True)

    id: str = Field(min_length=1)
    text: str = Field(min_length=1, max_length=10000)
    edits: tuple[ReferenceEdit, ...]

    @model_validator(mode="after")
    def validate_reference_spans(self) -> Self:
        previous_end = 0
        for edit in sorted(self.edits, key=lambda item: item.span_start):
            start, end = edit.span_start, edit.span_end
            if not previous_end <= start < end <= len(self.text) or self.text[start:end] != edit.error_text:
                raise ValueError(f"{self.id}: reference spans must be nonoverlapping and match the source text")
            if edit.error_text == edit.correct_form:
                raise ValueError(f"{self.id}: a reference edit must change the source text")
            previous_end = end
        return self


class PredictionResult(BaseModel):
    prediction: GrammarErrorItem
    matched_reference_index: int | None
    explanation_status: Literal["ok", "failed", "missing"]
    explanation: GrammarExplainResponse | None


class CaseResult(BaseModel):
    case: GrammarCase
    detection_http_status: int | None = None
    predictions: list[PredictionResult] = Field(default_factory=list)


class EditMetrics(TypedDict):
    true_positives: int
    false_positives: int
    false_negatives: int
    precision: float
    recall: float
    f0_5: float


def load_dataset(path: Path = DATASET_PATH) -> list[GrammarCase]:
    cases = TypeAdapter(list[GrammarCase]).validate_json(path.read_bytes())
    if len({case.id for case in cases}) != len(cases):
        raise ValueError("Grammar benchmark case IDs must be unique")
    return cases


def _source_key(edit: ReferenceEdit | GrammarErrorItem) -> tuple[int | None, int | None, str]:
    return edit.span_start, edit.span_end, edit.error_text


def _edit_key(edit: ReferenceEdit | GrammarErrorItem) -> tuple[int | None, int | None, str, str]:
    return (*_source_key(edit), edit.correct_form)


def match_edits(
    reference: Sequence[ReferenceEdit], predictions: Sequence[GrammarErrorItem],
) -> list[int | None]:
    """Match exact edits, consuming each validated reference at most once."""
    unmatched = {_edit_key(edit): index for index, edit in enumerate(reference)}
    return [unmatched.pop(_edit_key(predicted), None) for predicted in predictions]


async def evaluate_cases(cases: Sequence[GrammarCase], *, chunk_size: int = 6) -> list[CaseResult]:
    if not cases:
        return []
    detect_batch = await grammar_service.detect_batch(
        [GrammarBatchDetectItem(case_id=case.id, essay=case.text) for case in cases],
        chunk_size=chunk_size,
    )
    detect_by_id = {item.case_id: item for item in detect_batch.items}

    explain_requests: list[GrammarExplainRequest] = []
    for case in cases:
        detected = detect_by_id.get(case.id)
        if detected and detected.status == "ok":
            for edit in detected.errors:
                explain_requests.append(GrammarExplainRequest(
                    edit_id=f"{case.id}::{edit.edit_id}",
                    error_text=edit.error_text,
                    context=edit.context,
                    correct_form=edit.correct_form,
                ))

    explained_by_id = {}
    if explain_requests:
        batch = await grammar_service.explain_batch(explain_requests, bulk_chunk_size=chunk_size)
        # The legacy results list drops failures, so it cannot be joined by position.
        explained_by_id = {item.edit_id: item for item in batch.items}

    results: list[CaseResult] = []
    for case in cases:
        detected = detect_by_id.get(case.id)
        if detected is None or detected.status != "ok":
            results.append(CaseResult(case=case, detection_http_status=(detected.http_status if detected else 502) or 502))
            continue
        if not detected.errors:
            results.append(CaseResult(case=case))
            continue
        matches = match_edits(case.edits, detected.errors)
        predictions = []
        for edit, match in zip(detected.errors, matches, strict=True):
            item = explained_by_id.get(f"{case.id}::{edit.edit_id}")
            explanation = item.result if item and item.status == "ok" else None
            predictions.append(PredictionResult(
                prediction=edit,
                matched_reference_index=match,
                explanation_status="ok" if explanation else "failed" if item else "missing",
                explanation=explanation,
            ))
        results.append(CaseResult(case=case, predictions=predictions))
    return results


def _edit_metrics(tp: int, fp: int, fn: int) -> EditMetrics:
    return {
        "true_positives": tp,
        "false_positives": fp,
        "false_negatives": fn,
        "precision": tp / (tp + fp) if tp + fp else 0.0,
        "recall": tp / (tp + fn) if tp + fn else 0.0,
        "f0_5": 5 * tp / (5 * tp + 4 * fp + fn) if tp + fp + fn else 0.0,
    }


def _is_grounded(explanation: GrammarExplainResponse) -> bool:
    return (
        explanation.evidence_status == "grounded" and bool(explanation.citations)
        and all(c.id.strip() and c.source.strip() and c.text.strip() for c in explanation.citations)
    )


def _explanation_summary(cases: Sequence[CaseResult]) -> dict:
    outcomes: Counter[str] = Counter()
    evidence: Counter[str] = Counter()
    grounded = 0
    for case in cases:
        for row in case.predictions:
            outcomes[row.explanation_status] += 1
            if row.explanation is not None:
                evidence[row.explanation.evidence_status] += 1
                grounded += _is_grounded(row.explanation)
    return {
        "requested_count": outcomes.total(),
        "successful_count": outcomes["ok"],
        "failed_count": outcomes["failed"] + outcomes["missing"],
        "missing_count": outcomes["missing"],
        "grounded_count": grounded,
        "grounding_rate": grounded / outcomes["ok"] if outcomes["ok"] else None,
        "evidence_status_counts": {status: evidence[status] for status in EVIDENCE_STATUSES},
    }


def _apply_edits(text: str, edits: Sequence[tuple[int, int, str]]) -> str:
    """Apply non-overlapping character-span edits to produce corrected text."""
    ordered = sorted(edits, key=lambda item: (item[0], item[1]))
    parts: list[str] = []
    cursor = 0
    for start, end, replacement in ordered:
        if start < cursor or start > end or end > len(text):
            continue
        parts.append(text[cursor:start])
        parts.append(replacement)
        cursor = end
    parts.append(text[cursor:])
    return "".join(parts)


_ERRANT_ANNOTATOR = None
_ERRANT_NLP = None


def _get_errant():
    global _ERRANT_ANNOTATOR, _ERRANT_NLP
    if _ERRANT_ANNOTATOR is not None and _ERRANT_NLP is not None:
        return _ERRANT_NLP, _ERRANT_ANNOTATOR
    try:
        import errant
        import spacy
        try:
            nlp = spacy.load("en_core_web_sm")
        except OSError:
            return None, None
        annotator = errant.load("en", nlp)
        _ERRANT_NLP, _ERRANT_ANNOTATOR = nlp, annotator
        return nlp, annotator
    except Exception:
        return None, None


def _errant_summary(cases: Sequence[CaseResult]) -> dict:
    """Compute span+correction ERRANT precision, recall, and F0.5 across cases."""
    nlp, annotator = _get_errant()
    if nlp is None or annotator is None:
        return {
            "available": False,
            "true_positives": 0,
            "false_positives": 0,
            "false_negatives": 0,
            "precision": None,
            "recall": None,
            "f0_5": None,
        }

    tp = fp = fn = 0
    for result in cases:
        orig_text = result.case.text
        ref_edits_raw = [(e.span_start, e.span_end, e.correct_form) for e in result.case.edits]
        ref_text = _apply_edits(orig_text, ref_edits_raw)
        orig_doc = nlp(orig_text)
        ref_doc = nlp(ref_text)
        ref_keys = Counter(
            (ed.o_start, ed.o_end, ed.c_str)
            for ed in annotator.annotate(orig_doc, ref_doc)
        )

        if result.detection_http_status is not None:
            fn += ref_keys.total()
            continue

        hyp_edits_raw = [
            (row.prediction.span_start, row.prediction.span_end, row.prediction.correct_form)
            for row in result.predictions
            if row.prediction.span_start is not None and row.prediction.span_end is not None
        ]
        hyp_text = _apply_edits(orig_text, hyp_edits_raw)
        hyp_doc = nlp(hyp_text)
        hyp_keys = Counter(
            (ed.o_start, ed.o_end, ed.c_str)
            for ed in annotator.annotate(orig_doc, hyp_doc)
        )
        matched = sum((ref_keys & hyp_keys).values())
        tp += matched
        fp += hyp_keys.total() - matched
        fn += ref_keys.total() - matched

    metrics = _edit_metrics(tp, fp, fn)
    return {"available": True, **metrics}


def summarize(cases: Sequence[CaseResult]) -> dict:
    reference = Counter(edit.category for result in cases for edit in result.case.edits)
    true_positive: Counter[str] = Counter()
    false_positive: Counter[str] = Counter()
    clean_count = clean_completed = clean_flagged = failed = 0
    for result in cases:
        detection_failed = result.detection_http_status is not None
        failed += detection_failed
        if not result.case.edits:
            clean_count += 1
            clean_completed += not detection_failed
            clean_flagged += bool(result.predictions)
        for row in result.predictions:
            if row.matched_reference_index is not None:
                true_positive[result.case.edits[row.matched_reference_index].category] += 1
            else:
                category = row.explanation.category if row.explanation else "unclassified"
                false_positive[category] += 1
    tp = true_positive.total()
    return {
        "detection": {"case_count": len(cases), "completed_count": len(cases) - failed, "failed_count": failed},
        "edits": _edit_metrics(tp, false_positive.total(), reference.total() - tp),
        "errant": _errant_summary(cases),
        "clean": {
            "case_count": clean_count,
            "completed_count": clean_completed,
            "flagged_count": clean_flagged,
            "false_positive_rate": clean_flagged / clean_completed if clean_completed else None,
        },
        "per_category": {
            category: _edit_metrics(
                true_positive[category], false_positive[category], reference[category] - true_positive[category],
            )
            for category in CATEGORIES
        },
        "unclassified_false_positives": false_positive["unclassified"],
        "explanations": _explanation_summary(cases),
    }


class _MockEdit(NamedTuple):
    context: str
    error_text: str
    correct_form: str
    category: Category


# Independent provider fixtures, not derived from the benchmark's reference edits.
# Intentional misses, a clean false alarm and a partial batch failure exercise scoring.
_MOCK_EDITS = (
    _MockEdit("Yesterday, the café opens at seven.", "opens", "opened", "tense"),
    _MockEdit("Its volunteers usually has a printed rota.", "has", "have", "subject-verb"),
    _MockEdit("The briefing began in nine o’clock.", "in", "at", "preposition"),
    _MockEdit("The old library still opens on Sundays, even during the winter break.", "old", "former", "other"),
    _MockEdit("The number of passengers on the evening ferry have fallen.", "have", "has", "subject-verb"),
    _MockEdit("The survey explains why do residents avoid the square at night.", "do residents avoid", "residents avoid", "word-order"),
    _MockEdit("The committee proposed an uniform fee for all exhibitors.", "an", "a", "article"),
    _MockEdit("The guide invited Maya and I to inspect the glasshouse.", "I", "me", "pronoun"),
    _MockEdit("The council must do a decision before the roadworks begin.", "do", "make", "collocation"),
    _MockEdit("The brochure lists three activities: cycling, rowing and to climb.", "to climb", "climbing", "other"),
    _MockEdit("The first lift need a new cable.", "need", "needs", "subject-verb"),
    _MockEdit("The second lift need a software update.", "need", "needs", "subject-verb"),
)
_MOCK_RULES = {
    "tense": ("Past time marker", "Use the past tense for an event at a finished time.", "The gate opened at eight yesterday."),
    "subject-verb": ("Subject–verb agreement", "Match the verb to the number of the subject.", "The number of stops has increased."),
    "word-order": ("Embedded question", "An embedded question normally uses statement order.", "We asked why the gate was closed."),
    "article": ("Indefinite articles", "Choose a or an based on the following sound.", "They printed a useful guide."),
    "preposition": ("Clock times", "Use at before a specific clock time.", "The train left at four."),
    "pronoun": ("Object pronouns", "Use object forms in the object of a verb.", "The guide invited Nadia and me."),
    "collocation": ("Make a decision", "The customary verb with a decision is make.", "The panel made a decision on Friday."),
    "other": ("Parallel structure", "Use matching forms for items in a list.", "The centre offers painting, drawing and weaving."),
}


def _mock_explain_payload(context: str, error_text: str) -> dict:
    edit = next(edit for edit in _MOCK_EDITS if (edit.context, edit.error_text) == (context, error_text))
    if edit.error_text == "has":
        raise TimeoutError("Mock provider timed out for one batch item")
    name, rule, example = _MOCK_RULES[edit.category]
    return {
        "explanation": f"{rule} In this sentence, use ‘{edit.correct_form}’.",
        "rule_description": name,
        "correct_form": edit.correct_form,
        "examples": [example],
        "category": edit.category,
    }


async def _mock_generate(prompt_template: str, variables: dict, **kwargs) -> dict:
    if prompt_template == GRAMMAR_DETECT_PROMPT:
        return {"errors": [
            {"error_text": edit.error_text, "context": edit.context, "correct_form": edit.correct_form}
            for edit in _MOCK_EDITS if edit.context in variables["essay"]
        ]}
    if prompt_template == GRAMMAR_BATCH_DETECT_PROMPT:
        return {"cases": [
            {
                "case_id": entry["case_id"],
                "errors": [
                    {"error_text": edit.error_text, "context": edit.context, "correct_form": edit.correct_form}
                    for edit in _MOCK_EDITS if edit.context in entry["essay"]
                ],
            }
            for entry in json.loads(variables["inputs_json"])
        ]}
    if prompt_template == GRAMMAR_BATCH_EXPLAIN_PROMPT:
        items = []
        for entry in json.loads(variables["edits_json"]):
            if entry["error_text"] == "has":
                # Omit one edit so the service exercises per-edit fallback and records a partial failure.
                continue
            items.append({"edit_id": entry["edit_id"], **_mock_explain_payload(entry["context"], entry["error_text"])})
        return {"items": items}
    if prompt_template != GRAMMAR_EXPLAIN_PROMPT:
        raise ValueError("Unexpected grammar evaluation prompt")
    return _mock_explain_payload(variables["context"], variables["error_text"])


async def _mock_search(*, collection: str, query: str, top_k: int, filters: dict) -> list[SearchResult]:
    # Support both bare error_text queries and structured contextual queries
    err_line = next(
        (line[len("Error:"):].strip() for line in query.splitlines() if line.startswith("Error:")),
        query.strip(),
    )
    if err_line == "old":
        raise ConnectionError("Mock knowledge base unavailable")
    edit = next(
        (
            e for e in _MOCK_EDITS
            if e.error_text == err_line and (not e.context or e.context in query or err_line == query.strip())
        ),
        next(e for e in _MOCK_EDITS if e.error_text == err_line),
    )
    category = edit.category
    return [SearchResult(
        id=f"mock-rule-{category}",
        text=_MOCK_RULES[category][1],
        score=0.02 if err_line == "in" else 1.0,
        metadata={"category": category, "source_ref": "Grammar evaluation fixture"},
    )]


_REVIEW_FIELDS = (
    "case_id", "edit_id", "source_text", "context", "span_start", "span_end", "error_text", "proposed_correction",
    "reference_correction", "reference_category", "exact_match", "explanation_status", "explanation", "rule_description",
    "explained_correction", "examples", "explanation_category", "evidence_status", "citations",
    "correctness_1_to_5", "clarity_1_to_5", "helpfulness_1_to_5", "evidence_support_1_to_5",
    "valid_alternative_fix", "reviewer", "notes",
)


def _review_rows(cases: Sequence[CaseResult]) -> Iterator[dict]:
    for result in cases:
        references = {_source_key(edit): edit for edit in result.case.edits}
        for row in result.predictions:
            edit = row.prediction
            reference = references.get(_source_key(edit))
            explanation = row.explanation
            yield {
                "case_id": result.case.id,
                "edit_id": edit.edit_id,
                "source_text": result.case.text,
                "context": edit.context,
                "span_start": edit.span_start,
                "span_end": edit.span_end,
                "error_text": edit.error_text,
                "proposed_correction": edit.correct_form,
                "reference_correction": reference.correct_form if reference else "",
                "reference_category": reference.category if reference else "",
                "exact_match": "yes" if row.matched_reference_index is not None else "no",
                "explanation_status": row.explanation_status,
                **({
                    "explanation": explanation.explanation,
                    "rule_description": explanation.rule_description,
                    "explained_correction": explanation.correct_form,
                    "examples": json.dumps(explanation.examples, ensure_ascii=False),
                    "explanation_category": explanation.category,
                    "evidence_status": explanation.evidence_status,
                    "citations": json.dumps([c.model_dump(mode="json") for c in explanation.citations], ensure_ascii=False),
                } if explanation else {}),
            }


def _csv_cell(value: str | int | None) -> str | int | None:
    # Provider text is untrusted when opened in a spreadsheet.
    if isinstance(value, str) and value.lstrip().startswith(("=", "+", "-", "@")):
        return f"'{value}"
    return value


def _percent(value: float | None) -> str:
    return f"{value:.1%}" if value is not None else "n/a"


def _metric_row(label: str, metrics: EditMetrics, errant_f05: str = "n/a") -> str:
    return (
        f"| {label} | {metrics['true_positives']} | {metrics['false_positives']} | {metrics['false_negatives']} | "
        f"{_percent(metrics['precision'])} | {_percent(metrics['recall'])} | {_percent(metrics['f0_5'])} | {errant_f05} |"
    )


def _markdown_report(mode: Mode, summary: dict, dataset_size: int) -> str:
    detection, clean, explanations = (summary[key] for key in ("detection", "clean", "explanations"))
    errant_info = summary.get("errant") or {}
    errant_f05_overall = _percent(errant_info.get("f0_5")) if errant_info.get("available") else "n/a"
    notice = (
        "Offline mock: recorded scores check the pipeline, not model quality."
        if mode == "mock" else "Live: detection, explanations and retrieval used the configured services."
    )
    table_rows = [
        "| Category | TP | FP | FN | Precision | Recall | Exact F0.5 | ERRANT F0.5 |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |",
        _metric_row("Overall (micro)", summary["edits"], errant_f05_overall),
    ]
    if errant_info.get("available"):
        table_rows.append(
            f"| Overall (ERRANT) | {errant_info['true_positives']} | {errant_info['false_positives']} | "
            f"{errant_info['false_negatives']} | {_percent(errant_info['precision'])} | "
            f"{_percent(errant_info['recall'])} | — | {errant_f05_overall} |"
        )
    table_rows.extend(_metric_row(category, metrics, "—") for category, metrics in summary["per_category"].items())
    table = "\n".join(table_rows)
    statuses = ", ".join(f"{key}: {value}" for key, value in explanations["evidence_status_counts"].items())
    return f"""# Grammar evaluation report

**Mode: {mode}.** {notice}

- Cases: {detection['case_count']}/{dataset_size} original Langfens benchmark cases; detection completed for {detection['completed_count']}, failed for {detection['failed_count']}.
- Clean false-positive rate: **{_percent(clean['false_positive_rate'])}** ({clean['flagged_count']} flagged / {clean['completed_count']} completed clean cases; {clean['case_count']} clean cases attempted).
- Unclassified false positives: {summary['unclassified_false_positives']} (no successful explanation to supply a category).
- Explanations: {explanations['successful_count']}/{explanations['requested_count']} succeeded; {explanations['failed_count']} failed, including {explanations['missing_count']} missing batch results.
- Explanation grounding: **{_percent(explanations['grounding_rate'])}** ({explanations['grounded_count']} grounded / {explanations['successful_count']} successful explanations). Evidence statuses: {statuses}.

{table}

## Scoring protocol

- In each case, a prediction consumes at most one reference edit. Zero-based, half-open Unicode character offsets, source text and replacement must all match exactly. Duplicates, unanchored predictions and alternative corrections are false positives if unmatched. No ERRANT or normalization is used. The single-reference pilot can penalize valid alternatives.
- Precision and recall are micro edit counts overall; F0.5 gives precision more weight. Empty edit denominators score zero. Missed references on failed detections count as false negatives; failed clean detections are excluded from the clean false-positive denominator, never counted as clean successes.
- Matched edits and missed references use their reference category; unmatched predictions use the explanation category where available. This is not a category-classification score. JSON links each match to its zero-based index in the case's reference edits.
- Grounding is an operational measure: a successful explanation must report `grounded` with nonempty IDs, excerpts and sources from the service's retrieval path. It does not measure whether the cited text actually supports the explanation; check that in human review.

## Grammar error explanation (GEE) human review

Open `{REVIEW_FILENAME}`. Each row represents one detected edit; review only successful explanations and leave missing scores blank. Separately score correctness (accurate rule and correction in context), clarity (understandable to a learner), helpfulness (actionable guidance and examples), and evidence support (the quoted rules support the claim; leave blank if there are no citations). Use 1 for incorrect or absent, 3 for partly satisfactory, and 5 for fully satisfactory. Record reviewer and brief reasons. No human scores are generated by this script; mock explanations are for checking the export only.
"""


def _write_reports(out_dir: Path, mode: Mode, results: list[CaseResult], dataset_size: int) -> None:
    summary = summarize(results)
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / REPORT_FILENAME).write_text(_markdown_report(mode, summary, dataset_size), encoding="utf-8")
    payload = {
        "mode": mode,
        "dataset": DATASET_PATH.name,
        "dataset_size": dataset_size,
        "summary": summary,
        "cases": [result.model_dump(mode="json") for result in results],
    }
    (out_dir / RESULTS_FILENAME).write_text(json.dumps(payload, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    with (out_dir / REVIEW_FILENAME).open("w", encoding="utf-8", newline="") as csv_file:
        writer = csv.DictWriter(csv_file, fieldnames=_REVIEW_FIELDS)
        writer.writeheader()
        writer.writerows({key: _csv_cell(value) for key, value in row.items()} for row in _review_rows(results))


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode", choices=get_args(Mode), default="mock", help="mock (default) or explicitly use live services")
    parser.add_argument("--limit", type=int, help="Evaluate only the first N benchmark cases")
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR, help="Directory for the three evaluation artifacts")
    args = parser.parse_args(argv)
    if args.limit is not None and args.limit < 1:
        parser.error("--limit must be a positive integer")

    cases = load_dataset()
    with (
        patch.object(grammar_service.llm_service, "generate", _mock_generate) if args.mode == "mock" else nullcontext(),
        patch.object(grammar_service.search_service, "search", _mock_search) if args.mode == "mock" else nullcontext(),
    ):
        results = asyncio.run(evaluate_cases(cases[:args.limit]))
    _write_reports(args.out_dir, args.mode, results, len(cases))
    print(f"Wrote grammar {args.mode} evaluation to {args.out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
