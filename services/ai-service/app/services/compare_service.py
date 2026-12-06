import asyncio
import json
import logging
import re
import time

from fastapi import HTTPException
from langchain_core.exceptions import OutputParserException

from app.config import settings
from app.prompts.writing_compare import WRITING_COMPARE_EXEMPLAR_PROMPT, WRITING_COMPARE_PROMPT
from app.schemas import CompareRequest, CompareResponse, ReferenceEssay, SentenceComparison
from app.services import llm_service, search_service
from app.services.search_service import build_reference_excerpts

logger = logging.getLogger(__name__)

VALID_CATEGORIES = {"vocabulary", "grammar", "coherence", "structure"}
VALID_SEVERITIES = {"low", "medium", "high"}


def validate_sentence_comparisons_response(result: dict) -> dict:
    """
    Validate that the LLM response contains the required sentence_comparisons field.

    Returns the result unchanged if sentence_comparisons key exists (even if empty list).
    Raises ValueError if the key is completely missing from the response.
    """
    if "sentence_comparisons" not in result:
        logger.warning("LLM response missing required field: sentence_comparisons")
        raise ValueError("LLM response missing required field: sentence_comparisons")
    return result


def _soft_validate(result: dict) -> list[str]:
    """Run response-shape validation and return operator-facing warnings."""
    warnings: list[str] = []
    if "sentence_comparisons" not in result:
        logger.warning("compare: sentence_comparisons missing from LLM response")
        result["sentence_comparisons"] = []
        warnings.append("sentence_comparisons field missing from LLM response")
    return warnings


def _validate_compare_payload(result: object) -> list[str]:
    """Fail closed on malformed/non-dict LLM output; warn on missing soft fields."""
    if not isinstance(result, dict):
        raise HTTPException(status_code=502, detail="Comparison response could not be parsed; please retry.")
    overall = result.get("overall_analysis")
    if not isinstance(overall, str) or not overall.strip():
        raise HTTPException(status_code=502, detail="Comparison response missing overall_analysis; please retry.")
    return _soft_validate(result)


def _is_grounded_in_essay(original: str, essay_text: str) -> bool:
    """Deterministic entailment gate ensuring `original` comes from the student essay."""
    norm_orig = " ".join(original.lower().split())
    norm_essay = " ".join((essay_text or "").lower().split())
    if not norm_orig or not norm_essay:
        return False
    if norm_orig in norm_essay:
        return True
    orig_tokens = set(re.findall(r"[a-z0-9']+", norm_orig))
    if not orig_tokens:
        return False
    for sent in re.split(r"[.!?\n]+", norm_essay):
        sent_tokens = set(re.findall(r"[a-z0-9']+", sent))
        if sent_tokens and (len(orig_tokens & sent_tokens) / len(orig_tokens)) >= 0.65:
            return True
    return False


def _parse_sentence_comparisons(
    raw_comparisons: list,
    essay_text: str = "",
    max_items: int = 5,
    warnings: list[str] | None = None,
) -> list[SentenceComparison]:
    """Parse and validate sentence comparisons from LLM response."""
    if not isinstance(raw_comparisons, list) or not raw_comparisons:
        return []

    parsed = []
    for item in raw_comparisons[:max_items]:
        if not isinstance(item, dict):
            continue
        original = str(item.get("original", "")).strip()
        improved = str(item.get("improved", "")).strip()
        explanation = str(item.get("explanation", "")).strip()
        category = str(item.get("category", "vocabulary")).lower()
        severity = str(item.get("severity", "medium")).lower()

        if not original or not improved or not explanation:
            continue
        if essay_text and not _is_grounded_in_essay(original, essay_text):
            if warnings is not None:
                warnings.append("dropped ungrounded sentence_comparison original")
            continue
        if category not in VALID_CATEGORIES:
            category = "vocabulary"
        if severity not in VALID_SEVERITIES:
            severity = "medium"

        parsed.append(SentenceComparison(
            original=original,
            improved=improved,
            explanation=explanation,
            category=category,
            severity=severity,
        ))
    return parsed


async def _search_with_fallback(
    topic: str, band_center: float, task_type: str, top_k: int = 2
) -> list:
    """Search for essays near band_center with progressive fallback.

    Embedding/search failures (e.g. Ollama embed model missing, Qdrant down)
    degrade to an empty list so the caller returns grading-only instead of a
    500/503 — comparison is augmentation, not core grading.
    """
    async def _safe(query: str, lo: float, hi: float) -> list:
        return await search_service.search_and_reassemble(
            collection=settings.qdrant_collection_writing,
            query=query,
            top_k=top_k,
            filters={
                "band_overall": {"gte": lo, "lte": hi},
                "task_type": task_type,
            },
        )

    try:
        results = await _safe(topic, band_center - 0.5, band_center + 0.5)
        if results:
            return results
        results = await _safe(topic, band_center - 1.0, band_center + 1.0)
        if results:
            return results
        return await _safe(task_type, band_center - 1.0, band_center + 1.0)
    except Exception as e:
        logger.warning("compare: RAG search failed (degrading to no references): %s", e)
        return []


def _extract_hints(references: list, task_type: str = "TASK_2") -> dict:
    """Extract compact metadata hints from RAG results — no full essay text in prompt."""
    if not references:
        return {"reference_count": 0, "band_distribution": "none", "word_count_hints": "N/A",
                "vocab_hints": "N/A", "structure_hints": "N/A",
                "reference_excerpts": "No reference essays were retrieved for grounding."}

    bands = set()
    word_counts = []
    for r in references:
        b = r.metadata.get("band_overall", 0)
        w = r.metadata.get("word_count", 0)
        if b:
            bands.add(str(b))
        if w:
            word_counts.append(w)

    avg_words = sum(word_counts) // len(word_counts) if word_counts else 0
    min_words = "150+" if str(task_type).upper() == "TASK_1" else "250+"

    return {
        "reference_count": len(references),
        "band_distribution": ", ".join(sorted(bands, key=float)) if bands else "unknown",
        "word_count_hints": f"~{avg_words} words average at higher bands (your essay should aim for {min_words})",
        "vocab_hints": "Higher-band essays use more precise academic vocabulary, topic-specific terminology, "
                       "and avoid repetition through synonyms and paraphrase.",
        "structure_hints": "Higher-band essays have clear intro-body-conclusion structure, use cohesive devices "
                          "(however, furthermore, consequently), and develop each point with specific examples.",
        "reference_excerpts": build_reference_excerpts(references),
    }


async def compare_essay(req: CompareRequest) -> CompareResponse:
    student_band = req.student_band
    lower_band = max(4.0, student_band - 1.0)
    peer_band = student_band
    upper_band = min(student_band + 1.0, 9.0)
    step_up_band = min(student_band + 0.5, 9.0)
    target_band = min(student_band + 1.5, 9.0)

    # Edge case: top band → exemplar mode
    if student_band >= 8.5:
        return await _compare_exemplar(req, student_band)

    t0 = time.time()
    # 3-band anchor comparison: retrieve (b-1, b, b+1) references in parallel
    lower_refs, peer_refs, upper_refs = await asyncio.gather(
        _search_with_fallback(req.topic, lower_band, req.task_type, top_k=1),
        _search_with_fallback(req.topic, peer_band, req.task_type, top_k=1),
        _search_with_fallback(req.topic, upper_band, req.task_type, top_k=2),
    )
    t_search = time.time()
    logger.info("compare: 3-band anchor search (%s, %s, %s) took %.1fms", lower_band, peer_band, upper_band, (t_search - t0) * 1000)

    # Deduplicate references while preserving (b-1, b, b+1) band diversity
    seen_ids = set()
    all_refs = []
    for r in upper_refs + peer_refs + lower_refs:
        if r.parent_id not in seen_ids:
            seen_ids.add(r.parent_id)
            all_refs.append(r)

    if not all_refs:
        return CompareResponse(
            overall_analysis="No reference essays found for comparison at this band level and topic.",
            student_band=student_band,
            step_up_band=step_up_band,
            target_band=target_band,
            no_references_found=True,
        )

    hints = _extract_hints(all_refs, req.task_type)
    hints["reference_excerpts"] = build_reference_excerpts(all_refs, max_refs=4)

    variables = {
        "student_essay": req.essay_text,
        "topic": req.topic,
        "student_band": str(student_band),
        "step_up_band": str(step_up_band),
        "target_band": str(target_band),
        **hints,
    }

    try:
        result = await llm_service.generate(
            prompt_template=WRITING_COMPARE_PROMPT,
            variables=variables,
            expect_json=True,
        )
    except (OutputParserException, json.JSONDecodeError) as e:
        logger.warning("compare JSON parse failed: %s", e)
        raise HTTPException(status_code=502, detail="Comparison response could not be parsed; please retry.")
    except HTTPException:
        raise
    except Exception as e:
        logger.warning("LLM call failed: %s", e)
        raise HTTPException(status_code=503, detail="Comparison service temporarily unavailable")

    validation_warnings = _validate_compare_payload(result)
    comparisons = _parse_sentence_comparisons(
        result.get("sentence_comparisons", []),
        essay_text=req.essay_text,
        warnings=validation_warnings,
    )
    key_improvements = [
        str(item).strip()
        for item in (result.get("key_improvements") or [])
        if str(item).strip()
    ]

    t_llm = time.time()
    logger.info("compare: llm took %.1fms, total %.1fms", (t_llm - t_search) * 1000, (t_llm - t0) * 1000)

    return CompareResponse(
        overall_analysis=str(result.get("overall_analysis") or ""),
        vocabulary_feedback=str(result.get("vocabulary_feedback") or ""),
        coherence_feedback=str(result.get("coherence_feedback") or ""),
        grammar_feedback=str(result.get("grammar_feedback") or ""),
        task_response_feedback=str(result.get("task_response_feedback") or ""),
        student_band=student_band,
        step_up_band=step_up_band,
        target_band=target_band,
        step_up_analysis=str(result.get("step_up_analysis") or ""),
        target_analysis=str(result.get("target_analysis") or ""),
        key_improvements=key_improvements,
        sentence_comparisons=comparisons,
        validation_warnings=validation_warnings,
        references=[
            ReferenceEssay(
                id=r.parent_id,
                text=r.text,
                band=r.metadata.get("band_overall", 0),
                similarity_score=r.score,
            )
            for r in all_refs
        ],
    )


async def _compare_exemplar(req: CompareRequest, student_band: float) -> CompareResponse:
    """Exemplar mode for Band 8.5-9.0 students with 3-band anchor lookup."""
    t0 = time.time()
    lower_refs, peer_refs, exemplar_refs = await asyncio.gather(
        _search_with_fallback(req.topic, max(4.0, student_band - 1.0), req.task_type, top_k=1),
        _search_with_fallback(req.topic, student_band, req.task_type, top_k=1),
        _search_with_fallback(req.topic, 9.0, req.task_type, top_k=2),
    )
    t_search = time.time()

    seen_ids = set()
    all_refs = []
    for r in exemplar_refs + peer_refs + lower_refs:
        if r.parent_id not in seen_ids:
            seen_ids.add(r.parent_id)
            all_refs.append(r)

    if not all_refs:
        return CompareResponse(
            overall_analysis="No Band 9.0 exemplar essays found for this topic.",
            student_band=student_band,
            step_up_band=min(student_band + 0.5, 9.0),
            target_band=min(student_band + 1.5, 9.0),
            no_references_found=True,
        )

    hints = _extract_hints(all_refs, req.task_type)
    hints["reference_excerpts"] = build_reference_excerpts(all_refs, max_refs=4)

    variables = {
        "student_essay": req.essay_text,
        "topic": req.topic,
        "student_band": str(student_band),
        **hints,
        "exemplar_hints": "Band 9.0 essays use sophisticated vocabulary without artificial complexity, "
                          "demonstrate flawless grammar with varied complex structures, "
                          "and develop ideas with concrete examples and nuanced reasoning.",
    }

    try:
        result = await llm_service.generate(
            prompt_template=WRITING_COMPARE_EXEMPLAR_PROMPT,
            variables=variables,
            expect_json=True,
        )
    except (OutputParserException, json.JSONDecodeError) as e:
        logger.warning("compare exemplar JSON parse failed: %s", e)
        raise HTTPException(status_code=502, detail="Comparison response could not be parsed; please retry.")
    except HTTPException:
        raise
    except Exception as e:
        logger.warning("LLM call failed: %s", e)
        raise HTTPException(status_code=503, detail="Comparison service temporarily unavailable")

    validation_warnings = _validate_compare_payload(result)
    comparisons = _parse_sentence_comparisons(
        result.get("sentence_comparisons", []),
        essay_text=req.essay_text,
        warnings=validation_warnings,
    )
    key_improvements = [
        str(item).strip()
        for item in (result.get("key_improvements") or [])
        if str(item).strip()
    ]

    t_llm = time.time()
    logger.info("compare (exemplar): llm took %.1fms, total %.1fms", (t_llm - t_search) * 1000, (t_llm - t0) * 1000)

    return CompareResponse(
        overall_analysis=str(result.get("overall_analysis") or ""),
        vocabulary_feedback=str(result.get("vocabulary_feedback") or ""),
        coherence_feedback=str(result.get("coherence_feedback") or ""),
        grammar_feedback=str(result.get("grammar_feedback") or ""),
        task_response_feedback=str(result.get("task_response_feedback") or ""),
        student_band=student_band,
        step_up_band=min(student_band + 0.5, 9.0),
        target_band=min(student_band + 1.5, 9.0),
        step_up_analysis=str(result.get("step_up_analysis") or ""),
        target_analysis=str(result.get("target_analysis") or ""),
        key_improvements=key_improvements,
        sentence_comparisons=comparisons,
        validation_warnings=validation_warnings,
        references=[
            ReferenceEssay(
                id=r.parent_id,
                text=r.text,
                band=r.metadata.get("band_overall", 0),
                similarity_score=r.score,
            )
            for r in all_refs
        ],
    )
