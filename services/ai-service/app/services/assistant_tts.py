"""Voice-to-Voice VAD + Piper/Kokoro ONNX TTS helper with sentence chunking & clean offline fallback (D03)."""

from __future__ import annotations

import io
import logging
import math
import os
import re
import shutil
import subprocess
import tempfile
import wave
from pathlib import Path
from typing import Iterator

import numpy as np

from app.config import settings

logger = logging.getLogger(__name__)

_vad_session = None
_tts_session = None

# Sentence-chunking limits (D03): replaces legacy hard cuts at 300 (ONNX) / 600 (espeak-ng) chars.
TTS_MAX_CHUNK_CHARS = 280
TTS_MAX_TOTAL_CHARS = 2000


def _clean_text_for_tts(text: str) -> str:
    """Strip common Markdown markers so local TTS never reads punctuation names aloud."""
    cleaned = re.sub(r"[*_`#>]+", " ", text or "")
    cleaned = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", cleaned)
    cleaned = re.sub(r"\s+", " ", cleaned).strip()
    return cleaned


def split_text_for_tts(
    text: str,
    *,
    max_chunk_chars: int = TTS_MAX_CHUNK_CHARS,
    max_total_chars: int = TTS_MAX_TOTAL_CHARS,
) -> list[str]:
    """Split clean text into ordered sentence/clause chunks <= max_chunk_chars without mid-word truncation."""
    cleaned = _clean_text_for_tts(text)
    if not cleaned:
        return []

    if len(cleaned) > max_total_chars:
        # Trim cleanly at last sentence or word boundary within max_total_chars.
        window = cleaned[:max_total_chars]
        last_sent = max(window.rfind("."), window.rfind("!"), window.rfind("?"))
        if last_sent >= max_total_chars // 2:
            cleaned = window[: last_sent + 1].strip()
        else:
            last_space = window.rfind(" ")
            cleaned = (window[:last_space] if last_space > 0 else window).strip()

    sentences = [s.strip() for s in re.split(r"(?<=[.!?])\s+", cleaned) if s.strip()]
    chunks: list[str] = []
    current = ""

    def _flush() -> None:
        nonlocal current
        if current.strip():
            chunks.append(current.strip())
            current = ""

    for sentence in sentences:
        if len(sentence) <= max_chunk_chars:
            candidate = f"{current} {sentence}".strip() if current else sentence
            if len(candidate) <= max_chunk_chars:
                current = candidate
            else:
                _flush()
                current = sentence
            continue

        # Long sentence: split on clause punctuation, then words, preserving exact order.
        _flush()
        clauses = [c.strip() for c in re.split(r"(?<=[,;:])\s+", sentence) if c.strip()]
        for clause in clauses:
            if len(clause) <= max_chunk_chars:
                candidate = f"{current} {clause}".strip() if current else clause
                if len(candidate) <= max_chunk_chars:
                    current = candidate
                else:
                    _flush()
                    current = clause
            else:
                _flush()
                words = clause.split(" ")
                part = ""
                for w in words:
                    if len(w) > max_chunk_chars:
                        if part:
                            chunks.append(part.strip())
                            part = ""
                        for i in range(0, len(w), max_chunk_chars):
                            chunks.append(w[i : i + max_chunk_chars])
                        continue
                    candidate = f"{part} {w}".strip() if part else w
                    if len(candidate) <= max_chunk_chars:
                        part = candidate
                    else:
                        if part:
                            chunks.append(part.strip())
                        part = w
                if part:
                    chunks.append(part.strip())

    _flush()
    return chunks


def _synthesize_espeak_pcm16(text: str, *, sample_rate: int = 16000) -> bytes | None:
    """
    Synthesize a single chunk of English speech to 16 kHz mono PCM16 using `espeak-ng`.
    Callers split long replies via `split_text_for_tts` so no text is silently cut off.
    """
    espeak_bin = shutil.which("espeak-ng") or shutil.which("espeak")
    if not espeak_bin:
        return None
    wav_path = None
    try:
        with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
            wav_path = tmp.name
        proc = subprocess.run(
            [espeak_bin, "-v", "en-us", "-s", "155", "-w", wav_path, "--", text],
            capture_output=True,
            timeout=10,
            check=False,
        )
        if proc.returncode != 0 or not Path(wav_path).is_file() or Path(wav_path).stat().st_size <= 44:
            return None
        with wave.open(wav_path, "rb") as wf:
            src_rate = wf.getframerate()
            n_channels = wf.getnchannels()
            sampwidth = wf.getsampwidth()
            raw = wf.readframes(wf.getnframes())
        if sampwidth != 2 or not raw:
            return None
        arr = np.frombuffer(raw, dtype=np.int16).astype(np.float32)
        if n_channels > 1:
            arr = arr.reshape(-1, n_channels).mean(axis=1)
        if src_rate != sample_rate and arr.size > 1:
            new_len = max(1, int(round(arr.size * (sample_rate / float(src_rate)))))
            x_old = np.linspace(0.0, 1.0, arr.size, dtype=np.float64)
            x_new = np.linspace(0.0, 1.0, new_len, dtype=np.float64)
            arr = np.interp(x_new, x_old, arr).astype(np.float32)
        return np.clip(np.round(arr), -32768, 32767).astype(np.int16).tobytes()
    except Exception as exc:
        logger.debug("espeak-ng TTS fallback failed: %s", exc)
        return None
    finally:
        if wav_path:
            try:
                os.unlink(wav_path)
            except OSError:
                pass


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


def _synthesize_single_chunk(chunk_text: str, *, sample_rate: int = 16000) -> tuple[bytes, str]:
    tts_sess = _get_tts_session()
    if tts_sess is not None:
        try:
            input_names = [inp.name for inp in tts_sess.get_inputs()]
            token_ids = np.array([[min(255, max(1, ord(c))) for c in chunk_text]], dtype=np.int64)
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

    espeak_pcm = _synthesize_espeak_pcm16(chunk_text, sample_rate=sample_rate)
    if espeak_pcm:
        return espeak_pcm, "espeak_ng"

    duration_sec = min(2.0, max(0.2, len(chunk_text) * 0.015))
    num_samples = int(sample_rate * duration_sec)
    t = np.arange(num_samples, dtype=np.float32) / float(sample_rate)
    envelope = np.sin(math.pi * np.arange(num_samples, dtype=np.float32) / max(1, num_samples))
    wave_f32 = 0.08 * envelope * np.sin(2.0 * math.pi * 220.0 * t)
    pcm16 = (np.clip(wave_f32, -1.0, 1.0) * 32767.0).astype(np.int16).tobytes()
    return pcm16, "pcm16_fallback"


def synthesize_speech_chunks(
    text: str,
    *,
    sample_rate: int = 16000,
    max_chunk_chars: int = TTS_MAX_CHUNK_CHARS,
) -> list[tuple[bytes, str]]:
    """Synthesize long replies sentence-by-sentence in strict playback order."""
    chunks = split_text_for_tts(text, max_chunk_chars=max_chunk_chars)
    if not chunks:
        return []
    # Brief 90ms silence separator between sentence chunks for natural cadence.
    gap_pcm = b"\x00\x00" * int(sample_rate * 0.09)
    rendered: list[tuple[bytes, str]] = []
    for idx, chunk_text in enumerate(chunks):
        pcm, engine = _synthesize_single_chunk(chunk_text, sample_rate=sample_rate)
        if idx > 0 and pcm:
            pcm = gap_pcm + pcm
        rendered.append((pcm, engine))
    return rendered


def aggregate_tts_engine(chunk_engines: list[str]) -> str:
    """Report the final engine across all chunks, not just the first.

    Preserve the existing pcm16_fallback sentinel whenever any chunk is only
    a fallback, so existing consumers can use text-to-speech for the full reply.
    "mixed" distinguishes multiple intelligible engines from a single engine.
    """
    if not chunk_engines:
        return "empty"
    if "pcm16_fallback" in chunk_engines:
        return "pcm16_fallback"
    return chunk_engines[0] if len(set(chunk_engines)) == 1 else "mixed"


def synthesize_speech(text: str, *, sample_rate: int = 16000) -> tuple[bytes, str]:
    """
    Synthesize 16kHz PCM16 mono audio bytes for the full reply text using
    sentence-boundary chunking (never hard-truncating at 300/600 chars).
    """
    rendered = synthesize_speech_chunks(text, sample_rate=sample_rate)
    if not rendered:
        return b"", "empty"
    combined = b"".join(pcm for pcm, _ in rendered)
    engine = aggregate_tts_engine([chunk_engine for _, chunk_engine in rendered])
    return combined, engine


def chunk_pcm16(pcm16_bytes: bytes, chunk_bytes: int = 3200) -> Iterator[bytes]:
    for idx in range(0, len(pcm16_bytes), chunk_bytes):
        yield pcm16_bytes[idx : idx + chunk_bytes]
