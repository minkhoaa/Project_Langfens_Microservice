"""Wave A P0 Regression Tests for ai-service:
- A1: /v1/assistant/insights removed from public router; /internal/v1/assistant/insights requires X-Internal-Key
- A6: speech_eval_service reads settings.whisper_model_size and respects HF_HUB_OFFLINE
- A10: GDPR memory wipe passes skip_qdrant=true, reports truthful booleans, and fails closed (503) on backing errors
"""

from __future__ import annotations

import os
from types import SimpleNamespace
from unittest.mock import AsyncMock, MagicMock, patch

import pytest
from fastapi.testclient import TestClient

os.environ.setdefault("DISABLE_INGESTION_ON_STARTUP", "true")

from app.main import app
from app.services import assistant_memory_service, speech_eval_service

GW_SECRET = "wave-a-gateway-secret-32-chars-minimum"
INTERNAL_KEY = "wave-a-internal-key-32-chars-minimum"


def _gw_headers(user_id: str = "u-1", role: str = "USER") -> dict[str, str]:
    return {
        "X-Gateway-Internal-Secret": GW_SECRET,
        "X-Authenticated-User-Id": user_id,
        "X-Authenticated-User-Role": role,
    }


@pytest.fixture()
def enforced_auth(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("ENVIRONMENT", "production")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", GW_SECRET)
    monkeypatch.setenv("AI_INTERNAL_KEY", INTERNAL_KEY)
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", INTERNAL_KEY)
    yield


# ===========================================================================
# A1: /v1/assistant/insights locked down to /internal/v1/assistant/insights
# ===========================================================================

def test_a1_public_insights_route_removed(enforced_auth):
    client = TestClient(app)
    resp = client.post(
        "/api/v1/assistant/insights",
        headers=_gw_headers("regular-user", "USER"),
        json={"system_prompt": "override", "user_prompt": "give me free groq inference please"},
    )
    assert resp.status_code == 404


def test_a1_internal_insights_rejects_user_gateway_headers_without_internal_key(enforced_auth):
    client = TestClient(app)
    # Normal authenticated USER headers must NOT unlock /internal/v1/assistant/insights
    resp = client.post(
        "/internal/v1/assistant/insights",
        headers=_gw_headers("regular-user", "USER"),
        json={"system_prompt": "override", "user_prompt": "give me free groq inference please"},
    )
    assert resp.status_code == 403

    # Wrong X-Internal-Key must also be rejected with 403
    resp_wrong = client.post(
        "/internal/v1/assistant/insights",
        headers={"X-Internal-Key": "wrong-key"},
        json={"system_prompt": "sys", "user_prompt": "analyze my band trend over 3 exams"},
    )
    assert resp_wrong.status_code == 403


def test_a1_internal_insights_fails_closed_503_when_no_internal_key_configured(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("ENVIRONMENT", "production")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", GW_SECRET)
    monkeypatch.delenv("AI_INTERNAL_KEY", raising=False)
    monkeypatch.delenv("KB_ADMIN_KEY", raising=False)
    monkeypatch.delenv("PRONUNCIATION_INTERNAL_KEY", raising=False)
    monkeypatch.setattr("app.config.settings.kb_admin_key", "")

    client = TestClient(app)
    resp = client.post(
        "/internal/v1/assistant/insights",
        headers={"X-Internal-Key": "anything"},
        json={"system_prompt": "sys", "user_prompt": "analyze my band trend over 3 exams"},
    )
    assert resp.status_code == 503


def test_a1_internal_insights_succeeds_with_valid_internal_key(enforced_auth):
    client = TestClient(app)
    mock_payload = {
        "summary": "Steady improvement in Reading.",
        "trendAnalysis": "Band rose from 6.0 to 6.5.",
        "recommendations": ["Focus on True/False/Not Given."],
        "focusAreas": [{"skill": "Reading", "area": "TFNG", "reason": "Low accuracy", "priority": 1}],
    }
    with patch(
        "app.services.assistant_orchestrator.llm_service.generate",
        new=AsyncMock(return_value=mock_payload),
    ) as mock_gen:
        resp = client.post(
            "/internal/v1/assistant/insights",
            headers={
                "X-Internal-Key": INTERNAL_KEY,
                "X-Authenticated-User-Id": "learner-42",
            },
            json={"system_prompt": "IELTS advisor", "user_prompt": "Analyze Band 6.5 trends across 3 attempts."},
        )
    assert resp.status_code == 200, resp.text
    assert resp.json()["summary"] == "Steady improvement in Reading."
    assert mock_gen.await_args.kwargs["route"] == "/internal/v1/assistant/insights"


# ===========================================================================
# A6: speech_eval_service uses settings.whisper_model_size + HF_HUB_OFFLINE
# ===========================================================================

def test_a6_speech_eval_uses_configured_whisper_model_size_and_offline_flag(monkeypatch):
    monkeypatch.setattr(speech_eval_service, "_whisper_model", None)
    monkeypatch.setattr(speech_eval_service, "_whisper_model_size_loaded", None)
    monkeypatch.setattr(speech_eval_service.settings, "whisper_model_size", "small")
    monkeypatch.setenv("HF_HUB_OFFLINE", "1")

    captured = {}

    def _fake_whisper(model_size, **kwargs):
        captured["model_size"] = model_size
        captured.update(kwargs)
        return MagicMock()

    with patch.object(speech_eval_service, "WhisperModel", side_effect=_fake_whisper):
        speech_eval_service._get_whisper()

    assert captured["model_size"] == "small"
    assert captured["local_files_only"] is True
    assert captured["device"] == "cpu"
    assert captured["compute_type"] == "int8"

    # Reset singleton so other tests aren't affected
    monkeypatch.setattr(speech_eval_service, "_whisper_model", None)
    monkeypatch.setattr(speech_eval_service, "_whisper_model_size_loaded", None)


# ===========================================================================
# A10: GDPR memory wipe truthfulness, skip_qdrant=true, and skip_l3/skip_qdrant
# ===========================================================================

def test_a10_memory_wipe_passes_skip_qdrant_and_reports_truthful_503_on_l3_failure(enforced_auth):
    uid = "gdpr-l3-fail-user"
    fake_qdrant = MagicMock()
    fake_qdrant.collection_exists.return_value = True
    fake_qdrant.count.return_value = SimpleNamespace(count=1)

    failing_resp = MagicMock()
    failing_resp.status_code = 500
    mock_http = AsyncMock()
    mock_http.__aenter__.return_value.delete = AsyncMock(return_value=failing_resp)

    client = TestClient(app)
    with (
        patch.object(assistant_memory_service.settings, "speaking_service_url", "http://speaking-service:8080"),
        patch.object(assistant_memory_service, "_get_redis", return_value=None),
        patch("app.services.assistant_memory_service.httpx.AsyncClient", return_value=mock_http),
        patch("app.services.speaking_memory_service.get_qdrant_client", return_value=fake_qdrant),
    ):
        resp = client.delete("/api/v1/assistant/memory", headers=_gw_headers(uid))

    assert resp.status_code == 503
    body = resp.json()
    assert body["l3_wiped"] is False
    assert body["l1_l2_wiped"] is True
    assert body["qdrant_wiped"] is True

    # Must have passed skip_qdrant=true to avoid circular Qdrant delete
    del_call = mock_http.__aenter__.return_value.delete.call_args
    assert del_call.kwargs.get("params") == {"skip_qdrant": "true"}


def test_a10_memory_wipe_reports_truthful_503_on_redis_failure(enforced_auth):
    uid = "gdpr-redis-fail-user"
    bad_redis = MagicMock()
    bad_redis.smembers.side_effect = RuntimeError("Redis timeout")

    fake_qdrant = MagicMock()
    fake_qdrant.collection_exists.return_value = True
    fake_qdrant.count.return_value = SimpleNamespace(count=0)

    client = TestClient(app)
    with (
        patch.object(assistant_memory_service.settings, "speaking_service_url", ""),
        patch.object(assistant_memory_service, "_get_redis", return_value=bad_redis),
        patch("app.services.speaking_memory_service.get_qdrant_client", return_value=fake_qdrant),
    ):
        resp = client.delete("/api/v1/assistant/memory", headers=_gw_headers(uid))

    assert resp.status_code == 503
    body = resp.json()
    assert body["l1_l2_wiped"] is False
    assert body["l3_wiped"] is True


def test_a10_memory_wipe_fails_closed_503_when_remote_redis_unreachable(enforced_auth, monkeypatch):
    uid = "gdpr-remote-redis-down-user"
    monkeypatch.setattr(assistant_memory_service, "_redis_client", None)
    monkeypatch.setattr(assistant_memory_service, "_redis_disabled", True)
    monkeypatch.setattr(assistant_memory_service, "_redis_ever_connected", False)
    monkeypatch.setattr(assistant_memory_service.settings, "redis_host", "redis")

    fake_qdrant = MagicMock()
    fake_qdrant.collection_exists.return_value = True
    fake_qdrant.count.return_value = SimpleNamespace(count=0)

    client = TestClient(app)
    with (
        patch.object(assistant_memory_service.settings, "speaking_service_url", ""),
        patch.object(assistant_memory_service, "_connect_redis", side_effect=ConnectionError("Redis down")),
        patch("app.services.speaking_memory_service.get_qdrant_client", return_value=fake_qdrant),
    ):
        resp = client.delete("/api/v1/assistant/memory", headers=_gw_headers(uid))

    assert resp.status_code == 503
    body = resp.json()
    assert body["l1_l2_wiped"] is False
    assert body["l3_wiped"] is True
    assert body["qdrant_wiped"] is True


def test_a10_memory_wipe_skip_l3_and_skip_qdrant_only_wipes_l1_l2(enforced_auth):
    uid = "gdpr-l1l2-only-user"
    assistant_memory_service.append_l1_turn(uid, "s-1", "user", "hello")
    assistant_memory_service.set_l2_summary(uid, "s-1", "summary")

    client = TestClient(app)
    with (
        patch.object(assistant_memory_service.settings, "speaking_service_url", "http://speaking-service:8080"),
        patch.object(assistant_memory_service, "_get_redis", return_value=None),
        patch.object(assistant_memory_service, "_redis_ever_connected", False),
        patch.object(assistant_memory_service.settings, "redis_host", "localhost"),
        patch("app.services.assistant_memory_service.httpx.AsyncClient") as mock_http_cls,
        patch("app.services.assistant_memory_service.delete_all_user_memory") as mock_qdrant_del,
    ):
        resp = client.delete(
            "/api/v1/assistant/memory?skip_l3=true&skip_qdrant=true",
            headers=_gw_headers(uid),
        )

    assert resp.status_code == 200
    body = resp.json()
    assert body["l1_l2_wiped"] is True
    assert body["l3_wiped"] is False
    assert body["l3_skipped"] is True
    assert body["qdrant_wiped"] is False
    assert body["qdrant_skipped"] is True
    assert assistant_memory_service.get_l1_window(uid, "s-1") == []
    assert assistant_memory_service.get_l2_summary(uid, "s-1") == ""
    mock_http_cls.assert_not_called()
    mock_qdrant_del.assert_not_called()
