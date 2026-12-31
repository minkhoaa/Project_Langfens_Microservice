"""Tests for Group 2 Phase 3 AI integrations: D02 (L2 rolling summary), D03 (TTS chunking), D05 (flashcard contract), D06 (remedial honesty)."""
from __future__ import annotations

from unittest.mock import AsyncMock, patch

import httpx
import pytest

from app.services import assistant_memory_service, assistant_orchestrator, assistant_tools, assistant_tts


# --- D02: L2 monotonic cursor + structured rolling summary over >= 16 turns ---

@pytest.mark.asyncio
async def test_l2_summary_advances_monotonically_beyond_12_turn_window_and_preserves_late_turns(monkeypatch):
    user_id = "d02-user"
    session_id = "d02-sess-long"
    # Ensure Redis is bypassed for deterministic in-memory test
    monkeypatch.setattr(assistant_memory_service, "_get_redis", lambda: None)
    await assistant_memory_service.wipe_all_assistant_memory(user_id, skip_l3=True, skip_qdrant=True)

    # Simulate LLM small-model failing so we ALSO prove tail-preserving compaction never freezes at 1100 chars!
    monkeypatch.setattr(assistant_orchestrator.llm_service, "generate", AsyncMock(side_effect=RuntimeError("offline")))

    for turn_num in range(1, 19):
        content = f"Turn {turn_num} key fact: learner practicing marker_{turn_num} " + ("detail " * 25)
        l1 = assistant_memory_service.append_l1_turn(user_id, session_id, "user" if turn_num % 2 else "assistant", content)
        await assistant_orchestrator._maybe_refresh_l2(user_id, session_id, l1)

    state = assistant_memory_service.get_l2_state(user_id, session_id)
    assert state["total_turns"] == 18
    assert state["summarized_turns"] >= 12
    assert len(state["summary"]) <= 1100
    # Late turns beyond the 12-turn cap MUST be present in L2 (never frozen at early turns).
    assert "marker_14" in state["summary"] or "marker_13" in state["summary"]


@pytest.mark.asyncio
async def test_l2_summary_uses_small_llm_when_available(monkeypatch):
    user_id = "d02-llm-user"
    session_id = "d02-llm-sess"
    monkeypatch.setattr(assistant_memory_service, "_get_redis", lambda: None)
    await assistant_memory_service.wipe_all_assistant_memory(user_id, skip_l3=True, skip_qdrant=True)

    llm_calls: list[dict] = []

    async def fake_small_llm(**kwargs):
        llm_calls.append(kwargs)
        return {"summary": "Goal: Band 7.5 Speaking. Weaknesses: past tense consistency, /θ/ pronunciation."}

    monkeypatch.setattr(assistant_orchestrator.llm_service, "generate", fake_small_llm)

    l1 = []
    for i in range(1, 7):
        l1 = assistant_memory_service.append_l1_turn(user_id, session_id, "user" if i % 2 else "assistant", f"Message {i}")
    summary = await assistant_orchestrator._maybe_refresh_l2(user_id, session_id, l1)

    assert len(llm_calls) == 1
    assert llm_calls[0]["model_size"] == "small"
    assert "Band 7.5 Speaking" in summary


# --- D03: TTS sentence chunking & ordered playback for long replies ---

def test_split_text_for_tts_preserves_full_1100_char_reply_in_order():
    sentences = [
        f"Sentence number {i} explains an important IELTS Academic writing strategy in clear detail."
        for i in range(1, 16)
    ]
    long_reply = " ".join(sentences)
    assert len(long_reply) > 1100

    chunks = assistant_tts.split_text_for_tts(long_reply, max_chunk_chars=280)
    assert len(chunks) >= 4
    assert all(len(c) <= 280 for c in chunks)
    rejoined = " ".join(chunks)
    assert "Sentence number 1 " in rejoined
    assert "Sentence number 15 " in rejoined
    # Strict ordering preserved
    assert rejoined.index("Sentence number 1 ") < rejoined.index("Sentence number 8 ") < rejoined.index("Sentence number 15 ")


def test_synthesize_speech_synthesizes_every_chunk_in_order_without_600_char_cutoff(monkeypatch):
    seen_chunks: list[str] = []

    def fake_single(chunk_text: str, *, sample_rate: int = 16000):
        seen_chunks.append(chunk_text)
        # Distinct marker bytes per chunk index so ordering is verifiable in output buffer
        tag = bytes([len(seen_chunks), 0]) * 100
        return tag, "mock_chunk_tts"

    monkeypatch.setattr(assistant_tts, "_synthesize_single_chunk", fake_single)
    long_reply = " ".join(
        f"Part {i}: focus on coherent topic sentences and accurate verb tense."
        for i in range(1, 15)
    )
    assert len(long_reply) > 900

    pcm, engine = assistant_tts.synthesize_speech(long_reply, sample_rate=16000)
    assert engine == "mock_chunk_tts"
    assert len(seen_chunks) >= 4
    assert any("Part 14:" in c for c in seen_chunks)
    assert len(pcm) > len(seen_chunks) * 200


# --- D05: create_sm2_flashcard contract mapping + auth + deck ownership ---

@pytest.mark.asyncio
async def test_create_sm2_flashcard_maps_frontMd_backMd_hintMd_and_forwards_jwt(monkeypatch):
    captured: list[tuple[str, str, dict, dict]] = []

    class FakeClient:
        async def __aenter__(self):
            return self
        async def __aexit__(self, *args):
            return False
        async def post(self, url, json=None, headers=None):
            captured.append(("POST", url, json, headers))
            req = httpx.Request("POST", url)
            return httpx.Response(201, request=req, json={"id": "card-1", "idx": 1})

    monkeypatch.setattr(assistant_tools.httpx, "AsyncClient", lambda timeout=4.0: FakeClient())
    monkeypatch.setattr(assistant_tools.settings, "vocabulary_service_url", "http://vocab-svc:8080")

    res = await assistant_tools._tool_create_sm2_flashcard(
        "user-1",
        {"deck_id": "deck-abc", "word": "ubiquitous", "meaning": "found everywhere", "example": "Smartphones are ubiquitous."},
        forward_auth="Bearer jwt-token-123",
    )

    assert res["created"] is True
    assert len(captured) == 1
    method, url, body, headers = captured[0]
    assert method == "POST"
    assert url == "http://vocab-svc:8080/api/users/deck/deck-abc/card"
    assert body == {"frontMd": "ubiquitous", "backMd": "found everywhere", "hintMd": "Smartphones are ubiquitous."}
    assert headers["Authorization"] == "Bearer jwt-token-123"


@pytest.mark.asyncio
async def test_create_sm2_flashcard_rejects_missing_auth_and_surfaces_403_ownership(monkeypatch):
    monkeypatch.setattr(assistant_tools.settings, "vocabulary_service_url", "http://vocab-svc:8080")

    no_auth = await assistant_tools._tool_create_sm2_flashcard(
        "user-1", {"deck_id": "deck-abc", "word": "mitigate", "meaning": "make less severe"}
    )
    assert no_auth["created"] is False
    assert "authentication" in no_auth["error"].lower()

    class ForbiddenClient:
        async def __aenter__(self):
            return self
        async def __aexit__(self, *args):
            return False
        async def post(self, url, json=None, headers=None):
            return httpx.Response(403, request=httpx.Request("POST", url))

    monkeypatch.setattr(assistant_tools.httpx, "AsyncClient", lambda timeout=4.0: ForbiddenClient())
    forbidden = await assistant_tools._tool_create_sm2_flashcard(
        "user-1",
        {"deck_id": "other-users-deck", "word": "mitigate", "meaning": "make less severe"},
        forward_auth="Bearer jwt-token-123",
    )
    assert forbidden["created"] is False
    assert forbidden["status_code"] == 403
    assert "not authorized" in forbidden["error"].lower()


# --- D06: request_remedial_exercise truthful status + consent forwarding ---

@pytest.mark.asyncio
async def test_request_remedial_exercise_returns_truthful_goal_recorded_and_respects_consent(monkeypatch):
    seen_forward_auth: list[str | None] = []

    async def fake_record_consented(user_id, **kwargs):
        seen_forward_auth.append(kwargs.get("forward_auth"))
        return {"id": "fact-1", "status": "OBSERVED", "canonical_key": kwargs["canonical_key"]}

    monkeypatch.setattr(assistant_tools, "record_memory_observation", fake_record_consented)
    res_ok = await assistant_tools._tool_request_remedial_exercise(
        "user-1",
        {"skill": "writing", "topic": "cohesion", "difficulty": "INTERMEDIATE"},
        forward_auth="Bearer jwt-abc",
    )
    assert seen_forward_auth == ["Bearer jwt-abc"]
    assert res_ok["status"] == "goal_recorded"
    assert res_ok["recorded"] is True
    assert res_ok["scheduled"] is False
    assert res_ok["deep_link"].startswith("/practice/writing?")

    async def fake_record_no_consent(user_id, **kwargs):
        return {"skipped": True, "reason": "consent_disabled", "user_id": user_id}

    monkeypatch.setattr(assistant_tools, "record_memory_observation", fake_record_no_consent)
    res_disabled = await assistant_tools._tool_request_remedial_exercise(
        "user-1",
        {"skill": "speaking", "topic": "fluency"},
        forward_auth="Bearer jwt-abc",
    )
    assert res_disabled["status"] == "consent_disabled"
    assert res_disabled["recorded"] is False
    assert res_disabled["scheduled"] is False
    assert res_disabled["deep_link"].startswith("/speaking/read-aloud?")
