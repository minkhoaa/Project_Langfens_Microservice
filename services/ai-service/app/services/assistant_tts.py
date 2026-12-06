"""Voice-to-Voice VAD + Piper/Kokoro ONNX TTS helper with clean offline fallback."""

from __future__ import annotations

import io
import logging
import math
import os
import struct
import wave
from pathlib import Path
from typing import Iterator

import numpy as np

from app.config import settings

logger = logging.getLogger(__name__)

_vad_session = None
_tts_session = None


def _get_vad_session():
    global _vad_session
    if _vad_session is not None:
        return _vad_session
    model_path = (getattr(settings, "vad_model_path", "") or "").strip()
    if model_path and Path(model_path).is_file():
        try:
            import onnxruntime as ort
            _vad_session = ort.InferenceSession(model_path, providers=["CPUExecutionProvider"])
            return _vad_session
        except Exception as exc:
            logger.warning("Failed to load Silero VAD ONNX at %s: %s", model_path, exc)
    return None


def _get_tts_session():
    global _tts_session
    if _tts_session is not None:
        return _tts_session
    model_path = (getattr(settings, "tts_model_path", "") or "").strip()
    if model_path and Path(model_path).is_file():
        try:
            import onnxruntime as ort
            _tts_session = ort.InferenceSession(model_path, providers=["CPUExecutionProvider"])
            return _tts_session
        except Exception as exc:
            logger.warning("Failed to load ONNX TTS model at %s: %s", model_path, exc)
    return None


def detect_speech_vad(pcm16_bytes: bytes, *, sample_rate: int = 16000, rms_threshold: float = 0.012) -> dict:
    """
    Detect speech activity on 16kHz PCM16 mono audio.
    Uses Silero-VAD ONNX when VAD_MODEL_PATH weights exist; otherwise uses RMS energy VAD.
    """
    if not pcm16_bytes or len(pcm16_bytes) < 2:
        return {"is_speech": False, "probability": 0.0, "engine": "empty"}

    samples = np.frombuffer(pcm16_bytes[: len(pcm16_bytes) - (len(pcm16_bytes) % 2)], dtype=np.int16).astype(np.float32) / 32768.0
    if samples.size == 0:
        return {"is_speech": False, "probability": 0.0, "engine": "empty"}

    session = _get_vad_session()
    if session is not None:
        try:
            chunk = samples[:512]
            if chunk.size < 512:
                chunk = np.pad(chunk, (0, 512 - chunk.size))
            state = np.zeros((2, 1, 128), dtype=np.float32)
            sr = np.array([sample_rate], dtype=np.int64)
            outputs = session.run(None, {"input": chunk[None, :], "state": state, "sr": sr})
            prob = float(outputs[0].reshape(-1)[0])
            return {"is_speech": prob >= 0.5, "probability": round(prob, 4), "engine": "silero_onnx"}
        except Exception as exc:
            logger.debug("Silero ONNX inference fallback to energy VAD: %s", exc)

    rms = float(np.sqrt(np.mean(samples * samples)))
    prob = min(1.0, rms / max(rms_threshold * 3.0, 1e-5))
    return {"is_speech": rms >= rms_threshold, "probability": round(prob, 4), "engine": "energy_vad"}


def pcm16_to_wav(pcm16_bytes: bytes, sample_rate: int = 16000) -> bytes:
    buf = io.BytesIO()
    with wave.open(buf, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sample_rate)
        wf.writeframes(pcm16_bytes)
    return buf.getvalue()


def synthesize_speech(text: str, *, sample_rate: int = 16000) -> tuple[bytes, str]:
    """
    Synthesize 16kHz PCM16 mono audio bytes for the given reply text.
    Uses Piper/Kokoro ONNX when TTS_MODEL_PATH weights are mounted; otherwise
    synthesizes a compact PCM16 speech-cadence audio envelope cleanly so streaming
    audio frames never fail when weights are not yet baked.
    """
    clean_text = (text or "").strip()
    if not clean_text:
        return b"", "empty"

    tts_sess = _get_tts_session()
    if tts_sess is not None:
        try:
            # Generic phoneme/token-ID ONNX invocation for Piper/Kokoro style models
            input_names = [inp.name for inp in tts_sess.get_inputs()]
            token_ids = np.array([[min(255, max(1, ord(c))) for c in clean_text[:300]]], dtype=np.int64)
            feed: dict = {}
            if "input" in input_names:
                feed["input"] = token_ids
            if "input_lengths" in input_names:
                feed["input_lengths"] = np.array([token_ids.shape[1]], dtype=np.int64)
            if "scales" in input_names:
                feed["scales"] = np.array([0.667, 1.0, 0.8], dtype=np.float32)
            if feed:
                out = tts_sess.run(None, feed)[0]
                wav_arr = np.clip(np.asarray(out).reshape(-1), -1.0, 1.0)
                pcm = (wav_arr * 32767.0).astype(np.int16).tobytes()
                return pcm, "onnx_tts"
        except Exception as exc:
            logger.warning("ONNX TTS failed, falling back to local PCM16 envelope: %s", exc)

    # Clean deterministic PCM16 fallback when ONNX weights are not mounted
    duration_sec = min(2.0, max(0.2, len(clean_text) * 0.015))
    num_samples = int(sample_rate * duration_sec)
    t = np.arange(num_samples, dtype=np.float32) / float(sample_rate)
    envelope = np.sin(math.pi * np.arange(num_samples, dtype=np.float32) / max(1, num_samples))
    wave_f32 = 0.08 * envelope * np.sin(2.0 * math.pi * 220.0 * t)
    pcm16 = (np.clip(wave_f32, -1.0, 1.0) * 32767.0).astype(np.int16).tobytes()
    return pcm16, "pcm16_fallback"


def chunk_pcm16(pcm16_bytes: bytes, chunk_bytes: int = 3200) -> Iterator[bytes]:
    for idx in range(0, len(pcm16_bytes), chunk_bytes):
        yield pcm16_bytes[idx : idx + chunk_bytes]
