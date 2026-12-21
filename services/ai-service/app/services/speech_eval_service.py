"""
speech_eval_service.py
======================
Core speech evaluation logic. Three composable functions:
  - transcribe_audio(audio_bytes) -> str
  - compare_text(transcript, target) -> list[WordError]
  - compute_score(audio_bytes, transcript, target) -> float (0.0 – 1.0)

No paid APIs. Uses:
  • faster-whisper  (transcription)
  • ASR text differences (not acoustic diagnoses) and an optional global acoustic score
"""

from __future__ import annotations

import logging
import os
import tempfile
from dataclasses import dataclass
from typing import List, Literal, Optional

import numpy as np
from faster_whisper import WhisperModel
from app.config import settings
from app.services.text_alignment import align_words, words

logger = logging.getLogger(__name__)

# ---------------------------------------------------------------------------
# Lazy singletons — models are loaded once on first call
# ---------------------------------------------------------------------------

_whisper_model: Optional[WhisperModel] = None
_whisper_model_size_loaded: Optional[str] = None


def _resolve_whisper_model_size() -> str:
    return (getattr(settings, "whisper_model_size", None) or "base").strip() or "base"


def _get_whisper() -> WhisperModel:
    global _whisper_model, _whisper_model_size_loaded
    model_size = _resolve_whisper_model_size()
    if _whisper_model is None or _whisper_model_size_loaded != model_size:
        offline = os.getenv("HF_HUB_OFFLINE", "").strip().lower() in ("1", "true", "yes")
        logger.info("Loading faster-whisper model: %s (local_files_only=%s)", model_size, offline)
        _whisper_model = WhisperModel(
            model_size,
            device="cpu",
            compute_type="int8",
            local_files_only=offline,
        )
        _whisper_model_size_loaded = model_size
    return _whisper_model


# ---------------------------------------------------------------------------
# Data types
# ---------------------------------------------------------------------------

@dataclass
class WordError:
    word: str
    type: Literal["missing", "incorrect"]


# ---------------------------------------------------------------------------
# Step 1 — Transcription
# ---------------------------------------------------------------------------

def transcribe_audio(audio_bytes: bytes, language: str = "en") -> str:
    """
    Transcribe raw audio bytes (any format supported by ffmpeg / soundfile)
    using faster-whisper.

    Returns the plain-text transcript as a single string.
    """
    model = _get_whisper()

    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
        tmp.write(audio_bytes)
        tmp_path = tmp.name

    try:
        segments, _ = model.transcribe(
            tmp_path,
            language=language,
            beam_size=5,
            vad_filter=True,
        )
        transcript = " ".join(seg.text.strip() for seg in segments)
        return transcript.strip()
    finally:
        os.unlink(tmp_path)


# ---------------------------------------------------------------------------
# Step 2 — Text comparison
# ---------------------------------------------------------------------------

def compare_text(transcript: str, target: Optional[str]) -> Optional[List[WordError]]:
    """ASR/reference differences; missing/incorrect are legacy wire labels, not phoneme diagnoses."""
    if not target:
        return None
    expected = [w["normalized"] for w in words(target)]
    heard = [w["normalized"] for w in words(transcript)]
    return [WordError(word=expected[i] if kind == "omission" else heard[j],
                      type="missing" if kind == "omission" else "incorrect")
            for kind, i, j in align_words(expected, heard) if kind != "match"]


# ---------------------------------------------------------------------------
# Step 3 — Pronunciation scoring
# ---------------------------------------------------------------------------

def compute_score(
    audio_bytes: bytes,
    transcript: str,
    target: Optional[str] = None,
    errors: Optional[List[WordError]] = None,
    force_acoustic: bool = False,
) -> Optional[float]:
    """Optional global acoustic score. Text edits never establish pronunciation accuracy."""
    if not target and not force_acoustic:
        return None
    # 1. Compute acoustic score from model
    try:
        from app.services.pronunciation_scorer import evaluate_acoustic_pronunciation
        acoustic_scores = evaluate_acoustic_pronunciation(audio_bytes)
        acoustic_score = acoustic_scores["overall"]
    except Exception as exc:
        logger.warning(
            "Acoustic pronunciation scorer unavailable: %s",
            exc
        )
        return None
    if not np.isfinite(acoustic_score):
        return None
    return round(float(np.clip(acoustic_score, 0.0, 1.0)), 4)
