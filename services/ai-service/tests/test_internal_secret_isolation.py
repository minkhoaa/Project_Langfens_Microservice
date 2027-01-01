"""SP #5 Regression Tests: Channel-Isolated Internal Secrets in ai-service.

Verifies least-privilege key isolation across all 6 internal channels:
1. GATEWAY_INTERNAL_AUTH_SECRET -> gateway -> ai-service user proxy ONLY
2. AI_INTERNAL_KEY              -> backend S2S -> ai-service ONLY
3. KB_ADMIN_KEY                 -> gateway -> ai-service /api/v1/kb/* ONLY
4. PRONUNCIATION_INTERNAL_KEY   -> speaking -> ai-service pronunciation/grade ONLY
5. INTERNAL_SERVICE_BRIDGE_KEY  -> ai-service -> auth-service & speaking-service ONLY
6. ROLEPLAY_PROVENANCE_SECRET   -> HMAC-SHA256 turn score attestation ONLY
"""

from __future__ import annotations

import os
from unittest.mock import AsyncMock, MagicMock, patch

import pytest
from fastapi.testclient import TestClient

os.environ.setdefault("DISABLE_INGESTION_ON_STARTUP", "true")

from app.config import settings
from app.main import app
from app.routers import speaking as speaking_router
from app.services import assistant_memory_service, assistant_tools

GW_SECRET = "gw-only-secret-32-chars-minimum-01"
AI_KEY = "ai-s2s-only-key-32-chars-minimum-02"
KB_KEY = "kb-admin-only-key-32-chars-min-03"
PRON_KEY = "pron-worker-only-key-32-chars-0004"
BRIDGE_KEY = "service-bridge-only-key-32chars-05"
PROV_SECRET = "roleplay-provenance-only-32char-06"


@pytest.fixture()
def isolated_secrets(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("ENVIRONMENT", "production")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", GW_SECRET)
    monkeypatch.setenv("AI_INTERNAL_KEY", AI_KEY)
    monkeypatch.setenv("KB_ADMIN_KEY", KB_KEY)
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", PRON_KEY)
    monkeypatch.setenv("INTERNAL_SERVICE_BRIDGE_KEY", BRIDGE_KEY)
    monkeypatch.setenv("ROLEPLAY_PROVENANCE_SECRET", PROV_SECRET)
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", GW_SECRET)
    monkeypatch.setattr(settings, "ai_internal_key", AI_KEY)
    monkeypatch.setattr(settings, "kb_admin_key", KB_KEY)
    monkeypatch.setattr(settings, "internal_service_bridge_key", BRIDGE_KEY)
    monkeypatch.setattr(settings, "roleplay_provenance_secret", PROV_SECRET)
    yield


def test_kb_route_accepts_only_kb_admin_key_and_rejects_ai_and_pronunciation_keys(isolated_secrets):
    client = TestClient(app)
    for wrong_key in (AI_KEY, PRON_KEY, GW_SECRET, BRIDGE_KEY):
        resp = client.get("/api/v1/kb/status", headers={"X-Internal-Key": wrong_key})
        assert resp.status_code == 403, f"Key {wrong_key} unexpectedly allowed on /api/v1/kb/status"

    with patch("app.services.ingestion_service.load_manifest", return_value=None), patch(
        "app.services.ingestion_service.live_counts", return_value={}
    ):
        ok = client.get("/api/v1/kb/status", headers={"X-Internal-Key": KB_KEY})
    assert ok.status_code == 200


def test_internal_insights_accepts_only_ai_internal_key(isolated_secrets):
    client = TestClient(app)
    payload = {"system_prompt": "advisor", "user_prompt": "Analyze Band 6.5 trends across 3 exams."}

    for wrong_key in (KB_KEY, PRON_KEY, GW_SECRET, BRIDGE_KEY):
        resp = client.post("/internal/v1/assistant/insights", headers={"X-Internal-Key": wrong_key}, json=payload)
        assert resp.status_code == 403

    resp_gw = client.post(
        "/internal/v1/assistant/insights",
        headers={"X-Gateway-Internal-Secret": GW_SECRET, "X-Authenticated-User-Id": "u-1"},
        json=payload,
    )
    assert resp_gw.status_code == 403

    with patch(
        "app.services.assistant_orchestrator.llm_service.generate",
        new=AsyncMock(return_value={"summary": "ok", "trendAnalysis": "up", "recommendations": [], "focusAreas": []}),
    ):
        ok = client.post(
            "/internal/v1/assistant/insights",
            headers={"X-Internal-Key": AI_KEY, "X-Authenticated-User-Id": "u-1"},
            json=payload,
        )
    assert ok.status_code == 200


def test_standard_s2s_routes_accept_ai_internal_key_and_reject_kb_or_pronunciation_keys(isolated_secrets):
    client = TestClient(app)
    fake_qdrant = MagicMock()
    fake_qdrant.collection_exists.return_value = True
    fake_qdrant.count.return_value = MagicMock(count=0)

    for wrong_key in (KB_KEY, PRON_KEY, BRIDGE_KEY):
        resp = client.delete(
            "/api/v1/speaking/memory",
            headers={"X-Internal-Key": wrong_key, "X-Authenticated-User-Id": "user-1"},
        )
        assert resp.status_code == 403

    with patch("app.services.speaking_memory_service.get_qdrant_client", return_value=fake_qdrant):
        ok = client.delete(
            "/api/v1/speaking/memory",
            headers={"X-Internal-Key": AI_KEY, "X-Authenticated-User-Id": "user-1"},
        )
    assert ok.status_code == 200


def test_pronunciation_route_rejects_gateway_kb_and_ai_keys(isolated_secrets):
    client = TestClient(app)
    for wrong_key in (GW_SECRET, AI_KEY, KB_KEY, BRIDGE_KEY):
        resp = client.post(
            "/api/v1/speaking/grade",
            headers={"X-Pronunciation-Key": wrong_key},
            json={"task": "Describe a book.", "transcript": "I read a book."},
        )
        assert resp.status_code == 401


def test_roleplay_provenance_uses_dedicated_secret_never_gateway_secret(monkeypatch):
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", GW_SECRET)
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", GW_SECRET)
    monkeypatch.delenv("ROLEPLAY_PROVENANCE_SECRET", raising=False)
    monkeypatch.setattr(settings, "roleplay_provenance_secret", "")

    assert speaking_router._sign_roleplay_turn_provenance("u1", "s1", 1, 0.8, 0.8, 0.8, 0.8, False) is None

    monkeypatch.setenv("ROLEPLAY_PROVENANCE_SECRET", PROV_SECRET)
    monkeypatch.setattr(settings, "roleplay_provenance_secret", PROV_SECRET)
    sig = speaking_router._sign_roleplay_turn_provenance("u1", "s1", 1, 0.8, 0.8, 0.8, 0.8, False)
    assert sig is not None and len(sig) == 64


def test_assistant_action_secret_does_not_fall_back_to_gateway_secret(monkeypatch):
    monkeypatch.delenv("ASSISTANT_ACTION_SECRET", raising=False)
    monkeypatch.setattr(settings, "assistant_action_secret", "")
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", GW_SECRET)
    assert assistant_tools._action_secret() != GW_SECRET.encode("utf-8")


def test_outbound_bridge_headers_never_send_gateway_secret(isolated_secrets):
    mem_headers = assistant_memory_service._speaking_internal_headers()
    assert mem_headers == {"X-Service-Bridge-Key": BRIDGE_KEY}
    assert "X-Gateway-Internal-Secret" not in mem_headers

    tool_headers = assistant_tools._service_headers("u-1")
    assert tool_headers.get("X-Service-Bridge-Key") == BRIDGE_KEY
    assert "X-Gateway-Internal-Secret" not in tool_headers
