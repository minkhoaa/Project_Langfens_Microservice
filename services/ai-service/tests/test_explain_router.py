from unittest.mock import AsyncMock, patch

from fastapi.testclient import TestClient

from app.config import settings
from app.main import app


def _gw_headers(user_id: str = "test-user") -> dict[str, str]:
    return {
        "X-Gateway-Internal-Secret": settings.gateway_internal_auth_secret or "test-secret",
        "X-Authenticated-User-Id": user_id,
    }


def _enable_gateway_auth(monkeypatch) -> None:
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", settings.gateway_internal_auth_secret or "test-secret")


def test_reading_explain_item_routes(monkeypatch):
    _enable_gateway_auth(monkeypatch)
    client = TestClient(app)
    payload = {
        "item_id": "r1",
        "passage_text": "The library opens at nine. Members may borrow up to five books.",
        "question": "When does the library open?",
        "question_type": "MCQ",
        "options": ["A) 7am", "B) 9am"],
        "user_answer": "A) 7am",
        "correct_answer": "B) 9am",
    }
    assert client.post("/api/v1/reading/explain-item", json=payload).status_code == 401
    with patch(
        "app.services.reading_feedback_service.llm_service.generate",
        new=AsyncMock(return_value={
            "explanation": "The passage says the library opens at nine.",
            "passage_quote": "The library opens at nine.",
            "distractor_analysis": "A) 7am is wrong.",
            "suggestions": ["Re-read paragraph 1."],
        }),
    ):
        resp = client.post("/api/v1/reading/explain-item", json=payload, headers=_gw_headers())
    assert resp.status_code == 200, resp.text
    body = resp.json()
    assert body["domain"] == "reading"
    assert body["overall_band"] is None
    assert body["raw_llm_json"] == ""
    assert body["criteria"][0]["name"] == "comprehension"
    assert body["criteria"][0]["band"] == 0.0
    assert "A) 7am is wrong." in body["criteria"][0]["comment"]
    assert body["evidence"][0]["id"] == "passage-quote"


def test_listening_explain_item_routes():
    client = TestClient(app)
    payload = {
        "item_id": "l1",
        "transcript": "Librarian: The library closes at six.",
        "question": "When does it close?",
        "question_type": "MCQ",
        "options": ["A) 5pm", "B) 6pm"],
        "user_answer": "A) 5pm",
        "correct_answer": "B) 6pm",
        "section": 1,
    }
    with patch(
        "app.services.listening_feedback_service.search_service.search",
        new=AsyncMock(return_value=[]),
    ), patch(
        "app.services.listening_feedback_service.llm_service.generate",
        new=AsyncMock(return_value={
            "explanation": "The speaker states it closes at six.",
            "transcript_quote": "The library closes at six.",
            "skill_tags": ["detail"],
            "suggestions": ["Listen for numbers."],
        }),
    ):
        resp = client.post("/api/v1/listening/explain-item", json=payload, headers=_gw_headers())
    assert resp.status_code == 200, resp.text
    body = resp.json()
    assert body["domain"] == "listening"
    assert body["overall_band"] is None
    assert body["raw_llm_json"] == ""
    assert body["criteria"][0]["name"] == "comprehension"
    assert body["criteria"][0]["band"] == 0.0
    assert body["evidence"][0]["id"] == "transcript-quote"


def test_practice_stub_routes_removed():
    client = TestClient(app)
    assert client.get("/api/practice/hello", headers=_gw_headers()).status_code == 404
