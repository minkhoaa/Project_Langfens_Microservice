"""C16/C18–C21: deterministic regression coverage for KB, grammar and voice.

All tests use in-process HTTP/WebSocket clients, local in-memory data or inert
provider results. No external inference, shared Qdrant, or TTS engine is used.
"""

import json
from unittest.mock import AsyncMock

import pytest
from fastapi import FastAPI, WebSocketDisconnect
from fastapi.testclient import TestClient

from app.config import settings
from app.routers import grammar, ws_voice
from app.services import assistant_tts, grammar_service


@pytest.fixture
def grammar_client():
    test_app = FastAPI()
    test_app.include_router(grammar.router, prefix="/api")
    return TestClient(test_app)


@pytest.fixture
def voice_client(monkeypatch):
    test_app = FastAPI()
    test_app.include_router(ws_voice.router)
    monkeypatch.setenv("ENVIRONMENT", "development")
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "true")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", "synthetic-regression-only")
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", "synthetic-regression-only")
    return TestClient(test_app)


@pytest.mark.parametrize(
    ("essay", "error", "incorrect_replacement", "valid_replacement", "expected"),
    [
        (
            "The survey explains why do residents avoid the square at night.",
            "why do", "why residents", "why",
            "The survey explains why residents avoid the square at night.",
        ),
        ("Local residents thinks differently.", "thinks", "residents think", "think",
         "Local residents think differently."),
        ("Students should engages actively.", "engages", "engage actively", "engage",
         "Students should engage actively."),
    ],
)
def test_grammar_detection_rejects_new_boundary_duplicates_preserves_good_edits(
    grammar_client, monkeypatch, essay, error, incorrect_replacement, valid_replacement, expected,
):
    invalid = {"error_text": error, "context": essay, "correct_form": incorrect_replacement}
    valid = {**invalid, "correct_form": valid_replacement}
    generate = AsyncMock(side_effect=[
        {"errors": [invalid]},
        {"errors": [invalid, valid]},
    ])
    monkeypatch.setattr(grammar_service.llm_service, "generate", generate)
    path = "/api/v1/grammar/detect"

    # Do not turn a malformed proposed correction into a false "clean" result.
    invalid_response = grammar_client.post(path, json={"essay": essay})
    assert invalid_response.status_code == 502
    response = grammar_client.post(path, json={"essay": essay})
    assert response.status_code == 200
    errors = response.json()["errors"]
    assert len(errors) == 1
    edit = errors[0]
    assert edit["correct_form"] == valid_replacement
    assert essay[:edit["span_start"]] + edit["correct_form"] + essay[edit["span_end"]:] == expected
    assert generate.await_count == 2


def test_grammar_boundary_check_keeps_valid_repeated_auxiliaries(grammar_client, monkeypatch):
    essay = "Before the appointment, she has had breakfast."
    monkeypatch.setattr(grammar_service.llm_service, "generate", AsyncMock(return_value={
        "errors": [{"error_text": "has", "context": essay, "correct_form": "had"}],
    }))
    response = grammar_client.post("/api/v1/grammar/detect", json={"essay": essay})
    assert response.status_code == 200
    edit, = response.json()["errors"]
    assert essay[:edit["span_start"]] + edit["correct_form"] + essay[edit["span_end"]:] == (
        "Before the appointment, she had had breakfast."
    )


def test_grammar_explain_rejects_duplicate_override_of_valid_detect_edit(grammar_client, monkeypatch):
    essay = "The survey explains why do residents avoid the square at night."
    monkeypatch.setattr(grammar_service.search_service, "search", AsyncMock(return_value=[]))
    bad = {
        "explanation": "Use embedded question word order.",
        "rule_description": "Indirect questions",
        "category": "word-order",
        "examples": [],
        "correct_form": "why residents",
    }
    monkeypatch.setattr(grammar_service.llm_service, "generate", AsyncMock(side_effect=[
        bad, {**bad, "correct_form": "why"},
    ]))
    request = {"error_text": "why do", "context": essay, "correct_form": "why"}
    invalid = grammar_client.post("/api/v1/grammar/explain", json=request)
    assert invalid.status_code == 502
    good = grammar_client.post("/api/v1/grammar/explain", json=request)
    assert good.status_code == 200
    assert good.json()["correct_form"] == "why"


def test_grammar_batch_uses_same_replacement_guard_and_keeps_other_case(grammar_client, monkeypatch):
    essay = "The survey explains why do residents avoid the square at night."
    bad = {"error_text": "why do", "context": essay, "correct_form": "why residents"}
    good = {"error_text": "go", "context": "He go home.", "correct_form": "goes"}
    monkeypatch.setattr(grammar_service.llm_service, "generate", AsyncMock(side_effect=[
        {"cases": [{"case_id": "bad", "errors": [bad]}, {"case_id": "good", "errors": [good]}]},
        {"errors": [bad]},
    ]))
    response = grammar_client.post("/api/v1/grammar/batch-detect", json={"items": [
        {"case_id": "bad", "essay": essay},
        {"case_id": "good", "essay": "He go home."},
    ]})
    assert response.status_code == 200
    data = response.json()
    assert data["failed_count"] == 1
    assert [(item["case_id"], item["status"]) for item in data["items"]] == [
        ("bad", "failed"), ("good", "ok"),
    ]
    assert data["items"][1]["errors"][0]["correct_form"] == "goes"


@pytest.mark.parametrize("environment,required_flag", [("development", "true"), ("production", "false")])
@pytest.mark.parametrize("unconfigured_secret", ["", "   "])
def test_ws_required_auth_fails_closed_if_secret_unconfigured(
    voice_client, monkeypatch, environment, required_flag, unconfigured_secret,
):
    monkeypatch.setenv("ENVIRONMENT", environment)
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", required_flag)
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", unconfigured_secret)
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", unconfigured_secret)
    with pytest.raises(WebSocketDisconnect) as exc:
        with voice_client.websocket_connect("/ws/assistant/voice", headers={
            "x-authenticated-user-id": "synthetic-regression-user",
        }):
            pytest.fail("Socket was accepted despite required authentication being unconfigured")
    assert exc.value.code == 1008


def _voice_headers():
    return {
        "x-authenticated-user-id": "synthetic-regression-user",
        "x-gateway-internal-secret": "synthetic-regression-only",
    }


def test_ws_valid_configuration_maintains_session_reset(voice_client):
    with voice_client.websocket_connect("/ws/assistant/voice", headers=_voice_headers()) as ws:
        assert ws.receive_json()["type"] == "ready"
        ws.send_json({"type": "config", "session_id": "old", "mode": "roleplay"})
        assert ws.receive_json()["session_id"] == "old"
        ws.send_json({"type": "config", "session_id": None})
        assert ws.receive_json() == {"type": "configured", "session_id": None, "mode": "roleplay"}


def test_ws_dev_query_identity_stays_available_when_auth_optional(voice_client, monkeypatch):
    monkeypatch.setenv("REQUIRE_GATEWAY_AUTH", "false")
    monkeypatch.setenv("GATEWAY_INTERNAL_AUTH_SECRET", "")
    monkeypatch.setattr(settings, "gateway_internal_auth_secret", "")
    with voice_client.websocket_connect("/ws/assistant/voice?user_id=synthetic-dev-user") as ws:
        assert ws.receive_json()["type"] == "ready"


@pytest.mark.parametrize("frame", ["{malformed", "null", "[]", "1", "true", '"text"'])
def test_ws_invalid_json_control_frame_keeps_connection_usable(voice_client, frame):
    with voice_client.websocket_connect("/ws/assistant/voice", headers=_voice_headers()) as ws:
        assert ws.receive_json()["type"] == "ready"
        ws.send_text(frame)
        event = ws.receive_json()
        assert event["type"] == "error" and event["code"] == "INVALID_JSON"
        ws.send_json({"type": "config", "mode": "roleplay", "session_id": "valid"})
        assert ws.receive_json() == {"type": "configured", "mode": "roleplay", "session_id": "valid"}


@pytest.mark.parametrize("engines,final_engine", [
    (["espeak_ng", "pcm16_fallback"], "pcm16_fallback"),
    (["pcm16_fallback", "onnx_tts"], "pcm16_fallback"),
    (["onnx_tts", "espeak_ng"], "mixed"),
    (["espeak_ng", "espeak_ng"], "espeak_ng"),
    ([], "empty"),
])
def test_ws_stream_final_engine_reflects_all_chunks_without_changing_order(
    voice_client, monkeypatch, engines, final_engine,
):
    sentence_chunks = [f"Chunk {i}" for i in range(len(engines))]
    seen = []

    def synth(chunk, *, sample_rate):
        assert sample_rate == 16000
        i = len(seen)
        seen.append(chunk)
        # Inert binary test marker, not a generated audio recording.
        return bytes([i + 1, 0]) * 20, engines[i]

    monkeypatch.setattr(ws_voice, "split_text_for_tts", lambda _text: sentence_chunks)
    monkeypatch.setattr(ws_voice, "_synthesize_single_chunk", synth)
    monkeypatch.setattr(ws_voice, "handle_assistant_turn", AsyncMock(return_value={
        "session_id": "session", "mode": "tutor", "reply": "Synthetic reply",
        "abstained": False, "citations": [], "tool_results": [], "pending_action": None,
    }))

    with voice_client.websocket_connect("/ws/assistant/voice", headers=_voice_headers()) as ws:
        assert ws.receive_json()["type"] == "ready"
        ws.send_json({"type": "text", "text": "Test"})
        assert ws.receive_json()["type"] == "reply_text"
        start = ws.receive_json()
        assert start["type"] == "audio_start"
        assert start["chunks"] == len(engines)
        assert start["engine"] == (engines[0] if engines else "empty")
        received = bytearray()
        while True:
            frame = ws.receive()
            if frame.get("bytes") is not None:
                received.extend(frame["bytes"])
            else:
                final = json.loads(frame["text"])
                break
    assert final == {
        "type": "audio_end",
        "engine": final_engine,
        "engines": list(dict.fromkeys(engines)),
        "degraded": final_engine == "pcm16_fallback",
    }
    gap = b"\x00\x00" * int(16000 * 0.09)
    assert received == gap.join(bytes([i + 1, 0]) * 20 for i in range(len(engines)))
    assert seen == sentence_chunks


def test_nonstreaming_tts_reports_fallback_for_any_chunk(monkeypatch):
    monkeypatch.setattr(assistant_tts, "synthesize_speech_chunks", lambda *a, **kw: [
        (b"a", "espeak_ng"), (b"b", "pcm16_fallback"),
    ])
    assert assistant_tts.synthesize_speech("synthetic") == (b"ab", "pcm16_fallback")


def test_grammar_ambiguous_span_cannot_smuggle_duplicated_replacement(grammar_client, monkeypatch):
    essay = "They go home. They go late."
    monkeypatch.setattr(grammar_service.llm_service, "generate", AsyncMock(return_value={
        "errors": [{"error_text": "go", "context": "They go.", "correct_form": "go home"}],
    }))
    response = grammar_client.post("/api/v1/grammar/detect", json={"essay": essay})
    assert response.status_code == 502


def test_grammar_batch_explanation_cannot_reintroduce_invalid_replacement(grammar_client, monkeypatch):
    essay = "The survey explains why do residents avoid the square at night."
    bad = {
        "edit_id": "edit-bad", "explanation": "Indirect question.",
        "rule_description": "Word order", "category": "word-order",
        "examples": [], "correct_form": "why residents",
    }
    good = {**bad, "edit_id": "edit-good", "correct_form": "goes"}
    monkeypatch.setattr(grammar_service.search_service, "search", AsyncMock(return_value=[]))
    monkeypatch.setattr(grammar_service.llm_service, "generate", AsyncMock(side_effect=[
        {"items": [bad, good]}, bad
    ]))
    response = grammar_client.post("/api/v1/grammar/batch-explain", json={"errors": [
        {"edit_id": "edit-bad", "error_text": "why do", "context": essay, "correct_form": "why"},
        {"edit_id": "edit-good", "error_text": "go", "context": "He go home.", "correct_form": "goes"},
    ]})
    assert response.status_code == 200
    data = response.json()
    assert data["failed_count"] == 1
    assert [(item["edit_id"], item["status"]) for item in data["items"]] == [
        ("edit-bad", "failed"), ("edit-good", "ok"),
    ]
    assert data["items"][1]["result"]["correct_form"] == "goes"
