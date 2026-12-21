"""
speech_eval router  —  POST /api/v1/speech/evaluate
=====================================================
Accepts a WAV/any audio file + optional target sentence.
Returns transcript, per-word errors, and a pronunciation score.
"""

from __future__ import annotations

import asyncio
import logging
from typing import List, Literal, Optional

from fastapi import APIRouter, File, Form, HTTPException, UploadFile, status
from pydantic import BaseModel, Field

from app.services.speech_eval_service import (
    WordError,
    compare_text,
    compute_score,
    transcribe_audio,
)

logger = logging.getLogger(__name__)

router = APIRouter(prefix="/v1/speech", tags=["Speech Evaluation"])


# ---------------------------------------------------------------------------
# Response schema
# ---------------------------------------------------------------------------

class WordErrorOut(BaseModel):
    word: str
    type: Literal["missing", "incorrect"]
    source: Literal["asr_text_alignment"] = "asr_text_alignment"


class EvaluateResponse(BaseModel):
    error_source: Literal["asr_text_alignment"] = "asr_text_alignment"
    transcript: str = Field(..., description="What the model heard in the audio")
    errors: Optional[List[WordErrorOut]] = Field(
        default=None,
        description="Words that are missing or incorrect relative to the target (None if no target)",
    )
    score: Optional[float] = Field(
        default=None,
        ge=0.0,
        le=1.0,
        description="Optional global acoustic estimate, not a word/phoneme diagnosis (null when unavailable)",
    )


# ---------------------------------------------------------------------------
# Endpoint
# ---------------------------------------------------------------------------

_MAX_AUDIO_BYTES = 25 * 1024 * 1024  # 25 MB hard limit


@router.post(
    "/evaluate",
    response_model=EvaluateResponse,
    summary="Evaluate spoken audio",
    description=(
        "Upload a WAV (or any ffmpeg-compatible) audio file plus an optional "
        "target sentence. Returns a transcript, per-word error list, and a "
        "pronunciation score between 0.0 and 1.0."
    ),
)
async def evaluate_speech(
    audio: UploadFile = File(..., description="Audio file (WAV preferred, any format accepted)"),
    target: Optional[str] = Form(
        default=None,
        description="Target sentence the speaker was trying to say (optional)",
    ),
) -> EvaluateResponse:
    # --- size guard ---
    audio_bytes = await audio.read()
    if len(audio_bytes) > _MAX_AUDIO_BYTES:
        raise HTTPException(
            status_code=status.HTTP_413_REQUEST_ENTITY_TOO_LARGE,
            detail=f"Audio file exceeds the 25 MB limit ({len(audio_bytes)} bytes received).",
        )
    if len(audio_bytes) == 0:
        raise HTTPException(
            status_code=status.HTTP_422_UNPROCESSABLE_ENTITY,
            detail="Audio file is empty.",
        )

    # --- step 1: transcribe ---
    try:
        transcript = await asyncio.to_thread(transcribe_audio, audio_bytes)
    except Exception as exc:
        logger.exception("Transcription failed")
        raise HTTPException(
            status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
            detail="Audio transcription failed. Please try again.",
        ) from exc

    # --- step 2: compare text ---
    raw_errors: Optional[List[WordError]] = None
    if target:
        try:
            raw_errors = await asyncio.to_thread(compare_text, transcript, target)
        except Exception as exc:
            logger.exception("Text comparison failed")
            raise HTTPException(
                status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
                detail="Text comparison failed. Please try again.",
            ) from exc

    # --- step 3: score ---
    score: Optional[float] = None
    try:
        score = await asyncio.to_thread(compute_score, audio_bytes, transcript, target, raw_errors)
    except Exception as exc:
        logger.exception("Scoring failed")
        raise HTTPException(
            status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
            detail="Pronunciation scoring failed. Please try again.",
        ) from exc

    errors_out = None
    if raw_errors is not None:
        errors_out = [WordErrorOut(word=e.word, type=e.type) for e in raw_errors]

    return EvaluateResponse(
        transcript=transcript,
        errors=errors_out,
        score=score,
    )
