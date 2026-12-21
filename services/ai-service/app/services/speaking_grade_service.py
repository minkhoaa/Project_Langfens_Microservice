import logging
import time

from fastapi import HTTPException

from app.config import settings
from app.prompts.speaking_grade import build_speaking_prompt
from app.schemas import SpeakingGradeRequest, SpeakingGradeResponse
from app.services import llm_service, qwen_service
from app.services.pronunciation_band import round_half_band, summarize_pronunciation

logger = logging.getLogger(__name__)


async def grade_speaking(req: SpeakingGradeRequest) -> SpeakingGradeResponse:
    """Grade speaking criteria with the LLM using ENS3 as phoneme diagnostic evidence only (no ENS3->band overwrite)."""
    t0 = time.time()
    summary = summarize_pronunciation(req.pronunciation_analysis)
    prompt = build_speaking_prompt(req.task, req.transcript, None, summary) + (
        "\n\nNote: ENS3 supplies phoneme diagnostic evidence only (pronunciation_band is null; "
        "no calibrated ENS3 band exists). Independently estimate pr.b (0.0-9.0 in 0.5 steps) "
        "for self-study reference and compute ob as the half-band average of fc.b, lr.b, gr.b, and pr.b."
    )

    try:
        if settings.use_local_lora:
            result = await qwen_service.qwen_generate(prompt=prompt, expect_json=True)
            model, provider = settings.lora_base_model, "local"
        else:
            result = await llm_service.generate("{prompt}", {"prompt": prompt}, expect_json=True)
            model, provider = settings.groq_model, "groq"
    except Exception as exc:
        logger.error("LLM speaking grading failed: %s", exc)
        raise HTTPException(status_code=503, detail="LLM grading temporarily unavailable, please retry")

    t_llm = time.time()
    logger.info("grade_speaking: llm took %.1fms", (t_llm - t0) * 1000)

    try:
        response = SpeakingGradeResponse.model_validate({
            **result,
            "ob": 0.0,
        })
        if not response.pr.c.strip():
            raise ValueError("Missing pronunciation feedback")
        response.fc.b = round_half_band(response.fc.b)
        response.lr.b = round_half_band(response.lr.b)
        response.gr.b = round_half_band(response.gr.b)
        response.pr.b = round_half_band(response.pr.b)
        response.ob = round_half_band((response.fc.b + response.lr.b + response.gr.b + response.pr.b) / 4)
        response.raw_llm_json = ""
        response.model, response.model_provider = model, provider
        return response
    except (KeyError, ValueError, TypeError) as exc:
        logger.error("Failed to parse LLM speaking response (%s)", type(exc).__name__)
        raise HTTPException(status_code=502, detail="Failed to parse LLM response") from exc
