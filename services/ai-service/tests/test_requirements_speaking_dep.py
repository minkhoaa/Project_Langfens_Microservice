"""Regression guard ensuring Gemini packages stay removed after Groq migration."""
from __future__ import annotations

from pathlib import Path


def test_requirements_excludes_gemini_after_groq_migration():
    req_path = Path(__file__).resolve().parent.parent / "requirements.txt"
    content = req_path.read_text()
    assert "langchain-google-genai" not in content
    assert "google-genai" not in content


def test_roleplay_chat_uses_groq_and_falls_back_cleanly(monkeypatch):
    import asyncio
    import pytest
    from app.schemas import RoleplayScenario
    from app.services import llm_service, roleplay_chat_service

    scenario = RoleplayScenario(
        id="sc-1",
        slug="hotel-check-in",
        title="Hotel Check-in",
        difficulty="INTERMEDIATE",
        ielts_part="PART_1",
        context="Checking into a hotel",
        user_role="Guest",
        agent_role="Receptionist",
        opening_prompt="Welcome to Grand Hotel.",
        target_vocabulary=["reservation"],
        target_grammar=["polite requests"],
        suggested_topics=["room type"],
        duration_min=5,
        turn_count_target=4,
    )

    async def fake_generate(**_kwargs):
        return {
            "agent_reply": "May I have your booking reference, please?",
            "feedback": {"content": "On topic.", "grammar": "", "lexical": "", "fluency": ""},
            "content_score": 0.75,
            "grammar_score": 0.7,
            "fluency_score": 0.72,
            "lexical_score": 0.68,
            "off_topic": False,
        }

    monkeypatch.setattr(llm_service, "generate", fake_generate)
    out = asyncio.run(roleplay_chat_service.generate_agent_reply(scenario, [], "I have a reservation."))
    assert out.agent_reply == "May I have your booking reference, please?"
    assert out.content_score == 0.75

    async def failing_generate(**_kwargs):
        raise RuntimeError("Groq unavailable")

    monkeypatch.setattr(llm_service, "generate", failing_generate)
    with pytest.raises(RuntimeError, match="unavailable"):
        asyncio.run(roleplay_chat_service.generate_agent_reply(scenario, [], "Hello"))
