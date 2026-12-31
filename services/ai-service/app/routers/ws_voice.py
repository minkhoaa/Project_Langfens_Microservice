"""Streaming Voice-to-Voice WebSocket endpoint (/ws/assistant/voice)."""

from __future__ import annotations

import asyncio
import hmac
import json
import logging
import os

from fastapi import APIRouter, WebSocket, WebSocketDisconnect

from app.config import settings
from app.services.assistant_orchestrator import handle_assistant_turn
from app.services.assistant_tts import (
    _synthesize_single_chunk,
    aggregate_tts_engine,
    chunk_pcm16,
    detect_speech_vad,
    pcm16_to_wav,
    split_text_for_tts,
)
from app.services.speech_eval_service import transcribe_audio

logger = logging.getLogger(__name__)

router = APIRouter(tags=["Voice Assistant WebSocket"])

_MAX_AUDIO_BYTES = 25 * 1024 * 1024


def _authorize_ws(websocket: WebSocket) -> str | None:
    require_auth = (
        (os.getenv("REQUIRE_GATEWAY_AUTH") or str(settings.require_gateway_auth)).lower() == "true"
        or (os.getenv("ENVIRONMENT") or settings.environment).lower() == "production"
    )
    user_id = (websocket.headers.get("x-authenticated-user-id") or "").strip()
    supplied_secret = websocket.headers.get("x-gateway-internal-secret") or ""
    expected_secret = os.getenv("GATEWAY_INTERNAL_AUTH_SECRET") or settings.gateway_internal_auth_secret

    if require_auth and not (expected_secret or "").strip():
        # A required but unavailable trust boundary is a configuration error,
        # not permission to trust an unsigned user identity.
        return None

    if user_id:
        if expected_secret and not hmac.compare_digest(expected_secret.encode(), supplied_secret.encode()):
            return None
        if "," in user_id or len(user_id) > 128:
            return None
        return user_id

    if require_auth:
        return None

    qp_user = (websocket.query_params.get("user_id") or "").strip()
    return qp_user or None


@router.websocket("/ws/assistant/voice")
async def voice_assistant_ws(websocket: WebSocket):
    user_id = _authorize_ws(websocket)
    if not user_id:
        await websocket.close(code=1008, reason="Authentication required")
        return

    await websocket.accept()
    audio_buffer = bytearray()
    mode = "tutor"
    session_id: str | None = None
    page_context: dict | None = None
    forward_auth = websocket.headers.get("authorization")

    await websocket.send_json({
        "type": "ready",
        "sample_rate": 16000,
        "encoding": "pcm16",
        "mode": mode,
    })

    try:
        while True:
            msg = await websocket.receive()
            if msg.get("type") == "websocket.disconnect":
                break

            raw_bytes = msg.get("bytes")
            if raw_bytes is not None:
                if len(audio_buffer) + len(raw_bytes) > _MAX_AUDIO_BYTES:
                    audio_buffer.clear()
                    await websocket.send_json({
                        "type": "error",
                        "code": "AUDIO_TOO_LARGE",
                        "detail": "Audio utterance exceeded 25 MiB limit.",
                    })
                    continue

                audio_buffer.extend(raw_bytes)
                vad = detect_speech_vad(raw_bytes, sample_rate=16000)
                await websocket.send_json({"type": "vad", **vad})
                continue

            raw_text = msg.get("text")
            if raw_text is None:
                continue

            try:
                event = json.loads(raw_text)
            except json.JSONDecodeError:
                event = None
            if not isinstance(event, dict):
                await websocket.send_json({"type": "error", "code": "INVALID_JSON", "detail": "Expected a JSON object control frame."})
                continue

            ev_type = str(event.get("type") or "").strip().lower()
            if ev_type == "config":
                req_mode = str(event.get("mode") or mode).strip().lower()
                if req_mode in ("tutor", "roleplay", "ielts_mock", "pronunciation_bridge"):
                    mode = req_mode
                if "session_id" in event:
                    raw_sid = event.get("session_id")
                    session_id = str(raw_sid).strip()[:128] if raw_sid else None
                if isinstance(event.get("page_context"), dict):
                    page_context = event["page_context"]
                await websocket.send_json({"type": "configured", "mode": mode, "session_id": session_id})
                continue

            if ev_type == "barge_in":
                audio_buffer.clear()
                await websocket.send_json({"type": "barge_in_ack"})
                continue

            if ev_type == "audio_end":
                if not audio_buffer:
                    await websocket.send_json({"type": "error", "code": "EMPTY_AUDIO", "detail": "No audio buffered."})
                    continue

                wav_bytes = pcm16_to_wav(bytes(audio_buffer), sample_rate=16000)
                audio_buffer.clear()
                try:
                    transcript = await asyncio.to_thread(transcribe_audio, wav_bytes, "en")
                except Exception as exc:
                    logger.warning("ws_voice STT failed: %s", exc)
                    await websocket.send_json({
                        "type": "error",
                        "code": "STT_UNAVAILABLE",
                        "detail": "Speech transcription is temporarily unavailable.",
                    })
                    continue

                if not transcript or not transcript.strip():
                    await websocket.send_json({
                        "type": "error",
                        "code": "EMPTY_TRANSCRIPT",
                        "detail": "No speech recognized.",
                    })
                    continue

                await websocket.send_json({"type": "transcript", "text": transcript})
                user_text = transcript
            elif ev_type == "text":
                user_text = str(event.get("text") or "").strip()
                if not user_text:
                    continue
            else:
                continue

            try:
                turn_out = await handle_assistant_turn(
                    user_id=user_id,
                    message=user_text,
                    mode=mode,
                    session_id=session_id,
                    page_context=page_context,
                    forward_auth=forward_auth,
                    route="/ws/assistant/voice",
                )
                session_id = turn_out["session_id"]
            except Exception as exc:
                detail = getattr(exc, "detail", str(exc))
                status_code = getattr(exc, "status_code", 503)
                await websocket.send_json({
                    "type": "error",
                    "code": detail if detail == "EXAM_IN_PROGRESS" else "ASSISTANT_ERROR",
                    "status": status_code,
                    "detail": detail,
                })
                continue

            # Stream 1: Text & structured metadata
            await websocket.send_json({
                "type": "reply_text",
                "session_id": session_id,
                "mode": turn_out["mode"],
                "text": turn_out["reply"],
                "abstained": turn_out["abstained"],
                "citations": turn_out["citations"],
                "tool_results": turn_out["tool_results"],
                "pending_action": turn_out["pending_action"],
            })

            # Stream 2: Sentence-chunked PCM16 audio frames in strict order (D03)
            text_chunks = split_text_for_tts(turn_out["reply"])
            chunk_engines: list[str] = []
            started = False
            gap_pcm = b"\x00\x00" * int(16000 * 0.09)
            for idx, sentence_chunk in enumerate(text_chunks):
                pcm_chunk, chunk_engine = await asyncio.to_thread(
                    _synthesize_single_chunk, sentence_chunk, sample_rate=16000
                )
                chunk_engines.append(chunk_engine)
                if not started:
                    await websocket.send_json({
                        "type": "audio_start",
                        "sample_rate": 16000,
                        "encoding": "pcm16",
                        "engine": chunk_engine,
                        "engine_scope": "first_chunk",
                        "chunks": len(text_chunks),
                    })
                    started = True
                if idx > 0 and pcm_chunk:
                    pcm_chunk = gap_pcm + pcm_chunk
                for frame in chunk_pcm16(pcm_chunk):
                    await websocket.send_bytes(frame)
            if not started:
                await websocket.send_json({
                    "type": "audio_start",
                    "sample_rate": 16000,
                    "encoding": "pcm16",
                    "engine": "empty",
                    "engine_scope": "first_chunk",
                    "chunks": 0,
                })
            final_engine = aggregate_tts_engine(chunk_engines)
            await websocket.send_json({
                "type": "audio_end",
                "engine": final_engine,
                "engines": list(dict.fromkeys(chunk_engines)),
                "degraded": final_engine == "pcm16_fallback",
            })

    except WebSocketDisconnect:
        logger.debug("ws_voice disconnected user=%s", user_id)
