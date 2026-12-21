import csv
import json

import pytest


def test_exact_edit_matching_rejects_duplicates_and_near_matches():
    from app.eval.eval_grammar import ReferenceEdit, match_edits
    from app.schemas import GrammarErrorItem

    reference = [
        ReferenceEdit(span_start=8, span_end=10, error_text="go", correct_form="goes", category="subject-verb"),
        ReferenceEdit(span_start=25, span_end=27, error_text="go", correct_form="goes", category="subject-verb"),
    ]
    first = GrammarErrorItem(
        error_text="go", context="Students go home.", correct_form="goes", span_start=8, span_end=10,
    )
    predictions = [
        first.model_copy(update={"span_start": 7, "span_end": 9}),
        first.model_copy(update={"correct_form": "Goes"}),
        first.model_copy(update={"error_text": "GO"}),
        first,
        first,
        first.model_copy(update={"span_start": 25, "span_end": 27}),
        first.model_copy(update={"span_start": None, "span_end": None}),
    ]

    assert match_edits(reference, predictions) == [None, None, None, 0, None, 1, None]


def test_dataset_has_36_original_cases_with_annotated_source_spans():
    from app.eval.eval_grammar import load_dataset

    cases = load_dataset()

    assert sum(not case.edits for case in cases) == 8
    assert sum(bool(case.edits) for case in cases) == 28
    assert len({case.text for case in cases}) == 36
    assert {edit.category for case in cases for edit in case.edits} == {
        "tense", "subject-verb", "word-order", "article", "preposition", "pronoun", "collocation", "other",
    }
    for case in cases:
        for edit in case.edits:
            assert case.text[edit.span_start:edit.span_end] == edit.error_text
            assert edit.error_text != edit.correct_form


def test_dataset_rejects_an_offset_that_points_at_a_different_source(tmp_path):
    from app.eval.eval_grammar import load_dataset

    path = tmp_path / "wrong_offset.json"
    path.write_text(json.dumps([{
        "id": "bad-offset",
        "text": "The café open at seven.",
        "edits": [{
            "span_start": 8, "span_end": 12, "error_text": "open", "correct_form": "opens",
            "category": "subject-verb",
        }],
    }]), encoding="utf-8")

    with pytest.raises(ValueError, match="source text"):
        load_dataset(path)


@pytest.mark.asyncio
async def test_evaluation_keeps_partial_explanations_and_detection_failures_separate(monkeypatch):
    from langchain_core.exceptions import OutputParserException

    from app.eval.eval_grammar import GrammarCase, ReferenceEdit, evaluate_cases, summarize
    from app.prompts.grammar_detect import GRAMMAR_DETECT_PROMPT
    from app.prompts.grammar_explain import GRAMMAR_EXPLAIN_PROMPT
    from app.schemas import SearchResult
    from app.services import grammar_service

    text = "Mai walk to campus. Yesterday she buy fruit. She sent it to we."
    errors = [
        ("walk", "Mai walk to campus.", "walks"),
        ("buy", "Yesterday she buy fruit.", "bought"),
        ("we", "She sent it to we.", "they"),
    ]
    cases = [
        GrammarCase(id="annotated", text=text, edits=[
            ReferenceEdit(span_start=4, span_end=8, error_text="walk", correct_form="walks", category="subject-verb"),
            ReferenceEdit(span_start=34, span_end=37, error_text="buy", correct_form="bought", category="tense"),
            ReferenceEdit(span_start=60, span_end=62, error_text="we", correct_form="us", category="pronoun"),
        ]),
        GrammarCase(id="clean-flagged", text="The new library opens on Sundays.", edits=[]),
        GrammarCase(id="clean-failed", text="Cycles are stored in a locked shed.", edits=[]),
        GrammarCase(id="clean-unflagged", text="The eastern wing remains closed.", edits=[]),
        GrammarCase(id="annotated-failed", text="The boat sail early yesterday. It return after lunch.", edits=[
            ReferenceEdit(span_start=9, span_end=13, error_text="sail", correct_form="sailed", category="tense"),
            ReferenceEdit(span_start=34, span_end=40, error_text="return", correct_form="returned", category="tense"),
        ]),
    ]

    async def generate(prompt_template, variables, **kwargs):
        if prompt_template == GRAMMAR_DETECT_PROMPT:
            source = variables["essay"]
            if source in (cases[2].text, cases[4].text):
                raise OutputParserException("fixture: malformed response")
            raw = {text: errors, cases[1].text: [("new", cases[1].text, "modern")]}
            return {"errors": [
                {"error_text": error, "context": context, "correct_form": fix}
                for error, context, fix in raw.get(source, [])
            ]}

        assert prompt_template == GRAMMAR_EXPLAIN_PROMPT
        error = variables["error_text"]
        if error == "buy":
            raise TimeoutError("fixture: one explanation timed out")
        return {
            "explanation": f"Explanation for {error}.",
            "rule_description": "Test rule",
            "correct_form": variables["correct_form"],
            "examples": ["The student walks to campus."],
            "category": {"walk": "subject-verb", "we": "pronoun", "new": "collocation"}[error],
            "evidence_status": "grounded",
            "citations": [{"id": "not-retrieved", "text": "Fabricated rule.", "source": "grammar_knowledge"}],
        }

    async def search(*, collection, query, top_k, filters):
        if "Error: new" in query or query == "new":
            raise ConnectionError("fixture: KB unavailable")
        return [SearchResult(
            id="grammar-sv-fixture", text="A third-person singular subject takes walks.",
            score=0.95 if ("Error: walk" in query or query == "walk") else 0.05,
            metadata={"category": "subject-verb"},
        )]

    monkeypatch.setattr(grammar_service.llm_service, "generate", generate)
    monkeypatch.setattr(grammar_service.search_service, "search", search)
    monkeypatch.setattr(grammar_service.settings, "min_grammar_rag_score", 0.35)
    results = await evaluate_cases(cases)
    summary = summarize(results)

    assert [(row.prediction.error_text, row.explanation_status) for row in results[0].predictions] == [
        ("walk", "ok"), ("buy", "failed"), ("we", "ok"),
    ]
    assert results[0].predictions[2].explanation.explanation == "Explanation for we."
    assert results[0].predictions[2].explanation.citations == []
    assert results[2].detection_http_status == results[4].detection_http_status == 502
    assert summary["edits"] == {
        "true_positives": 2, "false_positives": 2, "false_negatives": 3,
        "precision": 0.5, "recall": 0.4, "f0_5": pytest.approx(10 / 21),
    }
    assert summary["clean"] == {
        "case_count": 3, "completed_count": 2, "flagged_count": 1, "false_positive_rate": 0.5,
    }
    assert summary["per_category"]["tense"]["true_positives"] == 1
    assert summary["per_category"]["tense"]["false_negatives"] == 2
    assert summary["per_category"]["pronoun"]["false_positives"] == 1
    assert summary["per_category"]["pronoun"]["false_negatives"] == 1
    assert summary["per_category"]["collocation"]["false_positives"] == 1
    assert summary["explanations"]["grounding_rate"] == pytest.approx(1 / 3)
    assert summary["explanations"]["failed_count"] == 1
    assert summary["explanations"]["evidence_status_counts"] == {
        "grounded": 1, "insufficient_evidence": 1, "kb_unavailable": 1,
    }


def test_default_cli_writes_limited_mock_artifacts_with_blank_human_scores(tmp_path, monkeypatch):
    from app.eval.eval_grammar import main
    from app.services import llm_service, search_service

    def deny_external(*args, **kwargs):
        pytest.fail("The default grammar evaluation must not reach a live provider")

    monkeypatch.setattr(llm_service, "groq_generate", deny_external)
    monkeypatch.setattr(search_service, "embed_query", deny_external)
    monkeypatch.setattr(search_service, "get_qdrant_client", deny_external)
    out_dir = tmp_path / "grammar"

    assert main(["--limit", "1", "--out-dir", str(out_dir)]) == 0

    report = json.loads((out_dir / "grammar_eval_results.json").read_text(encoding="utf-8"))
    assert report["mode"] == "mock"
    assert report["dataset_size"] == 36
    assert report["summary"]["detection"]["case_count"] == 1
    assert report["summary"]["edits"]["true_positives"] > 0
    assert report["summary"]["clean"]["false_positive_rate"] is None
    markdown = (out_dir / "GRAMMAR_EVAL_REPORT.md").read_text(encoding="utf-8")
    assert "not model quality" in markdown
    with (out_dir / "grammar_gee_review.csv").open(encoding="utf-8", newline="") as csv_file:
        rows = list(csv.DictReader(csv_file))
    assert [(row["error_text"], row["explanation_status"]) for row in rows] == [
        ("opens", "ok"), ("has", "failed"), ("in", "ok"),
    ]
    assert rows[0]["reference_correction"] == "opened"
    assert rows[0]["exact_match"] == "yes"
    assert "The briefing" in rows[0]["source_text"]
    assert rows[0]["correctness_1_to_5"] == rows[0]["notes"] == ""
    assert json.loads(rows[0]["citations"])[0]["text"]


def test_cli_rejects_nonpositive_limit_before_opening_a_report(tmp_path):
    from app.eval.eval_grammar import main

    out_dir = tmp_path / "grammar"
    with pytest.raises(SystemExit) as exc:
        main(["--limit", "0", "--out-dir", str(out_dir)])

    assert exc.value.code == 2
    assert not out_dir.exists()


@pytest.mark.asyncio
async def test_eval_grammar_uses_bulk_requests_instead_of_one_per_case(monkeypatch):
    from app.eval.eval_grammar import _mock_generate, _mock_search, evaluate_cases, load_dataset
    from app.services import grammar_service

    calls = []

    async def counting_generate(prompt_template, variables, **kwargs):
        calls.append(prompt_template)
        return await _mock_generate(prompt_template, variables, **kwargs)

    monkeypatch.setattr(grammar_service.llm_service, "generate", counting_generate)
    monkeypatch.setattr(grammar_service.search_service, "search", _mock_search)
    cases = load_dataset()
    results = await evaluate_cases(cases, chunk_size=6)

    assert len(results) == 36
    # 36 cases packed in chunks of 6 = 6 bulk detect calls + <= 3 bulk explain calls (+1 single fallback for "has")
    assert len(calls) <= 11
