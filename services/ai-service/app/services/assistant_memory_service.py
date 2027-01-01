"""3-Tier Epistemic Memory (L1 Redis Window -> L2 Rolling Summary -> L3 LearnerMemoryFact) & Privacy API."""

from __future__ import annotations

import json
import logging
import threading
from datetime import datetime, timezone
from typing import Any
from uuid import uuid4

import httpx
from cachetools import TTLCache

from app.config import settings
from app.services.speaking_memory_service import delete_all_user_memory

logger = logging.getLogger(__name__)

_WINDOW_TTL = 60 * 60 * 4
_MAX_L1_TURNS = 12

_redis_client = None
_redis_disabled = False
_redis_ever_connected = False
_l1_mem: TTLCache = TTLCache(maxsize=5000, ttl=_WINDOW_TTL)
_l2_mem: TTLCache = TTLCache(maxsize=5000, ttl=_WINDOW_TTL)
_l2_state_mem: TTLCache = TTLCache(maxsize=5000, ttl=_WINDOW_TTL)
_l3_lock = threading.Lock()
_l3_fallback_store: dict[str, list[dict[str, Any]]] = {}


def _is_remote_redis_configured() -> bool:
    host = (getattr(settings, "redis_host", "") or "").strip().lower()
    return bool(host) and host not in ("localhost", "127.0.0.1", "::1")


def _connect_redis():
    import redis
    client = redis.Redis(
        host=settings.redis_host,
        port=settings.redis_port,
        password=settings.redis_password or None,
        ssl=settings.redis_ssl,
        ssl_cert_reqs="none" if settings.redis_ssl else None,
        decode_responses=True,
        socket_timeout=0.5,
        socket_connect_timeout=0.5,
    )
    client.ping()
    return client


def _get_redis():
    global _redis_client, _redis_disabled, _redis_ever_connected
    if _redis_disabled:
        return None
    if _redis_client is not None:
        return _redis_client
    try:
        _redis_client = _connect_redis()
        _redis_ever_connected = True
        return _redis_client
    except Exception:
        _redis_disabled = True
        return None


def _l1_key(user_id: str, session_id: str) -> str:
    return f"assistant:l1:{user_id}:{session_id}"


def _l2_key(user_id: str, session_id: str) -> str:
    return f"assistant:l2:{user_id}:{session_id}"


def _l2_state_key(user_id: str, session_id: str) -> str:
    return f"assistant:l2state:{user_id}:{session_id}"


def _user_sessions_key(user_id: str) -> str:
    return f"assistant:sessions:{user_id}"


# ---------------------------------------------------------------------------
# L1: Recent Conversation Window
# ---------------------------------------------------------------------------

def get_l1_window(user_id: str, session_id: str) -> list[dict[str, Any]]:
    key = _l1_key(user_id, session_id)
    client = _get_redis()
    if client is not None:
        try:
            raw = client.get(key)
            if raw:
                return json.loads(raw)
        except Exception:
            pass
    return list(_l1_mem.get(key, []))


def append_l1_turn(user_id: str, session_id: str, role: str, content: str) -> list[dict[str, Any]]:
    key = _l1_key(user_id, session_id)
    turns = get_l1_window(user_id, session_id)
    state = get_l2_state(user_id, session_id)
    next_turn_seq = max(int(state.get("total_turns", 0)), len(turns)) + 1
    turns.append({
        "seq": next_turn_seq,
        "role": role,
        "content": (content or "").strip()[:1500],
        "timestamp": datetime.now(timezone.utc).isoformat(),
    })
    turns = turns[-_MAX_L1_TURNS:]

    state["total_turns"] = next_turn_seq
    state_key = _l2_state_key(user_id, session_id)

    client = _get_redis()
    if client is not None:
        try:
            pipe = client.pipeline()
            pipe.setex(key, _WINDOW_TTL, json.dumps(turns))
            pipe.setex(state_key, _WINDOW_TTL, json.dumps(state))
            pipe.sadd(_user_sessions_key(user_id), session_id)
            pipe.expire(_user_sessions_key(user_id), _WINDOW_TTL)
            pipe.execute()
            return turns
        except Exception:
            pass

    _l1_mem[key] = turns
    _l2_state_mem[state_key] = state
    return turns


# ---------------------------------------------------------------------------
# L2: Rolling Episode Summary + Monotonic Turn Cursor (D02)
# ---------------------------------------------------------------------------

def get_l2_state(user_id: str, session_id: str) -> dict[str, Any]:
    state_key = _l2_state_key(user_id, session_id)
    client = _get_redis()
    if client is not None:
        try:
            raw = client.get(state_key)
            if raw:
                parsed = json.loads(raw)
                if isinstance(parsed, dict):
                    return {
                        "summary": str(parsed.get("summary") or ""),
                        "total_turns": int(parsed.get("total_turns") or 0),
                        "summarized_turns": int(parsed.get("summarized_turns") or 0),
                    }
        except Exception:
            pass
    cached = _l2_state_mem.get(state_key)
    if isinstance(cached, dict):
        return {
            "summary": str(cached.get("summary") or ""),
            "total_turns": int(cached.get("total_turns") or 0),
            "summarized_turns": int(cached.get("summarized_turns") or 0),
        }
    return {
        "summary": get_l2_summary(user_id, session_id),
        "total_turns": 0,
        "summarized_turns": 0,
    }


def set_l2_state(
    user_id: str,
    session_id: str,
    *,
    summary: str,
    total_turns: int,
    summarized_turns: int,
) -> dict[str, Any]:
    clean = (summary or "").strip()[:1200]
    state = {
        "summary": clean,
        "total_turns": max(0, int(total_turns)),
        "summarized_turns": max(0, int(summarized_turns)),
    }
    l2_key = _l2_key(user_id, session_id)
    state_key = _l2_state_key(user_id, session_id)
    client = _get_redis()
    if client is not None:
        try:
            pipe = client.pipeline()
            pipe.setex(l2_key, _WINDOW_TTL, clean)
            pipe.setex(state_key, _WINDOW_TTL, json.dumps(state))
            pipe.execute()
            return state
        except Exception:
            pass
    _l2_mem[l2_key] = clean
    _l2_state_mem[state_key] = state
    return state


def get_l2_summary(user_id: str, session_id: str) -> str:
    key = _l2_key(user_id, session_id)
    client = _get_redis()
    if client is not None:
        try:
            val = client.get(key)
            if val is not None:
                return val
        except Exception:
            pass
    return str(_l2_mem.get(key, ""))


def set_l2_summary(user_id: str, session_id: str, summary: str) -> None:
    state = get_l2_state(user_id, session_id)
    set_l2_state(
        user_id,
        session_id,
        summary=summary,
        total_turns=state["total_turns"],
        summarized_turns=state["summarized_turns"],
    )


# ---------------------------------------------------------------------------
# L3: LearnerMemoryFact (PostgreSQL via speaking-service, local fallback)
# ---------------------------------------------------------------------------

_INITIAL_SERVICE_BRIDGE_KEY = settings.internal_service_bridge_key


def _expected_service_bridge_key() -> str:
    import os
    if settings.internal_service_bridge_key != _INITIAL_SERVICE_BRIDGE_KEY:
        return settings.internal_service_bridge_key.strip()
    return (os.getenv("INTERNAL_SERVICE_BRIDGE_KEY") or settings.internal_service_bridge_key or "").strip()


def _speaking_internal_headers() -> dict[str, str]:
    """Headers for ai-service -> internal .NET bridge endpoints (auth consent & speaking memory)."""
    headers: dict[str, str] = {}
    key = _expected_service_bridge_key()
    if key:
        headers["X-Service-Bridge-Key"] = key
    return headers


def _speaking_url() -> str:
    return (getattr(settings, "speaking_service_url", "") or "").rstrip("/")


def _auth_url() -> str:
    return (getattr(settings, "auth_service_url", "") or "").rstrip("/")


def _is_consent_fail_closed() -> bool:
    import os
    return (
        (os.getenv("REQUIRE_GATEWAY_AUTH") or str(getattr(settings, "require_gateway_auth", False))).lower() == "true"
        or (os.getenv("ENVIRONMENT") or str(getattr(settings, "environment", ""))).lower() == "production"
    )


async def is_ai_memory_consented(
    user_id: str,
    *,
    forward_auth: str | None = None,
) -> bool:
    """
    Check whether the learner has enabled long-term AI memory consent (`ConsentAiMemory`)
    in `auth-service`.

    - Returns `False` whenever `auth-service` explicitly reports `consentAiMemory=false`.
    - Fails closed (`False`) when `auth-service` returns a non-200 error or is unreachable
      under enforced gateway auth / production.
    - Returns `True` only when auth-service explicitly confirms boolean true.
      Missing configuration, unavailable services and malformed responses fail closed.
      Isolated tests must stub the consent authority explicitly.
    """
    base = _auth_url()
    if not base:
        return False

    internal_headers = _speaking_internal_headers()
    try:
        async with httpx.AsyncClient(timeout=2.5) as client:
            if internal_headers:
                resp = await client.get(
                    f"{base}/api/auth/internal/users/{user_id}/memory-consent",
                    headers=internal_headers,
                )
                if resp.status_code == 200:
                    data = resp.json()
                    if isinstance(data, dict) and "consentAiMemory" in data:
                        return data["consentAiMemory"] is True
                    return False
                if resp.status_code in (401, 403, 404) and forward_auth:
                    pass
                else:
                    logger.warning(
                        "auth-service memory-consent check returned HTTP %s for user=%s; failing closed",
                        resp.status_code,
                        user_id,
                    )
                    return False

            if forward_auth:
                me_resp = await client.get(
                    f"{base}/api/auth/me",
                    headers={"Authorization": forward_auth},
                )
                if me_resp.status_code == 200:
                    payload = me_resp.json()
                    inner = payload.get("data", payload) if isinstance(payload, dict) else {}
                    if isinstance(inner, dict) and "consentAiMemory" in inner:
                        return inner["consentAiMemory"] is True
                    return False
                logger.warning(
                    "auth-service /me memory-consent check returned HTTP %s for user=%s; failing closed",
                    me_resp.status_code,
                    user_id,
                )
                return False
    except Exception as exc:
        logger.warning(
            "auth-service memory-consent unavailable; failing closed (%s)", type(exc).__name__,
        )
        return False

    return False


async def list_memory_facts(
    user_id: str,
    *,
    skill: str | None = None,
    status: str | None = None,
) -> list[dict[str, Any]]:
    base = _speaking_url()
    if base:
        params = {}
        if skill:
            params["skill"] = skill
        if status:
            params["status"] = status
        try:
            async with httpx.AsyncClient(timeout=3.0) as client:
                resp = await client.get(
                    f"{base}/internal/speaking/memory/facts/{user_id}",
                    params=params,
                    headers=_speaking_internal_headers(),
                )
                if resp.status_code == 200:
                    return list(resp.json().get("facts", []))
        except Exception as exc:
            logger.debug("L3 speaking-service list fallback to local store: %s", exc)

    with _l3_lock:
        facts = [dict(f) for f in _l3_fallback_store.get(user_id, [])]
    if skill:
        s = skill.strip().lower()
        facts = [f for f in facts if f.get("skill") == s]
    if status:
        st = status.strip().upper()
        facts = [f for f in facts if f.get("status") == st]
    facts.sort(key=lambda f: f.get("last_seen_at", ""), reverse=True)
    return facts


async def record_memory_observation(
    user_id: str,
    *,
    skill: str,
    topic: str,
    fact_type: str,
    canonical_key: str,
    summary: str,
    session_id: str | None = None,
    forward_auth: str | None = None,
    enforce_consent: bool = True,
) -> dict[str, Any]:
    """
    Record an epistemic memory observation.
    Promotes OBSERVED -> RECURRING once >= 2 independent session observations occur.
    Honors learner `ConsentAiMemory` across both speaking-service and local fallback storage.
    """
    if enforce_consent and not await is_ai_memory_consented(user_id, forward_auth=forward_auth):
        logger.info("Skipping L3 memory observation for user=%s because AI memory consent is disabled", user_id)
        return {"skipped": True, "reason": "consent_disabled", "user_id": user_id}
    clean_key = (canonical_key or "").strip().lower()[:160]
    clean_topic = (topic or "").strip()[:128]
    clean_summary = (summary or "").strip()[:1000]
    clean_skill = (skill or "speaking").strip().lower()[:32]
    clean_type = (fact_type or "weakness").strip().lower()[:32]
    if clean_type not in ("weakness", "preference", "goal", "error_pattern"):
        clean_type = "weakness"

    payload = {
        "skill": clean_skill,
        "topic": clean_topic or clean_key,
        "factType": clean_type,
        "canonicalKey": clean_key,
        "summary": clean_summary,
        "sessionId": session_id,
    }

    base = _speaking_url()
    if base:
        try:
            async with httpx.AsyncClient(timeout=3.0) as client:
                resp = await client.post(
                    f"{base}/internal/speaking/memory/facts/{user_id}",
                    json=payload,
                    headers=_speaking_internal_headers(),
                )
                if resp.status_code == 200:
                    return resp.json()
        except Exception as exc:
            logger.debug("L3 speaking-service record fallback to local store: %s", exc)

    now_iso = datetime.now(timezone.utc).isoformat()
    with _l3_lock:
        user_facts = _l3_fallback_store.setdefault(user_id, [])
        existing = next((f for f in user_facts if f["canonical_key"] == clean_key), None)
        if existing is None:
            sessions = [session_id] if session_id else []
            fact = {
                "id": str(uuid4()),
                "user_id": user_id,
                "skill": clean_skill,
                "topic": clean_topic or clean_key,
                "fact_type": clean_type,
                "canonical_key": clean_key,
                "summary": clean_summary,
                "status": "OBSERVED",
                "observation_count": 1,
                "source_session_ids": sessions,
                "last_seen_at": now_iso,
                "created_at": now_iso,
                "updated_at": now_iso,
            }
            user_facts.append(fact)
            return dict(fact)

        sessions = list(existing.get("source_session_ids", []))
        is_new_obs = not session_id or session_id not in sessions
        if session_id and session_id not in sessions:
            sessions.append(session_id)
        if is_new_obs:
            existing["observation_count"] = int(existing.get("observation_count", 1)) + 1
        existing["summary"] = clean_summary
        existing["topic"] = clean_topic or existing["topic"]
        existing["source_session_ids"] = sessions[-20:]
        existing["last_seen_at"] = now_iso
        existing["updated_at"] = now_iso
        if existing["status"] == "OBSERVED" and existing["observation_count"] >= 2:
            existing["status"] = "RECURRING"
        return dict(existing)


async def update_memory_fact(
    user_id: str,
    fact_id: str,
    *,
    status: str | None = None,
    summary: str | None = None,
) -> dict[str, Any] | None:
    if status is not None and status.strip().upper() not in ("OBSERVED", "RECURRING", "RESOLVED_SKILL"):
        raise ValueError("Invalid status; expected OBSERVED, RECURRING, or RESOLVED_SKILL.")

    base = _speaking_url()
    if base:
        try:
            body: dict[str, Any] = {}
            if status is not None:
                body["status"] = status.strip().upper()
            if summary is not None:
                body["summary"] = summary.strip()[:1000]
            async with httpx.AsyncClient(timeout=3.0) as client:
                resp = await client.patch(
                    f"{base}/internal/speaking/memory/facts/{user_id}/{fact_id}",
                    json=body,
                    headers=_speaking_internal_headers(),
                )
                if resp.status_code == 200:
                    return resp.json()
                if resp.status_code == 404:
                    return None
        except Exception as exc:
            logger.debug("L3 speaking-service patch fallback to local store: %s", exc)

    with _l3_lock:
        for fact in _l3_fallback_store.get(user_id, []):
            if str(fact["id"]) == str(fact_id):
                if status is not None:
                    fact["status"] = status.strip().upper()
                if summary is not None:
                    fact["summary"] = summary.strip()[:1000]
                fact["updated_at"] = datetime.now(timezone.utc).isoformat()
                return dict(fact)
    return None


async def delete_memory_fact(user_id: str, fact_id: str) -> bool:
    base = _speaking_url()
    if base:
        try:
            async with httpx.AsyncClient(timeout=3.0) as client:
                resp = await client.delete(
                    f"{base}/internal/speaking/memory/facts/{user_id}/{fact_id}",
                    headers=_speaking_internal_headers(),
                )
                if resp.status_code in (200, 204):
                    return True
                if resp.status_code == 404:
                    return False
        except Exception as exc:
            logger.debug("L3 speaking-service delete fallback to local store: %s", exc)

    with _l3_lock:
        facts = _l3_fallback_store.get(user_id, [])
        before = len(facts)
        _l3_fallback_store[user_id] = [f for f in facts if str(f["id"]) != str(fact_id)]
        return len(_l3_fallback_store[user_id]) < before


async def wipe_all_assistant_memory(
    user_id: str,
    *,
    skip_l3: bool = False,
    skip_qdrant: bool = False,
) -> dict[str, Any]:
    """
    Full GDPR / UserErasureRequestedEvent wipe:
    - Clears L1/L2 Redis + in-memory windows
    - Clears L3 LearnerMemoryFact rows (passing skip_qdrant=true to avoid circular Qdrant calls)
    - Clears Qdrant speaking_memory vectors

    Reports truthful per-layer status booleans; never claims success when a backing store fails.
    """
    # 1. Clear L1/L2
    global _redis_client, _redis_disabled, _redis_ever_connected
    l1_l2_wiped = True
    client = _get_redis()
    if client is None and (_redis_ever_connected or _is_remote_redis_configured()):
        # Fail closed for GDPR erasure: if Redis was previously connected or explicitly configured
        # on a remote host, never claim L1/L2 wiped while Redis is unreachable.
        try:
            client = _connect_redis()
            _redis_client = client
            _redis_disabled = False
            _redis_ever_connected = True
        except Exception as exc:
            logger.warning("Redis unavailable during GDPR L1/L2 wipe for user=%s: %s", user_id, exc)
            l1_l2_wiped = False

    if client is not None:
        try:
            s_key = _user_sessions_key(user_id)
            s_ids = client.smembers(s_key) or set()
            keys_to_del = [s_key]
            for sid in s_ids:
                keys_to_del.append(_l1_key(user_id, sid))
                keys_to_del.append(_l2_key(user_id, sid))
                keys_to_del.append(_l2_state_key(user_id, sid))
            if keys_to_del:
                client.delete(*keys_to_del)
        except Exception as exc:
            logger.warning("Redis L1/L2 wipe failed for user=%s: %s", user_id, exc)
            _redis_client = None
            l1_l2_wiped = False

    prefix_l1 = f"assistant:l1:{user_id}:"
    prefix_l2 = f"assistant:l2:{user_id}:"
    prefix_l2s = f"assistant:l2state:{user_id}:"
    for k in list(_l1_mem.keys()):
        if str(k).startswith(prefix_l1):
            _l1_mem.pop(k, None)
    for k in list(_l2_mem.keys()):
        if str(k).startswith(prefix_l2):
            _l2_mem.pop(k, None)
    for k in list(_l2_state_mem.keys()):
        if str(k).startswith(prefix_l2s):
            _l2_state_mem.pop(k, None)

    # 2. Clear L3
    l3_wiped = False if skip_l3 else True
    if not skip_l3:
        base = _speaking_url()
        if base:
            try:
                async with httpx.AsyncClient(timeout=5.0) as http_client:
                    resp = await http_client.delete(
                        f"{base}/internal/speaking/memory/facts/{user_id}",
                        params={"skip_qdrant": "true"},
                        headers=_speaking_internal_headers(),
                    )
                    if resp.status_code not in (200, 204, 404):
                        logger.warning(
                            "L3 remote wipe returned HTTP %s for user=%s",
                            resp.status_code,
                            user_id,
                        )
                        l3_wiped = False
            except Exception as exc:
                logger.warning("L3 remote wipe failed for user=%s: %s", user_id, exc)
                l3_wiped = False

        with _l3_lock:
            _l3_fallback_store.pop(user_id, None)

    # 3. Clear Qdrant speaking_memory
    qdrant_wiped = False if skip_qdrant else True
    qdrant_deleted = 0
    if not skip_qdrant:
        try:
            qdrant_deleted = delete_all_user_memory(user_id)
        except Exception as exc:
            logger.warning("Qdrant speaking_memory wipe failed for user=%s: %s", user_id, exc)
            qdrant_wiped = False

    return {
        "user_id": user_id,
        "qdrant_deleted": qdrant_deleted,
        "qdrant_wiped": qdrant_wiped,
        "qdrant_skipped": skip_qdrant,
        "l3_wiped": l3_wiped,
        "l3_skipped": skip_l3,
        "l1_l2_wiped": l1_l2_wiped,
    }
