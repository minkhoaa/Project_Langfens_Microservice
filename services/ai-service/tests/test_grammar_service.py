from unittest.mock import AsyncMock, patch

import pytest

from app.schemas import GrammarExplainRequest, SearchResult


@pytest.mark.asyncio
async def test_explain_single_uses_runtime_service_and_parses_response():
    from app.services.grammar_service import explain_single

    request = GrammarExplainRequest(
        error_text="He go to school yesterday.",
        context="Short practice sentence",
        correct_form="He went to school yesterday.",
        language="en-GB",
    )
    rules = [
        SearchResult(
            id="rule-1",
            text="Use past tense for completed actions in the past.",
            score=0.9,
            metadata={"task": "gec"},
        ),
        SearchResult(
            id="rule-unrelated",
            text="An unrelated rule.",
            score=0.34,
            metadata={},
        ),
    ]
    llm_result = {
        "explanation": "The verb needs past tense.",
        "rule_description": "Past completed actions use the past simple.",
        "correct_form": "He went to school yesterday.",
        "examples": ["She went home early."],
        "category": "tense",
    }

    with patch("app.services.grammar_service.search_service.search", new_callable=AsyncMock, return_value=rules), \
         patch("app.services.grammar_service.llm_service.generate", new_callable=AsyncMock, return_value=llm_result) as mock_generate:
        result = await explain_single(request)

    assert result.category == "tense"
    assert "past tense" in result.explanation
    assert result.evidence_status == "grounded"
    assert [(c.id, c.source, c.relevance) for c in result.citations] == [
        ("rule-1", "grammar_knowledge", 0.9),
    ]
    assert "An unrelated rule." not in mock_generate.await_args.kwargs["variables"]["relevant_rules"]
    mock_generate.assert_awaited_once()


@pytest.mark.asyncio
async def test_detect_returns_errors_for_essay_with_known_mistakes():
    from app.schemas import GrammarDetectRequest
    from app.services.grammar_service import detect

    request = GrammarDetectRequest(
        essay="He go to school yesterday. She have many books.",
        max_errors=20,
    )
    llm_result = {
        "errors": [
            {
                "error_text": "He go to school",
                "context": "He go to school yesterday.",
                "correct_form": "He went to school",
            },
            {
                "error_text": "She have many books",
                "context": "She have many books.",
                "correct_form": "She has many books",
            },
        ]
    }

    with patch(
        "app.services.grammar_service.llm_service.generate",
        new_callable=AsyncMock,
        return_value=llm_result,
    ) as mock_generate:
        response = await detect(request)

    assert len(response.errors) == 2
    assert response.errors[0].error_text == "He go to school"
    assert response.errors[0].correct_form == "He went to school"
    assert response.errors[1].error_text == "She have many books"
    mock_generate.assert_awaited_once()


@pytest.mark.asyncio
async def test_detect_returns_empty_on_clean_essay():
    from app.schemas import GrammarDetectRequest
    from app.services.grammar_service import detect

    request = GrammarDetectRequest(essay="The student writes a clear, error-free sentence.")
    with patch(
        "app.services.grammar_service.llm_service.generate",
        new_callable=AsyncMock,
        return_value={"errors": []},
    ):
        response = await detect(request)
    assert response.errors == []


@pytest.mark.asyncio
@pytest.mark.parametrize("provider_reply", [None, {"text": "not JSON"}, {"errors": None}])
async def test_detect_returns_502_for_malformed_provider_reply(provider_reply):
    from fastapi import HTTPException
    from langchain_core.exceptions import OutputParserException
    from app.schemas import GrammarDetectRequest
    from app.services.grammar_service import detect

    request = GrammarDetectRequest(essay="Some essay text that triggers a malformed reply.")
    error = OutputParserException("could not parse") if provider_reply is None else None
    with patch(
        "app.services.grammar_service.llm_service.generate",
        new_callable=AsyncMock,
        side_effect=error,
        return_value=provider_reply,
    ), pytest.raises(HTTPException) as exc:
        await detect(request)
    assert exc.value.status_code == 502
    assert exc.value.detail == "Grammar analysis could not be parsed; please retry."


@pytest.mark.asyncio
async def test_detect_respects_max_errors_limit():
    from app.schemas import GrammarDetectRequest
    from app.services.grammar_service import detect

    llm_result = {
        "errors": [
            {"error_text": f"err{i}", "context": f"ctx{i}", "correct_form": f"fix{i}"}
            for i in range(5)
        ]
    }
    request = GrammarDetectRequest(essay="essay text", max_errors=2)
    with patch(
        "app.services.grammar_service.llm_service.generate",
        new_callable=AsyncMock,
        return_value=llm_result,
    ):
        response = await detect(request)
    assert len(response.errors) == 2


@pytest.mark.asyncio
async def test_detect_deduplicates_identical_errors():
    from app.schemas import GrammarDetectRequest
    from app.services.grammar_service import detect

    llm_result = {
        "errors": [
            {"error_text": "He go", "context": "He go to school.", "correct_form": "He went"},
            {"error_text": "He go", "context": "He go to school.", "correct_form": "He went"},
            {"error_text": "She have", "context": "She have books.", "correct_form": "She has"},
        ]
    }
    request = GrammarDetectRequest(essay="He go to school. She have books.")
    with patch(
        "app.services.grammar_service.llm_service.generate",
        new_callable=AsyncMock,
        return_value=llm_result,
    ):
        response = await detect(request)
    assert len(response.errors) == 2


@pytest.mark.asyncio
async def test_detect_assigns_distinct_offsets_to_repeated_identical_sentences():
    from app.schemas import GrammarDetectRequest
    from app.services import grammar_service

    request = GrammarDetectRequest(essay="📘 He go home. He go home.")
    error = {"error_text": "He go", "context": "He go home.", "correct_form": "He goes"}
    with patch.object(grammar_service.llm_service, "generate", return_value={"errors": [error] * 3}):
        result = await grammar_service.detect(request)
    assert [(e.edit_id, e.span_start, e.span_end) for e in result.errors] == [
        ("edit-1", 2, 7), ("edit-2", 14, 19),
    ]


@pytest.mark.asyncio
async def test_detect_ignores_word_substrings_and_leaves_ambiguous_spans_unset():
    from app.schemas import GrammarDetectRequest
    from app.services import grammar_service

    request = GrammarDetectRequest(essay="The briefing began in June. They go often. They go late.")
    provider_reply = {"errors": [
        {"error_text": "in", "context": "The briefing began in June.", "correct_form": "during"},
        {"error_text": "go", "context": "They go.", "correct_form": "went"},
    ]}
    with patch.object(grammar_service.llm_service, "generate", return_value=provider_reply):
        result = await grammar_service.detect(request)
    assert [(edit.span_start, edit.span_end) for edit in result.errors] == [(19, 21), (None, None)]


@pytest.mark.asyncio
@pytest.mark.parametrize(
    ("hits", "search_error", "status"),
    [
        ([SearchResult(id="low", text="Unrelated", score=0.2, metadata={})], None, "insufficient_evidence"),
        ([], ConnectionError("offline"), "kb_unavailable"),
    ],
)
async def test_explain_labels_missing_evidence_without_citing_rules(hits, search_error, status):
    from app.services import grammar_service

    req = GrammarExplainRequest(error_text="He go", context="He go home.", correct_form="He goes")
    answer = {
        "explanation": "Use goes with he.",
        "rule_description": "Agreement",
        "correct_form": "He goes",
        "examples": ["She goes to work."],
        "category": "subject-verb",
    }
    with patch.object(grammar_service.search_service, "search", return_value=hits, side_effect=search_error), \
         patch.object(grammar_service.llm_service, "generate", return_value=answer) as generate:
        result = await grammar_service.explain_single(req)
    assert result.evidence_status == status
    assert result.citations == []
    prompt = generate.call_args.kwargs["prompt_template"].format(**generate.call_args.kwargs["variables"])
    assert "general grammar guidance" in prompt
    assert "Unrelated" not in prompt


@pytest.mark.asyncio
async def test_batch_preserves_ids_and_context_when_middle_explanation_fails():
    from app.services import grammar_service

    reqs = [
        GrammarExplainRequest(edit_id=f"e-{i}", error_text=text, context=text, correct_form=fix)
        for i, (text, fix) in enumerate([("He go", "He goes"), ("an report", "a report"), ("at June", "in June")], 1)
    ]

    async def generate(*, variables, **_):
        if variables["error_text"] == "an report":
            raise RuntimeError("private upstream information")
        return {
            "explanation": f"Use {variables['correct_form']}.",
            "rule_description": "Usage",
            "correct_form": variables["correct_form"],
            "examples": ["Example"],
            "category": "other",
        }

    with patch.object(grammar_service.search_service, "search", return_value=[]), \
         patch.object(grammar_service.llm_service, "generate", side_effect=generate):
        batch = await grammar_service.explain_batch(reqs)
    assert [(item.edit_id, item.error_text, item.status) for item in batch.items] == [
        ("e-1", "He go", "ok"), ("e-2", "an report", "failed"), ("e-3", "at June", "ok"),
    ]
    assert batch.items[1].result is None
    assert "private upstream information" not in batch.items[1].error
    assert batch.items[2].result.explanation == "Use in June."
    assert [item.correct_form for item in batch.results] == ["He goes", "in June"]
    assert (batch.failed_count, batch.total_count) == (1, 3)


@pytest.mark.asyncio
async def test_batch_generates_id_without_colliding_with_explicit_id():
    from app.services import grammar_service

    reqs = [
        GrammarExplainRequest(edit_id="edit-2", error_text="He go", context="He go.", correct_form="He goes"),
        GrammarExplainRequest(error_text="at June", context="It started at June.", correct_form="in June"),
    ]
    with patch.object(grammar_service.search_service, "search", return_value=[]), \
         patch.object(grammar_service.llm_service, "generate", side_effect=RuntimeError("offline")), \
         patch.object(grammar_service, "explain_single", side_effect=RuntimeError("offline")):
        batch = await grammar_service.explain_batch(reqs)

    assert batch.items[0].edit_id == "edit-2"
    assert batch.items[1].edit_id and batch.items[1].edit_id != "edit-2"


@pytest.mark.asyncio
async def test_explain_batch_packs_edits_into_bulk_chunks_and_deduplicates_rules():
    import json
    from app.prompts.grammar_explain import GRAMMAR_BATCH_EXPLAIN_PROMPT
    from app.services import grammar_service

    reqs = [
        GrammarExplainRequest(edit_id=f"e-{i}", error_text=f"err {i}", context=f"ctx {i}", correct_form=f"fix {i}")
        for i in range(1, 9)
    ]
    shared_rule = SearchResult(id="rule-shared", text="Shared grammar rule.", score=0.9, metadata={})
    calls = []

    async def fake_generate(prompt_template, variables, **kwargs):
        calls.append((prompt_template, variables))
        assert prompt_template == GRAMMAR_BATCH_EXPLAIN_PROMPT
        # Shared rule must appear only once in deduplicated <relevant_rules>.
        assert variables["relevant_rules"].count("[rule-shared]") == 1
        edits = json.loads(variables["edits_json"])
        return {
            "items": [
                {
                    "edit_id": e["edit_id"],
                    "explanation": f"Explained {e['edit_id']}",
                    "rule_description": "Rule",
                    "correct_form": e["correct_form"],
                    "examples": ["Ex 1"],
                    "category": "tense",
                }
                for e in edits
            ]
        }

    with patch.object(grammar_service.search_service, "search", new_callable=AsyncMock, return_value=[shared_rule]), \
         patch.object(grammar_service.llm_service, "generate", side_effect=fake_generate):
        batch = await grammar_service.explain_batch(reqs, bulk_chunk_size=6)

    # 8 edits with chunk_size=6 -> 2 bulk LLM calls instead of 8!
    assert len(calls) == 2
    assert batch.total_count == 8
    assert batch.failed_count == 0
    assert [item.edit_id for item in batch.items] == [f"e-{i}" for i in range(1, 9)]
    assert all(item.result.evidence_status == "grounded" for item in batch.items)


@pytest.mark.asyncio
async def test_explain_batch_falls_back_only_for_missing_edit_id_without_shifting():
    import json
    from app.prompts.grammar_explain import GRAMMAR_BATCH_EXPLAIN_PROMPT, GRAMMAR_EXPLAIN_PROMPT
    from app.services import grammar_service

    reqs = [
        GrammarExplainRequest(edit_id="e-1", error_text="He go", context="He go.", correct_form="He goes"),
        GrammarExplainRequest(edit_id="e-2", error_text="an report", context="an report", correct_form="a report"),
        GrammarExplainRequest(edit_id="e-3", error_text="at June", context="at June", correct_form="in June"),
    ]
    calls = []

    async def fake_generate(prompt_template, variables, **kwargs):
        calls.append(prompt_template)
        if prompt_template == GRAMMAR_BATCH_EXPLAIN_PROMPT:
            # Deliberately omit e-2 from bulk response.
            edits = [e for e in json.loads(variables["edits_json"]) if e["edit_id"] != "e-2"]
            return {
                "items": [
                    {
                        "edit_id": e["edit_id"],
                        "explanation": f"Bulk {e['edit_id']}",
                        "rule_description": "Bulk rule",
                        "correct_form": e["correct_form"],
                        "examples": ["Ex"],
                        "category": "other",
                    }
                    for e in edits
                ]
            }
        assert prompt_template == GRAMMAR_EXPLAIN_PROMPT
        assert variables["error_text"] == "an report"
        return {
            "explanation": "Fallback e-2",
            "rule_description": "Article",
            "correct_form": "a report",
            "examples": ["A book."],
            "category": "article",
        }

    with patch.object(grammar_service.search_service, "search", new_callable=AsyncMock, return_value=[]), \
         patch.object(grammar_service.llm_service, "generate", side_effect=fake_generate):
        batch = await grammar_service.explain_batch(reqs)

    assert calls == [GRAMMAR_BATCH_EXPLAIN_PROMPT, GRAMMAR_EXPLAIN_PROMPT]
    assert [(i.edit_id, i.result.explanation) for i in batch.items] == [
        ("e-1", "Bulk e-1"), ("e-2", "Fallback e-2"), ("e-3", "Bulk e-3"),
    ]


@pytest.mark.asyncio
async def test_detect_batch_chunks_cases_and_falls_back_for_missing_case():
    import json
    from app.prompts.grammar_detect import GRAMMAR_BATCH_DETECT_PROMPT, GRAMMAR_DETECT_PROMPT
    from app.schemas import GrammarBatchDetectItem
    from app.services import grammar_service

    items = [
        GrammarBatchDetectItem(case_id="c-1", essay="He go home."),
        GrammarBatchDetectItem(case_id="c-2", essay="The river flows smoothly."),
        GrammarBatchDetectItem(case_id="c-3", essay="She have books."),
    ]
    calls = []

    async def fake_generate(prompt_template, variables, **kwargs):
        calls.append(prompt_template)
        if prompt_template == GRAMMAR_BATCH_DETECT_PROMPT:
            inputs = json.loads(variables["inputs_json"])
            assert len(inputs) == 3
            return {
                "cases": [
                    {
                        "case_id": "c-1",
                        "errors": [{"error_text": "go", "context": "He go home.", "correct_form": "goes"}],
                    },
                    {"case_id": "c-2", "errors": []},
                    # Omit c-3 to verify targeted single-case fallback.
                ]
            }
        assert prompt_template == GRAMMAR_DETECT_PROMPT
        return {"errors": [{"error_text": "have", "context": "She have books.", "correct_form": "has"}]}

    with patch.object(grammar_service.llm_service, "generate", side_effect=fake_generate):
        resp = await grammar_service.detect_batch(items, chunk_size=6)

    assert calls == [GRAMMAR_BATCH_DETECT_PROMPT, GRAMMAR_DETECT_PROMPT]
    assert resp.total_count == 3
    assert resp.failed_count == 0
    assert [(r.case_id, len(r.errors)) for r in resp.items] == [("c-1", 1), ("c-2", 0), ("c-3", 1)]
    assert resp.items[0].errors[0].span_start == 3
    assert resp.items[2].errors[0].correct_form == "has"


@pytest.mark.asyncio
async def test_retrieve_grammar_evidence_omits_synthetic_omit_wrapper_when_correct_form_empty():
    from app.services import grammar_service

    with patch.object(
        grammar_service.search_service, "search", new_callable=AsyncMock, return_value=[]
    ) as mock_search:
        citations, status = await grammar_service._retrieve_grammar_evidence(
            error_text="How do I configure a Kubernetes ingress controller?",
            context="",
            correct_form="",
        )

    assert citations == []
    assert status == "insufficient_evidence"
    query = mock_search.await_args.kwargs["query"]
    assert "Change:" not in query
    assert "-> (omit)" not in query
    assert "Error:" not in query
    assert query == "How do I configure a Kubernetes ingress controller?"

