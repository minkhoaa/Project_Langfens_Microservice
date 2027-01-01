"""Tests for B05 (Writing/RAG token-budget preflight & prompt dedup) and B06 (429/413/503 resilience)."""
from __future__ import annotations

import json
from types import SimpleNamespace
from unittest.mock import AsyncMock, Mock

import httpx
import pytest
from fastapi import HTTPException
from openai import APIStatusError, RateLimitError

from app.prompts.writing_grade_criterion import (
    build_budgeted_grade_prompt,
    build_criterion_evidence_block,
    estimate_prompt_tokens,
)
from app.schemas import WritingGradeRequest
from app.services.groq_service import (
    GroqService,
    KeyManager,
    LLMPayloadTooLargeError,
    LLMRateLimitError,
    _parse_retry_after_seconds,
)


def _make_fake_response(content: str):
    return SimpleNamespace(
        choices=[SimpleNamespace(message=SimpleNamespace(content=content))],
        usage=SimpleNamespace(prompt_tokens=100, completion_tokens=50, total_tokens=150),
    )


def _make_http_error(status: int, message: str, headers: dict | None = None):
    req = httpx.Request("POST", "https://api.groq.com/openai/v1/chat/completions")
    resp = httpx.Response(status, request=req, headers=headers or {})
    if status == 429:
        return RateLimitError(message, response=resp, body={"error": {"message": message}})
    return APIStatusError(message, response=resp, body={"error": {"message": message}})


# --- B05: Prompt dedup + token-budget preflight ---

def test_prompt_deduplicates_shared_reference_essays_across_criteria():
    shared_text = "Urbanization reshapes public transit demand significantly. " * 40
    shared_ref = {"id": "ws-shared-1", "text": shared_text, "band": 7.0}
    rag = {
        "ta": [shared_ref],
        "cc": [shared_ref],
        "lr": [shared_ref],
        "gr": [shared_ref],
        "grammar_rules": [],
    }
    stats: dict = {}
    block = build_criterion_evidence_block(rag, dedup_stats=stats)

    assert stats["deduped_refs"] == 3
    # Full excerpt appears only once, while all 4 sections retain citable [ws-shared-1] ID.
    assert block.count("Urbanization reshapes public transit demand significantly.") == 40
    assert block.count("[ws-shared-1]") == 4
    assert "reference excerpt shown above under TA" in block


def test_budgeted_prompt_trims_evidence_to_fit_budget_and_preserves_all_four_criteria():
    long_essay = "This student essay discusses technology and education in modern society. " * 30
    rag = {
        crit: [
            {"id": f"{crit}-ref-{i}", "text": f"Reference {crit} {i} " + ("academic prose " * 250), "band": 7.0}
            for i in range(3)
        ]
        for crit in ("ta", "cc", "lr", "gr")
    }
    rag["grammar_rules"] = []

    prompt, meta = build_budgeted_grade_prompt(
        task="Discuss the impact of technology on education.",
        essay=long_essay,
        word_count=300,
        rag_by_criterion=rag,
        task_type="TASK_2",
        token_budget=7600,
        completion_tokens=2200,
    )

    assert meta["trimmed"] is True
    assert meta["within_budget"] is True
    assert meta["estimated_total_tokens"] <= 7600
    assert estimate_prompt_tokens(prompt) + 2200 + 120 <= 7600
    # Student essay and all four criteria must be preserved intact.
    assert long_essay in prompt
    assert "## Task Response" in prompt
    assert "## Coherence & Cohesion" in prompt
    assert "## Lexical Resource" in prompt
    assert "## Grammatical Range & Accuracy" in prompt


# --- B06: Standardized 429 / 413 / 503 resilience ---

def test_parse_retry_after_headers_and_message_formats():
    err_sec = _make_http_error(429, "rate limit", headers={"Retry-After": "4"})
    assert _parse_retry_after_seconds(err_sec) == 4.0

    err_ms = _make_http_error(429, "rate limit", headers={"retry-after-ms": "1500"})
    assert _parse_retry_after_seconds(err_ms) == 1.5

    err_groq = _make_http_error(429, "rate limit", headers={"x-ratelimit-reset-tokens": "1m5s"})
    assert _parse_retry_after_seconds(err_groq) == 65.0

    err_msg = _make_http_error(429, "Rate limit reached. Please try again in 2.5s.")
    assert _parse_retry_after_seconds(err_msg) == 2.5


@pytest.mark.asyncio
async def test_413_raises_payload_too_large_immediately_without_blind_retry_or_key_exhaustion(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600},
        {"key": "gsk_k2", "index": 1, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)

    calls = 0

    class TooLargeCompletions:
        def create(self, **kwargs):
            nonlocal calls
            calls += 1
            raise _make_http_error(413, "Request too large for model on TPM: Requested 8172, Limit 8000")

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: SimpleNamespace(chat=SimpleNamespace(completions=TooLargeCompletions())))

    with pytest.raises(LLMPayloadTooLargeError):
        await svc.generate("{prompt}", {"prompt": "huge prompt"}, expect_json=True)

    # Zero blind retries and both keys remain healthy!
    assert calls == 1
    assert km.get_status("groq")["groq"]["available"] == 2


@pytest.mark.asyncio
async def test_429_rotates_key_respecting_retry_after_header(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600},
        {"key": "gsk_k2", "index": 1, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)

    used_keys: list[str] = []

    def fake_client(_p, key):
        class C:
            def create(self, **kwargs):
                used_keys.append(key)
                if key == "gsk_k1":
                    raise _make_http_error(429, "rate limit", headers={"Retry-After": "12"})
                return _make_fake_response('{"ok": true}')
        return SimpleNamespace(chat=SimpleNamespace(completions=C()))

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", fake_client)

    res = await svc.generate("{prompt}", {"prompt": "test"}, expect_json=True)
    assert res == {"ok": True}
    assert used_keys == ["gsk_k1", "gsk_k2"]
    assert km._keys["groq"][0]["exhausted"] is True
    assert km._keys["groq"][0]["cooldown_seconds"] == 12


@pytest.mark.asyncio
async def test_503_retries_with_bounded_backoff_and_succeeds(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)

    sleeps: list[float] = []
    async def fake_sleep(sec):
        sleeps.append(sec)
    monkeypatch.setattr(gs_mod.asyncio, "sleep", fake_sleep)

    attempts = 0
    class Flaky503:
        def create(self, **kwargs):
            nonlocal attempts
            attempts += 1
            if attempts < 3:
                raise _make_http_error(503, "Service temporarily unavailable")
            return _make_fake_response('{"band": 7.0}')

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: SimpleNamespace(chat=SimpleNamespace(completions=Flaky503())))

    res = await svc.generate("{prompt}", {"prompt": "test"}, expect_json=True)
    assert res == {"band": 7.0}
    assert attempts == 3
    assert len(sleeps) == 2
    assert sleeps[1] > sleeps[0]


@pytest.mark.asyncio
async def test_grade_writing_retries_once_trimmed_on_413_and_raises_413_if_still_too_large(monkeypatch):
    from app.schemas import ReassembledEssay
    from app.services import grade_service, per_criterion_rag

    monkeypatch.setattr(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(6.5, {"estimator": "mock"})))
    monkeypatch.setattr(per_criterion_rag, "retrieve", AsyncMock(return_value={
        "ta": [ReassembledEssay(parent_id="e1", text="sample " * 300, score=0.91, metadata={"band_overall": 6.5})],
        "cc": [],
        "lr": [],
        "gr": [],
        "grammar_rules": [],
    }))

    prompts_seen: list[str] = []

    async def fail_first_413(**kwargs):
        prompts_seen.append(kwargs["variables"]["prompt"])
        if len(prompts_seen) == 1:
            raise LLMPayloadTooLargeError("Requested 8172 > 8000")
        return {
            "ob": 6.5,
            "ta": {"b": 6.5, "c": "Clear position.", "evidence_ids": []},
            "cc": {"b": 6.5, "c": "Logical flow.", "evidence_ids": []},
            "lr": {"b": 6.5, "c": "Good lexis.", "evidence_ids": []},
            "gr": {"b": 6.5, "c": "Accurate grammar.", "evidence_ids": []},
            "s": ["Add examples."],
            "p": "Improved paragraph.",
        }

    monkeypatch.setattr(grade_service.llm_service, "generate", fail_first_413)
    req = WritingGradeRequest(task="Discuss remote work.", answer="Remote work has pros and cons. " * 45, word_count=270)
    resp = await grade_service.grade_writing(req)
    assert resp.ob == 6.5
    assert len(prompts_seen) == 2
    assert len(prompts_seen[1]) < len(prompts_seen[0])

    # If 413 persists even after emergency trim, surface HTTP 413 cleanly without looping.
    calls_413 = 0
    async def always_413(**kwargs):
        nonlocal calls_413
        calls_413 += 1
        raise LLMPayloadTooLargeError("Still too large")

    monkeypatch.setattr(grade_service.llm_service, "generate", always_413)
    with pytest.raises(HTTPException) as exc_info:
        await grade_service.grade_writing(req)
    assert exc_info.value.status_code == 413
    assert calls_413 == 2


@pytest.mark.asyncio
@pytest.mark.parametrize("json_error", ["malformed", "json_validate_failed"])
async def test_task1_emergency_json_retry_stays_within_budget(monkeypatch, json_error):
    from app.schemas import ReassembledEssay
    from app.services import grade_service, groq_service as gs, per_criterion_rag

    monkeypatch.setattr(grade_service.settings, "writing_prompt_token_budget", 7600)
    monkeypatch.setattr(grade_service.settings, "writing_grade_max_tokens", 2200)
    monkeypatch.setattr(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(7.0, {})))
    monkeypatch.setattr(grade_service, "get_guardrails", Mock())
    ref = ReassembledEssay(parent_id="sample", text="Chart trends " * 120, score=0.9, metadata={})
    refs = {"ta": [ref], "cc": [], "lr": [], "gr": [], "grammar_rules": []}
    monkeypatch.setattr(per_criterion_rag, "retrieve", AsyncMock(return_value=refs))

    # Size the chart against the actual emergency prompt so rubric edits don't mask the overflow.
    task = "Describe the chart."
    essay = "Passenger numbers increased. " * 163
    base, _ = build_budgeted_grade_prompt(
        task, essay, 489, refs, task_type="TASK_1", chart_description="Chart:",
        band_estimate=7.0, completion_tokens=1600, emergency_trim=True,
    )
    padding = int((4313 - 64) * 3.2) - len(base)
    chart = "Chart:" + (" annual totals" * 500)[:padding]
    req = WritingGradeRequest(task=task, answer=essay, word_count=489, task_type="TASK_1", chart_description=chart)

    monkeypatch.setitem(gs.PROVIDERS["groq"]["models"], "large", "openai/gpt-oss-20b")
    monkeypatch.setattr(gs.key_manager, "get_next_key", lambda _: ("test-key", 0))
    monkeypatch.setattr(gs.key_manager, "mark_error", Mock())
    monkeypatch.setattr(gs, "record_usage", Mock())
    rubric = {key: {"b": 7, "c": "Clear trends."} for key in ("ta", "cc", "lr", "gr")}
    create = Mock(side_effect=[
        _make_http_error(413, "Request too large"),
        _make_fake_response("{") if json_error == "malformed" else _make_http_error(400, json_error),
        _make_fake_response(json.dumps(rubric)),
    ])
    client = SimpleNamespace(chat=SimpleNamespace(completions=SimpleNamespace(create=create)))
    monkeypatch.setattr(gs.groq_service, "_get_client", lambda *_: client)

    result = await grade_service.grade_writing(req)
    assert result.ob == 7
    calls = [call.kwargs for call in create.call_args_list]
    inputs = [estimate_prompt_tokens(call["messages"][-1]["content"]) for call in calls]
    completions = [call["max_completion_tokens"] for call in calls]
    assert inputs[0] > inputs[1] == inputs[2] == 4313
    assert completions == [2200, 1600, 3167]
    assert all(size + limit + 120 <= 7600 for size, limit in zip(inputs, completions))


@pytest.mark.asyncio
async def test_grade_writing_blocks_over_budget_prompt_without_calling_llm(monkeypatch):
    from app.config import settings
    from app.services import grade_service, per_criterion_rag

    monkeypatch.setattr(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(6.5, {"estimator": "mock"})))
    monkeypatch.setattr(per_criterion_rag, "retrieve", AsyncMock(return_value={
        "ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": [],
    }))
    monkeypatch.setattr(settings, "writing_prompt_token_budget", 2600)
    monkeypatch.setattr(settings, "writing_grade_max_tokens", 1200)

    llm_calls = 0
    async def must_not_be_called(**kwargs):
        nonlocal llm_calls
        llm_calls += 1
        return {}

    monkeypatch.setattr(grade_service.llm_service, "generate", must_not_be_called)

    # Oversized essay + task (within 5000-char API limit) that exceeds budget even with zero RAG evidence!
    huge_essay = "This verbose essay discusses economic policy in detail. " * 85  # ~4,760 chars (~1,190 tokens)
    req = WritingGradeRequest(task="Discuss economic policy in detail. " * 25, answer=huge_essay, word_count=750)
    with pytest.raises(HTTPException) as exc_info:
        await grade_service.grade_writing(req)
    assert exc_info.value.status_code == 413
    assert llm_calls == 0


@pytest.mark.asyncio
async def test_grade_writing_syncs_envelope_evidence_strictly_with_trimmed_prompt(monkeypatch):
    from app.config import settings
    from app.schemas import ReassembledEssay
    from app.services import grade_service, per_criterion_rag

    monkeypatch.setattr(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(7.0, {"estimator": "mock"})))
    # 3 huge essays per criterion forces budget ladder to trim max_refs_per_criterion down from 3 to <= 1
    monkeypatch.setattr(per_criterion_rag, "retrieve", AsyncMock(return_value={
        "ta": [
            ReassembledEssay(parent_id="ta-kept", text="urban transit infrastructure planning " * 220, score=0.95, metadata={"band_overall": 7.0}),
            ReassembledEssay(parent_id="ta-dropped-1", text="secondary transit essay " * 220, score=0.90, metadata={"band_overall": 7.0}),
            ReassembledEssay(parent_id="ta-dropped-2", text="tertiary transit essay " * 220, score=0.85, metadata={"band_overall": 7.0}),
        ],
        "cc": [
            ReassembledEssay(parent_id="cc-kept", text="cohesive paragraph linking devices " * 220, score=0.92, metadata={"band_overall": 7.0}),
            ReassembledEssay(parent_id="cc-dropped-1", text="dropped cc essay " * 220, score=0.88, metadata={"band_overall": 7.0}),
        ],
        "lr": [
            ReassembledEssay(parent_id="lr-kept", text="lexical precision collocation variety " * 220, score=0.91, metadata={"band_overall": 7.0}),
            ReassembledEssay(parent_id="lr-dropped-1", text="dropped lr essay " * 220, score=0.84, metadata={"band_overall": 7.0}),
        ],
        "gr": [
            ReassembledEssay(parent_id="gr-kept", text="complex subordinate clauses grammar " * 220, score=0.90, metadata={"band_overall": 7.0}),
            ReassembledEssay(parent_id="gr-dropped-1", text="dropped gr essay " * 220, score=0.80, metadata={"band_overall": 7.0}),
        ],
        "grammar_rules": [],
    }))
    monkeypatch.setattr(settings, "writing_prompt_token_budget", 4800)
    monkeypatch.setattr(settings, "writing_grade_max_tokens", 1200)

    captured_prompt: list[str] = []
    async def fake_generate(**kwargs):
        captured_prompt.append(kwargs["variables"]["prompt"])
        return {
            "ob": 7.0,
            "ta": {"b": 7.0, "c": "Urban transit infrastructure planning is clearly addressed.", "evidence_ids": ["ta-kept", "ta-dropped-2"]},
            "cc": {"b": 7.0, "c": "Cohesive paragraph linking devices work well.", "evidence_ids": ["cc-dropped-1"]},
            "lr": {"b": 7.0, "c": "Lexical precision and collocation variety.", "evidence_ids": ["lr-kept"]},
            "gr": {"b": 7.0, "c": "Complex subordinate clauses grammar.", "evidence_ids": ["gr-kept"]},
            "s": ["Keep refining."],
            "p": "Improved paragraph.",
        }

    monkeypatch.setattr(grade_service.llm_service, "generate", fake_generate)
    req = WritingGradeRequest(
        task="Discuss urban transit.",
        answer="Urban transit infrastructure planning improves cities. " * 40,
        word_count=280,
    )
    resp = await grade_service.grade_writing(req)
    assert len(captured_prompt) == 1
    assert "ta-dropped-2" not in captured_prompt[0]

    # Dropped essays MUST NOT appear in envelope.evidence AND MUST NOT survive citation filtering!
    ev_ids = {ev.id for ev in (resp.envelope.evidence if resp.envelope else [])}
    assert "ta-dropped-2" not in ev_ids
    assert "cc-dropped-1" not in ev_ids
    assert "lr-dropped-1" not in ev_ids
    assert "gr-dropped-1" not in ev_ids
    cited_by_crit = {
        c.name: list(c.evidence_ids)
        for c in (resp.envelope.criteria if resp.envelope else [])
    }
    assert "ta-dropped-2" not in cited_by_crit.get("task_achievement", [])
    assert "ta-dropped-2" not in cited_by_crit.get("task_response", [])
    assert "cc-dropped-1" not in cited_by_crit.get("coherence_cohesion", [])
    assert "cc-dropped-1" not in cited_by_crit.get("coherence_and_cohesion", [])


# --- SP #4: Per-model 429 cooldown isolation, bounded TPM wait, HTTP 429 propagation ---

@pytest.mark.asyncio
async def test_429_waits_for_tpm_cooldown_and_recovers_without_503(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "global_exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600, "model_cooldowns": {}},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)

    sleeps: list[float] = []
    async def fake_sleep(sec):
        sleeps.append(sec)
        # Simulate cooldown expiring during sleep
        km._keys["groq"][0]["model_cooldowns"].clear()
        km._keys["groq"][0]["exhausted"] = False
        km._keys["groq"][0]["exhausted_at"] = None
    monkeypatch.setattr(gs_mod.asyncio, "sleep", fake_sleep)

    calls = 0
    class Flaky429:
        def create(self, **kwargs):
            nonlocal calls
            calls += 1
            if calls == 1:
                raise _make_http_error(429, "TPM reached", headers={"Retry-After": "18"})
            return _make_fake_response('{"ok": true}')

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: SimpleNamespace(chat=SimpleNamespace(completions=Flaky429())))

    res = await svc.generate("{prompt}", {"prompt": "grade"}, expect_json=True)
    assert res == {"ok": True}
    assert calls == 2
    assert len(sleeps) == 1
    assert 17.5 <= sleeps[0] <= 19.0


@pytest.mark.asyncio
async def test_429_cooldown_is_isolated_per_model_between_xlarge_and_large(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "global_exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600, "model_cooldowns": {}},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)
    monkeypatch.setenv("GROQ_RATE_LIMIT_MAX_WAITS", "0")

    def fake_client(_p, _key):
        class C:
            def create(self, **kwargs):
                if kwargs["model"] == gs_mod.PROVIDERS["groq"]["models"]["xlarge"]:
                    raise _make_http_error(429, "120b TPM limit", headers={"Retry-After": "45"})
                return _make_fake_response('{"model": "large_ok"}')
        return SimpleNamespace(chat=SimpleNamespace(completions=C()))

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", fake_client)

    with pytest.raises(LLMRateLimitError) as exc_info:
        await svc.generate("{prompt}", {"prompt": "estimate"}, model_size="xlarge", expect_json=True)
    assert exc_info.value.status_code == 429
    assert exc_info.value.retry_after_seconds and exc_info.value.retry_after_seconds >= 40

    # Large model (gpt-oss-20b) MUST still succeed immediately on the same key!
    large_res = await svc.generate("{prompt}", {"prompt": "grade"}, model_size="large", expect_json=True)
    assert large_res == {"model": "large_ok"}


@pytest.mark.asyncio
async def test_grade_writing_surfaces_http_429_with_retry_after_instead_of_503(monkeypatch):
    from app.services import grade_service, per_criterion_rag

    monkeypatch.setattr(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(6.5, {"estimator": "mock"})))
    monkeypatch.setattr(per_criterion_rag, "retrieve", AsyncMock(return_value={
        "ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": [],
    }))
    monkeypatch.setattr(
        grade_service.llm_service,
        "generate",
        AsyncMock(side_effect=LLMRateLimitError("all keys rate-limited", retry_after_seconds=22.3)),
    )

    req = WritingGradeRequest(
        task="Discuss urban transport.",
        answer="Public transit supports modern cities effectively. " * 30,
        word_count=210,
    )
    with pytest.raises(HTTPException) as exc_info:
        await grade_service.grade_writing(req)

    assert exc_info.value.status_code == 429
    assert exc_info.value.headers is not None
    assert exc_info.value.headers.get("Retry-After") == "23"


@pytest.mark.asyncio
async def test_incomplete_rubric_json_retries_when_required_keys_missing(monkeypatch):
    from app.services import groq_service as gs_mod

    km = KeyManager()
    km._keys["groq"] = [
        {"key": "gsk_k1", "index": 0, "exhausted": False, "global_exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600, "model_cooldowns": {}},
    ]
    km._initialized = True
    monkeypatch.setattr(gs_mod, "key_manager", km)

    calls = 0
    full_rubric = json.dumps({
        "ob": 7.0,
        "ta": {"b": 7.0, "c": "Good.", "evidence_ids": []},
        "cc": {"b": 7.0, "c": "Clear.", "evidence_ids": []},
        "lr": {"b": 7.0, "c": "Varied.", "evidence_ids": []},
        "gr": {"b": 7.0, "c": "Accurate.", "evidence_ids": []},
    })

    class TruncatedThenFull:
        def create(self, **kwargs):
            nonlocal calls
            calls += 1
            if calls == 1:
                # Simulates prematurely closed JSON missing cc/lr/gr
                return _make_fake_response('{"ob": 7.0, "ta": {"b": 7.0, "c": "Good."}}')
            return _make_fake_response(full_rubric)

    svc = GroqService()
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: SimpleNamespace(chat=SimpleNamespace(completions=TruncatedThenFull())))

    res = await svc.generate(
        "{prompt}",
        {"prompt": "grade"},
        expect_json=True,
        max_tokens=2200,
        required_keys=("ta", "cc", "lr", "gr"),
    )
    assert calls == 2
    assert set(("ta", "cc", "lr", "gr")).issubset(res.keys())


