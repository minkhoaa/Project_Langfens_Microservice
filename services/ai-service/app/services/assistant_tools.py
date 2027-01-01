"""11 Agentic Tools for /assistant with Zero-LLM Identity Binding and HMAC PendingAction tokens."""

from __future__ import annotations

import base64
import hashlib
import hmac
import json
import logging
import secrets
import threading
import time
from datetime import datetime, timedelta, timezone
from typing import Any
from urllib.parse import quote

import httpx

from app.config import settings
from app.services import assistant_memory_service, cache_service, search_service
from app.services.assistant_memory_service import (
    delete_memory_fact,
    is_ai_memory_consented,
    list_memory_facts,
    record_memory_observation,
    update_memory_fact,
)

logger = logging.getLogger(__name__)

_EPHEMERAL_ACTION_SECRET = secrets.token_hex(32)
_ACTION_TTL_SECONDS = 600
# Local-only fallback: never evict unexpired claims to free space.
_LOCAL_ACTION_CLAIM_LIMIT = 10000
_local_action_claims: dict[str, int] = {}
_action_claim_lock = threading.Lock()


class ActionClaimUnavailable(RuntimeError):
    """The confirmation store cannot guarantee one-time dispatch."""


def claim_pending_action(payload: dict[str, Any]) -> bool:
    """Atomically consume a verified pending action before emitting any side effect.

    Redis SET NX EX protects concurrent requests and all workers. For isolated local use with an
    ephemeral process-bound signature and no remote store, use a bounded locked
    store; deployments fail closed if shared storage cannot be reached.
    A consumed token stays consumed even when dispatch fails (the write may
    already have succeeded).
    """
    now = int(time.time())
    expires_at = int(payload["exp"])
    if expires_at < now:
        return False
    key = f"assistant:confirmed:{payload['action_id']}"
    expiry = max(1, expires_at - now + 1)
    # Choose a fixed storage mode from configuration. Falling back after a
    # Redis claim (or moving a local claim to Redis) could reopen a token.
    shared_store_required = (
        assistant_memory_service._is_consent_fail_closed()
        or assistant_memory_service._is_remote_redis_configured()
        or settings.assistant_action_secret
        or settings.gateway_internal_auth_secret
    )
    if shared_store_required:
        # Cache client retries connection on later requests after an outage,
        # unlike the optional L1/L2 memory fallback. Never dispatch on failure.
        client = cache_service._get_redis()
        if client is None:
            raise ActionClaimUnavailable("Confirmation store unavailable.")
        try:
            return bool(client.set(key, "1", nx=True, ex=expiry))
        except Exception as exc:
            raise ActionClaimUnavailable("Confirmation store unavailable.") from exc

    with _action_claim_lock:
        expired = [k for k, exp in _local_action_claims.items() if exp < now]
        for k in expired:
            del _local_action_claims[k]
        if key in _local_action_claims:
            return False
        if len(_local_action_claims) >= _LOCAL_ACTION_CLAIM_LIMIT:
            raise ActionClaimUnavailable("Confirmation store unavailable.")
        _local_action_claims[key] = expires_at
        return True

TIER_0_TOOLS = frozenset({
    "query_rag_kb",
    "get_learner_weaknesses",
    "explain_attempt_item",
    "get_writing_submission",
    "get_pronunciation_summary",
    "lookup_dictionary",
})

TIER_1_TOOLS = frozenset({
    "launch_pronunciation_drill",
    "create_sm2_flashcard",
})

TIER_2_TOOLS = frozenset({
    "request_remedial_exercise",
    "update_study_focus",
    "manage_learner_memory",
})

ALL_TOOLS = TIER_0_TOOLS | TIER_1_TOOLS | TIER_2_TOOLS


def _action_secret() -> bytes:
    import os
    secret = (
        os.getenv("ASSISTANT_ACTION_SECRET")
        or settings.assistant_action_secret
        or _EPHEMERAL_ACTION_SECRET
    )
    return secret.encode("utf-8")


def _b64url_encode(raw: bytes) -> str:
    return base64.urlsafe_b64encode(raw).rstrip(b"=").decode("ascii")


def _b64url_decode(val: str) -> bytes:
    pad = "=" * (-len(val) % 4)
    return base64.urlsafe_b64decode((val + pad).encode("ascii"))


def create_pending_action(
    *,
    user_id: str,
    tool_name: str,
    args: dict[str, Any],
) -> dict[str, Any]:
    """Create an HMAC-SHA256 signed PendingAction bound to user_id + tool + args + expiry."""
    clean_args = {k: v for k, v in (args or {}).items() if k != "user_id"}
    exp = int(time.time()) + _ACTION_TTL_SECONDS
    action_id = secrets.token_hex(16)
    payload = {
        "action_id": action_id,
        "user_id": user_id,
        "tool": tool_name,
        "args": clean_args,
        "exp": exp,
    }
    payload_bytes = json.dumps(payload, sort_keys=True, separators=(",", ":")).encode("utf-8")
    sig = hmac.new(_action_secret(), payload_bytes, hashlib.sha256).hexdigest()
    token = f"{_b64url_encode(payload_bytes)}.{sig}"
    return {
        "action_id": action_id,
        "tool_name": tool_name,
        "args": clean_args,
        "expires_at": exp,
        "confirmation_token": token,
        "requires_confirmation": True,
    }


def verify_pending_action_token(token: str, authenticated_user_id: str) -> dict[str, Any]:
    """Verify HMAC signature, expiration, and strict user_id binding."""
    if not token or "." not in token:
        raise ValueError("Invalid confirmation token format.")
    encoded_payload, supplied_sig = token.split(".", 1)
    try:
        payload_bytes = _b64url_decode(encoded_payload)
        payload = json.loads(payload_bytes.decode("utf-8"))
    except Exception as exc:
        raise ValueError("Malformed confirmation token.") from exc

    expected_sig = hmac.new(_action_secret(), payload_bytes, hashlib.sha256).hexdigest()
    if not hmac.compare_digest(expected_sig, supplied_sig):
        raise ValueError("Invalid confirmation token signature.")

    if not isinstance(payload, dict):
        raise ValueError("Malformed confirmation token.")
    if not isinstance(payload.get("action_id"), str) or not payload["action_id"]:
        raise ValueError("Missing confirmation action ID.")
    if not isinstance(payload.get("exp"), int) or payload["exp"] < int(time.time()):
        raise ValueError("Confirmation token has expired.")

    if payload.get("user_id") != authenticated_user_id:
        raise PermissionError("Confirmation token belongs to a different user.")

    if payload.get("tool") not in TIER_2_TOOLS:
        raise ValueError("Unknown confirmed tool.")

    return payload


def _service_headers(user_id: str, forward_auth: str | None = None) -> dict[str, str]:
    import os
    headers = {"X-Authenticated-User-Id": user_id}
    bridge_key = (os.getenv("INTERNAL_SERVICE_BRIDGE_KEY") or settings.internal_service_bridge_key or "").strip()
    if bridge_key:
        headers["X-Service-Bridge-Key"] = bridge_key
    if forward_auth:
        headers["Authorization"] = forward_auth
    return headers


# ---------------------------------------------------------------------------
# Tier 0 Read Tools (6)
# ---------------------------------------------------------------------------

async def _tool_query_rag_kb(user_id: str, args: dict[str, Any], **_: Any) -> dict[str, Any]:
    query = str(args.get("query") or "").strip()[:400]
    if not query:
        return {"hits": [], "evidence_status": "insufficient_evidence"}

    collection_map = {
        "grammar_knowledge": settings.qdrant_collection_grammar,
        "writing_samples": settings.qdrant_collection_writing,
        "reading_samples": settings.qdrant_collection_reading,
        "listening_samples": settings.qdrant_collection_listening,
    }
    requested = str(args.get("collection") or "grammar_knowledge").strip()
    collection = collection_map.get(requested, settings.qdrant_collection_grammar)
    top_k = max(1, min(5, int(args.get("top_k") or 3)))

    try:
        results = await search_service.search(collection=collection, query=query, top_k=top_k)
        min_score = getattr(settings, "min_grammar_rag_score", 0.43)
        grounded = [
            {"id": r.id, "score": round(float(r.score), 4), "text": r.text[:450]}
            for r in results if float(r.score) >= min_score
        ]
        return {
            "collection": collection,
            "hits": grounded,
            "evidence_status": "grounded" if grounded else "insufficient_evidence",
        }
    except Exception as exc:
        logger.warning("query_rag_kb failed: %s", exc)
        return {"collection": collection, "hits": [], "evidence_status": "kb_unavailable"}


async def _tool_get_learner_weaknesses(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    facts = (
        await list_memory_facts(user_id)
        if await is_ai_memory_consented(user_id, forward_auth=forward_auth)
        else []
    )
    remote_data: dict[str, Any] | None = None
    attempt_url = (settings.attempt_service_url or "").rstrip("/")
    if attempt_url:
        try:
            async with httpx.AsyncClient(timeout=3.0) as client:
                resp = await client.get(
                    f"{attempt_url}/api/analytics/strengths",
                    headers=_service_headers(user_id, forward_auth),
                )
                if resp.status_code == 200:
                    remote_data = resp.json()
        except Exception as exc:
            logger.debug("get_learner_weaknesses attempt-service unavailable: %s", exc)

    return {
        "memory_facts": facts[:10],
        "analytics": remote_data,
    }


async def _tool_explain_attempt_item(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    attempt_id = str(args.get("attempt_id") or "").strip()
    item_id = args.get("item_id")
    if not attempt_id:
        return {"error": "attempt_id is required"}

    attempt_url = (settings.attempt_service_url or "").rstrip("/")
    if not attempt_url:
        return {"error": "attempt_service_url not configured"}

    try:
        async with httpx.AsyncClient(timeout=4.0) as client:
            resp = await client.get(
                f"{attempt_url}/api/attempt/getresult/{attempt_id}",
                headers=_service_headers(user_id, forward_auth),
            )
            if resp.status_code == 404:
                return {"error": "Attempt not found"}
            if resp.status_code in (401, 403):
                return {"error": "Forbidden or unauthorized for this attempt"}
            if resp.status_code != 200:
                return {"error": f"Attempt service returned HTTP {resp.status_code}"}
            data = resp.json()
            return {"attempt_id": attempt_id, "item_id": item_id, "result": data}
    except Exception as exc:
        logger.warning("explain_attempt_item failed: %s", exc)
        return {"error": "Attempt service unavailable"}


async def _tool_get_writing_submission(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    submission_id = str(args.get("submission_id") or "").strip()
    if not submission_id:
        return {"error": "submission_id is required"}
    writing_url = (settings.writing_service_url or "").rstrip("/")
    if not writing_url:
        return {"error": "writing_service_url not configured"}
    try:
        async with httpx.AsyncClient(timeout=4.0) as client:
            resp = await client.get(
                f"{writing_url}/api/writing/history/{submission_id}",
                headers=_service_headers(user_id, forward_auth),
            )
            if resp.status_code != 200:
                return {"error": f"Writing service returned HTTP {resp.status_code}"}
            return {"submission_id": submission_id, "data": resp.json()}
    except Exception as exc:
        logger.warning("get_writing_submission failed: %s", exc)
        return {"error": "Writing service unavailable"}


async def _tool_get_pronunciation_summary(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    analysis_id = str(args.get("analysis_id") or "").strip()
    speaking_url = (settings.speaking_service_url or "").rstrip("/")
    if not speaking_url:
        return {"error": "speaking_service_url not configured"}
    path = f"/api/speaking/pronunciation/{analysis_id}" if analysis_id else "/api/speaking/pronunciation"
    try:
        async with httpx.AsyncClient(timeout=4.0) as client:
            resp = await client.get(
                f"{speaking_url}{path}",
                headers=_service_headers(user_id, forward_auth),
            )
            if resp.status_code != 200:
                return {"error": f"Speaking service returned HTTP {resp.status_code}"}
            return resp.json()
    except Exception as exc:
        logger.warning("get_pronunciation_summary failed: %s", exc)
        return {"error": "Speaking service unavailable"}


async def _tool_lookup_dictionary(user_id: str, args: dict[str, Any], **_: Any) -> dict[str, Any]:
    word = str(args.get("word") or "").strip()[:64]
    if not word:
        return {"error": "word is required"}
    dict_url = (settings.dictionary_service_url or "").rstrip("/")
    if not dict_url:
        return {"error": "dictionary_service_url not configured"}
    try:
        async with httpx.AsyncClient(timeout=3.0) as client:
            resp = await client.get(f"{dict_url}/api/dictionary/lookup", params={"word": word})
            if resp.status_code == 404:
                return {"word": word, "found": False}
            if resp.status_code != 200:
                return {"word": word, "error": f"Dictionary service returned HTTP {resp.status_code}"}
            return {"word": word, "found": True, "entry": resp.json()}
    except Exception as exc:
        logger.warning("lookup_dictionary failed: %s", exc)
        return {"word": word, "error": "Dictionary service unavailable"}


# ---------------------------------------------------------------------------
# Tier 1 Soft Write Tools (2)
# ---------------------------------------------------------------------------

async def _tool_launch_pronunciation_drill(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    target_text = str(args.get("target_text") or "").strip()[:600]
    mode = str(args.get("mode") or "read_aloud").strip()
    if mode not in ("read_aloud", "free_speech"):
        mode = "read_aloud"
    if mode == "read_aloud" and not target_text:
        return {"error": "target_text is required for read_aloud drill"}

    await record_memory_observation(
        user_id,
        skill="pronunciation",
        topic="targeted_drill",
        fact_type="goal",
        canonical_key=f"drill:{target_text[:40].lower() or 'free_speech'}",
        summary=f"Launched pronunciation drill: {target_text[:120] or 'free speech'}",
        forward_auth=forward_auth,
    )
    query = f"mode={mode}"
    if target_text:
        query += f"&text={quote(target_text)}"
    return {
        "launched": True,
        "mode": mode,
        "target_text": target_text,
        "deep_link": f"/speaking/read-aloud?{query}",
    }


async def _tool_create_sm2_flashcard(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    deck_id = str(args.get("deck_id") or "").strip()
    word = str(args.get("word") or "").strip()[:120]
    meaning = str(args.get("meaning") or "").strip()[:500]
    example = str(args.get("example") or "").strip()[:500]
    if not word or not meaning:
        return {"created": False, "error": "word and meaning are required"}

    vocab_url = (settings.vocabulary_service_url or "").rstrip("/")
    if not vocab_url:
        return {"created": False, "error": "vocabulary_service_url is not configured"}

    if not forward_auth:
        return {
            "created": False,
            "error": "User authentication token is required to create flashcards in a deck.",
        }

    headers = _service_headers(user_id, forward_auth)
    try:
        async with httpx.AsyncClient(timeout=4.0) as client:
            if not deck_id:
                own_resp = await client.get(
                    f"{vocab_url}/api/users/{user_id}/own",
                    headers=headers,
                )
                if own_resp.status_code == 200:
                    own_payload = own_resp.json()
                    decks = own_payload.get("data") if isinstance(own_payload, dict) else own_payload
                    if isinstance(decks, list) and decks:
                        first = decks[0]
                        if isinstance(first, dict):
                            deck_id = str(first.get("id") or first.get("deckId") or "").strip()
                if not deck_id:
                    return {
                        "created": False,
                        "error": "No owned vocabulary deck found; supply deck_id or create a deck first.",
                    }

            # D05: Match vocabulary-service CreateCardRequest(Idx, FrontMd, BackMd, HintMd) contract.
            card_payload: dict[str, Any] = {
                "frontMd": word,
                "backMd": meaning,
            }
            if example:
                card_payload["hintMd"] = example

            resp = await client.post(
                f"{vocab_url}/api/users/deck/{deck_id}/card",
                json=card_payload,
                headers=headers,
            )
            if resp.status_code in (200, 201):
                return {"created": True, "deck_id": deck_id, "word": word, "card": resp.json()}
            if resp.status_code in (401, 403):
                return {
                    "created": False,
                    "status_code": resp.status_code,
                    "error": "Not authorized to add flashcards to this deck (ownership or role check failed).",
                }
            return {
                "created": False,
                "status_code": resp.status_code,
                "error": "Vocabulary service rejected flashcard",
            }
    except Exception as exc:
        logger.warning("create_sm2_flashcard failed: %s", exc)
        return {"created": False, "error": "Vocabulary service unavailable"}


# ---------------------------------------------------------------------------
# Tier 2 Confirmed Write Tools (3)
# ---------------------------------------------------------------------------

_REMEDIAL_DEEP_LINKS: dict[str, str] = {
    "speaking": "/speaking/read-aloud",
    "pronunciation": "/speaking/read-aloud",
    "writing": "/practice/writing",
    "reading": "/practice/reading",
    "listening": "/practice/listening",
    "grammar": "/practice/grammar",
    "vocabulary": "/vocabulary",
}


async def _tool_request_remedial_exercise(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    skill = str(args.get("skill") or "speaking").strip().lower()[:32]
    topic = str(args.get("topic") or "general fluency").strip()[:128]
    difficulty = str(args.get("difficulty") or "INTERMEDIATE").strip().upper()
    if difficulty not in ("BEGINNER", "INTERMEDIATE", "ADVANCED"):
        difficulty = "INTERMEDIATE"

    fact = await record_memory_observation(
        user_id,
        skill=skill,
        topic=topic,
        fact_type="goal",
        canonical_key=f"remedial:{skill}:{topic.lower()}",
        summary=f"Confirmed remedial {skill} focus goal on '{topic}' ({difficulty})",
        forward_auth=forward_auth,
    )
    base_link = _REMEDIAL_DEEP_LINKS.get(skill, "/practice")
    deep_link = f"{base_link}?topic={quote(topic)}&difficulty={quote(difficulty)}"
    if isinstance(fact, dict) and fact.get("skipped"):
        return {
            "status": "consent_disabled",
            "recorded": False,
            "scheduled": False,
            "skill": skill,
            "topic": topic,
            "difficulty": difficulty,
            "deep_link": deep_link,
            "note": "AI memory consent is disabled; remedial goal was not stored. Open the practice link directly.",
            "fact": fact,
        }
    return {
        "status": "goal_recorded",
        "recorded": True,
        "scheduled": False,
        "skill": skill,
        "topic": topic,
        "difficulty": difficulty,
        "deep_link": deep_link,
        "note": "Remedial study goal recorded in learner memory (no auto-generated task was scheduled). Open the practice link to begin.",
        "fact": fact,
    }


async def _tool_update_study_focus(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    skill = str(args.get("skill") or "speaking").strip().lower()[:32]
    target_band = args.get("target_band")
    daily_minutes = args.get("daily_minutes")
    goal_note = str(args.get("goal_note") or "").strip()[:300]

    summary_parts = [f"Study focus: {skill}"]
    if target_band is not None:
        summary_parts.append(f"target band {target_band}")
    if daily_minutes is not None:
        summary_parts.append(f"{daily_minutes} min/day")
    if goal_note:
        summary_parts.append(goal_note)

    fact = await record_memory_observation(
        user_id,
        skill=skill,
        topic="study_focus",
        fact_type="preference",
        canonical_key=f"focus:{skill}",
        summary=" | ".join(summary_parts),
        forward_auth=forward_auth,
    )

    study_goal_synced = False
    study_goal: dict[str, Any] | None = None
    attempt_url = (settings.attempt_service_url or "").rstrip("/")
    if attempt_url and forward_auth:
        try:
            band_val = float(target_band) if target_band is not None else 7.0
            band_val = max(4.0, min(9.0, round(band_val * 2.0) / 2.0))
            hours_val = max(0.5, min(8.0, round((float(daily_minutes) if daily_minutes else 60.0) / 60.0, 2)))
            payload = {
                "targetBandScore": band_val,
                "targetDate": (datetime.now(timezone.utc) + timedelta(days=90)).isoformat(),
                "focusSkills": [skill.upper()],
                "studyHoursPerDay": hours_val,
            }
            async with httpx.AsyncClient(timeout=4.0) as client:
                resp = await client.post(
                    f"{attempt_url}/api/study-plan/goals",
                    json=payload,
                    headers=_service_headers(user_id, forward_auth),
                )
                if resp.status_code in (200, 201):
                    study_goal_synced = True
                    study_goal = resp.json()
        except Exception as exc:
            logger.debug("update_study_focus study-plan sync skipped: %s", exc)

    return {
        "updated": True,
        "skill": skill,
        "fact": fact,
        "study_goal_synced": study_goal_synced,
        "study_goal": study_goal,
    }


async def _tool_manage_learner_memory(
    user_id: str, args: dict[str, Any], *, forward_auth: str | None = None, **_: Any
) -> dict[str, Any]:
    operation = str(args.get("operation") or "").strip().lower()
    fact_id = str(args.get("fact_id") or "").strip()
    if not fact_id:
        return {"error": "fact_id is required"}

    if operation == "delete":
        deleted = await delete_memory_fact(user_id, fact_id)
        return {"deleted": deleted, "fact_id": fact_id}

    if operation in ("resolve", "update"):
        if not await is_ai_memory_consented(user_id, forward_auth=forward_auth):
            return {"updated": False, "error": "AI memory consent is disabled"}
        new_status = "RESOLVED_SKILL" if operation == "resolve" else args.get("status")
        updated = await update_memory_fact(
            user_id,
            fact_id,
            status=new_status,
            summary=args.get("summary"),
        )
        if updated is None:
            return {"updated": False, "error": "Fact not found"}
        return {"updated": True, "fact": updated}

    return {"error": "Unsupported operation; use resolve, update, or delete"}


_TOOL_REGISTRY = {
    "query_rag_kb": _tool_query_rag_kb,
    "get_learner_weaknesses": _tool_get_learner_weaknesses,
    "explain_attempt_item": _tool_explain_attempt_item,
    "get_writing_submission": _tool_get_writing_submission,
    "get_pronunciation_summary": _tool_get_pronunciation_summary,
    "lookup_dictionary": _tool_lookup_dictionary,
    "launch_pronunciation_drill": _tool_launch_pronunciation_drill,
    "create_sm2_flashcard": _tool_create_sm2_flashcard,
    "request_remedial_exercise": _tool_request_remedial_exercise,
    "update_study_focus": _tool_update_study_focus,
    "manage_learner_memory": _tool_manage_learner_memory,
}


def unwrap_tool_call(tool_name: str, args: dict[str, Any] | str | None) -> tuple[str, dict[str, Any]]:
    """Unwrap nested wrapper tool invocations like call_tool({name, arguments}) or call_tool({tool, args})."""
    def _as_dict(raw: Any) -> dict[str, Any]:
        if isinstance(raw, str):
            try:
                raw = json.loads(raw)
            except Exception:
                return {}
        return raw if isinstance(raw, dict) else {}

    name = (tool_name or "").strip()
    parsed_args = _as_dict(args)
    for _ in range(3):
        if name.lower() != "call_tool":
            break
        inner_name = parsed_args.get("tool_name") or parsed_args.get("name") or parsed_args.get("tool")
        if not isinstance(inner_name, str) or not inner_name.strip():
            break
        if "tool_args" in parsed_args:
            inner_args = _as_dict(parsed_args["tool_args"])
        elif "arguments" in parsed_args:
            inner_args = _as_dict(parsed_args["arguments"])
        elif "args" in parsed_args:
            inner_args = _as_dict(parsed_args["args"])
        else:
            inner_args = {
                k: v for k, v in parsed_args.items()
                if k not in ("action", "tool_name", "name", "tool")
            }
        name = inner_name.strip()
        parsed_args = inner_args
    return name, parsed_args


async def dispatch_tool(
    *,
    tool_name: str,
    args: dict[str, Any],
    authenticated_user_id: str,
    forward_auth: str | None = None,
    confirmed: bool = False,
) -> dict[str, Any]:
    """
    Execute a tool with Zero-LLM Identity Binding.
    `user_id` is ALWAYS taken from `authenticated_user_id`; any LLM-supplied `user_id` is stripped.
    Tier 2 tools ALWAYS emit a PendingAction unless `confirmed=True`.
    """
    tool_name, unwrapped_args = unwrap_tool_call(tool_name, args)
    if tool_name not in _TOOL_REGISTRY:
        err = f"Unknown tool: {tool_name or 'empty'}"
        return {"tool_name": tool_name, "error": err, "result": {"error": err}}

    sanitized_args = {k: v for k, v in unwrapped_args.items() if k != "user_id"}

    if tool_name in TIER_2_TOOLS and not confirmed:
        pending = create_pending_action(
            user_id=authenticated_user_id,
            tool_name=tool_name,
            args=sanitized_args,
        )
        return {"pending_action": pending}

    fn = _TOOL_REGISTRY[tool_name]
    result = await fn(authenticated_user_id, sanitized_args, forward_auth=forward_auth)
    return {"tool_name": tool_name, "result": result}
