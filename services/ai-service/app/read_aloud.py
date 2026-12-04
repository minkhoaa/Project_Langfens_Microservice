"""Internal whole-recording worker. User ownership/jobs live in speaking-service."""

import asyncio
import hmac
import json
import logging
import os
from threading import Lock
from typing import Literal

from fastapi import APIRouter, HTTPException, Request
from pydantic import BaseModel, Field, ValidationError
from starlette.formparsers import MultiPartException, MultiPartParser

from app.services.pronunciation_analysis import MAX_BYTES, analyze

router = APIRouter()
logger = logging.getLogger(__name__)
_scoring = Lock()


class AsrSegment(BaseModel):
    text: str = Field(min_length=1, max_length=6000)
    start: float = Field(ge=0, allow_inf_nan=False)
    end: float = Field(gt=0, allow_inf_nan=False)
    probability: float = Field(ge=0, le=1, allow_inf_nan=False)


class Transcription(BaseModel):
    model: str = Field(min_length=1, max_length=120)
    model_sha256: str = Field(pattern="^[a-f0-9]{64}$")
    segments: list[AsrSegment] = Field(min_length=1, max_length=600)


class AnalysisResult(BaseModel):
    schema_version: Literal["pronunciation-v2"]
    status: Literal["completed", "partial", "failed"]
    mode: Literal["read_aloud", "free_speech"]
    validation_status: Literal["not_human_validated"]
    reference: str
    reference_source: Literal["user_text", "asr_inferred"]
    reference_sha256: str
    transcript: str
    audio_sha256: str
    duration: float = Field(gt=0, le=180)
    versions: dict[str, str]
    words: list[dict]
    gaps: list[dict]
    segments: list[dict]
    untranscribed_regions: list[dict]
    issues: list[dict]
    coverage: dict[str, int]
    inference_ms: float = Field(ge=0)
    limitations: list[str]


def run_analysis(raw, mode, reference, transcription):
    if not _scoring.acquire(blocking=False):
        raise HTTPException(429, "Pronunciation worker is busy. Please retry later.")
    try:
        return AnalysisResult.model_validate(analyze(raw, mode, reference, transcription))
    except ValidationError as exc:
        logger.warning("Pronunciation analysis validation failed: %s", exc)
        raise HTTPException(422, "Invalid pronunciation analysis input or output.") from exc
    except ValueError as exc:
        raise HTTPException(422, str(exc)) from exc
    except Exception as exc:
        logger.exception("Whole-recording analysis unavailable")
        raise HTTPException(503, "Pronunciation analysis is unavailable. No result was fabricated.") from exc
    finally:
        _scoring.release()


@router.get("/api/v1/speaking/read-aloud")
@router.post("/api/v1/speaking/read-aloud/evaluate")
def retired_demo():
    raise HTTPException(410, "The fixed-prompt demo is retired. Submit recordings through speaking-service pronunciation analyses.")


def require_pronunciation_key(request: Request):
    key = os.getenv("PRONUNCIATION_INTERNAL_KEY", "")
    if len(key) < 32:
        raise HTTPException(503, "Internal pronunciation authentication is not configured.")
    if not hmac.compare_digest(request.headers.get("x-pronunciation-key", "").encode(), key.encode()):
        raise HTTPException(401, "Internal authentication required.")


@router.post("/internal/pronunciation/analyze", response_model=AnalysisResult, include_in_schema=False)
async def evaluate(request: Request):
    require_pronunciation_key(request)
    if not request.headers.get("content-type", "").lower().startswith("multipart/form-data;"):
        raise HTTPException(415, "Send normalized WAV and timed transcript as multipart/form-data.")
    body = bytearray()
    async for chunk in request.stream():
        if len(body) + len(chunk) > MAX_BYTES + 256 * 1024:
            raise HTTPException(413, "Recording exceeds the pronunciation upload limit.")
        body.extend(chunk)

    async def stream():
        yield bytes(body)

    try:
        form = await MultiPartParser(request.headers, stream(), max_files=1, max_fields=3).parse()
    except MultiPartException as exc:
        raise HTTPException(422, "Invalid pronunciation upload.") from exc
    try:
        audio = form.get("audio")
        mode, reference = form.get("mode", ""), form.get("reference", "")
        if not hasattr(audio, "read") or not isinstance(mode, str) or not isinstance(reference, str):
            raise HTTPException(422, "Provide audio, mode and reference text when reading aloud.")
        transcription = Transcription.model_validate_json(form.get("transcription", ""))
        raw = await audio.read(MAX_BYTES + 1)
        if len(raw) > MAX_BYTES:
            raise HTTPException(413, "Recording exceeds 25 MiB.")
        return await asyncio.to_thread(run_analysis, raw, mode, reference, transcription.model_dump())
    except (ValidationError, TypeError, json.JSONDecodeError) as exc:
        raise HTTPException(422, "Provide a valid timed transcript from the speaking service.") from exc
    finally:
        await form.close()
