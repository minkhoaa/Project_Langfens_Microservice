"""Unit tests for /ws/assistant/voice session reset (H07) and intelligible espeak-ng TTS fallback."""

from __future__ import annotations

import os
import shutil
from unittest.mock import AsyncMock, patch

import pytest
from fastapi.testclient import TestClient

os.environ.setdefault("DISABLE_INGESTION_ON_STARTUP", "true")

from app.main import app
from app.services.assistant_tts import _clean_text_for_tts, detect_speech_vad, pcm16_to_wav, synthesize_speech


def test_clean_text_for_tts_strips_markdown_markers():
    cleaned = _clean_text_for_tts("Use **past tense** like *had earned* and `received`.")
    assert "*" not in cleaned
    assert "`" not in cleaned
    assert "past tense" in cleaned and "had earned" in cleaned


def test_synthesize_speech_uses_espeak_ng_when_installed():
    pcm, engine = synthesize_speech("Welcome to Langfens voice practice.", sample_rate=16000)
    assert len(pcm) > 3200
    if shutil.which("espeak-ng") or shutil.which("espeak"):
        assert engine == "espeak_ng"
        vad = detect_speech_vad(pcm, sample_rate=16000)
        assert vad["is_speech"] is True
        wav = pcm16_to_wav(pcm, sample_rate=16000)
        assert wav[:4] == b"RIFF"
    else:
        assert engine == "pcm16_fallback"


def test_ws_voice_config_null_session_id_resets_conversation():
    client = TestClient(app)
    seen_sessions: list[str | None] = []

    async def fake_turn(**kwargs):
        seen_sessions.append(kwargs.get("session_id"))
        sid = kwargs.get("session_id") or f"new-session-{len(seen_sessions)}"
        return {
            "session_id": sid,
            "mode": kwargs.get("mode", "tutor"),
            "reply": "Hello from voice tutor.",
            "abstained": False,
            "citations": [],
            "tool_results": [],
            "pending_action": None,
            "memory_facts_count": 0,
        }

    with patch("app.routers.ws_voice.handle_assistant_turn", side_effect=fake_turn):
        with client.websocket_connect("/ws/assistant/voice?user_id=ws-reset-user") as ws:
            ready = ws.receive_json()
            assert ready["type"] == "ready"

            ws.send_json({"type": "config", "mode": "roleplay", "session_id": "sess-old"})
            cfg1 = ws.receive_json()
            assert cfg1["session_id"] == "sess-old"

            # Explicitly resetting session_id to null must clear the old session ID (H07 fix)
            ws.send_json({"type": "config", "mode": "roleplay", "session_id": None})
            cfg2 = ws.receive_json()
            assert cfg2["session_id"] is None

            ws.send_json({"type": "text", "text": "Hello receptionist"})
            reply = ws.receive_json()
            assert reply["type"] == "reply_text"
            assert reply["session_id"] == "new-session-1"

            audio_start = ws.receive_json()
            assert audio_start["type"] == "audio_start"
            total_bytes = 0
            while True:
                frame = ws.receive()
                if "bytes" in frame and frame["bytes"] is not None:
                    total_bytes += len(frame["bytes"])
                else:
                    import json
                    ev = json.loads(frame["text"])
                    assert ev["type"] == "audio_end"
                    break
            assert total_bytes > 0

    assert seen_sessions == [None]
