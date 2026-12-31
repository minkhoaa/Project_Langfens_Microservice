"""Targeted regression tests for Roleplay evaluation scope and Assistant tool unwrapping/error guard."""

from __future__ import annotations

from unittest.mock import AsyncMock, patch

import pytest

from app.prompts.assistant_prompt import build_assistant_messages, tool_results_have_error
from app.prompts.roleplay_prompt import build_roleplay_messages
from app.schemas import FeedbackDetails, RoleplayLLMOutput, RoleplayScenario
from app.services import assistant_orchestrator, assistant_tools, groq_service
from app.services.roleplay_chat_service import _enforce_output_caps


def _sample_scenario() -> RoleplayScenario:
    return RoleplayScenario(
        id="sc-1",
        slug="hotel-check-in",
        title="Hotel Check-In",
        difficulty="BEGINNER",
        ielts_part="SITUATIONAL",
        context="Checking in at a hotel front desk.",
        user_role="Hotel guest",
        agent_role="Hotel receptionist",
        opening_prompt="Good evening! Welcome to the Grand Hotel. How may I assist you?",
        target_vocabulary=["reservation", "check in"],
        target_grammar=["Polite requests"],
        suggested_topics=["check-in"],
        duration_min=5,
        turn_count_target=6,
    )


def test_roleplay_prompt_isolates_learner_utterance_and_orders_feedback_before_agent_reply():
    msgs = build_roleplay_messages(
        scenario=_sample_scenario(),
        history=[{"speaker": "agent", "text": "Good evening! May I see your reservation confirmation?"}],
        user_utterance="I want book room for two night.",
        nonce="abc123",
    )
    sys_prompt = msgs[0]["content"]
    latest_user = msgs[-1]["content"]

    assert "<learner_utterance_abc123>" in latest_user
    assert "I want book room for two night." in latest_user
    assert "STRICTLY AND ONLY" in sys_prompt
    assert "NEVER evaluate, quote, critique, or praise words or phrases from agent_reply" in sys_prompt
    assert sys_prompt.index('"feedback":') < sys_prompt.index('"agent_reply":')


def test_roleplay_enforce_output_caps_strips_self_praise_of_agent_reply_words():
    out = RoleplayLLMOutput(
        agent_reply="Certainly! I will gladly accommodate your reservation immediately.",
        feedback=FeedbackDetails(
            grammar="Use 'a room for two nights' instead of 'room for two night'.",
            lexical='Great use of "accommodate" in this context. Try saying "make a reservation" instead of "book room".',
        ),
        content_score=0.7,
        grammar_score=0.45,
        lexical_score=0.5,
        fluency_score=0.6,
    )
    cleaned = _enforce_output_caps(out, user_utterance="I want book room for two night.")
    assert "accommodate" not in cleaned.feedback.lexical
    assert 'Try saying "make a reservation"' in cleaned.feedback.lexical
    assert "two nights" in cleaned.feedback.grammar


def test_groq_unwrap_tool_call_handles_nested_call_tool_shapes():
    name1, args1 = groq_service._unwrap_tool_call(
        "call_tool",
        {"name": "update_study_focus", "arguments": '{"skill": "speaking", "target_band": 7.5}'},
    )
    assert name1 == "update_study_focus"
    assert args1 == {"skill": "speaking", "target_band": 7.5}

    name2, args2 = groq_service._unwrap_tool_call(
        "call_tool",
        {"tool": "lookup_dictionary", "args": {"word": "ubiquitous"}},
    )
    assert name2 == "lookup_dictionary"
    assert args2 == {"word": "ubiquitous"}


@pytest.mark.asyncio
async def test_dispatch_tool_unwraps_call_tool_and_creates_tier2_pending_action():
    res = await assistant_tools.dispatch_tool(
        tool_name="call_tool",
        args={"name": "update_study_focus", "arguments": {"skill": "speaking", "target_band": 7.0}},
        authenticated_user_id="user-42",
        confirmed=False,
    )
    assert "pending_action" in res
    assert res["pending_action"]["tool_name"] == "update_study_focus"
    assert res["pending_action"]["args"]["skill"] == "speaking"


def test_assistant_prompt_adds_strict_error_guard_when_tool_fails():
    failed_results = [{"tool_name": "create_sm2_flashcard", "result": {"created": False, "error": "deck_id required"}}]
    assert tool_results_have_error(failed_results) is True

    msgs, _ = build_assistant_messages(
        mode="tutor",
        user_message="Save a flashcard for ubiquitous",
        l1_history=[],
        tool_results=failed_results,
        allow_tool_calls=False,
    )
    assert "CRITICAL TOOL FAILURE RULE" in msgs[0]["content"]
    assert "MUST NOT claim, imply, or pretend that the action succeeded" in msgs[0]["content"]


@pytest.mark.asyncio
async def test_assistant_orchestrator_does_not_hallucinate_success_when_tool_fails_and_synth_throws(monkeypatch):
    monkeypatch.setattr(assistant_orchestrator, "enforce_exam_guard", AsyncMock())
    monkeypatch.setattr(assistant_orchestrator, "is_ai_memory_consented", AsyncMock(return_value=True))
    monkeypatch.setattr(assistant_orchestrator, "get_l1_window", lambda *_a, **_kw: [])
    monkeypatch.setattr(assistant_orchestrator, "get_l2_summary", lambda *_a, **_kw: "")
    monkeypatch.setattr(assistant_orchestrator, "list_memory_facts", AsyncMock(return_value=[]))
    monkeypatch.setattr(assistant_orchestrator, "_retrieve_rag_context", AsyncMock(return_value=("", [])))
    monkeypatch.setattr(assistant_orchestrator, "append_l1_turn", lambda *_a, **_kw: [])
    monkeypatch.setattr(assistant_orchestrator, "_maybe_refresh_l2", AsyncMock(return_value=""))

    calls = {"n": 0}

    async def fake_generate(**_kwargs):
        calls["n"] += 1
        if calls["n"] == 1:
            return {
                "action": "call_tool",
                "tool_name": "create_sm2_flashcard",
                "tool_args": {"word": "ubiquitous", "meaning": "everywhere"},
                "reply": "Done! I added the flashcard.",
            }
        raise RuntimeError("synthesis timeout")

    with patch.object(assistant_orchestrator.llm_service, "generate", side_effect=fake_generate):
        out = await assistant_orchestrator.handle_assistant_turn(
            user_id="user-42",
            message="Add ubiquitous to my deck",
            mode="tutor",
        )

    assert "could not complete" in out["reply"].lower()
    assert "Done! I added" not in out["reply"]
