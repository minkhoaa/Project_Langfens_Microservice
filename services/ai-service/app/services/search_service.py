import json as json_lib
import logging

from qdrant_client.models import FieldCondition, Filter, MatchValue, Range

from app.schemas import ReassembledEssay, SearchResult
from app.services import cache_service
from app.services.embedding_service import embed_query
from app.services.qdrant_factory import get_qdrant_client

logger = logging.getLogger(__name__)

CHUNK_ORDER = ["intro", "body1", "body2", "body3", "body4", "conclusion"]


def _build_filter(filters: dict) -> Filter | None:
    if not filters:
        return None
    conditions = []
    for key, value in filters.items():
        if isinstance(value, dict):
            conditions.append(FieldCondition(
                key=key,
                range=Range(gte=value.get("gte"), lte=value.get("lte")),
            ))
        elif isinstance(value, (int, float)):
            conditions.append(FieldCondition(key=key, range=Range(gte=value)))
        else:
            conditions.append(FieldCondition(key=key, match=MatchValue(value=value)))
    return Filter(must=conditions)


async def search(collection: str, query: str, top_k: int = 5, filters: dict | None = None) -> list[SearchResult]:
    vector = await embed_query(query)
    client = get_qdrant_client()

    hits = client.query_points(
        collection_name=collection,
        query=vector,
        limit=top_k,
        query_filter=_build_filter(filters or {}),
        with_payload=True,
    )

    results = []
    for point in hits.points:
        payload = point.payload or {}
        results.append(SearchResult(
            id=str(payload.get("doc_id") or point.id),
            text=payload.get("text", ""),
            score=point.score,
            metadata={key: value for key, value in payload.items() if key != "text"},
        ))
    return results


def _fetch_children(client, collection: str, parent_id: str) -> list:
    points, _ = client.scroll(
        collection_name=collection,
        scroll_filter=Filter(
            must=[FieldCondition(key="parent_id", match=MatchValue(value=parent_id))]
        ),
        limit=10,
        with_payload=True,
        with_vectors=False,
    )
    return points


def _reassemble_text(children: list) -> str:
    by_type = {}
    for child in children:
        ct = (child.payload or {}).get("chunk_type", "")
        text = (child.payload or {}).get("text", "")
        if ct and text:
            by_type[ct] = text
    parts = [by_type[ct] for ct in CHUNK_ORDER if ct in by_type]
    return "\n\n".join(parts)


async def search_and_reassemble(
    collection: str, query: str, top_k: int = 5, filters: dict | None = None
) -> list[ReassembledEssay]:
    vector = await embed_query(query)
    client = get_qdrant_client()
    f = filters or {}

    # Pin the cache generation before retrieval so an in-flight read cannot
    # repopulate the newly invalidated namespace with old results.
    prefix = cache_service.versioned_prefix(cache_service.reassembly_prefix(collection))
    cached = cache_service.get_cached(prefix, vector, top_k, f) if prefix is not None else None
    if cached:
        data = json_lib.loads(cached)
        return [ReassembledEssay(**item) for item in data]

    hits = client.query_points(
        collection_name=collection,
        query=vector,
        limit=top_k * 3,
        query_filter=_build_filter(f),
        with_payload=True,
    )

    seen_parents: dict[str, float] = {}
    chunk_scores: dict[str, dict[str, float]] = {}

    for point in hits.points:
        payload = point.payload or {}
        parent_id = payload.get("parent_id", "")
        chunk_type = payload.get("chunk_type", "")
        if not parent_id:
            continue
        if parent_id not in seen_parents or point.score > seen_parents[parent_id]:
            seen_parents[parent_id] = point.score
        chunk_scores.setdefault(parent_id, {})[chunk_type] = point.score

    sorted_parents = sorted(seen_parents.items(), key=lambda x: x[1], reverse=True)[:top_k]

    results = []
    for parent_id, best_score in sorted_parents:
        children = _fetch_children(client, collection, parent_id)
        if not children:
            continue
        text = _reassemble_text(children)
        if not text:
            continue
        first_payload = children[0].payload or {}
        metadata = {
            k: v for k, v in first_payload.items()
            if k not in ("text", "chunk_id", "chunk_type", "parent_id", "doc_id")
        }
        results.append(ReassembledEssay(
            parent_id=parent_id,
            text=text,
            score=best_score,
            metadata=metadata,
            chunk_scores=chunk_scores.get(parent_id, {}),
        ))

    # Store in cache
    if results and prefix is not None:
        cache_service.set_cached(
            prefix,
            vector,
            top_k,
            f,
            json_lib.dumps([r.model_dump() for r in results]),
            ttl_seconds=3600,
        )

    return results


def build_reference_excerpts(references: list, max_refs: int = 3, max_chars_per_ref: int = 600) -> str:
    """Build a compact, RAG-grounded excerpt block from retrieved reference essays.

    Injects the actual retrieved text (intro + first body paragraph per reference,
    bounded by char budget) so the LLM grounds its analysis in real band-level
    exemplars instead of generic boilerplate. Falls back to an explicit
    "no references" sentinel so prompts never see an empty block.
    """
    if not references:
        return "No reference essays were retrieved for grounding."

    blocks = []
    for i, r in enumerate(references[:max_refs], 1):
        text = (getattr(r, "text", "") or "").strip()
        if not text:
            continue
        # Reassembled text joins chunks with blank lines; keep the first two
        # paragraphs (typically intro + body1) to anchor band-level style.
        paras = [p.strip() for p in text.split("\n\n") if p.strip()]
        excerpt = "\n\n".join(paras[:2]) if paras else text
        excerpt = excerpt[:max_chars_per_ref].strip()
        band = ""
        meta = getattr(r, "metadata", {}) or {}
        b = meta.get("band_overall", 0)
        if b:
            band = f" (Band {b})"
        blocks.append(f"--- Reference {i}{band} ---\n{excerpt}")

    if not blocks:
        return "No reference essays were retrieved for grounding."
    return "\n\n".join(blocks)
