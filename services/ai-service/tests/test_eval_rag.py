import json
import socket
from collections import Counter

import pytest


def test_grounded_kpis_keep_unavailable_queries_in_the_denominator():
    from app.eval.eval_rag import CaseResult, GrammarCase, Hit, Retrieval, retrieval_metrics

    def case(case_id, *expected):
        return GrammarCase(
            id=case_id, domain="grammar", query="A sample sentence.",
            context="A sample sentence.", correct_form="A sample sentence.",
            expected_ids=expected,
        )

    results = [
        CaseResult(case("partial", "rule-a", "rule-b"), Retrieval((
            Hit("other", "Different rule", 0.9),
            Hit("rule-a", "A relevant rule", 0.8),
            Hit("other-2", "Different rule", 0.7),
            Hit("rule-b", "Another relevant rule", 0.6),
        ))),
        CaseResult(case("unavailable", "rule-c"), Retrieval(error="ConnectionError")),
        CaseResult(case("oos"), Retrieval()),
    ]
    metrics = retrieval_metrics(results)

    assert metrics["grounded_count"] == 2
    assert metrics["grounded_unavailable_count"] == 1
    assert metrics["recall_at_1"] == 0.0
    assert metrics["recall_at_3"] == 0.25
    assert metrics["recall_at_5"] == 0.5
    assert metrics["mrr_at_5"] == 0.25


@pytest.mark.parametrize(
    ("gold", "payload", "status", "resolved", "outcome"),
    [
        (("target",), {"status": "grounded", "text": "Sample answer", "citation_ids": ["target"]},
         "grounded", True, True),
        (("target",), {"status": "grounded", "text": "Sample answer", "citation_ids": []},
         "grounded", False, False),
        (("target",), {"status": "grounded", "text": "Sample answer", "citation_ids": ["target", "hidden"]},
         "grounded", False, False),
        (("not-the-target",), {"status": "grounded", "text": "Sample answer", "citation_ids": ["target"]},
         "grounded", True, False),
        ((), {"status": "grounded", "text": "Sample answer", "citation_ids": ["target"]},
         "grounded", True, False),
        ((), {"status": "insufficient_evidence", "text": "", "citation_ids": []},
         "insufficient_evidence", False, True),
        ((), {"status": "insufficient_evidence", "text": "Unsupported answer", "citation_ids": []},
         "insufficient_evidence", False, False),
        ((), {"text": "fallback from malformed provider output"}, "generation_error", False, False),
    ],
)
async def test_writing_scores_the_actual_response_and_only_supplied_citations(
    monkeypatch, gold, payload, status, resolved, outcome
):
    from app.eval.eval_rag import (
        CaseResult, Hit, Retrieval, WritingCase, generate_writing, score_generation,
    )
    from app.services import llm_service

    case = WritingCase(
        id="reference-citation", domain="writing", task_type="TASK_2",
        query="Should towns provide public tool lending?", expected_ids=gold,
    )
    retrieval = Retrieval((
        Hit("target", "A shared tool library helps residents.", 0.9),
        Hit("another", "Municipal services can broaden access.", 0.8),
        Hit("third", "Local spending should reflect residents' needs.", 0.7),
        Hit("hidden", "Fourth-ranked material is not supplied.", 0.6),
    ))

    async def complete(_template, variables, **_kwargs):
        supplied = json.loads(variables["references"])
        assert supplied[0] == {"id": "target", "excerpt": "A shared tool library helps residents."}
        return payload

    monkeypatch.setattr(llm_service, "groq_generate", complete)
    generated = await generate_writing(case, retrieval)
    score = score_generation(CaseResult(case, retrieval, generated))

    assert generated.status == status
    assert score == {"citations_resolved": resolved, "passed": outcome}


def test_dataset_has_28_queries_and_ground_truth_resolves_to_the_committed_corpus():
    from app.eval.eval_rag import DATA_DIR, DATASET_PATH, load_cases

    cases = load_cases(DATASET_PATH.read_bytes())
    catalogs = {}
    for domain, filename in (('grammar', 'grammar_knowledge.jsonl'), ('writing', 'writing_samples.jsonl')):
        records = (DATA_DIR / filename).read_text(encoding="utf-8").splitlines()
        catalogs[domain] = {
            record["metadata"].get("parent_id", record["id"])
            for line in records if line.strip() for record in [json.loads(line)]
        }

    assert Counter((case.domain, bool(case.expected_ids)) for case in cases) == {
        ("grammar", True): 12, ("writing", True): 8,
        ("grammar", False): 4, ("writing", False): 4,
    }
    assert all(set(case.expected_ids) <= catalogs[case.domain] for case in cases)


def test_retrieval_only_cli_writes_reports_without_model_calls(monkeypatch, tmp_path):
    from app.eval import eval_rag
    from app.services import llm_service

    def reject_live_model(*_args, **_kwargs):
        pytest.fail("retrieval-only and its local outage probe cannot call the provider")

    def reject_network(*_args, **_kwargs):
        pytest.fail("mock evaluation cannot open a network connection")

    monkeypatch.setattr(llm_service, "groq_generate", reject_live_model)
    monkeypatch.setattr(socket.socket, "connect", reject_network)
    assert eval_rag.main(["--mode", "mock", "--retrieval-only", "--limit", "2", "--out-dir", str(tmp_path)]) == 0

    report = json.loads((tmp_path / "rag_eval_results.json").read_text(encoding="utf-8"))
    markdown = (tmp_path / "RAG_EVAL_REPORT.md").read_text(encoding="utf-8")
    assert len(report["cases"]) == 2
    assert report["generation"] is None
    assert report["simulated_qdrant_unavailable"]["grammar"]["generation_status"] == "kb_unavailable"
    assert report["simulated_qdrant_unavailable"]["passed"] is True
    assert "not evidence of retrieval or model quality" in markdown


async def test_full_mock_runs_production_search_and_distinguishes_healthy_empty_from_outage(monkeypatch, tmp_path):
    from app.eval.eval_rag import GrammarCase, WritingCase, run_evaluation

    def reject_network(*_args, **_kwargs):
        pytest.fail("mock evaluation cannot open a network connection")

    monkeypatch.setattr(socket.socket, "connect", reject_network)
    grammar_text = "The tram stopped outside the archive yesterday. Finished past events use simple past."
    writing_text = "Tool lending libraries help residents borrow drills, clamps and ladders."
    for filename, record in (
        ("grammar_knowledge.jsonl", {"id": "gram-gold", "text": grammar_text, "metadata": {}}),
        ("writing_samples.jsonl", {
            "id": "wrt-gold-intro", "text": writing_text,
            "metadata": {"parent_id": "wrt-gold", "chunk_type": "intro", "task_type": "TASK_2"},
        }),
    ):
        (tmp_path / filename).write_text(json.dumps(record) + "\n", encoding="utf-8")

    cases = [
        GrammarCase(id="grammar-supported", domain="grammar", query="The tram stopped outside the archive yesterday.",
                    context=grammar_text, correct_form="The tram stopped outside the archive yesterday.",
                    expected_ids=("gram-gold",)),
        GrammarCase(id="grammar-oos", domain="grammar", query="Explain quaternion multiplication.",
                    context="A rotation uses quaternions.", correct_form="", expected_ids=()),
        WritingCase(id="writing-supported", domain="writing", query="Should residents borrow drills from tool lending libraries?",
                    task_type="TASK_2", expected_ids=("wrt-gold",)),
        WritingCase(id="writing-oos", domain="writing", query="Describe maritime sandbanks in a satellite image.",
                    task_type="TASK_1", expected_ids=()),
    ]
    report = await run_evaluation(cases, mode="mock", full=True, corpus_dir=tmp_path)
    by_id = {case["id"]: case for case in report["cases"]}

    assert by_id["grammar-supported"]["generation"]["citation_ids"] == ["gram-gold"]
    assert by_id["writing-supported"]["generation"]["citation_ids"] == ["wrt-gold"]
    assert by_id["grammar-oos"]["generation"]["status"] == "insufficient_evidence"
    assert by_id["writing-oos"]["retrieval"]["status"] == "empty"
    assert by_id["writing-oos"]["generation"]["status"] == "insufficient_evidence"
    assert report["generation"]["overall"]["oos_refusal_accuracy"] == 1.0
    assert report["simulated_qdrant_unavailable"]["writing"]["generation_status"] == "kb_unavailable"
    assert report["simulated_qdrant_unavailable"]["passed"] is True


@pytest.mark.asyncio
async def test_full_mock_batches_full_28_query_dataset_into_few_llm_calls(monkeypatch):
    from app.eval import eval_rag

    calls = []
    real_mock = eval_rag._mock_completion

    async def counting_mock(prompt, variables, **kwargs):
        calls.append(list(variables.keys()))
        return await real_mock(prompt, variables, **kwargs)

    monkeypatch.setattr(eval_rag, "_mock_completion", counting_mock)
    cases = eval_rag.load_cases(eval_rag.DATASET_PATH.read_bytes())
    report = await eval_rag.run_evaluation(cases, mode="mock", full=True)

    assert len(report["cases"]) == 28
    # 16 grammar queries -> 3 bulk calls; <=12 writing queries -> <=3 bulk calls (+1 outage probe grammar call)
    assert len(calls) <= 9
