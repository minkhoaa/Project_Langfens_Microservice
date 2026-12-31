import asyncio
from difflib import SequenceMatcher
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
    raw_result: object,
    citations: list[Evidence],
    evidence_status: GrammarEvidenceStatus,
    inferred_category: str | None = None,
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
    # Reconcile high-confidence structural tags when LLM mislabels preposition/conjunction edits as tense/other.
    if inferred_category in ("preposition", "word-order") and category in ("tense", "other"):
        category = inferred_category
    return GrammarExplainResponse(
        explanation=explanation,
        rule_description=rule_description,
        correct_form=correct_form,
        examples=examples,
        category=category,
        citations=citations,
        evidence_status=evidence_status,
    )


_CONCESSION_PREP_WORDS = frozenset({"despite", "spite", "due", "owing", "during"})
_SUBORDINATOR_WORDS = frozenset({
    "although", "though", "whereas", "while", "because", "since", "unless", "until",
})
_PREP_PHRASE_MARKERS = ("in spite of", "because of", "due to", "owing to", "despite")
_SUBORDINATOR_PHRASE_MARKERS = ("even though", "although", "though", "because", "while", "whereas")
_CONCESSION_RAG_KEYWORDS = (
    "despite", "spite", "although", "though", "conjunction", "subordinat",
    "clause", "because", "due to", "during", "while", "whereas",
)
_PLURAL_QUANTIFIERS = frozenset({
    "many", "several", "two", "three", "four", "five", "few", "some", "all", "most", "these", "those",
})
_SV_PAIRS = frozenset({
    frozenset({"is", "are"}),
    frozenset({"was", "were"}),
    frozenset({"has", "have"}),
    frozenset({"do", "does"}),
})
_TENSE_AUX_PAIRS = frozenset({
    frozenset({"is", "was"}),
    frozenset({"are", "were"}),
    frozenset({"has", "had"}),
    frozenset({"have", "had"}),
    frozenset({"do", "did"}),
    frozenset({"does", "did"}),
    frozenset({"will", "would"}),
    frozenset({"can", "could"}),
})
_ARTICLE_TOKENS = frozenset({"a", "an", "the"})
_PREPOSITION_TOKENS = frozenset({
    "in", "on", "at", "to", "for", "of", "by", "with", "from", "into", "onto",
    "during", "since", "about", "between", "among", "despite", "over", "under", "through",
})
_PRONOUN_TOKENS = frozenset({
    "i", "me", "my", "myself", "you", "yourself", "yourselves",
    "he", "him", "his", "himself", "she", "her", "hers", "herself",
    "it", "its", "it's", "itself", "we", "us", "our", "ourselves",
    "they", "them", "their", "themselves",
    "who", "whom", "which", "that", "whose", "this", "these", "those",
})
_COLLOCATION_VERBS = frozenset({
    "do", "did", "make", "made", "take", "took", "give", "gave",
    "have", "had", "get", "got", "conduct", "conducted", "pose", "posed",
    "draw", "drew", "reach", "reached", "meet", "met", "cause", "caused",
})


def _diff_span_tokens(error_text: str, correct_form: str) -> tuple[list[str], list[str]]:
    """Return lowercased tokens that actually changed between error_text and correct_form."""
    err_tokens = re.findall(r"[a-z']+", (error_text or "").lower())
    cor_tokens = re.findall(r"[a-z']+", (correct_form or "").lower())
    if not err_tokens or not cor_tokens:
        return err_tokens, cor_tokens
    matcher = SequenceMatcher(None, err_tokens, cor_tokens)
    removed: list[str] = []
    added: list[str] = []
    for tag, i1, i2, j1, j2 in matcher.get_opcodes():
        if tag in ("replace", "delete"):
            removed.extend(err_tokens[i1:i2])
        if tag in ("replace", "insert"):
            added.extend(cor_tokens[j1:j2])
    return removed, added


def _is_concession_subordinator_error(
    err: str, cor: str, err_tokens: list[str], removed: set[str], added: set[str],
) -> bool:
    changed = removed | added
    if not changed:
        return False
    prep_to_sub = (
        ((removed & _CONCESSION_PREP_WORDS) or any(p in err for p in _PREP_PHRASE_MARKERS))
        and ((added & _SUBORDINATOR_WORDS) or any(s in cor for s in _SUBORDINATOR_PHRASE_MARKERS))
        and bool(changed & (_CONCESSION_PREP_WORDS | _SUBORDINATOR_WORDS | {"of", "to", "even", "in"}))
    )
    sub_to_prep = bool((removed & _SUBORDINATOR_WORDS) and (added & _CONCESSION_PREP_WORDS))
    despite_of = "despite" in err_tokens and "of" in removed
    return prep_to_sub or sub_to_prep or despite_of


def _infer_grammar_analysis(error_text: str, context: str, correct_form: str) -> tuple[str | None, str, bool]:
    """Deterministic (category, retrieval_hint, is_concession_subordinator) based on changed span tokens."""
    err = (error_text or "").strip().lower()
    cor = (correct_form or "").strip().lower()
    ctx = (context or "").strip().lower()
    err_tokens = re.findall(r"[a-z']+", err)
    cor_tokens = re.findall(r"[a-z']+", cor)
    removed_list, added_list = _diff_span_tokens(error_text, correct_form)
    removed, added = set(removed_list), set(added_list)
    changed = removed | added

    # 1. Preposition vs subordinating conjunction (e.g., despite + clause -> although; because of -> because)
    if _is_concession_subordinator_error(err, cor, err_tokens, removed, added):
        return (
            "preposition",
            "preposition vs subordinating conjunction despite in spite of takes noun phrase although takes subject and verb clause",
            True,
        )

    # 1b. Double conjunction (although...but / because...so)
    if (
        (("although" in err_tokens or "though" in err_tokens) and "but" in removed)
        or (("because" in err_tokens or "since" in err_tokens) and "so" in removed)
    ):
        return (
            "word-order",
            "double conjunction do not pair although with but or because with so",
            False,
        )

    # 2. Word order / embedded indirect question
    if err_tokens and sorted(err_tokens) == sorted(cor_tokens) and err_tokens != cor_tokens:
        return ("word-order", "word-order embedded indirect question statement order adverb position", False)
    if (
        removed
        and removed <= {"do", "does", "did"}
        and not added
        and any(w in ctx for w in ("why ", "how ", "where ", "what ", "when ", "whether "))
    ):
        return ("word-order", "word-order embedded indirect question statement order", False)

    # 3. Articles (only when changed tokens are articles)
    if changed and changed <= _ARTICLE_TOKENS:
        return ("article", "article definite indefinite a an the countable uncountable noun", False)

    # 4. Prepositions (only when changed tokens are prepositions, or prep + gerund)
    if changed and changed <= _PREPOSITION_TOKENS:
        return ("preposition", "preposition time place dependent at on in of to for about between among", False)
    if len(removed_list) == 1 and len(added_list) == 1 and added_list[0].endswith("ing"):
        try:
            idx = err_tokens.index(removed_list[0])
        except ValueError:
            idx = -1
        if idx > 0 and err_tokens[idx - 1] in _PREPOSITION_TOKENS:
            return ("preposition", "preposition followed by gerund -ing verb form", False)

    # 5. Pronouns (only when changed tokens are pronouns — never triggered by unchanged pronouns in the span)
    if changed and changed <= _PRONOUN_TOKENS:
        return ("pronoun", "pronoun subject object reflexive relative demonstrative who whom which that its myself", False)

    # 6. Subject-verb agreement (pure SV pair or -s/-es/-ies present inflection, excluding plural nouns)
    if len(removed_list) == 1 and len(added_list) == 1:
        r, a = removed_list[0], added_list[0]
        if frozenset({r, a}) in _SV_PAIRS:
            return ("subject-verb", "subject-verb agreement singular plural subject number of", False)
        is_s_inflection = (
            r + "s" == a
            or r + "es" == a
            or a + "s" == r
            or a + "es" == r
            or (r.endswith("y") and r[:-1] + "ies" == a)
            or (a.endswith("y") and a[:-1] + "ies" == r)
        )
        if is_s_inflection:
            try:
                idx = err_tokens.index(r)
            except ValueError:
                idx = -1
            if idx > 0 and err_tokens[idx - 1] in _PLURAL_QUANTIFIERS:
                return ("other", "plural countable noun suffix -s after quantifier", False)
            return ("subject-verb", "subject-verb agreement singular plural subject number of", False)

    # 7. Tense (only when verb/auxiliary actually changed)
    if ("since" in ctx or "for " in ctx) and ({"has", "have"} & added):
        return ("tense", "tense present perfect with since and for state continuing to present", False)
    if "had" in changed and (removed_list or added_list):
        return ("tense", "tense past perfect earlier event had past participle", False)
    if len(removed_list) == 1 and len(added_list) == 1:
        r, a = removed_list[0], added_list[0]
        if (
            frozenset({r, a}) in _TENSE_AUX_PAIRS
            or r + "ed" == a
            or r + "d" == a
            or a + "ed" == r
            or a + "d" == r
            or (r.endswith("s") and a.endswith("ed"))
        ):
            return ("tense", "tense past simple completed event finished time marker", False)
    if (
        changed
        and any(m in ctx for m in ("yesterday", "last ", "ago", "in 19", "in 20", "previous"))
        and not (changed & (_CONCESSION_PREP_WORDS | _SUBORDINATOR_WORDS | _ARTICLE_TOKENS | _PREPOSITION_TOKENS | _PRONOUN_TOKENS))
    ):
        return ("tense", "tense past simple completed event finished time marker", False)

    # 8. Collocations
    if (removed & _COLLOCATION_VERBS) and (added & _COLLOCATION_VERBS):
        return ("collocation", "collocation verb noun make do take conduct pose draw", False)

    return (None, "", False)


def _infer_grammar_hint(error_text: str, context: str, correct_form: str) -> str:
    """Deterministic sub-rule hint for structured grammar KB retrieval."""
    _, hint, _ = _infer_grammar_analysis(error_text, context, correct_form)
    return hint


def _hit_matches_analysis(
    hit: SearchResult,
    inferred_category: str | None,
    is_concession_subordinator: bool,
) -> bool:
    if inferred_category:
        hit_cat = str((hit.metadata or {}).get("category") or "").strip().lower()
        if hit_cat and hit_cat != inferred_category:
            return False
    if is_concession_subordinator:
        lower_text = (hit.text or "").lower()
        if not any(kw in lower_text for kw in _CONCESSION_RAG_KEYWORDS):
            return False
    return True


async def _retrieve_grammar_evidence(
    error_text: str,
    context: str = "",
    correct_form: str = "",
) -> tuple[list[Evidence], GrammarEvidenceStatus]:
    citations: list[Evidence] = []
    inferred_category, inferred_hint, is_concession_subordinator = _infer_grammar_analysis(
        error_text, context, correct_form,
    )
    has_correction = bool(correct_form and correct_form.strip())
    removed_tokens, added_tokens = (
        _diff_span_tokens(error_text, correct_form) if has_correction else ([], [])
    )
    query_parts = []
    if inferred_category:
        query_parts.append(f"Category: {inferred_category}")
    if inferred_hint:
        query_parts.append(f"Rule: {inferred_hint}")
    if has_correction and (removed_tokens or added_tokens):
        wrong_part = " ".join(removed_tokens) or "(missing)"
        fixed_part = " ".join(added_tokens) or "(omit)"
        query_parts.append(f"Change: {wrong_part} -> {fixed_part}")
    if has_correction or inferred_category or inferred_hint:
        query_parts.append(f"Error: {error_text.strip()}")
    else:
        query_parts.append(error_text.strip())
    if has_correction:
        query_parts.append(f"Correction: {correct_form.strip()}")
    # Only include full sentence context for tiny unclassified spans so unrelated clauses do not pollute RAG.
    if not inferred_category and context and context.strip() and len(error_text.strip().split()) <= 2:
        query_parts.append(f"Sentence: {context.strip()}")
    query = "\n".join(query_parts)

    try:
        hits = await search_service.search(
            collection=settings.qdrant_collection_grammar,
            query=query,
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
        if hit.id
        and hit.text.strip()
        and hit.score >= settings.min_grammar_rag_score
        and _hit_matches_analysis(hit, inferred_category, is_concession_subordinator)
    ]
    return citations, ("grounded" if citations else "insufficient_evidence")


async def explain_single(request: GrammarExplainRequest) -> GrammarExplainResponse:
    """Explain a single grammar error."""
    t0 = time.time()
    inferred_category, _, _ = _infer_grammar_analysis(
        request.error_text, request.context, request.correct_form,
    )
    citations, evidence_status = await _retrieve_grammar_evidence(
        request.error_text, request.context, request.correct_form,
    )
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
    parsed = _parse_grammar_response(result, citations, evidence_status, inferred_category=inferred_category)
    return _validate_grammar_explanation(request, parsed)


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
                inferred_category, _, _ = _infer_grammar_analysis(
                    req.error_text, req.context, req.correct_form,
                )
                parsed = _parse_grammar_response(
                    raw_item, citations, evidence_status, inferred_category=inferred_category,
                )
                parsed = _validate_grammar_explanation(req, parsed)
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
                return await _retrieve_grammar_evidence(req.error_text, req.context, req.correct_form)

        evidence_list = await asyncio.gather(*(_fetch(req) for req in requests))
        records = [
            (idx, req, edit_id, citations, status)
            for idx, (req, edit_id, (citations, status)) in enumerate(
                zip(requests, edit_ids, evidence_list, strict=True)
            )
        ]
        # Cap concurrent bulk chunks to 4 to match the 4 Groq keys and avoid TPM bursts.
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


def _quote_pattern(quote: str) -> re.Pattern[str]:
    beginning = r"(?<!\w)" if quote[0].isalnum() else ""
    ending = r"(?!\w)" if quote[-1].isalnum() else ""
    return re.compile(beginning + re.escape(quote) + ending)


def _find_edit(essay: str, quote: str, context: str, used: set[int]) -> int | None:
    """Prefer verbatim context; do not guess when only an ambiguous quote matches."""
    pattern = _quote_pattern(quote)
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


# Some repeated words are grammatical (e.g. "had had", "that that", "very
# very"). This guard intentionally catches newly introduced content-word
# duplication across a replacement boundary, not every possible grammar error.
_REPEAT_COMPATIBLE_WORDS = frozenset({
    "a", "an", "the", "had", "has", "have", "that", "this", "which", "what",
    "who", "whom", "where", "when", "there", "is", "was", "are", "were", "be",
    "been", "being", "do", "does", "did", "can", "will", "may", "might",
    "could", "would", "should", "must", "very", "really", "so", "too", "quite",
    "more", "much", "well", "no", "yes", "to", "in", "on", "for", "of",
})
_EDIT_WORD = r"[^\W\d_]+(?:['’\-][^\W\d_]+)*"


def _introduces_boundary_duplicate(source: str, start: int, end: int, replacement: str) -> bool:
    """Reject copying a neighbouring word into a verbatim replacement span."""
    if not (0 <= start < end <= len(source)):
        return False

    left, original, right = source[:start], source[start:end], source[end:]

    def word(pattern: str, text: str) -> str | None:
        match = re.search(pattern, text)
        return match.group(1).casefold() if match else None

    start_word = r"(" + _EDIT_WORD + r")(?!\w)"
    end_word = r"(?<!\w)(" + _EDIT_WORD + r")"
    left_word = word(end_word + r"\s+\Z", left)
    right_word = word(r"^\s+" + start_word, right)
    original_first = word(r"^" + start_word, original)
    original_last = word(end_word + r"\Z", original)
    replacement_first = word(r"^" + start_word, replacement)
    replacement_last = word(end_word + r"\Z", replacement)

    return any(
        adjacent is not None and adjacent not in _REPEAT_COMPATIBLE_WORDS
        and adjacent == proposed and adjacent != previous
        for adjacent, proposed, previous in (
            (left_word, replacement_first, original_first),
            (right_word, replacement_last, original_last),
        )
    )


def _has_invalid_edit_boundary(source: str, quote: str, replacement: str, start: int | None = None) -> bool:
    if not quote:
        return False
    # If the quote is ambiguous the client may use a fallback occurrence.
    # Check every possible span in that case without assigning an unsafe offset.
    starts = (start,) if start is not None else (match.start() for match in _quote_pattern(quote).finditer(source))
    return any(
        _introduces_boundary_duplicate(source, pos, pos + len(quote), replacement)
        for pos in starts
    )


def _validate_grammar_explanation(request: GrammarExplainRequest, result: GrammarExplainResponse) -> GrammarExplainResponse:
    # Explanation responses may drive the same UI replacement as detection.
    # Validate the corrected span against the provided context as well.
    if _has_invalid_edit_boundary(request.context, request.error_text, result.correct_form):
        raise HTTPException(status_code=502, detail="Grammar explanation contains an invalid replacement; please retry.")
    return result


def _build_error_items(essay: str, raw_errors: object, max_errors: int) -> list[GrammarErrorItem]:
    if not isinstance(raw_errors, list):
        raise HTTPException(status_code=502, detail=DETECT_PARSE_ERROR)
    items: list[GrammarErrorItem] = []
    used_spans: dict[str, set[int]] = {}
    seen_contexts: set[tuple[str, str]] = set()
    rejected_boundary_count = 0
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
        if _has_invalid_edit_boundary(essay, error_text, correct_form, start):
            logger.warning("Discarded grammar edit introducing a repeated boundary word")
            rejected_boundary_count += 1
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
        detail = (
            "Grammar analysis contains invalid replacements; please retry."
            if rejected_boundary_count else DETECT_PARSE_ERROR
        )
        raise HTTPException(status_code=502, detail=detail)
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
