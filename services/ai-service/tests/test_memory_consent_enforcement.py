"""Regression tests for F02: Long-term AI Memory Consent (`ConsentAiMemory`) enforcement.

Verifies that disabling `ConsentAiMemory` in `auth-service` blocks L3 memory writes across
both the remote `speaking-service` path and the in-process fallback store, and that
enforced/production environments fail closed when `auth-service` is unreachable.
"""

from __future__ import annotations

import os
from unittest.mock import AsyncMock, MagicMock, patch

import pytest

os.environ.setdefault("DISABLE_INGESTION_ON_STARTUP", "true")

from app.services import assistant_memory_service, assistant_orchestrator


def _mock_http_response(status_code: int, payload: dict) -> MagicMock:
    resp = MagicMock()
    resp.status_code = status_code
    resp.json.return_value = payload
    return resp


@pytest.mark.asyncio
async def test_consent_false_blocks_both_remote_and_local_l3_writes(monkeypatch):
    uid = "consent-opt-out-user"
    assistant_memory_service._l3_fallback_store.pop(uid, None)
    monkeypatch.setattr(assistant_memory_service.settings, "auth_service_url", "http://auth-service:8080")
    monkeypatch.setattr(assistant_memory_service.settings, "speaking_service_url", "http://speaking-service:8080")
    monkeypatch.setattr(assistant_memory_service.settings, "gateway_internal_auth_secret", "shared-secret-32-chars-minimum!!")

    mock_http = AsyncMock()
    mock_http.__aenter__.return_value.get = AsyncMock(
        return_value=_mock_http_response(200, {"userId": uid, "consentAiMemory": False})
    )
    mock_http.__aenter__.return_value.post = AsyncMock()

    with patch("app.services.assistant_memory_service.httpx.AsyncClient", return_value=mock_http):
        out = await assistant_memory_service.record_memory_observation(
            uid,
            skill="speaking",
            topic="final consonants",
            fact_type="weakness",
            canonical_key="speaking.final_t",
            summary="Drops final /t/ in past tense.",
            session_id="sess-1",
        )

    assert out["skipped"] is True
    assert out["reason"] == "consent_disabled"
    mock_http.__aenter__.return_value.post.assert_not_awaited()
    assert assistant_memory_service._l3_fallback_store.get(uid, []) == []


@pytest.mark.asyncio
async def test_consent_true_allows_l3_recording(monkeypatch):
    uid = "consent-opt-in-user"
    assistant_memory_service._l3_fallback_store.pop(uid, None)
    monkeypatch.setattr(assistant_memory_service.settings, "auth_service_url", "http://auth-service:8080")
    monkeypatch.setattr(assistant_memory_service.settings, "speaking_service_url", "")
    monkeypatch.setattr(assistant_memory_service.settings, "gateway_internal_auth_secret", "shared-secret-32-chars-minimum!!")

    mock_http = AsyncMock()
    mock_http.__aenter__.return_value.get = AsyncMock(
        return_value=_mock_http_response(200, {"userId": uid, "consentAiMemory": True})
    )

    with patch("app.services.assistant_memory_service.httpx.AsyncClient", return_value=mock_http):
        out = await assistant_memory_service.record_memory_observation(
            uid,
            skill="speaking",
            topic="word stress",
            fact_type="weakness",
            canonical_key="speaking.word_stress",
            summary="Misplaces primary stress on multi-syllable words.",
            session_id="sess-2",
        )

    assert out.get("skipped") is not True
    assert out["canonical_key"] == "speaking.word_stress"
    assert len(assistant_memory_service._l3_fallback_store.get(uid, [])) == 1
    assistant_memory_service._l3_fallback_store.pop(uid, None)


@pytest.mark.asyncio
async def test_consent_unreachable_fails_closed_when_gateway_auth_required(monkeypatch):
    uid = "consent-fail-closed-user"
    assistant_memory_service._l3_fallback_store.pop(uid, None)
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("ENVIRONMENT", "production")
    monkeypatch.setattr(assistant_memory_service.settings, "auth_service_url", "http://auth-service:8080")
    monkeypatch.setattr(assistant_memory_service.settings, "speaking_service_url", "")
    monkeypatch.setattr(assistant_memory_service.settings, "gateway_internal_auth_secret", "shared-secret-32-chars-minimum!!")

    mock_http = AsyncMock()
    mock_http.__aenter__.return_value.get = AsyncMock(side_effect=ConnectionError("auth-service down"))

    with patch("app.services.assistant_memory_service.httpx.AsyncClient", return_value=mock_http):
        out = await assistant_memory_service.record_memory_observation(
            uid,
            skill="writing",
            topic="cohesion",
            fact_type="weakness",
            canonical_key="writing.cohesion",
            summary="Overuses basic linkers.",
            session_id="sess-3",
        )

    assert out["skipped"] is True
    assert assistant_memory_service._l3_fallback_store.get(uid, []) == []


@pytest.mark.asyncio
async def test_handle_assistant_turn_respects_consent_opt_out(monkeypatch):
    uid = "turn-opt-out-user"
    assistant_memory_service._l3_fallback_store.pop(uid, None)
    monkeypatch.setattr(assistant_orchestrator, "enforce_exam_guard", AsyncMock())
    monkeypatch.setattr(assistant_orchestrator, "get_l1_window", lambda *_a, **_kw: [])
    monkeypatch.setattr(assistant_orchestrator, "get_l2_summary", lambda *_a, **_kw: "")
    monkeypatch.setattr(assistant_orchestrator, "list_memory_facts", AsyncMock(return_value=[]))
    monkeypatch.setattr(assistant_orchestrator, "_retrieve_rag_context", AsyncMock(return_value=("", [])))
    monkeypatch.setattr(assistant_orchestrator, "append_l1_turn", lambda *_a, **_kw: [])
    monkeypatch.setattr(assistant_orchestrator, "_maybe_refresh_l2", AsyncMock(return_value=""))
    monkeypatch.setattr(assistant_memory_service.settings, "auth_service_url", "http://auth-service:8080")
    monkeypatch.setattr(assistant_memory_service.settings, "speaking_service_url", "")
    monkeypatch.setattr(assistant_memory_service.settings, "gateway_internal_auth_secret", "shared-secret-32-chars-minimum!!")

    llm_output = {
        "reply": "Try pronouncing the final /t/ sound clearly in 'worked'.",
        "abstained": False,
        "observed_fact": {
            "skill": "speaking",
            "topic": "final consonants",
            "fact_type": "weakness",
            "canonical_key": "speaking.final_t_optout",
            "summary": "Omitted final /t/.",
        },
    }

    mock_http = AsyncMock()
    mock_http.__aenter__.return_value.get = AsyncMock(
        return_value=_mock_http_response(200, {"userId": uid, "consentAiMemory": False})
    )

    with (
        patch.object(assistant_orchestrator.llm_service, "generate", new=AsyncMock(return_value=llm_output)),
        patch("app.services.assistant_memory_service.httpx.AsyncClient", return_value=mock_http),
    ):
        result = await assistant_orchestrator.handle_assistant_turn(
            user_id=uid,
            message="How do I improve my past tense pronunciation?",
            mode="tutor",
        )

    assert "final /t/" in result["reply"]
    assert assistant_memory_service._l3_fallback_store.get(uid, []) == []
