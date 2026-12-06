import asyncio
import json as json_lib
import logging
import os
import re
from pathlib import Path

from qdrant_client.models import FieldCondition, Filter, MatchValue, Range

from app.config import settings
from app.schemas import ReassembledEssay, SearchResult
from app.services import cache_service
from app.services.embedding_service import embed_query
from app.services.qdrant_factory import get_qdrant_client

logger = logging.getLogger(__name__)

CHUNK_ORDER = ["intro", "body1", "body2", "body3", "body4", "conclusion"]
RRF_K = 60
_TOKEN_RE = re.compile(r"[a-z0-9]+")
_CROSS_ENCODER = None
_CROSS_ENCODER_PATH: str | None = None


def _tokenize(text: str) -> list[str]:
    return _TOKEN_RE.findall((text or "").lower())


def _bm25_enabled() -> bool:
    env_val = os.getenv("ENABLE_BM25_HYBRID")
    if env_val is not None:
        return env_val.strip().lower() in ("1", "true", "yes")
    return bool(getattr(settings, "enable_bm25_hybrid", True))


def _essay_excerpt_limit() -> int:
    return max(2500, int(getattr(settings, "essay_excerpt_limit", 2500)))


def _get_cross_encoder():
    global _CROSS_ENCODER, _CROSS_ENCODER_PATH
    model_path = (
        getattr(settings, "reranker_model_path", "")
        or os.getenv("RERANKER_MODEL_PATH", "")
    ).strip()
    if not model_path or not Path(model_path).exists():
        return None
    if _CROSS_ENCODER is not None and _CROSS_ENCODER_PATH == model_path:
        return _CROSS_ENCODER
    try:
        from sentence_transformers import CrossEncoder
        _CROSS_ENCODER = CrossEncoder(model_path, local_files_only=True)
        _CROSS_ENCODER_PATH = model_path
        return _CROSS_ENCODER
    except Exception as exc:
        logger.warning("Failed to load offline cross-encoder reranker at %s: %s", model_path, exc)
        return None


def _bm25_rrf_rerank_hits(
    query: str,
    points: list,
    limit: int,
) -> tuple[list, dict[str, dict[str, float]]]:
    """Blend dense Qdrant rank and rank_bm25 rank via RRF (k=60).

    Preserves the point's dense cosine score while recording RRF/BM25 diagnostics.
    """
    if not points or not _bm25_enabled():
        return points[:limit], {}
    try:
        from rank_bm25 import BM25Okapi
    except ImportError:
        return points[:limit], {}

    tokenized_docs = [_tokenize((p.payload or {}).get("text", "")) for p in points]
    tokenized_query = _tokenize(query)
    if not tokenized_query or not any(tokenized_docs):
        return points[:limit], {}

    bm25 = BM25Okapi(tokenized_docs)
    bm25_scores = list(bm25.get_scores(tokenized_query))
    bm25_order = sorted(range(len(points)), key=lambda idx: bm25_scores[idx], reverse=True)
    bm25_ranks = {idx: rank for rank, idx in enumerate(bm25_order, 1)}

    rrf_scores: list[tuple[int, float]] = []
    metrics_by_id: dict[str, dict[str, float]] = {}
    for dense_rank, point in enumerate(points, 1):
        idx = dense_rank - 1
        bm25_rank = bm25_ranks[idx]
        rrf = (1.0 / (RRF_K + dense_rank)) + (1.0 / (RRF_K + bm25_rank))
        # Only add BM25 contribution when there is actual lexical overlap
        if bm25_scores[idx] <= 0.0:
            rrf = 1.0 / (RRF_K + dense_rank)
        pid = str((point.payload or {}).get("doc_id") or point.id)
        metrics_by_id[pid] = {
            "dense_score": float(point.score),
            "bm25_score": float(bm25_scores[idx]),
            "rrf_score": float(rrf),
        }
        rrf_scores.append((idx, rrf))

    rrf_scores.sort(key=lambda item: (item[1], float(points[item[0]].score)), reverse=True)
    ranked_points = [points[idx] for idx, _ in rrf_scores[:limit]]
    return ranked_points, metrics_by_id


def _cross_encoder_rerank(query: str, results: list[SearchResult]) -> list[SearchResult]:
    if len(results) <= 1:
        return results
    encoder = _get_cross_encoder()
    if encoder is None:
        return results
    try:
        pairs = [(query, r.text[:1500]) for r in results]
        scores = encoder.predict(pairs)
        paired = []
        for res, ce_score in zip(results, scores, strict=True):
            meta = dict(res.metadata)
            meta["rerank_score"] = float(ce_score)
            paired.append((float(ce_score), res.score, res.model_copy(update={"metadata": meta})))
        paired.sort(key=lambda item: (item[0], item[1]), reverse=True)
        return [item[2] for item in paired]
    except Exception as exc:
        logger.warning("Cross-encoder rerank failed, keeping RRF order: %s", exc)
        return results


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
    query_filter = _build_filter(filters or {})
    candidate_limit = max(top_k * 3, 15) if _bm25_enabled() else top_k

    hits = await asyncio.to_thread(
        client.query_points,
        collection_name=collection,
        query=vector,
        limit=candidate_limit,
        query_filter=query_filter,
        with_payload=True,
    )

    ranked_points, rrf_metrics = _bm25_rrf_rerank_hits(query, list(hits.points), top_k)

    results = []
    for point in ranked_points:
        payload = point.payload or {}
        doc_id = str(payload.get("doc_id") or point.id)
        metadata = {key: value for key, value in payload.items() if key != "text"}
        if doc_id in rrf_metrics:
            metadata.update(rrf_metrics[doc_id])
        results.append(SearchResult(
            id=doc_id,
            text=payload.get("text", ""),
            score=point.score,
            metadata=metadata,
        ))

    if _get_cross_encoder() is not None:
        results = await asyncio.to_thread(_cross_encoder_rerank, query, results)
    return results[:top_k]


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
    prefix = await cache_service.async_versioned_prefix(cache_service.reassembly_prefix(collection))
    cached = await cache_service.async_get_cached(prefix, vector, top_k, f) if prefix is not None else None
    if cached:
        data = json_lib.loads(cached)
        return [ReassembledEssay(**item) for item in data]

    hits = await asyncio.to_thread(
        client.query_points,
        collection_name=collection,
        query=vector,
        limit=top_k * 4,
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

    sorted_parents = sorted(seen_parents.items(), key=lambda x: x[1], reverse=True)[: max(top_k * 2, top_k)]

    children_lists = await asyncio.gather(*(
        asyncio.to_thread(_fetch_children, client, collection, parent_id)
        for parent_id, _ in sorted_parents
    ))

    results = []
    for (parent_id, best_score), children in zip(sorted_parents, children_lists, strict=True):
        if not children:
            continue
        text = _reassemble_text(children)
        if not text:
            continue
        merged_payload: dict = {}
        for child in children:
            for k, v in (child.payload or {}).items():
                if k not in ("text", "chunk_id", "chunk_type", "parent_id", "doc_id") and k not in merged_payload:
                    merged_payload[k] = v
        results.append(ReassembledEssay(
            parent_id=parent_id,
            text=text,
            score=best_score,
            metadata=merged_payload,
            chunk_scores=chunk_scores.get(parent_id, {}),
        ))

    # Hybrid BM25 + dense RRF (k=60) over reassembled essays when enabled
    if len(results) > 1 and _bm25_enabled():
        try:
            from rank_bm25 import BM25Okapi
            tokenized_docs = [_tokenize(r.text) for r in results]
            tokenized_query = _tokenize(query)
            if tokenized_query and any(tokenized_docs):
                bm25 = BM25Okapi(tokenized_docs)
                bm25_scores = list(bm25.get_scores(tokenized_query))
                bm25_order = sorted(range(len(results)), key=lambda idx: bm25_scores[idx], reverse=True)
                bm25_ranks = {idx: rank for rank, idx in enumerate(bm25_order, 1)}
                reranked = []
                for dense_rank, essay in enumerate(results, 1):
                    idx = dense_rank - 1
                    rrf = (1.0 / (RRF_K + dense_rank)) + (
                        (1.0 / (RRF_K + bm25_ranks[idx])) if bm25_scores[idx] > 0.0 else 0.0
                    )
                    meta = dict(essay.metadata)
                    meta["rrf_score"] = float(rrf)
                    meta["bm25_score"] = float(bm25_scores[idx])
                    reranked.append((rrf, essay.score, essay.model_copy(update={"metadata": meta})))
                reranked.sort(key=lambda item: (item[0], item[1]), reverse=True)
                results = [item[2] for item in reranked]
        except ImportError:
            pass

    results = results[:top_k]

    # Store in cache
    if results and prefix is not None:
        await cache_service.async_set_cached(
            prefix,
            vector,
            top_k,
            f,
            json_lib.dumps([r.model_dump() for r in results]),
            ttl_seconds=3600,
        )

    return results


def build_reference_excerpts(
    references: list,
    max_refs: int = 3,
    max_chars_per_ref: int | None = None,
) -> str:
    """Build a RAG-grounded excerpt block from retrieved reference essays.

    Preserves intro, body1, body2, and conclusion up to `max_chars_per_ref`
    (defaulting to `essay_excerpt_limit >= 2500`) and includes `band_overall`.
    """
    if not references:
        return "No reference essays were retrieved for grounding."

    limit = max_chars_per_ref if max_chars_per_ref is not None else _essay_excerpt_limit()
    blocks = []
    for i, r in enumerate(references[:max_refs], 1):
        text = (getattr(r, "text", "") or "").strip()
        if not text:
            continue
        paras = [p.strip() for p in text.split("\n\n") if p.strip()]
        full_text = "\n\n".join(paras) if paras else text
        excerpt = full_text[:limit].strip()
        band = ""
        meta = getattr(r, "metadata", {}) or {}
        b = meta.get("band_overall", 0)
        if b:
            band = f" (Band {b})"
        blocks.append(f"--- Reference {i}{band} ---\n{excerpt}")

    if not blocks:
        return "No reference essays were retrieved for grounding."
    return "\n\n".join(blocks)
