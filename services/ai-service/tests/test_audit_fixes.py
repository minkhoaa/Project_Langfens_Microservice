import time
import pytest
from app.config import settings
from app.services.roleplay_session_service import _memory_sessions, get_session, create_session
from app.schemas import RoleplayLLMOutput, RoleplayScenario
from app.routers import speaking as speaking_router
from fastapi.testclient import TestClient
from app.main import app
from unittest.mock import patch, AsyncMock


def _gw_headers(user_id: str = "user-1") -> dict[str, str]:
    return {
        "X-Gateway-Internal-Secret": settings.gateway_internal_auth_secret or "test-secret",
        "X-Authenticated-User-Id": user_id,
    }


def test_session_fallback_expires_correctly(monkeypatch):
    # Temporarily set TTL to 1 second for testing
    monkeypatch.setattr("app.services.roleplay_session_service.SESSION_TTL_SECONDS", 1)
    # Re-initialize the TTLCache with the new TTL via monkeypatch so it resets after test
    from cachetools import TTLCache
    import app.services.roleplay_session_service as rss
    monkeypatch.setattr(rss, "_memory_sessions", TTLCache(maxsize=10, ttl=1))
    monkeypatch.setattr(rss, "_redis_disabled", True)
    monkeypatch.setattr(rss, "_redis_client", None)

    scenario = RoleplayScenario(
        id="123", slug="test-scenario", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2
    )
    
    session = create_session("user-1", scenario)
    session_id = session["session_id"]
    
    # Should exist immediately
    assert get_session(session_id) is not None
    
    # Wait for TTL to expire
    time.sleep(1.1)
    
    # Should be evicted
    assert get_session(session_id) is None


@pytest.mark.asyncio
async def test_roleplay_works_when_qdrant_unavailable(monkeypatch):
    client = TestClient(app)
    
    # Mock Qdrant to throw an exception
    async def mock_search(*args, **kwargs):
        raise Exception("Qdrant connection refused")
        
    monkeypatch.setattr("app.routers.speaking.search_speaking_memory", mock_search)
    monkeypatch.setattr("app.routers.speaking.get_scenario_by_slug", lambda x: RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2
    ))
    
    # Mock LLM generation so we don't need Ollama running
    async def mock_generate(*args, **kwargs):
        return RoleplayLLMOutput(agent_reply="This is a fallback reply.")
    monkeypatch.setattr("app.routers.speaking.generate_agent_reply", mock_generate)
    
    # Create a session
    from cachetools import TTLCache
    import app.services.roleplay_session_service as rss
    monkeypatch.setattr(rss, "_memory_sessions", TTLCache(maxsize=100, ttl=600))
    monkeypatch.setattr(rss, "_redis_disabled", True)
    monkeypatch.setattr(rss, "_redis_client", None)
    session = rss.create_session("user-1", rss.RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2
    ))
    
    # Make request
    resp = client.post("/api/v1/speaking/roleplay/turn-with-speech", headers=_gw_headers("user-1"), json={
        "session_id": session["session_id"],
        "user_id": "user-1",
        "text": "Hello",
        "errors": [{"word": "hello", "type": "incorrect"}],
        "score": 0.5
    })
    
    # Should succeed despite Qdrant error (isolated failure)
    assert resp.status_code == 200
    data = resp.json()
    assert data["agent_message"]["text"] == "This is a fallback reply."


@pytest.mark.asyncio
async def test_memory_retrieval_uses_new_strategy_error_words(monkeypatch):
    client = TestClient(app)
    
    # Track the query text used
    captured_query = {}
    
    async def mock_search(user_id, query_text, scenario_slug, limit, **kwargs):
        captured_query["text"] = query_text
        return []
        
    monkeypatch.setattr("app.routers.speaking.search_speaking_memory", mock_search)
    monkeypatch.setattr("app.routers.speaking.get_scenario_by_slug", lambda x: RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2
    ))
    
    async def mock_generate(*args, **kwargs):
        return RoleplayLLMOutput(agent_reply="Reply")
    monkeypatch.setattr("app.routers.speaking.generate_agent_reply", mock_generate)
    
    import app.services.roleplay_session_service as rss
    rss._redis_disabled = True
    rss._redis_client = None
    session = rss.create_session("user-1", rss.RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2
    ))
    
    # Make request with specific error words
    client.post("/api/v1/speaking/roleplay/turn-with-speech", headers=_gw_headers("user-1"), json={
        "session_id": session["session_id"],
        "user_id": "user-1",
        "text": "I like to eat aplle",
        "errors": [{"word": "apple", "type": "incorrect"}],
        "score": 0.5
    })
    
    # Ensure memory search used the error word ("apple"), not the full text
    assert captured_query.get("text") == "apple"


@pytest.mark.asyncio
async def test_ollama_roleplay_delegates_to_groq_roleplay_chat_service(monkeypatch):
    from app.schemas import FeedbackDetails
    from app.services import ollama_service, roleplay_chat_service

    scenario = RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2,
    )
    monkeypatch.setattr(
        roleplay_chat_service,
        "generate_agent_reply",
        AsyncMock(return_value=RoleplayLLMOutput(
            agent_reply="Great answer!",
            feedback=FeedbackDetails(content="Try saying 'comfortable' with three syllables."),
        )),
    )

    out = await ollama_service.generate_roleplay_reply(
        utterance="I am comfortable",
        errors=None,
        score=None,
        scenario=scenario,
        history=[],
    )
    assert isinstance(out, RoleplayLLMOutput)
    assert isinstance(out.feedback, FeedbackDetails)
    assert "comfortable" in out.feedback.content


def test_speaking_and_speech_eval_do_not_leak_raw_exception_messages(monkeypatch):
    client = TestClient(app)

    monkeypatch.setattr("app.routers.speaking.get_scenario_by_slug", lambda _slug: RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2,
    ))
    monkeypatch.setattr(
        "app.routers.speaking.ensure_speaking_memory_collection",
        lambda: (_ for _ in ()).throw(RuntimeError("SECRET_QDRANT_TOKEN_123")),
    )
    resp = client.post("/api/v1/speaking/roleplay/start", headers=_gw_headers("u1"), json={"scenario_slug": "test", "user_id": "u1"})
    assert resp.status_code == 503
    assert "SECRET_QDRANT_TOKEN_123" not in resp.text

    monkeypatch.setattr(
        "app.routers.speech_eval.transcribe_audio",
        lambda *_args, **_kwargs: (_ for _ in ()).throw(RuntimeError("SECRET_INTERNAL_PATH_456")),
    )
    resp2 = client.post(
        "/api/v1/speech/evaluate",
        headers=_gw_headers("u1"),
        files={"audio": ("a.wav", b"RIFF0000WAVE", "audio/wav")},
    )
    assert resp2.status_code == 500
    assert "SECRET_INTERNAL_PATH_456" not in resp2.text


def test_turn_with_speech_runtime_error_returns_sanitized_503(monkeypatch):
    client = TestClient(app)
    scenario = RoleplayScenario(
        id="123", slug="test", title="Test", difficulty="BEGINNER",
        ielts_part="SITUATIONAL", context="ctx", user_role="user", agent_role="agent",
        opening_prompt="hello", target_vocabulary=[], target_grammar=[], suggested_topics=[],
        duration_min=1, turn_count_target=2,
    )
    monkeypatch.setattr("app.routers.speaking.get_scenario_by_slug", lambda _slug: scenario)

    async def fail_groq(*_args, **_kwargs):
        raise RuntimeError("GROQ_SECRET_URL_789")

    monkeypatch.setattr("app.routers.speaking.generate_agent_reply", fail_groq)

    import app.services.roleplay_session_service as rss
    rss._redis_disabled = True
    rss._redis_client = None
    session = rss.create_session("user-1", scenario)

    resp = client.post("/api/v1/speaking/roleplay/turn-with-speech", headers=_gw_headers("user-1"), json={
        "session_id": session["session_id"],
        "user_id": "user-1",
        "text": "Hello there",
        "errors": [],
    })
    assert resp.status_code == 503
    assert resp.json()["detail"] == "Roleplay service is temporarily unavailable."
    assert "GROQ_SECRET_URL_789" not in resp.text
