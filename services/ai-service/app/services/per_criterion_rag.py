"""Per-criterion RAG retrieval for writing grading.

Runs 4 parallel Qdrant searches (one per IELTS criterion) with
criterion-tuned query strings. Reuses the existing
search_and_reassemble primitive so the cache, index, and
failure-degradation logic are shared with the rest of the service.

In addition, runs a 5th parallel search against the grammar_knowledge
collection to ground the `gr` (Grammatical Range & Accuracy) criterion
on explicit rules rather than only on essay examples. The returned
`grammar_rules` list is consumed by `writing_grade_criterion` to render
a "Grammar rules" subsection inside the `gr` evidence block.
"""
import asyncio
import json
import logging
import re
from functools import lru_cache
from pathlib import Path
from typing import Literal

from app.config import settings
from app.schemas import ReassembledEssay, SearchResult
from app.schemas.rag_feedback import Evidence
from app.services import search_service

logger = logging.getLogger(__name__)

# Query templates per criterion. The base task is appended to each.
CRITERION_QUERIES: dict[str, str] = {
    "ta": "paragraph structure introduction body conclusion task response position",
    "cc": "coherence cohesive devices however furthermore consequently linking words",
    "lr": "academic vocabulary collocations precise synonyms paraphrase topic-specific",
    "gr": "complex sentence structures subordinate clauses passive voice conditionals accuracy",
}

# Query used to retrieve explicit grammar rules from the
# `grammar_knowledge` collection. Kept generic so it surfaces
# rule-typical entries (subject-verb agreement, articles, conditionals,
# tense, word order, prepositions) regardless of topic.
GRAMMAR_RULES_QUERY = "IELTS writing common grammatical errors subject verb agreement articles conditionals tense prepositions"

# How many grammar rules to inject into the `gr` evidence block. Small
# budget on purpose: 1-2 rules is enough to anchor the LLM and avoids
# diluting the per-criterion essay evidence with rule prose.
GRAMMAR_RULES_TOP_K = 2
ESSAY_EXCERPT_LIMIT = 2500
GRAMMAR_RULE_EXCERPT_LIMIT = 400
BUILTIN_FALLBACK = "builtin_fallback"

_CONTENT_STOPWORDS = frozenset({
    "the", "and", "for", "that", "with", "this", "from", "are", "was", "were",
    "have", "has", "had", "not", "but", "can", "will", "would", "could",
    "should", "may", "might", "also", "more", "most", "some", "many", "such",
    "into", "about", "than", "then", "they", "their", "them", "there", "these",
    "those", "which", "when", "where", "while", "what", "who", "how", "essay",
    "student", "writing", "band", "use", "used", "using",
})


def _essay_excerpt_limit() -> int:
    return max(ESSAY_EXCERPT_LIMIT, int(getattr(settings, "essay_excerpt_limit", ESSAY_EXCERPT_LIMIT)))


@lru_cache(maxsize=1)
def load_k1_descriptors() -> list[dict]:
    """Load K1 IELTS Band Descriptors from packaged JSONL if present."""
    candidates = [
        Path(settings.data_dir) / "rag" / "k1_band_descriptors.jsonl",
        Path(__file__).resolve().parents[2] / "data" / "rag" / "k1_band_descriptors.jsonl",
    ]
    for path in candidates:
        if path.is_file():
            rows = []
            for line in path.read_text(encoding="utf-8").splitlines():
                if line.strip():
                    try:
                        rows.append(json.loads(line))
                    except json.JSONDecodeError:
                        continue
            return rows
    return []


def get_k1_descriptor(criterion: str, task_type: str, band_estimate: float | None) -> str:
    """Return the closest K1 IELTS Band Descriptor line for (criterion, task_type, band)."""
    rows = load_k1_descriptors()
    if not rows:
        return ""
    target_band = round(max(4.0, min(9.0, float(band_estimate or 6.0))))
    best = None
    best_dist = 99.0
    for row in rows:
        meta = row.get("metadata") or {}
        if meta.get("criterion") != criterion:
            continue
        row_task = meta.get("task_type", "ALL")
        if row_task not in ("ALL", task_type):
            continue
        dist = abs(float(meta.get("band", 0)) - target_band)
        # Prefer task-specific descriptor (e.g. TASK_1 vs TASK_2 for 'ta') on tie
        if dist < best_dist or (dist == best_dist and row_task == task_type):
            best = row.get("text", "")
            best_dist = dist
    return best or ""


def check_citation_entailment(claim_text: str, evidence_text: str, min_overlap: float = 0.08) -> tuple[bool, float]:
    """Deterministic lexical entailment gate between a claim/comment and cited evidence."""
    def _tokens(text: str) -> set[str]:
        words = set(re.findall(r"[a-z0-9]{3,}", (text or "").lower()))
        return words - _CONTENT_STOPWORDS

    claim_tokens = _tokens(claim_text)
    ev_tokens = _tokens(evidence_text)
    if not claim_tokens or not ev_tokens:
        return False, 0.0
    overlap = len(claim_tokens & ev_tokens) / max(1, min(len(claim_tokens), len(ev_tokens)))
    return overlap >= min_overlap, round(overlap, 4)

# Built-in fallback rule set. Used when the `grammar_knowledge` Qdrant
# collection is empty (data file missing on disk, ingestion skipped, or
# the search returns no hits). Each entry has the same shape as a
# `SearchResult` (id, text, score, metadata) so downstream consumers
# (prompt builder, response mapper) don't need to special-case it.
# Categories align with the grammar service's VALID_CATEGORIES.
_FALLBACK_GRAMMAR_RULES: list[SearchResult] = [
    SearchResult(
        id="fallback-sv",
        text="Subject-verb agreement: a singular subject takes a singular verb, a plural subject takes a plural verb. 'The number of students has increased' (not 'have'). 'A number of students have increased'.",
        score=0.0,
        metadata={"category": "subject-verb", "origin": BUILTIN_FALLBACK},
    ),
    SearchResult(
        id="fallback-article",
        text="Article use: count singular nouns need a/an (first mention) or the (subsequent or specific). 'Education is an important tool' (not 'a important' or no article on 'education' when used in a general sense). 'The government has announced' (specific referent).",
        score=0.0,
        metadata={"category": "article", "origin": BUILTIN_FALLBACK},
    ),
    SearchResult(
        id="fallback-tense",
        text="Tense consistency: maintain the same tense within a paragraph unless a time shift is signaled. Academic writing typically uses present simple for facts and present perfect for recent actions with present relevance: 'Research has shown that exercise improves health.'",
        score=0.0,
        metadata={"category": "tense", "origin": BUILTIN_FALLBACK},
    ),
]

async def _retrieve_one(
    criterion: str,
    task: str,
    task_type: str,
    essay: str = "",
    band_estimate: float | None = None,
) -> list[ReassembledEssay]:
    """One criterion's worth of RAG. Failures degrade to []."""
    # Include a snippet of the student's essay in the query so the vector
    # search surfaces reference essays that resemble the student's writing
    # in register/vocab, not only essays on the same topic. Without this,
    # a Band 3 essay and a Band 8 essay on the same topic return the same
    # high-band exemplars and the LLM anchors scores to the corpus median
    # (~Band 7) instead of to the student's actual level.
    essay_snippet = (essay or "")[:300]
    query = f"{task} {CRITERION_QUERIES[criterion]} {essay_snippet}".strip()

    # Scope the band_overall filter to the LLM-estimated band ± 2.0 so the
    # retrieved exemplars are near the student's level. Without this, the
    # corpus (78% Band 6.5-7.5) anchors every prompt to mid-band. The ±2.0
    # window is wide enough to allow a Band 5 essay to retrieve Band 4-7
    # neighbours for similarity, narrow enough to exclude the Band 8-9
    # exemplars that cause the inflation.
    if band_estimate is None:
        lo, hi = 2.0, 9.0
    else:
        lo = max(2.0, band_estimate - 2.0)
        hi = min(9.0, band_estimate + 2.0)

    filters = {
        "criterion": criterion,
        "task_type": task_type,
        "band_overall": {"gte": lo, "lte": hi},
    }
    try:
        return await search_service.search_and_reassemble(
            collection=settings.qdrant_collection_writing,
            query=query,
            top_k=4,
            filters=filters,
        )
    except Exception as exc:
        logger.warning("per_criterion_rag: %s query failed: %s", criterion, exc)
        return []

async def _retrieve_grammar_rules(task: str, essay: str = "") -> list[SearchResult]:
    """Retrieve explicit grammar rules for the `gr` criterion.

    Uses the regular `search` primitive (not `search_and_reassemble`)
    because grammar rules are stored as single-chunk points without
    a parent_id reassembly structure. Failures degrade to the built-in
    fallback set so the `gr` evidence block and the FE pill row always
    have content to show (the fallback covers the most common IELTS
    grammar pitfalls).
    """
    essay_snippet = (essay or "")[:200]
    query = f"{task} {GRAMMAR_RULES_QUERY} {essay_snippet}".strip()
    try:
        hits = await search_service.search(
            collection=settings.qdrant_collection_grammar,
            query=query,
            top_k=GRAMMAR_RULES_TOP_K,
            filters={},
        )
    except Exception as exc:
        logger.warning("per_criterion_rag: grammar rules query failed: %s", exc)
        return _FALLBACK_GRAMMAR_RULES

    if hits:
        return hits

    logger.info(
        "per_criterion_rag: grammar_knowledge returned 0 hits — using built-in fallback rules"
    )
    return _FALLBACK_GRAMMAR_RULES

async def retrieve(task: str, task_type: str, essay: str = "", band_estimate: float | None = None) -> dict[str, list]:
    """Run the 4 criterion RAG queries plus the grammar-rules query in parallel.

    Returns a dict with 4 criterion essay lists and a `grammar_rules` list:
    ``{"ta": [...], "cc": [...], "lr": [...], "gr": [...], "grammar_rules": [...]}``.
    Callers that only consume the 4 criteria (the existing contract) keep
    working — the new key is additive.

    `band_estimate` scopes each criterion's band_overall filter to
    ±2.0 bands of the LLM-derived estimate. This prevents the corpus
    (78% Band 6.5-7.5) from anchoring low-band essays to mid-band.
    """
    criteria: tuple[Literal["ta", "cc", "lr", "gr"], ...] = ("ta", "cc", "lr", "gr")
    raw_essay_results, grammar_rules = await asyncio.gather(
        asyncio.gather(*(_retrieve_one(c, task, task_type, essay, band_estimate) for c in criteria)),
        _retrieve_grammar_rules(task, essay),
    )

    # Cross-criterion diversification (SP #4): pick up to 2 reference essays per
    # criterion, preferring parent_ids not yet assigned to an earlier criterion so
    # CC/LR/GR each display fresh, visible reference excerpts rather than collapsing
    # into deduplication pointers under TA. Falls back to already-seen IDs if fewer
    # than 2 unseen candidates exist for a criterion.
    per_criterion_limit = 2
    seen_parents: set[str] = set()
    diversified: dict[str, list] = {}
    for crit, candidates in zip(criteria, raw_essay_results):
        unseen = [item for item in candidates if item.parent_id not in seen_parents]
        already = [item for item in candidates if item.parent_id in seen_parents]
        chosen = (unseen + already)[:per_criterion_limit]
        diversified[crit] = chosen
        for item in chosen:
            if item.parent_id:
                seen_parents.add(item.parent_id)

    return {**diversified, "grammar_rules": grammar_rules}


def build_writing_evidence(
    retrieved: dict[str, list],
    *,
    prompt_excerpts: dict[str, str] | None = None,
) -> tuple[dict[str, list[Evidence]], list[Evidence]]:
    """Share one excerpt and the best observed relevance per document ID.

    When the prompt renderer supplies its actual excerpts, the wire catalog
    is limited to exactly that text (or a prefix allowed by the schema).
    """
    catalog: dict[str, Evidence] = {}
    essay_limit = _essay_excerpt_limit()

    def collect(items: list[ReassembledEssay] | list[SearchResult]) -> list[str]:
        group: dict[str, None] = {}
        for item in items:
            if isinstance(item, ReassembledEssay):
                evidence_id, source, limit = item.parent_id, "writing_samples", essay_limit
            else:
                source = (
                    BUILTIN_FALLBACK
                    if item.metadata.get("origin") == BUILTIN_FALLBACK
                    else "grammar_knowledge"
                )
                evidence_id, limit = item.id, GRAMMAR_RULE_EXCERPT_LIMIT

            # Evidence schema caps wire excerpts at 2000 chars; prompt rendering
            # uses the full essay_limit (>= 2500) directly from ReassembledEssay.
            source_text = (
                prompt_excerpts.get(evidence_id, "")
                if prompt_excerpts is not None
                else item.text.strip()[:limit]
            )
            text = source_text[:2000].rstrip()
            if not evidence_id or not text:
                continue
            evidence = catalog.get(evidence_id)
            relevance = min(1.0, max(0.0, item.score))
            if evidence is not None and evidence.source != source:
                continue
            if evidence is None or relevance > evidence.relevance:
                evidence = Evidence(
                    id=evidence_id,
                    text=text,
                    source=source,
                    relevance=relevance,
                )
                catalog[evidence_id] = evidence
            group[evidence_id] = None
        return list(group)

    ids_by_criterion = {
        key: collect(retrieved.get(key, []))
        for key in (*CRITERION_QUERIES, "grammar_rules")
    }
    by_criterion = {
        key: [catalog[evidence_id] for evidence_id in ids]
        for key, ids in ids_by_criterion.items()
    }
    return by_criterion, list(catalog.values())
