import asyncio
import json
import logging
import re
import time

from fastapi import HTTPException
from langchain_core.exceptions import OutputParserException

from app.config import settings
from app.prompts.grammar_detect import GRAMMAR_BATCH_DETECT_PROMPT, GRAMMAR_DETECT_PROMPT
from app.prompts.grammar_explain import GRAMMAR_BATCH_EXPLAIN_PROMPT, GRAMMAR_EXPLAIN_PROMPT
from app.schemas import (
    GrammarBatchDetectItem,
    GrammarBatchDetectItemResult,
    GrammarBatchDetectResponse,
    GrammarBatchExplainResponse,
    GrammarBatchItemResult,
    GrammarDetectRequest,
    GrammarDetectResponse,
    GrammarErrorItem,
    GrammarEvidenceStatus,
    GrammarExplainRequest,
    GrammarExplainResponse,
    SearchResult,
)
from app.schemas.rag_feedback import Evidence
from app.services import llm_service, search_service

logger = logging.getLogger(__name__)

VALID_CATEGORIES = {"tense", "subject-verb", "word-order", "article", "preposition", "pronoun", "collocation", "other"}
DETECT_PARSE_ERROR = "Grammar analysis could not be parsed; please retry."
DEFAULT_BULK_CHUNK_SIZE = 6
DEFAULT_DETECT_MAX_CHUNK_CHARS = 4000


def _format_relevant_rules(rules: list[Evidence]) -> str:
    if not rules:
        return "No relevant grammar rules found in the knowledge base."
    return "\n\n".join(f"[{rule.id}] {rule.text}" for rule in rules)


def format_grammar_rules_for_gr_evidence(
    rules: list[SearchResult],
    max_chars_per_rule: int = 400,
) -> str:
    """Format grammar rules for inclusion in the writing grade `gr` evidence block.

    Slightly tighter than the full explain prompt formatter: a 400-char cap per
    rule keeps the `gr` block compact so it does not crowd out the per-criterion
    essay excerpts. Falls back to an explicit "no rules" sentinel so the LLM
    never sees an empty block.
    """
    if not rules:
        return "No grammar rules retrieved for this criterion."
    parts: list[str] = []
    for i, rule in enumerate(rules, 1):
        text = (getattr(rule, "text", "") or "").strip()
        if not text:
            continue
        text = text[:max_chars_per_rule].rstrip()
        parts.append(f"--- Rule {i} --- [{rule.id}]\n{text}")
    if not parts:
        return "No grammar rules retrieved for this criterion."
    return "\n\n".join(parts)


def _parse_category(category: object) -> str:
    if not isinstance(category, str):
        return "other"
    normalized = category.lower().strip()
    return normalized if normalized in VALID_CATEGORIES else "other"


def _parse_grammar_response(
    raw_result: object, citations: list[Evidence], evidence_status: GrammarEvidenceStatus,
) -> GrammarExplainResponse:
    # Groq can return a text wrapper when its JSON retry fails.
    invalid = "Grammar explanation could not be parsed; please retry."
    if not isinstance(raw_result, dict):
        raise HTTPException(status_code=502, detail=invalid)
    fields = [raw_result.get(key) for key in ("explanation", "rule_description", "correct_form")]
    if not all(isinstance(field, str) and field.strip() for field in fields):
        raise HTTPException(status_code=502, detail=invalid)
    explanation, rule_description, correct_form = (field.strip() for field in fields)
    raw_examples = raw_result.get("examples")
    examples = (
        [ex.strip() for ex in raw_examples if isinstance(ex, str) and ex.strip()]
        if isinstance(raw_examples, list) else []
    )
    category = _parse_category(raw_result.get("category"))
    return GrammarExplainResponse(
        explanation=explanation,
        rule_description=rule_description,
        correct_form=correct_form,
        examples=examples,
        category=category,
        citations=citations,
        evidence_status=evidence_status,
    )


async def _retrieve_grammar_evidence(error_text: str) -> tuple[list[Evidence], GrammarEvidenceStatus]:
    citations: list[Evidence] = []
    try:
        hits = await search_service.search(
            collection=settings.qdrant_collection_grammar,
            query=error_text,
            top_k=3,
            filters={},
        )
    except Exception as exc:
        logger.warning("grammar: rule search failed (%s)", type(exc).__name__)
        return [], "kb_unavailable"
    citations = [
        Evidence(
            id=hit.id,
            text=hit.text[:2000],
            source=settings.qdrant_collection_grammar,
            relevance=min(1.0, hit.score),
        )
        for hit in hits
        if hit.id and hit.text.strip() and hit.score >= settings.min_grammar_rag_score
    ]
    return citations, ("grounded" if citations else "insufficient_evidence")


async def explain_single(request: GrammarExplainRequest) -> GrammarExplainResponse:
    """Explain a single grammar error."""
    t0 = time.time()
    citations, evidence_status = await _retrieve_grammar_evidence(request.error_text)
    t_search = time.time()
    logger.info("grammar: search took %.1fms", (t_search - t0) * 1000)

    variables = {
        "error_text": request.error_text,
        "context": request.context,
        "correct_form": request.correct_form,
        "language": request.language,
        "relevant_rules": _format_relevant_rules(citations),
    }

    try:
        result = await llm_service.generate(
            prompt_template=GRAMMAR_EXPLAIN_PROMPT,
            variables=variables,
            expect_json=True,
        )
    except asyncio.TimeoutError:
        raise HTTPException(status_code=504, detail="Grammar explanation timed out") from None
    except OutputParserException as exc:
        logger.warning("Grammar explanation JSON parse failed")
        raise HTTPException(status_code=502, detail="Grammar explanation could not be parsed; please retry.") from exc
    except Exception as exc:
        logger.warning("Grammar explanation provider failed (%s)", type(exc).__name__)
        raise HTTPException(status_code=502, detail="Grammar explanation failed; please retry.") from exc

    t_llm = time.time()
    logger.info("grammar: llm took %.1fms, total %.1fms", (t_llm - t_search) * 1000, (t_llm - t0) * 1000)
    return _parse_grammar_response(result, citations, evidence_status)


async def _explain_one(
    request: GrammarExplainRequest, edit_id: str, semaphore: asyncio.Semaphore
) -> GrammarBatchItemResult:
    async with semaphore:
        try:
            result = await asyncio.wait_for(explain_single(request), timeout=30)
        except Exception as exc:
            logger.warning("Grammar batch item failed (%s)", type(exc).__name__)
            return GrammarBatchItemResult(
                edit_id=edit_id, error_text=request.error_text, status="failed",
                error="Grammar explanation unavailable; please retry.",
            )
        return GrammarBatchItemResult(edit_id=edit_id, error_text=request.error_text, status="ok", result=result)


def _unique_batch_ids(supplied_ids: list[str | None], prefix: str, error_detail: str) -> list[str]:
    supplied = [item_id for item_id in supplied_ids if item_id]
    reserved = set(supplied)
    if len(reserved) != len(supplied):
        raise HTTPException(status_code=422, detail=error_detail)
    after_batch = len(supplied_ids) + 1
    ids: list[str] = []
    for i, item_id in enumerate(supplied_ids, 1):
        if item_id:
            ids.append(item_id)
            continue
        generated = f"{prefix}-{i}"
        while generated in reserved:
            generated = f"{prefix}-{after_batch}"
            after_batch += 1
        ids.append(generated)
    return ids


def _batch_edit_ids(requests: list[GrammarExplainRequest]) -> list[str]:
    return _unique_batch_ids([req.edit_id for req in requests], "edit", "Batch edit IDs must be unique.")


async def _explain_chunk(
    chunk: list[tuple[int, GrammarExplainRequest, str, list[Evidence], GrammarEvidenceStatus]],
    chunk_semaphore: asyncio.Semaphore,
    fallback_semaphore: asyncio.Semaphore,
) -> list[tuple[int, GrammarBatchItemResult]]:
    deduped_rules: dict[str, Evidence] = {}
    edits_payload: list[dict] = []
    for _, req, edit_id, citations, _ in chunk:
        for rule in citations:
            deduped_rules.setdefault(rule.id, rule)
        edits_payload.append({
            "edit_id": edit_id,
            "error_text": req.error_text,
            "context": req.context,
            "correct_form": req.correct_form,
            "language": req.language,
            "rule_ids": [rule.id for rule in citations],
        })

    by_id: dict[str, dict] = {}
    async with chunk_semaphore:
        try:
            raw_bulk = await asyncio.wait_for(
                llm_service.generate(
                    prompt_template=GRAMMAR_BATCH_EXPLAIN_PROMPT,
                    variables={
                        "relevant_rules": _format_relevant_rules(list(deduped_rules.values())),
                        "edits_json": json.dumps(edits_payload, ensure_ascii=False),
                    },
                    expect_json=True,
                    max_tokens=4096,
                ),
                timeout=45,
            )
            raw_items = raw_bulk.get("items") if isinstance(raw_bulk, dict) else None
            if isinstance(raw_items, list):
                for entry in raw_items:
                    if isinstance(entry, dict) and isinstance(entry.get("edit_id"), str):
                        by_id.setdefault(entry["edit_id"], entry)
        except Exception as exc:
            logger.warning("Grammar bulk explain chunk failed (%s); falling back per edit", type(exc).__name__)

    resolved: dict[int, GrammarBatchItemResult] = {}
    missing: list[tuple[int, GrammarExplainRequest, str]] = []
    for pos, req, edit_id, citations, evidence_status in chunk:
        raw_item = by_id.get(edit_id)
        if raw_item is not None:
            try:
                parsed = _parse_grammar_response(raw_item, citations, evidence_status)
                resolved[pos] = GrammarBatchItemResult(
                    edit_id=edit_id, error_text=req.error_text, status="ok", result=parsed
                )
                continue
            except HTTPException:
                pass
        missing.append((pos, req, edit_id))

    if missing:
        fallback_results = await asyncio.gather(*(
            _explain_one(req, edit_id, fallback_semaphore) for _, req, edit_id in missing
        ))
        for (pos, _, _), item_result in zip(missing, fallback_results, strict=True):
            resolved[pos] = item_result

    return [(pos, resolved[pos]) for pos, _, _, _, _ in chunk]


async def explain_batch(
    requests: list[GrammarExplainRequest],
    max_concurrent: int = 8,
    bulk_chunk_size: int = DEFAULT_BULK_CHUNK_SIZE,
) -> GrammarBatchExplainResponse:
    """Explain edits in bulk LLM chunks with per-edit ID preservation and fallback."""
    edit_ids = _batch_edit_ids(requests)
    if not requests:
        return GrammarBatchExplainResponse(results=[], failed_count=0, total_count=0, items=[])

    semaphore = asyncio.Semaphore(min(max_concurrent, 10))
    if len(requests) == 1 or bulk_chunk_size <= 1:
        items = list(await asyncio.gather(*(
            _explain_one(req, edit_id, semaphore)
            for req, edit_id in zip(requests, edit_ids, strict=True)
        )))
    else:
        async def _fetch(req: GrammarExplainRequest):
            async with semaphore:
                return await _retrieve_grammar_evidence(req.error_text)

        evidence_list = await asyncio.gather(*(_fetch(req) for req in requests))
        records = [
            (idx, req, edit_id, citations, status)
            for idx, (req, edit_id, (citations, status)) in enumerate(
                zip(requests, edit_ids, evidence_list, strict=True)
            )
        ]
        # ponytail: cap concurrent bulk chunks to 4 (matches 4 Groq keys, avoids TPM bursts)
        chunk_semaphore = asyncio.Semaphore(min(max_concurrent, 4))
        chunks = [records[i:i + bulk_chunk_size] for i in range(0, len(records), bulk_chunk_size)]
        chunk_outputs = await asyncio.gather(*(
            _explain_chunk(chunk, chunk_semaphore, semaphore) for chunk in chunks
        ))
        ordered: list[GrammarBatchItemResult | None] = [None] * len(requests)
        for chunk_result in chunk_outputs:
            for pos, item in chunk_result:
                ordered[pos] = item
        items = [item for item in ordered if item is not None]

    explanations = [item.result for item in items if item.result is not None]
    return GrammarBatchExplainResponse(
        results=explanations,
        failed_count=len(items) - len(explanations),
        total_count=len(items),
        items=items,
    )


def _find_edit(essay: str, quote: str, context: str, used: set[int]) -> int | None:
    """Prefer verbatim context; do not guess when only an ambiguous quote matches."""
    beginning = r"(?<!\w)" if quote[0].isalnum() else ""
    ending = r"(?!\w)" if quote[-1].isalnum() else ""
    pattern = re.compile(beginning + re.escape(quote) + ending)
    context_start = essay.find(context) if quote in context else -1
    if context_start >= 0:
        while context_start >= 0:
            end = context_start + len(context)
            for match in pattern.finditer(essay, context_start):
                if match.end() > end:
                    break
                if match.start() not in used:
                    return match.start()
            context_start = essay.find(context, end)
        return None

    matches = (match.start() for match in pattern.finditer(essay) if match.start() not in used)
    start = next(matches, None)
    return start if next(matches, None) is None else None


def _build_error_items(essay: str, raw_errors: object, max_errors: int) -> list[GrammarErrorItem]:
    if not isinstance(raw_errors, list):
        raise HTTPException(status_code=502, detail=DETECT_PARSE_ERROR)
    items: list[GrammarErrorItem] = []
    used_spans: dict[str, set[int]] = {}
    seen_contexts: set[tuple[str, str]] = set()
    for item in raw_errors:
        if not isinstance(item, dict):
            continue
        fields = [item.get(key) for key in ("error_text", "context", "correct_form")]
        if not all(isinstance(field, str) and field.strip() for field in fields):
            continue
        error_text, context, correct_form = (field.strip() for field in fields)
        used = used_spans.setdefault(error_text, set())
        start = _find_edit(essay, error_text, context, used)
        if start is None and (error_text, context) in seen_contexts:
            continue
        if start is not None:
            used.add(start)
        seen_contexts.add((error_text, context))
        items.append(
            GrammarErrorItem(
                error_text=error_text,
                context=context,
                correct_form=correct_form,
                edit_id=f"edit-{len(items) + 1}",
                span_start=start,
                span_end=start + len(error_text) if start is not None else None,
            )
        )
        if len(items) >= max_errors:
            break
    if raw_errors and not items:
        raise HTTPException(status_code=502, detail=DETECT_PARSE_ERROR)
    return items


async def detect(request: GrammarDetectRequest) -> GrammarDetectResponse:
    """Detect grammatical errors and distinguish provider failure from a clean essay."""
    t0 = time.time()
    # Pass the task prompt as additional context so the LLM can distinguish
    # real grammatical mistakes from intentional paraphrases of the prompt
    # (e.g. "the chart shows" repeats in the task itself).
    task_context = (
        f"\n\nThe student was responding to this task prompt (for context only — do not flag phrases that are direct quotes of it):\n<task>\n{request.task}\n</task>\n"
        if request.task
        else ""
    )
    variables = {
        "essay": request.essay,
        "max_errors": request.max_errors,
        "task_context": task_context,
    }

    try:
        result = await llm_service.generate(
            prompt_template=GRAMMAR_DETECT_PROMPT,
            variables=variables,
            expect_json=True,
        )
    except asyncio.TimeoutError:
        logger.warning("Grammar detect timed out for essay length=%d", len(request.essay))
        raise HTTPException(status_code=504, detail="Grammar detection timed out")
    except OutputParserException as exc:
        logger.warning("Grammar detect LLM JSON parse failed")
        raise HTTPException(status_code=502, detail=DETECT_PARSE_ERROR) from exc
    except Exception as exc:
        logger.warning("Grammar detect provider failed (%s)", type(exc).__name__)
        raise HTTPException(status_code=502, detail="Grammar detection failed; please retry.") from exc

    raw_errors = result.get("errors") if isinstance(result, dict) else None
    items = _build_error_items(request.essay, raw_errors, request.max_errors)

    logger.info(
        "grammar.detect: %d errors, took %.1fms",
        len(items),
        (time.time() - t0) * 1000,
    )
    return GrammarDetectResponse(errors=items)


def _pack_detect_chunks(
    records: list[tuple[int, GrammarBatchDetectItem, str]],
    chunk_size: int,
    max_chunk_chars: int,
) -> list[list[tuple[int, GrammarBatchDetectItem, str]]]:
    chunks: list[list[tuple[int, GrammarBatchDetectItem, str]]] = []
    current: list[tuple[int, GrammarBatchDetectItem, str]] = []
    current_chars = 0
    for record in records:
        item_chars = len(record[1].essay) + len(record[1].task or "")
        if current and (len(current) >= chunk_size or current_chars + item_chars > max_chunk_chars):
            chunks.append(current)
            current = []
            current_chars = 0
        current.append(record)
        current_chars += item_chars
    if current:
        chunks.append(current)
    return chunks


async def _detect_one_fallback(item: GrammarBatchDetectItem, case_id: str) -> GrammarBatchDetectItemResult:
    try:
        response = await detect(
            GrammarDetectRequest(essay=item.essay, task=item.task, max_errors=item.max_errors)
        )
        return GrammarBatchDetectItemResult(case_id=case_id, status="ok", errors=response.errors)
    except HTTPException as exc:
        return GrammarBatchDetectItemResult(
            case_id=case_id,
            status="failed",
            error=str(exc.detail),
            http_status=exc.status_code,
        )


async def _detect_chunk(
    chunk: list[tuple[int, GrammarBatchDetectItem, str]],
    chunk_semaphore: asyncio.Semaphore,
) -> list[tuple[int, GrammarBatchDetectItemResult]]:
    if len(chunk) == 1:
        pos, item, case_id = chunk[0]
        return [(pos, await _detect_one_fallback(item, case_id))]

    inputs_payload = [
        {
            "case_id": case_id,
            "essay": item.essay,
            "max_errors": item.max_errors,
            **({"task": item.task} if item.task else {}),
        }
        for _, item, case_id in chunk
    ]
    by_id: dict[str, object] = {}
    async with chunk_semaphore:
        try:
            raw_bulk = await asyncio.wait_for(
                llm_service.generate(
                    prompt_template=GRAMMAR_BATCH_DETECT_PROMPT,
                    variables={"inputs_json": json.dumps(inputs_payload, ensure_ascii=False)},
                    expect_json=True,
                    max_tokens=4096,
                ),
                timeout=45,
            )
            raw_cases = raw_bulk.get("cases") if isinstance(raw_bulk, dict) else None
            if isinstance(raw_cases, list):
                for entry in raw_cases:
                    if isinstance(entry, dict) and isinstance(entry.get("case_id"), str):
                        by_id.setdefault(entry["case_id"], entry.get("errors"))
        except Exception as exc:
            logger.warning("Grammar bulk detect chunk failed (%s); falling back per case", type(exc).__name__)

    resolved: dict[int, GrammarBatchDetectItemResult] = {}
    missing: list[tuple[int, GrammarBatchDetectItem, str]] = []
    for pos, item, case_id in chunk:
        if case_id in by_id:
            try:
                errors = _build_error_items(item.essay, by_id[case_id], item.max_errors)
                resolved[pos] = GrammarBatchDetectItemResult(case_id=case_id, status="ok", errors=errors)
                continue
            except HTTPException:
                pass
        missing.append((pos, item, case_id))

    if missing:
        fallbacks = await asyncio.gather(*(
            _detect_one_fallback(item, case_id) for _, item, case_id in missing
        ))
        for (pos, _, _), result in zip(missing, fallbacks, strict=True):
            resolved[pos] = result

    return [(pos, resolved[pos]) for pos, _, _ in chunk]


async def detect_batch(
    items: list[GrammarBatchDetectItem],
    chunk_size: int = DEFAULT_BULK_CHUNK_SIZE,
    max_chunk_chars: int = DEFAULT_DETECT_MAX_CHUNK_CHARS,
) -> GrammarBatchDetectResponse:
    """Detect grammatical errors across multiple texts in bulk chunks with per-case fallback."""
    case_ids = _unique_batch_ids([item.case_id for item in items], "case", "Batch case IDs must be unique.")
    if not items:
        return GrammarBatchDetectResponse(items=[], failed_count=0, total_count=0)

    records = [(idx, item, cid) for idx, (item, cid) in enumerate(zip(items, case_ids, strict=True))]
    chunks = _pack_detect_chunks(records, max(1, chunk_size), max_chunk_chars)
    chunk_semaphore = asyncio.Semaphore(4)
    chunk_outputs = await asyncio.gather(*(_detect_chunk(chunk, chunk_semaphore) for chunk in chunks))

    ordered: list[GrammarBatchDetectItemResult | None] = [None] * len(items)
    for chunk_result in chunk_outputs:
        for pos, res in chunk_result:
            ordered[pos] = res
    results = [res for res in ordered if res is not None]
    failed = sum(1 for res in results if res.status != "ok")
    return GrammarBatchDetectResponse(items=results, failed_count=failed, total_count=len(results))
