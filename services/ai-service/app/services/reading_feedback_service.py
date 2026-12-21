import logging
import time

from fastapi import HTTPException

from app.config import settings
from app.prompts.reading_explain import build_reading_prompt
from app.schemas.rag_feedback import (
    CriterionScore,
    Evidence,
    RagFeedbackEnvelope,
    Suggestion as EnvelopeSuggestion,
)
from app.schemas.reading import ReadingExplainRequest
from app.services import llm_service, search_service

logger = logging.getLogger(__name__)


async def _corpus_hints(question: str, question_type: str) -> str:
    """1-2 retrieved reading_samples strategy guides. Empty on failure."""
    try:
        query = f"{question_type} {question}".strip()
        results = await search_service.search(
            collection=settings.qdrant_collection_reading,
            query=query,
            top_k=2,
            filters={"question_type": question_type} if question_type else {},
        )
        if not results and question_type:
            results = await search_service.search(
                collection=settings.qdrant_collection_reading,
                query=query,
                top_k=2,
                filters={},
            )
        if not results:
            return ""
        parts: list[str] = []
        for r in results:
            meta = r.metadata or {}
            skill = meta.get("skill", "reading")
            parts.append(f"--- {r.id} (skill: {skill}) ---\n{(r.text or '')[:500]}")
        return "\n\n".join(parts)
    except Exception as exc:
        logger.warning("reading corpus RAG failed, continuing without hints: %s", exc)
        return ""


async def explain_item(req: ReadingExplainRequest) -> RagFeedbackEnvelope:
    t0 = time.time()
    if not req.passage_text or len(req.passage_text.strip()) < 20:
        raise HTTPException(status_code=422, detail="passage_text is required and must be >= 20 chars")

    corpus_hints = await _corpus_hints(req.question, req.question_type)

    prompt = build_reading_prompt(
        question_type=req.question_type,
        passage=req.passage_text,
        question=req.question,
        options=req.options,
        user_answer=req.user_answer,
        correct_answer=req.correct_answer,
        corpus_hints=corpus_hints or None,
    )

    try:
        result = await llm_service.generate(
            prompt_template="{prompt}",
            variables={"prompt": prompt},
            expect_json=True,
        )
    except Exception as exc:
        logger.warning("reading explain LLM call failed: %s", exc)
        raise HTTPException(status_code=503, detail="Reading explainer temporarily unavailable")

    t_llm = time.time()
    logger.info("reading.explain: llm took %.1fms", (t_llm - t0) * 1000)

    explanation = str(result.get("explanation", "")).strip()
    quote = str(result.get("passage_quote", "")).strip()
    distractor = str(result.get("distractor_analysis", "")).strip()
    suggestions_raw = result.get("suggestions", [])
    if not isinstance(suggestions_raw, list):
        suggestions_raw = []

    # Passage quote is the sole evidence item; distractor analysis is folded
    # into the comprehension comment so learners see it directly.
    evidence: list[Evidence] = []
    if quote:
        evidence.append(Evidence(
            id="passage-quote",
            text=quote[:2000],
            source="passage:inline",
            relevance=1.0,
        ))

    comment = explanation
    if distractor and distractor.lower() not in comment.lower():
        comment = f"{comment}\n\n{distractor}" if comment else distractor

    if not comment:
        raise HTTPException(status_code=502, detail="Failed to generate answer explanation.")

    return RagFeedbackEnvelope(
        item_id=req.item_id,
        domain="reading",
        overall_band=None,
        criteria=[CriterionScore(
            name="comprehension",
            band=0.0,
            comment=comment,
            evidence_ids=[e.id for e in evidence],
        )],
        evidence=evidence,
        suggestions=[
            EnvelopeSuggestion(text=str(s), target="comprehension")
            for s in suggestions_raw
            if isinstance(s, str) and s.strip()
        ],
        raw_llm_json="",
    )
