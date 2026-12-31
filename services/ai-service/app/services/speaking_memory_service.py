import logging
import re
from datetime import datetime, timezone
from uuid import uuid4

from qdrant_client.models import (
    Distance,
    FieldCondition,
    Filter,
    FilterSelector,
    MatchValue,
    PayloadSchemaType,
    PointStruct,
    VectorParams,
)

from app.config import settings
from app.services.qdrant_factory import get_qdrant_client

logger = logging.getLogger(__name__)

_collection_ready = False
_SAFE_WORD_RE = re.compile(r"^[A-Za-z'-]{1,32}$")


def sanitize_memory_word(word: str | None) -> str | None:
    if not isinstance(word, str):
        return None
    cleaned = word.strip()
    if not _SAFE_WORD_RE.fullmatch(cleaned):
        return None
    return cleaned


def _sanitize_text_for_payload(text: str | None, max_len: int = 1000) -> str:
    if not isinstance(text, str):
        return ""
    cleaned = re.sub(r"[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]", " ", text).strip()
    return cleaned[:max_len]


# ---------------------------------------------------------------------------
# Collection setup
# ---------------------------------------------------------------------------

def ensure_speaking_memory_collection() -> None:
    global _collection_ready
    if _collection_ready:
        return

    client = get_qdrant_client()
    collection_name = settings.qdrant_collection_speaking_memory

    if not client.collection_exists(collection_name):
        client.create_collection(
            collection_name=collection_name,
            vectors_config=VectorParams(size=settings.ollama_embed_dimensions, distance=Distance.COSINE),
        )

    for field_name in ("user_id", "session_id", "scenario_slug"):
        try:
            client.create_payload_index(
                collection_name=collection_name,
                field_name=field_name,
                field_schema=PayloadSchemaType.KEYWORD,
            )
        except Exception as exc:
            logger.debug("Skipping payload index %s on %s: %s", field_name, collection_name, exc)

    _collection_ready = True


# ---------------------------------------------------------------------------
# WRITE — save one speaking turn into Qdrant
# ---------------------------------------------------------------------------

async def save_speaking_memory(
    user_id: str,
    session_id: str,
    scenario_slug: str,
    text: str,
    errors: list | None,
    score: float | None,
    *,
    forward_auth: str | None = None,
) -> None:
    """
    Embed the spoken utterance and upsert a single point into the
    speaking_memory collection. Only validated safe words matching
    ^[A-Za-z'-]{1,32}$ are persisted in error metadata.
    """
    from app.services.embedding_service import embed_query

    safe_text = _sanitize_text_for_payload(text, max_len=1000)
    if not safe_text or not user_id or not session_id:
        return
    # Lazy import: assistant memory erasure also uses this module.
    from app.services.assistant_memory_service import is_ai_memory_consented
    if not await is_ai_memory_consented(user_id, forward_auth=forward_auth):
        return

    try:
        vector = await embed_query(safe_text)
    except Exception as exc:
        logger.warning("Speaking memory: embedding failed, skipping save. %s", exc)
        return

    errors_payload = []
    if errors is not None:
        for e in errors:
            if hasattr(e, "model_dump"):
                item = e.model_dump()
            elif isinstance(e, dict):
                item = dict(e)
            else:
                item = {"word": str(e), "type": "incorrect"}

            safe_word = sanitize_memory_word(item.get("word"))
            if not safe_word:
                continue
            err_type = item.get("type") if item.get("type") in ("missing", "incorrect") else "incorrect"
            errors_payload.append({
                "word": safe_word,
                "type": err_type,
                "source": "asr_text_alignment",
            })

    payload = {
        "text": safe_text,
        "user_id": user_id,
        "session_id": session_id,
        "scenario_slug": scenario_slug,
        "errors": errors_payload,
        "error_source": "asr_text_alignment",
        "score": float(score) if isinstance(score, (int, float)) else None,
        "timestamp": datetime.now(timezone.utc).isoformat(),
    }

    point = PointStruct(
        id=str(uuid4()),
        vector=vector,
        payload=payload,
    )

    try:
        ensure_speaking_memory_collection()
        client = get_qdrant_client()
        client.upsert(
            collection_name=settings.qdrant_collection_speaking_memory,
            points=[point],
        )
        logger.debug(
            "Speaking memory saved: user=%s session=%s score=%s errors=%d",
            user_id, session_id, score, len(errors_payload),
        )
    except Exception as exc:
        logger.warning("Speaking memory: Qdrant upsert failed, skipping. %s", exc)


# ---------------------------------------------------------------------------
# READ — search relevant past speaking memory for prompt injection
# ---------------------------------------------------------------------------

async def search_speaking_memory(
    user_id: str,
    query_text: str,
    scenario_slug: str | None = None,
    limit: int = 5,
    *,
    forward_auth: str | None = None,
) -> list[dict]:
    """
    Search the speaking_memory collection for past turns similar to
    query_text, strictly filtered by user_id (required).
    """
    from app.services.embedding_service import embed_query

    if not user_id or not query_text or not query_text.strip():
        return []
    from app.services.assistant_memory_service import is_ai_memory_consented
    if not await is_ai_memory_consented(user_id, forward_auth=forward_auth):
        return []

    try:
        vector = await embed_query(query_text)
    except Exception as exc:
        logger.warning("Speaking memory: embedding failed for search, returning empty. %s", exc)
        return []

    must_conditions = [
        FieldCondition(key="user_id", match=MatchValue(value=user_id)),
    ]
    if scenario_slug:
        must_conditions.append(
            FieldCondition(key="scenario_slug", match=MatchValue(value=scenario_slug))
        )

    try:
        client = get_qdrant_client()
        hits = client.query_points(
            collection_name=settings.qdrant_collection_speaking_memory,
            query=vector,
            limit=limit,
            query_filter=Filter(must=must_conditions),
            with_payload=True,
        )
    except Exception as exc:
        logger.warning("Speaking memory: Qdrant search failed, returning empty. %s", exc)
        return []

    results = []
    for point in hits.points:
        payload = point.payload or {}
        if payload.get("user_id") != user_id:
            continue
        sanitized_errors = []
        for err in payload.get("errors", []) or []:
            if not isinstance(err, dict):
                continue
            safe_word = sanitize_memory_word(err.get("word"))
            if safe_word:
                sanitized_errors.append({
                    "word": safe_word,
                    "type": err.get("type", "incorrect"),
                })
        results.append({
            "text": _sanitize_text_for_payload(payload.get("text", ""), max_len=300),
            "errors": sanitized_errors,
            "score": payload.get("score"),
            "error_source": payload.get("error_source", "legacy_unverified"),
        })

    return results


# ---------------------------------------------------------------------------
# SUMMARISE — convert raw memory hits into a safe, bounded prompt string
# ---------------------------------------------------------------------------

def summarise_memory_for_prompt(memory_hits: list[dict]) -> str:
    """
    Collapse past memory hits into <= 3 safe lines for prompt injection.
    Only words matching ^[A-Za-z'-]{1,32}$ are emitted; all untrusted text
    is stripped.
    """
    if not memory_hits:
        return ""

    problem_words: list[str] = []
    seen: set[str] = set()
    low_score_count = 0

    for hit in memory_hits:
        if isinstance(hit.get("score"), (int, float)) and hit["score"] < 0.70:
            low_score_count += 1
        for err in hit.get("errors", []):
            if not isinstance(err, dict):
                continue
            safe_word = sanitize_memory_word(err.get("word"))
            if not safe_word:
                continue
            lowered = safe_word.lower()
            if lowered not in seen:
                problem_words.append(safe_word)
                seen.add(lowered)

    if not problem_words and low_score_count == 0:
        return ""

    lines: list[str] = []

    if problem_words:
        sample = problem_words[:3]
        words_str = ", ".join(f'"{w}"' for w in sample)
        lines.append(
            f"• Earlier unverified ASR/reference differences involved {words_str}; "
            "these are not established pronunciation mistakes."
        )

    if low_score_count >= 2:
        lines.append(
            "• Several prior score estimates were low; this does not establish any specific sound error."
        )

    return "\n".join(lines[:3])


# ---------------------------------------------------------------------------
# DELETE — atomic cascade delete by (user_id, session_id) or full user wipe
# ---------------------------------------------------------------------------

def delete_speaking_memory(user_id: str, session_id: str) -> int:
    """
    Delete all Qdrant speaking_memory vectors belonging to (user_id, session_id).
    Raises RuntimeError if Qdrant is unreachable so callers can fail closed
    and preserve atomicity.
    """
    if not user_id or not session_id:
        raise ValueError("user_id and session_id are required")

    client = get_qdrant_client()
    collection_name = settings.qdrant_collection_speaking_memory
    if not client.collection_exists(collection_name):
        return 0

    q_filter = Filter(
        must=[
            FieldCondition(key="user_id", match=MatchValue(value=user_id)),
            FieldCondition(key="session_id", match=MatchValue(value=session_id)),
        ]
    )
    count_resp = client.count(collection_name=collection_name, count_filter=q_filter, exact=True)
    deleted_count = int(getattr(count_resp, "count", 0) or 0)
    if deleted_count > 0:
        client.delete(
            collection_name=collection_name,
            points_selector=FilterSelector(filter=q_filter),
            wait=True,
        )
    logger.info(
        "Speaking memory deleted: user=%s session=%s count=%d",
        user_id, session_id, deleted_count,
    )
    return deleted_count


def delete_all_user_memory(user_id: str) -> int:
    """
    Delete ALL Qdrant speaking_memory vectors belonging to user_id (GDPR erasure).
    Raises RuntimeError if Qdrant is unreachable.
    """
    if not user_id:
        raise ValueError("user_id is required")

    client = get_qdrant_client()
    collection_name = settings.qdrant_collection_speaking_memory
    if not client.collection_exists(collection_name):
        return 0

    q_filter = Filter(
        must=[
            FieldCondition(key="user_id", match=MatchValue(value=user_id)),
        ]
    )
    count_resp = client.count(collection_name=collection_name, count_filter=q_filter, exact=True)
    deleted_count = int(getattr(count_resp, "count", 0) or 0)
    if deleted_count > 0:
        client.delete(
            collection_name=collection_name,
            points_selector=FilterSelector(filter=q_filter),
            wait=True,
        )
    logger.info("Speaking memory wiped for user=%s count=%d", user_id, deleted_count)
    return deleted_count
