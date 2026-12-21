from unittest.mock import AsyncMock

import pytest
from fastapi import FastAPI
from fastapi.testclient import TestClient

from app.routers import health, speaking
from app.schemas import RoleplayLLMOutput, RoleplayScenario
from app.services import roleplay_session_service as sessions

PREFIX = "/api/v1/speaking/roleplay"
OWNER = {"X-Authenticated-User-Id": "user-a", "X-Gateway-Internal-Secret": "test-secret"}
START = {"scenario_slug": "cafe"}


@pytest.fixture
def client(monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", "test-secret")
    monkeypatch.delenv("ENVIRONMENT", raising=False)
    monkeypatch.setattr(sessions, "_connect_redis", lambda: None)
    monkeypatch.setattr(sessions, "_memory_sessions", {})
    monkeypatch.setattr(speaking, "ensure_speaking_memory_collection", lambda: None)
    monkeypatch.setattr(speaking, "get_scenario_by_slug", lambda slug: RoleplayScenario(
        id="cafe", slug=slug, title="Café", difficulty="BEGINNER", ielts_part="SITUATIONAL",
        context="Order a drink", user_role="Customer", agent_role="Barista", opening_prompt="Hi!",
        duration_min=5, target_vocabulary=["tea"],
    ))
    monkeypatch.setattr(speaking, "generate_agent_reply", AsyncMock(return_value=RoleplayLLMOutput(agent_reply="OK")))
    app = FastAPI()
    app.include_router(speaking.router, prefix="/api")
    app.include_router(health.router, prefix="/api")
    return TestClient(app)


@pytest.mark.parametrize(("path", "payload"), [
    ("start", START),
    ("turn", {"session_id": "s", "utterance": "hi"}),
    ("turn-with-speech", {"session_id": "s", "text": "hi"}),
    ("turn-local", {"session_id": "s", "text": "hi"}),
])
def test_json_routes_require_gateway_identity_and_reject_mismatch(client, path, payload):
    assert client.post(f"{PREFIX}/{path}", json=payload).status_code == 401
    response = client.post(f"{PREFIX}/{path}", headers=OWNER, json={**payload, "user_id": "user-b"})
    assert response.status_code == 403
    assert response.json()["detail"] == "User ID mismatch with authenticated identity"


def test_audio_rejects_missing_or_mismatched_identity(client):
    form = {"session_id": "s", "user_id": "user-b"}
    audio = {"audio": ("turn.wav", b"not transcribed", "audio/wav")}
    assert client.post(f"{PREFIX}/turn-audio", data=form, files=audio).status_code == 401
    assert client.post(f"{PREFIX}/turn-audio", data=form, files=audio, headers=OWNER).status_code == 403


@pytest.mark.parametrize("secret", [None, b"incorrect", b"s\xebcret"])
def test_gateway_secret_is_required_and_checked(client, secret):
    headers = [(b"X-Authenticated-User-Id", b"user-a")]
    if secret is not None:
        headers.append((b"X-Gateway-Internal-Secret", secret))
    assert client.post(f"{PREFIX}/start", headers=headers, json=START).status_code == 403


def test_trusted_identity_binds_session_and_blocks_other_users(client):
    response = client.post(f"{PREFIX}/start", headers=OWNER, json=START)
    assert response.status_code == 200, response.text
    assert response.json()["user_id"] == "user-a"
    session_id = response.json()["session_id"]
    assert sessions.get_session(session_id)["user_id"] == "user-a"

    other = {**OWNER, "X-Authenticated-User-Id": "user-b"}
    turn = {"session_id": session_id, "utterance": "A tea please"}
    assert client.post(f"{PREFIX}/turn", headers=other, json=turn).status_code == 403
    assert client.post(f"{PREFIX}/turn-audio", headers=other, data={"session_id": session_id},
                       files={"audio": ("turn.wav", b"not transcribed", "audio/wav")}).status_code == 403
    assert len(sessions.get_session(session_id)["turns"]) == 1
    assert client.post(f"{PREFIX}/turn", headers=OWNER, json=turn).status_code == 200


def test_production_requires_gateway_but_direct_dev_can_claim_nonblank_identity(client, monkeypatch):
    monkeypatch.delenv("REQUIRE_GATEWAY_AUTH")
    monkeypatch.setenv("ENVIRONMENT", "Production")
    assert client.post(f"{PREFIX}/start", json={**START, "user_id": "dev"}).status_code == 401
    monkeypatch.setenv("ENVIRONMENT", "development")
    monkeypatch.setattr("app.config.settings.require_gateway_auth", False)
    assert client.post(f"{PREFIX}/start", json={**START, "user_id": " "}).status_code == 422
    assert client.post(f"{PREFIX}/start", json={**START, "user_id": "dev"}).json()["user_id"] == "dev"


def test_public_health_does_not_depend_on_model_or_storage(client):
    assert client.get("/api/health").json() == {"status": "ok"}


def test_turn_audio_rejects_empty_transcript_with_422(client, monkeypatch):
    session_id = client.post(f"{PREFIX}/start", headers=OWNER, json=START).json()["session_id"]
    monkeypatch.setattr(speaking, "transcribe_audio", lambda *_args, **_kwargs: "")
    resp = client.post(
        f"{PREFIX}/turn-audio",
        headers=OWNER,
        data={"session_id": session_id},
        files={"audio": ("silent.wav", b"RIFF0000WAVE", "audio/wav")},
    )
    assert resp.status_code == 422
    assert "empty transcript" in resp.json()["detail"].lower()


def test_turn_audio_scorer_failure_returns_none_not_fake_score(client, monkeypatch):
    session_id = client.post(f"{PREFIX}/start", headers=OWNER, json=START).json()["session_id"]
    monkeypatch.setattr(speaking, "transcribe_audio", lambda *_args, **_kwargs: "I would like a green tea please.")
    monkeypatch.setattr(speaking, "compute_score", lambda *_args, **_kwargs: (_ for _ in ()).throw(RuntimeError("scorer down")))
    resp = client.post(
        f"{PREFIX}/turn-audio",
        headers=OWNER,
        data={"session_id": session_id},
        files={"audio": ("turn.wav", b"RIFF0000WAVE", "audio/wav")},
    )
    assert resp.status_code == 200, resp.text
    body = resp.json()
    assert body["pronunciation_score"] is None
    assert body["pronunciation_mode"] == "none"
    assert body["transcript"] == "I would like a green tea please."
