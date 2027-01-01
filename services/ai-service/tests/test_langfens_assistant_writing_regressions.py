"""C04–C06, C08, C13 and C15: local, synthetic regression tests.

All provider, attempt, consent, Redis and vector storage interfaces are stubbed.
The code under test is the real production service/orchestrator.
"""
import asyncio
import copy
import threading
from types import SimpleNamespace
from unittest.mock import AsyncMock, Mock

import pytest
from fastapi import HTTPException
from pydantic import ValidationError

from app.schemas import ReassembledEssay, SearchResult, WritingGradeRequest
from app.services import (
    assistant_memory_service as memory,
    assistant_orchestrator as assistant,
    assistant_tools as tools,
    grade_service as grade,
    per_criterion_rag as rag,
    speaking_memory_service as vector_memory,
)
from app.prompts.writing_grade import minimum_words
from app.prompts.writing_grade_criterion import build_budgeted_grade_prompt
from app.services.groq_service import LLMPayloadTooLargeError


class AtomicRedisStub:
    """Models exact SET NX EX behavior under concurrent callers."""
    def __init__(self):
        self.claims = {}
        self.lock = threading.Lock()

    def set(self, key, value, *, nx, ex):
        assert nx is True and ex >= 1
        with self.lock:
            if key in self.claims:
                return None
            self.claims[key] = (value, ex)
            return True


def new_confirmation():
    return tools.create_pending_action(
        user_id="synthetic-user", tool_name="update_study_focus", args={"skill": "writing"}
    )["confirmation_token"]


@pytest.mark.asyncio
async def test_c04_confirmation_replay_and_parallel_claims_dispatch_at_most_once(monkeypatch):
    store = AtomicRedisStub()
    monkeypatch.setattr(tools.settings, "assistant_action_secret", "synthetic-stable-secret")
    monkeypatch.setattr(tools.cache_service, "_get_redis", lambda: store)
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    effect = AsyncMock(return_value={"ok": True})
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    token = new_confirmation()

    with pytest.raises(HTTPException) as exc:
        await assistant.confirm_assistant_action(user_id="other-user", confirmation_token=token)
    assert exc.value.status_code == 403
    effect.assert_not_awaited()
    results = await asyncio.gather(*(
        assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=token)
        for _ in range(8)
    ), return_exceptions=True)
    assert sum(isinstance(item, dict) for item in results) == 1
    assert sum(isinstance(item, HTTPException) and item.status_code == 409 for item in results) == 7
    assert effect.await_count == 1
    assert len(store.claims) == 1
    print("C04: 8 parallel confirms -> 1 dispatch / 7 HTTP 409; wrong owner -> HTTP 403")


@pytest.mark.asyncio
async def test_c04_failed_or_unknown_dispatch_does_not_reopen_confirmation(monkeypatch):
    store = AtomicRedisStub()
    monkeypatch.setattr(tools.settings, "assistant_action_secret", "synthetic-stable-secret")
    monkeypatch.setattr(tools.cache_service, "_get_redis", lambda: store)
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    effect = AsyncMock(side_effect=RuntimeError("unknown write outcome"))
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    token = new_confirmation()
    with pytest.raises(RuntimeError):
        await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=token)
    with pytest.raises(HTTPException) as exc:
        await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=token)
    assert exc.value.status_code == 409
    assert effect.await_count == 1


@pytest.mark.asyncio
async def test_c04_store_unavailable_fails_closed_in_deployment(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setattr(tools.cache_service, "_get_redis", lambda: None)
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    effect = AsyncMock()
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    with pytest.raises(HTTPException) as exc:
        await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=new_confirmation())
    assert exc.value.status_code == 503
    effect.assert_not_awaited()
    print("C04: shared confirmation store unavailable -> HTTP 503; no dispatch")


def response(code=200, data=None):
    return SimpleNamespace(status_code=code, json=lambda: data)


def mock_http(monkeypatch, module, *responses):
    client = AsyncMock()
    get = AsyncMock(side_effect=list(responses))
    client.__aenter__.return_value.get = get
    monkeypatch.setattr(module.httpx, "AsyncClient", lambda **kw: client)
    return get


@pytest.mark.asyncio
@pytest.mark.parametrize("context", [None, {"surface": "dashboard"}, {"surface": "exam", "entityId": "fixture-attempt"}])
async def test_c05_active_attempt_blocks_all_ui_contexts_before_model(monkeypatch, context):
    get = mock_http(monkeypatch, assistant, response(data={"data": {"hasActiveAttempt": True}}))
    provider = AsyncMock()
    monkeypatch.setattr(assistant.llm_service, "generate", provider)
    with pytest.raises(HTTPException) as exc:
        await assistant.handle_assistant_turn(user_id="synthetic-user", message="Teach me", page_context=context, forward_auth="Bearer synthetic")
    assert exc.value.status_code == 403
    provider.assert_not_awaited()
    assert get.await_count == 1
    request = get.await_args
    assert request.args[0].endswith("/api/attempt/active-status")
    assert request.kwargs["headers"]["Authorization"] == "Bearer synthetic"
    print(f"C05: {context!r} active -> 403, authoritative lookup=1, model=0")


@pytest.mark.asyncio
async def test_c05_idle_and_graded_context_allowed_active_confirmation_rejected(monkeypatch):
    get = mock_http(
        monkeypatch, assistant,
        response(data={"data": {"hasActiveAttempt": False}}),
        response(data={"data": {"status": "GRADED"}}),
        response(data={"data": {"hasActiveAttempt": True}}),
    )
    await assistant.enforce_exam_guard(
        user_id="synthetic-user", page_context={"surface": "exam", "entityId": "graded-fixture"}
    )
    effect = AsyncMock()
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    with pytest.raises(HTTPException) as exc:
        await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=new_confirmation())
    assert exc.value.status_code == 403
    effect.assert_not_awaited()
    assert get.await_count == 3


@pytest.mark.asyncio
@pytest.mark.parametrize("bad", [response(503), response(data={"data": {}}), response(data={"hasActiveAttempt": "false"}), ConnectionError("offline")])
async def test_c05_authoritative_lookup_unavailable_or_malformed_fails_closed(monkeypatch, bad):
    mock_http(monkeypatch, assistant, bad)
    with pytest.raises(HTTPException) as exc:
        await assistant.enforce_exam_guard(user_id="synthetic-user", page_context=None)
    assert exc.value.status_code == 403


@pytest.mark.asyncio
async def test_c06_missing_auth_config_never_grants_consent(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setattr(memory.settings, "auth_service_url", "")
    assert await memory.is_ai_memory_consented("synthetic-user") is False
    print("C06: absent auth URL -> consent=false")


@pytest.mark.asyncio
@pytest.mark.parametrize("consent,expected", [(True, True), (False, False), ("false", False), ("true", False), (1, False)])
async def test_c06_only_authority_boolean_true_grants_consent(monkeypatch, consent, expected):
    monkeypatch.setattr(memory.settings, "auth_service_url", "http://fixture")
    monkeypatch.setattr(memory.settings, "internal_service_bridge_key", "synthetic-bridge")
    get = mock_http(monkeypatch, memory, response(data={"consentAiMemory": consent}))
    assert await memory.is_ai_memory_consented("synthetic-user") is expected
    sent_headers = get.await_args.kwargs["headers"]
    assert sent_headers.get("X-Service-Bridge-Key") == "synthetic-bridge"
    assert "X-Gateway-Internal-Secret" not in sent_headers


@pytest.mark.asyncio
@pytest.mark.parametrize("consented", [False, True])
async def test_c06_consent_gates_existing_memory_in_prompt_and_preserves_tutoring(monkeypatch, consented):
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    monkeypatch.setattr(assistant, "is_ai_memory_consented", AsyncMock(return_value=consented))
    monkeypatch.setattr(assistant, "get_l1_window", lambda *_: [])
    monkeypatch.setattr(assistant, "get_l2_summary", lambda *_: "")
    marker = "synthetic quartz heliotrope private marker"
    facts = AsyncMock(return_value=[{"summary": marker, "status": "OBSERVED", "canonical_key": "marker"}])
    monkeypatch.setattr(assistant, "list_memory_facts", facts)
    monkeypatch.setattr(assistant, "_retrieve_rag_context", AsyncMock(return_value=("", [])))
    monkeypatch.setattr(assistant, "append_l1_turn", lambda *_: [])
    monkeypatch.setattr(assistant, "_maybe_refresh_l2", AsyncMock())
    generate = AsyncMock(return_value={"reply": "Tutoring works."})
    monkeypatch.setattr(assistant.llm_service, "generate", generate)
    reply = await assistant.handle_assistant_turn(user_id="synthetic-user", message="Teach me")
    assert reply["reply"] == "Tutoring works."
    assert reply["memory_facts_count"] == int(consented)
    assert facts.await_count == int(consented)
    prompt = str(generate.await_args.kwargs["messages"])
    assert (marker in prompt) is consented
    print(f"C06: consent={consented}, memory reads={facts.await_count}, prompt marker={marker in prompt}, tutoring=OK")


@pytest.mark.asyncio
async def test_c06_learner_tool_and_roleplay_vectors_respect_opt_out(monkeypatch):
    monkeypatch.setattr(memory, "is_ai_memory_consented", AsyncMock(return_value=False))
    monkeypatch.setattr(tools, "is_ai_memory_consented", AsyncMock(return_value=False))
    facts = AsyncMock()
    monkeypatch.setattr(tools, "list_memory_facts", facts)
    monkeypatch.setattr(tools.settings, "attempt_service_url", "")
    got = await tools._tool_get_learner_weaknesses("synthetic-user", {})
    assert got["memory_facts"] == []
    facts.assert_not_awaited()

    embed = AsyncMock()
    monkeypatch.setattr("app.services.embedding_service.embed_query", embed)
    qdrant = Mock()
    monkeypatch.setattr(vector_memory, "get_qdrant_client", qdrant)
    await vector_memory.save_speaking_memory("synthetic-user", "session", "topic", "hello", [], 0.5)
    assert await vector_memory.search_speaking_memory("synthetic-user", "hello") == []
    embed.assert_not_awaited()
    qdrant.assert_not_called()
    print("C06: opt-out -> learner tool facts=0; vector embedding/query/upsert=0")


async def test_assistant_rag_similarity_floor_is_inclusive(monkeypatch):
    hits = [
        SearchResult(id="strong", text="Despite takes a noun phrase.", score=0.9, metadata={}),
        SearchResult(id="boundary", text="Use a clause after a conjunction.", score=0.43, metadata={}),
        SearchResult(id="weak", text="Although takes a clause.", score=0.42999, metadata={}),
    ]
    monkeypatch.setattr(assistant.settings, "min_grammar_rag_score", 0.43)
    monkeypatch.setattr(assistant.search_service, "search", AsyncMock(return_value=hits))

    context, citations = await assistant._retrieve_rag_context("Although vs despite: what's the difference?")

    assert [item["id"] for item in citations] == ["strong", "boundary"]
    assert "[strong]" in context and "[boundary]" in context and "[weak]" not in context


@pytest.mark.parametrize("error", [None, RuntimeError("Search unavailable")])
async def test_assistant_rag_degrades_cleanly_on_empty_results_or_error(monkeypatch, error):
    monkeypatch.setattr(assistant.search_service, "search", AsyncMock(return_value=[], side_effect=error))
    assert await assistant._retrieve_rag_context("Explain grammar rules.") == ("", [])


NO_RAG = {key: [] for key in ("ta", "cc", "lr", "gr", "grammar_rules")}
VALID = {
    "ob": 6.5,
    **{key: {"b": 6.5, "c": "Specific feedback.", "evidence_ids": []} for key in ("ta", "cc", "lr", "gr")},
    "s": [], "p": "",
}


def grade_fixture(monkeypatch, payload, refs=NO_RAG):
    monkeypatch.setattr(grade, "_estimate_band_with_llm", AsyncMock(return_value=(7.0, {})))
    monkeypatch.setattr(rag, "retrieve", AsyncMock(return_value=refs))
    monkeypatch.setattr(grade.llm_service, "generate", AsyncMock(return_value=payload))
    monkeypatch.setattr(grade, "get_guardrails", Mock())


@pytest.mark.parametrize("task", [
    "Write 100 words in your introduction.",
    "Do you agree that children should be able to write 100 words by age six?",
    "Some teachers ask students to write 100 words daily. Discuss both views.",
    "Write 100 words in each of the three paragraphs.",
    "Write at least 100 words per section.",
    "Allow 100–120 words in each paragraph.",
    "Write 120–150 words. Write at least 250 words.",
    "Write at least 250 words. Aim for 120 words.",
    "Write **120–150 words** describing online shopping.",
    "Your response must be at least 120 words.",
    "Write 80 words.",
    "Write 500 words.",
])
@pytest.mark.parametrize("kind, minimum", [("TASK_1", 150), ("TASK_2", 250)])
async def test_standard_floor_ignores_prompt_wording(monkeypatch, task, kind, minimum):
    grade_fixture(monkeypatch, {key: {"b": 8, "c": "Clear."} for key in ("ta", "cc", "lr", "gr")})
    wc = minimum - 1
    out = await grade.grade_writing(WritingGradeRequest(
        task=task, task_type=kind, answer="shopping " * wc, word_count=wc, min_word_count=None,
    ))
    prompt = grade.llm_service.generate.await_args.kwargs["variables"]["prompt"]
    assert f"WC < {minimum}." in prompt
    label = "Task 1" if kind == "TASK_1" else "Task 2"
    assert out.ta.c == f"Clear. [Word count penalty: {wc}/{minimum} words minimum for {label}.]"


@pytest.mark.parametrize("minimum", [120, None])
def test_minimum_word_count_accepts_integer_or_none(minimum):
    request = WritingGradeRequest(task="Describe a city.", answer="shopping " * 20, word_count=20, min_word_count=minimum)
    assert request.min_word_count == minimum


@pytest.mark.parametrize("invalid", [True, False, "120", 120.0, 0, -1, 1001])
def test_minimum_word_count_requires_bounded_integer(invalid):
    with pytest.raises(ValidationError, match="min_word_count"):
        WritingGradeRequest(task="Describe a city.", answer="shopping " * 20, word_count=20, min_word_count=invalid)


@pytest.mark.parametrize("kind, standard", [("TASK_1", 150), ("TASK_2", 250)])
def test_metadata_can_only_lower_the_standard_floor(kind, standard):
    assert minimum_words(kind) == standard
    assert minimum_words(kind, 1000) == standard
    assert minimum_words(kind, 120) == 120


@pytest.mark.parametrize("kind, task, wc, minimum, ta, overall", [
    ("TASK_2", "Describe online shopping.", 119, 120, 6, 7),
    ("TASK_2", "Describe online shopping.", 120, 120, 8, 8),
    ("TASK_2", "Write **120–150 words** describing online shopping.", 150, 120, 8, 8),
    ("TASK_2", "Write at least 250 words.", 135, 120, 8, 8),
    ("TASK_2", "Write 120 words.", 45, 120, 4, 5),
    ("TASK_2", "Minimum of 120 words.", 75, 120, 5, 6),
    ("TASK_1", "Describe the chart.", 49, 150, 3, 4),
    ("TASK_1", "Describe the chart.", 99, 150, 4.5, 5.5),
    ("TASK_1", "Describe the chart.", 149, 150, 5.5, 6.5),
    ("TASK_1", "Write at least 150 words.", 150, 150, 8, 8),
    ("TASK_2", "Discuss online shopping.", 99, 250, 4, 5),
    ("TASK_2", "Discuss online shopping.", 119, 250, 5, 6),
    ("TASK_2", "Discuss learning 120 words a day.", 249, 250, 6, 7),
    ("TASK_2", "Write at least 250 words.", 250, 250, 8, 8),
])
async def test_prompt_and_caps_share_word_floor(monkeypatch, kind, task, wc, minimum, ta, overall):
    grade_fixture(monkeypatch, {key: {"b": 8, "c": "Clear."} for key in ("ta", "cc", "lr", "gr")})
    out = await grade.grade_writing(WritingGradeRequest(
        task=task, task_type=kind, answer="shopping " * wc, word_count=wc, min_word_count=minimum,
    ))
    prompt = grade.llm_service.generate.await_args.kwargs["variables"]["prompt"]
    assert f"WC < {minimum}." in prompt
    assert (out.ta.b, out.ob) == (ta, overall)
    assert out.envelope.criteria[0].comment == out.ta.c
    if wc < minimum:
        label = "" if minimum == 120 else " for " + kind.replace("_", " ").title()
        assert out.ta.c == f"Clear. [Word count penalty: {wc}/{minimum} words minimum{label}.]"
    else:
        assert out.ta.c == "Clear."


async def test_short_target_with_missing_count_and_failed_estimator(monkeypatch):
    monkeypatch.setattr(rag, "retrieve", AsyncMock(return_value=NO_RAG))
    generate = AsyncMock(side_effect=[{}, VALID])
    monkeypatch.setattr(grade.llm_service, "generate", generate)
    monkeypatch.setattr(grade, "get_guardrails", Mock())
    out = await grade.grade_writing(WritingGradeRequest(
        task="Write 120–150 words.", answer="shopping " * 120, word_count=0, min_word_count=120,
    ))
    assert "WC:120" in generate.await_args.kwargs["variables"]["prompt"]
    assert out.ta.b == out.ob == 6.5


@pytest.mark.parametrize("kind", ["TASK_1", "TASK_2"])
async def test_writing_prompt_and_verified_citations(monkeypatch, kind):
    ref = ReassembledEssay(parent_id="wrt-t2-16", text="Urban transit reduces congestion.", score=0.9, metadata={})
    rule = SearchResult(id="gram-1", text="A singular subject takes a singular verb.", score=0.8, metadata={})
    refs = {**NO_RAG, "ta": [ref], "cc": [ref], "grammar_rules": [rule]}
    payload = {
        "ta": {"b": 7, "c": "Compare 'urban transit' in the reference.", "evidenceIds": [" [wrt-t2-16] ", "K1"]},
        "cc": {"b": 7, "c": "Singular subject and verb.", "evidence_ids": ["gram-1", "[wrt-t2-16]"]},
        "lr": {"b": 7, "c": "Urban transit reduces congestion.", "evidence_ids": ["wrt-t2-16"]},
        "gr": {"b": 7, "c": "Check singular subject agreement.", "evidence_ids": ["gram-1"]},
    }
    grade_fixture(monkeypatch, payload, refs)
    out = await grade.grade_writing(req().model_copy(update={"task_type": kind}))
    prompt = grade.llm_service.generate.await_args.kwargs["variables"]["prompt"]
    assert '[wrt-t2-16]' in prompt and '[gram-1]' in prompt
    assert 'Allowed IDs by criterion: {"ta": ["wrt-t2-16"], "cc": ["wrt-t2-16"], "lr": [], "gr": ["gram-1"]}' in prompt
    assert prompt.count('"evidence_ids": ["<supported ID>"]') == 3
    assert "quote a short distinctive phrase" in prompt
    assert [c.evidence_ids for c in out.envelope.criteria] == [["wrt-t2-16"], [], [], ["gram-1"]]


@pytest.mark.parametrize("value", [True, False])
async def test_boolean_citation_ids_are_not_stringified(monkeypatch, value):
    ref = ReassembledEssay(parent_id=str(value), text="Urban transit reduces congestion.", score=0.9, metadata={})
    claim = {"b": 7, "c": ref.text}
    payload = {
        **VALID,
        "ta": {**claim, "evidence_ids": [value]},
        "cc": {**claim, "evidence_ids": [str(value)]},
    }
    grade_fixture(monkeypatch, payload, {**NO_RAG, "ta": [ref], "cc": [ref]})
    out = await grade.grade_writing(req())
    assert [c.evidence_ids for c in out.envelope.criteria] == [[], [str(value)], [], []]


async def test_only_cited_excerpts_at_or_above_eight_percent_overlap_survive(monkeypatch):
    # Two shared content words out of 25 pass; adding one distinct word drops below 0.08.
    ref = ReassembledEssay(parent_id="transit", score=0.9, metadata={},
                           text="urban transit " + " ".join(f"source{i}" for i in range(24)))
    comment = "urban transit " + " ".join(f"claim{i}" for i in range(23))
    payload = {
        **VALID,
        "ta": {"b": 7, "c": comment, "evidence_ids": ["[transit]"]},
        "cc": {"b": 7, "c": comment + " extra", "evidence_ids": ["[transit]"]},
        "lr": {"b": 7, "c": comment, "evidence_ids": []},
    }
    grade_fixture(monkeypatch, payload, {**NO_RAG, "ta": [ref], "cc": [ref], "lr": [ref]})
    out = await grade.grade_writing(req())
    assert [c.evidence_ids for c in out.envelope.criteria] == [["transit"], [], [], []]


async def test_penalty_note_cannot_ground_a_citation(monkeypatch):
    ref = ReassembledEssay(parent_id="minimum", text="The minimum word count.", score=0.9, metadata={})
    payload = {**VALID, "ta": {"b": 7, "c": "Urban transit.", "evidence_ids": ["minimum"]}}
    grade_fixture(monkeypatch, payload, {**NO_RAG, "ta": [ref]})
    out = await grade.grade_writing(WritingGradeRequest(
        task="Write 120–150 words.", answer="shopping " * 119, word_count=119, min_word_count=120,
    ))
    assert "Word count penalty" in out.ta.c
    assert not out.envelope.criteria[0].evidence_ids


def req():
    return WritingGradeRequest(task="Discuss public transport.", answer="Public transit supports cities. "*70, word_count=280)


@pytest.mark.asyncio
@pytest.mark.parametrize("invalid", ["missing", None, "bad", {"b": "invalid"}, {"b": float("nan")}, {"b": 99}, {"b": 10**400}, {"b": -1}, {"b": True}, {"c": "absent band"}, {"b": 6, "c": ["not text"]}])
async def test_c08_rejects_missing_or_malformed_criteria_before_publishing_score(monkeypatch, invalid):
    payload = copy.deepcopy(VALID)
    if invalid == "missing":
        payload.pop("gr")
    else:
        payload["gr"] = invalid
    grade_fixture(monkeypatch, payload)
    with pytest.raises(HTTPException) as exc:
        await grade.grade_writing(req())
    assert exc.value.status_code == 503
    print(f"C08: invalid GR {invalid!r} -> HTTP 503, no score")


@pytest.mark.asyncio
async def test_c08_valid_rubric_explicit_zero_kept_and_overall_recomputed(monkeypatch):
    payload = copy.deepcopy(VALID)
    payload["gr"]["b"] = 0
    grade_fixture(monkeypatch, payload)
    out = await grade.grade_writing(req())
    assert out.gr.b == 0 and out.ob == 5.0
    assert out.envelope.overall_band == out.ob
    print("C08: valid complete rubric -> score 5.0 (including legitimate explicit zero)")


@pytest.mark.asyncio
async def test_c13_impossible_budget_rejects_before_estimator_provider_and_retrieval(monkeypatch):
    generate = AsyncMock(return_value={"band": 6.5})
    retrieve = AsyncMock(return_value=NO_RAG)
    monkeypatch.setattr(grade.llm_service, "generate", generate)
    monkeypatch.setattr(rag, "retrieve", retrieve)
    monkeypatch.setattr(grade.settings, "writing_prompt_token_budget", 2600)
    monkeypatch.setattr(grade.settings, "writing_grade_max_tokens", 1200)
    request = WritingGradeRequest(task="Discuss economic policy in detail. " * 25,
        answer="This verbose essay discusses economic policy in detail. " * 85, word_count=750)
    with pytest.raises(HTTPException) as exc:
        await grade.grade_writing(request)
    assert exc.value.status_code == 413
    generate.assert_not_awaited()
    retrieve.assert_not_awaited()
    print("C13: 2600 budget -> HTTP 413, estimator+grader calls=0, retrieval=0")


def test_c13_budget_does_not_raise_minimum_allowance_above_configured_limit():
    _, meta = build_budgeted_grade_prompt(
        task="Task", essay="Essay", word_count=1, rag_by_criterion={},
        token_budget=1400, completion_tokens=1300,
    )
    assert meta["within_budget"] is False
    assert meta["estimated_total_tokens"] > meta["token_budget"]


@pytest.mark.asyncio
async def test_c15_trimmed_reference_marker_never_becomes_cited_response_evidence(monkeypatch):
    marker = "quartz heliotrope zirconium"
    prefix = ("urban planning and sustainable transport improvements. " * 45)[:1840]
    reference = ReassembledEssay(parent_id="synthetic-ref", text=prefix + " " + marker + " filler " * 20,
                                 score=0.95, metadata={"band_overall":7.0})
    refs = {**NO_RAG, "ta": [reference], "cc": [reference]}
    request = WritingGradeRequest(task="Discuss urban transport.",
       answer="Cities should improve public transit to serve residents. " * 30, word_count=270)
    # Use the exact budget search over real prompt implementation, not a
    # manually constructed post-trim evidence fixture.
    budget = None
    for candidate in range(2800, 8001, 25):
        prompt, meta = build_budgeted_grade_prompt(request.task, request.answer, request.word_count,
            refs, task_type=request.task_type, band_estimate=7.0, token_budget=candidate, completion_tokens=1200)
        if meta["within_budget"] and meta["excerpt_limit"] == 200 and "[synthetic-ref]" in prompt:
            budget = candidate
            break
    assert budget is not None
    monkeypatch.setattr(grade.settings, "writing_prompt_token_budget", budget)
    monkeypatch.setattr(grade.settings, "writing_grade_max_tokens", 1200)
    payload = copy.deepcopy(VALID)
    payload["ta"] = {"b": 6.5, "c": marker, "evidence_ids": ["synthetic-ref"]}
    payload["cc"] = {"b": 6.5, "c": "urban planning sustainable transport", "evidence_ids": ["synthetic-ref"]}
    grade_fixture(monkeypatch, payload, refs)
    out = await grade.grade_writing(request)
    prompt = grade.llm_service.generate.await_args.kwargs["variables"]["prompt"]
    evidence = out.envelope.evidence[0]
    assert marker not in prompt and marker not in evidence.text
    assert len(evidence.text) <= 200 and evidence.text in prompt
    assert out.envelope.criteria[0].evidence_ids == []
    assert out.envelope.criteria[1].evidence_ids == ["synthetic-ref"]
    print(f"C15: budget={budget}, rendered evidence={len(evidence.text)} chars, absent marker not cited, grounded control cited")


@pytest.mark.asyncio
async def test_c15_emergency_trim_keeps_only_actual_prompt_excerpt_and_grammar_rule_text(monkeypatch):
    marker = "quartz heliotrope zirconium"
    ref = ReassembledEssay(parent_id="ref", text="urban transport " * 120 + marker, score=.9, metadata={})
    rule = SearchResult(id="rule", text="grammar agreement " * 18 + marker, score=.9, metadata={})
    refs = {**NO_RAG, "ta": [ref], "grammar_rules": [rule]}
    payload = copy.deepcopy(VALID)
    payload["gr"] = {"b":6.5,"c":marker,"evidence_ids":["rule"]}
    payload["ta"] = {"b":6.5,"c":"urban transport","evidence_ids":["ref"]}
    grade_fixture(monkeypatch, payload, refs)
    grade.llm_service.generate.side_effect = [LLMPayloadTooLargeError("fixture 413"), payload]
    out = await grade.grade_writing(req())
    assert grade.llm_service.generate.await_count == 2
    final_prompt = grade.llm_service.generate.await_args.kwargs["variables"]["prompt"]
    catalog = {item.id: item.text for item in out.envelope.evidence}
    assert len(catalog["ref"]) <= 200 and catalog["ref"] in final_prompt
    assert len(catalog["rule"]) <= 150 and catalog["rule"] in final_prompt
    assert out.grammar_rules[0]["text"] == catalog["rule"]
    assert out.envelope.criteria[3].evidence_ids == []
    assert out.envelope.criteria[0].evidence_ids == ["ref"]
    print("C15: emergency retry -> essay <=200 chars, grammar <=150 chars, both exactly in final prompt")


@pytest.mark.asyncio
async def test_c04_ephemeral_local_confirmation_is_one_time_without_redis(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "false")
    monkeypatch.setenv("ENVIRONMENT", "development")
    monkeypatch.setattr(tools.settings, "assistant_action_secret", "")
    monkeypatch.setattr(tools.settings, "gateway_internal_auth_secret", "")
    monkeypatch.setattr(tools.settings, "redis_host", "localhost")
    redis = Mock()
    monkeypatch.setattr(tools.cache_service, "_get_redis", redis)
    monkeypatch.setattr(tools, "_local_action_claims", {})
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    effect = AsyncMock(return_value={"ok": True})
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    token = new_confirmation()
    await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=token)
    with pytest.raises(HTTPException) as exc:
        await assistant.confirm_assistant_action(user_id="synthetic-user", confirmation_token=token)
    assert exc.value.status_code == 409
    assert effect.await_count == 1
    redis.assert_not_called()


def test_c04_confirmation_http_entrypoint_returns_409_on_second_request(monkeypatch):
    from app.main import app
    from fastapi.testclient import TestClient

    store = AtomicRedisStub()
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", "synthetic-gateway-secret")
    monkeypatch.setattr(tools.settings, "gateway_internal_auth_secret", "synthetic-gateway-secret")
    monkeypatch.setattr(tools.cache_service, "_get_redis", lambda: store)
    monkeypatch.setattr(assistant, "enforce_exam_guard", AsyncMock())
    effect = AsyncMock(return_value={"ok": True})
    monkeypatch.setitem(tools._TOOL_REGISTRY, "update_study_focus", effect)
    token = new_confirmation()
    headers = {
        "X-Authenticated-User-Id": "synthetic-user",
        "X-Gateway-Internal-Secret": "synthetic-gateway-secret",
    }
    client = TestClient(app)
    first = client.post("/api/v1/assistant/confirm", headers=headers, json={"confirmation_token": token})
    second = client.post("/api/v1/assistant/confirm", headers=headers, json={"confirmation_token": token})
    assert (first.status_code, second.status_code) == (200, 409)
    assert effect.await_count == 1
    print(f"C04: actual HTTP /confirm baseline-repeat -> {first.status_code}, {second.status_code}, dispatch=1")


def test_c05_chat_http_entrypoint_blocks_dashboard_and_no_context(monkeypatch):
    from app.main import app
    from fastapi.testclient import TestClient

    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", "synthetic-gateway-secret")
    monkeypatch.setattr(tools.settings, "gateway_internal_auth_secret", "synthetic-gateway-secret")
    get = mock_http(monkeypatch, assistant, *(
        response(data={"data": {"hasActiveAttempt": True}}) for _ in range(2)
    ))
    generate = AsyncMock()
    monkeypatch.setattr(assistant.llm_service, "generate", generate)
    headers = {
        "X-Authenticated-User-Id": "synthetic-user",
        "X-Gateway-Internal-Secret": "synthetic-gateway-secret",
    }
    client = TestClient(app)
    results = [
        client.post("/api/v1/assistant/chat", headers=headers, json={"message": "Help me"}),
        client.post("/api/v1/assistant/chat", headers=headers,
                    json={"message": "Help me", "page_context": {"surface": "dashboard"}}),
    ]
    assert [result.status_code for result in results] == [403, 403]
    assert get.await_count == 2
    generate.assert_not_awaited()
    print("C05: actual HTTP /chat with absent + dashboard context -> 403, 403; model=0")


@pytest.mark.asyncio
async def test_c08_writing_http_entrypoint_returns_503_instead_of_partial_grade(monkeypatch):
    from app.main import app
    from httpx import ASGITransport, AsyncClient

    payload = copy.deepcopy(VALID)
    payload.pop("gr")
    grade_fixture(monkeypatch, payload)
    async with AsyncClient(transport=ASGITransport(app=app), base_url="http://fixture") as client:
        res = await client.post("/api/v1/writing/grade", json=req().model_dump())
    assert res.status_code == 503
    assert "ob" not in res.json()
    print("C08: actual HTTP /writing/grade incomplete rubric -> HTTP 503, no score in JSON")
