from unittest.mock import AsyncMock, patch

import pytest

from app.schemas import ReassembledEssay, SearchResult, WritingGradeRequest
from app.services import grade_service, search_service

def _ref(pid: str, band: float = 7.0):
    return ReassembledEssay(
        parent_id=pid,
        text=f"ref {pid}",
        score=0.9,
        metadata={"band_overall": band},
    )

@pytest.mark.asyncio
async def test_retrieve_runs_four_queries_in_parallel():
    refs_ta = [_ref("ta1")]
    refs_cc = [_ref("cc1")]
    refs_lr = [_ref("lr1")]
    refs_gr = [_ref("gr1")]
    grammar_rules = [SearchResult(id="g1", text="rule", score=0.8, metadata={"category": "subject-verb"})]

    async def fake_reassemble(collection, query, top_k, filters):
        # Crude routing: the criterion label is in filters["criterion"]
        crit = filters.get("criterion", "")
        return {
            "ta": refs_ta,
            "cc": refs_cc,
            "lr": refs_lr,
            "gr": refs_gr,
        }[crit]

    async def fake_search(collection, query, top_k, filters):
        return grammar_rules

    with patch(
        "app.services.search_service.search_and_reassemble",
        new=AsyncMock(side_effect=fake_reassemble),
    ) as mock_sa, patch(
        "app.services.search_service.search",
        new=AsyncMock(side_effect=fake_search),
    ) as mock_search, patch(
        "app.services.per_criterion_rag.settings"
    ) as mock_settings:
        mock_settings.qdrant_collection_writing = "writing_samples"
        mock_settings.qdrant_collection_grammar = "grammar_knowledge"
        from app.services import per_criterion_rag

        out = await per_criterion_rag.retrieve("should students wear uniforms", "TASK_2")

    assert set(out.keys()) == {"ta", "cc", "lr", "gr", "grammar_rules"}
    assert out["ta"][0].parent_id == "ta1"
    assert out["gr"][0].parent_id == "gr1"
    assert out["grammar_rules"][0].id == "g1"
    # 4 essay queries + 1 grammar rules query
    assert mock_sa.await_count == 4
    assert mock_search.await_count == 1

@pytest.mark.asyncio
async def test_retrieve_degrades_to_essay_empty_and_grammar_fallback_on_rag_failure():
    async def boom(*args, **kwargs):
        raise RuntimeError("qdrant down")

    with patch(
        "app.services.search_service.search_and_reassemble",
        new=AsyncMock(side_effect=boom),
    ), patch(
        "app.services.search_service.search",
        new=AsyncMock(side_effect=boom),
    ), patch(
        "app.services.per_criterion_rag.settings"
    ) as mock_settings:
        mock_settings.qdrant_collection_writing = "writing_samples"
        mock_settings.qdrant_collection_grammar = "grammar_knowledge"
        from app.services import per_criterion_rag

        out = await per_criterion_rag.retrieve("topic", "TASK_2")

    # Essay criteria degrade to []; grammar rules fall back to the built-in set
    # so the FE pill row and the LLM prompt always have content.
    assert out["ta"] == [] and out["cc"] == [] and out["lr"] == [] and out["gr"] == []
    assert len(out["grammar_rules"]) > 0
    assert all(r.id.startswith("fallback-") for r in out["grammar_rules"])

    assert all(r.metadata["origin"] == "builtin_fallback" and r.score == 0 for r in out["grammar_rules"])


async def _grade_with_search_results(monkeypatch, refs, rules, scores):
    async def search_essays(collection, query, top_k, filters):
        return refs[filters["criterion"]]

    prompts = []

    async def generate(*, variables, **kwargs):
        prompt = variables["prompt"]
        if "<criterion_evidence>" in prompt:
            prompts.append(prompt.split("<criterion_evidence>", 1)[1].split("</criterion_evidence>", 1)[0])
            return scores
        return {"band": 6.0}

    monkeypatch.setattr(search_service, "search_and_reassemble", search_essays)
    monkeypatch.setattr(search_service, "search", AsyncMock(return_value=rules))
    monkeypatch.setattr(grade_service.llm_service, "generate", generate)
    with patch.object(grade_service, "get_guardrails"):
        response = await grade_service.grade_writing(WritingGradeRequest(
            task="Should students wear uniforms?",
            answer="Uniforms can help students feel like members of a community.",
            word_count=11,
        ))
    assert response.envelope is not None
    return response.envelope, prompts[0]


@pytest.mark.asyncio
async def test_grade_writing_keeps_only_citations_shown_for_each_criterion(monkeypatch):
    shared = ReassembledEssay(parent_id="shared", text="  " + "Essay excerpt. " * 200, score=1.2, metadata={})
    lower_scored_match = shared.model_copy(update={"score": 0.6})
    ta_only = ReassembledEssay(parent_id="ta-only", text="Clear position.", score=-0.1, metadata={})
    rule = SearchResult(id="rule", text="  " + "Grammar rule. " * 200, score=0.8, metadata={})
    envelope, evidence_prompt = await _grade_with_search_results(
        monkeypatch,
        {"ta": [lower_scored_match, ta_only], "cc": [shared], "lr": [_ref("lr-1"), _ref("lr-2")], "gr": [_ref("gr-1")]},
        [rule, rule],
        {
            "ta": {"b": 6, "c": "States position clearly.", "evidence_ids": ["invented", "rule"]},
            "cc": {"b": 6, "c": "Paragraphs flow logically."},
            "lr": {"b": 6, "c": "Matches ref essay vocabulary.", "evidence_ids": ["lr-2", "lr-2", "ta-only"]},
            "gr": {"b": 6, "c": "Applies grammar rule accurately.", "evidence_ids": ["rule", "ta-only"]},
        },
    )

    assert {c.name: c.evidence_ids for c in envelope.criteria} == {
        "task_response": [],
        "coherence": [],
        "lexical_resource": ["lr-2"],
        "grammatical_range": ["rule"],
    }
    evidence = {item.id: item for item in envelope.evidence}
    assert len(envelope.evidence) == len(evidence) == 6
    assert {item.id: item.source for item in envelope.evidence} == {
        "shared": "writing_samples", "ta-only": "writing_samples", "lr-1": "writing_samples",
        "lr-2": "writing_samples", "gr-1": "writing_samples", "rule": "grammar_knowledge",
    }
    assert evidence["shared"].relevance == 1.0
    assert evidence["ta-only"].relevance == 0.0
    assert evidence["rule"].relevance == 0.8
    assert all(0 < len(item.text) <= 2000 for item in envelope.evidence)
    before_gr, gr_section = evidence_prompt.split("## Grammatical Range & Accuracy", 1)
    assert "[rule]" not in before_gr
    assert "[rule]" in gr_section
    assert evidence["rule"].text in gr_section
    assert evidence["shared"].text in before_gr.split("[shared] ", 1)[1].splitlines()[0]


@pytest.mark.asyncio
async def test_grade_writing_does_not_backfill_uncited_builtin_grammar_rules(monkeypatch):
    envelope, _ = await _grade_with_search_results(
        monkeypatch,
        {"ta": [], "cc": [], "lr": [], "gr": []},
        [],
        {criterion: {"b": 6, "evidence_ids": ["unretrieved"]} for criterion in ("ta", "cc", "lr", "gr")},
    )

    criteria = {c.name: c.evidence_ids for c in envelope.criteria}
    assert criteria.pop("grammatical_range") == []
    assert not any(criteria.values())
    assert {item.id: (item.source, item.relevance) for item in envelope.evidence} == {
        "fallback-sv": ("builtin_fallback", 0.0),
        "fallback-article": ("builtin_fallback", 0.0),
        "fallback-tense": ("builtin_fallback", 0.0),
    }


@pytest.mark.asyncio
async def test_retrieve_diversifies_reference_essays_across_criteria():
    shared_pool = [_ref("e1"), _ref("e2"), _ref("e3"), _ref("e4")]

    async def same_pool(collection, query, top_k, filters):
        return list(shared_pool)

    with patch(
        "app.services.search_service.search_and_reassemble",
        new=AsyncMock(side_effect=same_pool),
    ), patch(
        "app.services.search_service.search",
        new=AsyncMock(return_value=[]),
    ), patch(
        "app.services.per_criterion_rag.settings"
    ) as mock_settings:
        mock_settings.qdrant_collection_writing = "writing_samples"
        mock_settings.qdrant_collection_grammar = "grammar_knowledge"
        from app.services import per_criterion_rag

        out = await per_criterion_rag.retrieve("topic", "TASK_2")

    assert [r.parent_id for r in out["ta"]] == ["e1", "e2"]
    assert [r.parent_id for r in out["cc"]] == ["e3", "e4"]
    # When all 4 pool essays are already used, lr/gr still fall back cleanly to 2 refs.
    assert len(out["lr"]) == 2 and len(out["gr"]) == 2

