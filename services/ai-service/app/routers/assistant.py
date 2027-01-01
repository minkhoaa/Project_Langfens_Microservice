"""Unified /assistant Copilot, 3-tier Epistemic Memory Privacy API, and Telemetry endpoints."""

from __future__ import annotations

import hmac
import logging
import os
from typing import Any, Literal, Optional

from fastapi import APIRouter, HTTPException, Request, Response, status
from fastapi.responses import JSONResponse
from pydantic import BaseModel, Field

from app.config import settings
from app.core.cost_guardrails import get_usage_summary
from app.services.assistant_memory_service import (
    delete_memory_fact,
    list_memory_facts,
    update_memory_fact,
    wipe_all_assistant_memory,
)
from app.services.assistant_orchestrator import (
    confirm_assistant_action,
    generate_learning_insights,
    handle_assistant_turn,
)

logger = logging.getLogger(__name__)

router = APIRouter(prefix="/v1/assistant", tags=["Assistant Copilot & Privacy"])
internal_router = APIRouter(prefix="/internal/v1/assistant", tags=["Assistant Internal"])
telemetry_router = APIRouter(prefix="/v1/telemetry", tags=["Telemetry"])


_INITIAL_AI_INTERNAL_KEY = settings.ai_internal_key


def _expected_internal_key() -> str:
    """Backend service-to-service key (AI_INTERNAL_KEY only; no fallback to KB or pronunciation keys)."""
    if settings.ai_internal_key != _INITIAL_AI_INTERNAL_KEY:
        return settings.ai_internal_key.strip()
    return (os.getenv("AI_INTERNAL_KEY") or settings.ai_internal_key or "").strip()


def _require_internal_key(request: Request) -> None:
    expected = _expected_internal_key()
    if not expected:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Internal assistant authentication is not configured.",
        )
    supplied = request.headers.getlist("X-Internal-Key")
    if len(supplied) != 1 or not hmac.compare_digest(supplied[0].encode("utf-8"), expected.encode("utf-8")):
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="Internal authentication required.",
        )


def _resolve_user_id(request: Request, fallback_user_id: str | None = None) -> str:
    require_auth = (
        (os.getenv("REQUIRE_GATEWAY_AUTH") or str(settings.require_gateway_auth)).lower() == "true"
        or (os.getenv("ENVIRONMENT") or settings.environment).lower() == "production"
    )
    trusted = request.headers.getlist("X-Authenticated-User-Id")
    if trusted:
        gw_secret = (os.getenv("GATEWAY_INTERNAL_AUTH_SECRET") or settings.gateway_internal_auth_secret or "").strip()
        internal_key = _expected_internal_key()
        supplied_gw = request.headers.getlist("X-Gateway-Internal-Secret")
        supplied_internal = request.headers.getlist("X-Internal-Key")

        if supplied_gw:
            if (gw_secret and (len(supplied_gw) != 1 or not hmac.compare_digest(
                gw_secret.encode("utf-8"), supplied_gw[0].encode("utf-8")
            ))) or (not gw_secret and require_auth):
                raise HTTPException(status_code=403, detail="Unverified gateway identity")
        elif supplied_internal:
            if (internal_key and (len(supplied_internal) != 1 or not hmac.compare_digest(
                internal_key.encode("utf-8"), supplied_internal[0].encode("utf-8")
            ))) or (not internal_key and require_auth):
                raise HTTPException(status_code=403, detail="Unverified internal service identity")
        elif gw_secret or internal_key or require_auth:
            raise HTTPException(status_code=403, detail="Unverified gateway identity")

        if len(trusted) != 1 or not trusted[0].strip() or "," in trusted[0]:
            raise HTTPException(status_code=403, detail="Invalid gateway identity")
        return trusted[0].strip()

    if require_auth:
        raise HTTPException(status_code=401, detail="Gateway authentication required")
    if fallback_user_id and fallback_user_id.strip():
        return fallback_user_id.strip()
    raise HTTPException(status_code=422, detail="X-Authenticated-User-Id is required")


class PageContextEnvelope(BaseModel):
    surface: str = Field(..., min_length=1, max_length=64)
    entityId: Optional[str] = Field(default=None, max_length=128)
    itemId: Optional[str] = Field(default=None, max_length=128)


class AssistantChatRequest(BaseModel):
    message: str = Field(..., min_length=1, max_length=2000)
    mode: Literal["tutor", "roleplay", "ielts_mock", "pronunciation_bridge"] = "tutor"
    session_id: Optional[str] = Field(default=None, max_length=128)
    page_context: Optional[PageContextEnvelope] = None
    user_id: Optional[str] = Field(default=None, max_length=128)


class AssistantChatResponse(BaseModel):
    session_id: str
    mode: str
    reply: str
    abstained: bool = False
    citations: list[dict[str, Any]] = Field(default_factory=list)
    tool_results: list[dict[str, Any]] = Field(default_factory=list)
    pending_action: Optional[dict[str, Any]] = None
    memory_facts_count: int = 0


class AssistantConfirmRequest(BaseModel):
    confirmation_token: str = Field(..., min_length=8, max_length=4096)
    user_id: Optional[str] = Field(default=None, max_length=128)


class InsightsRequest(BaseModel):
    system_prompt: str = Field(default="", max_length=4000)
    user_prompt: str = Field(..., min_length=10, max_length=8000)
    user_id: Optional[str] = Field(default=None, max_length=128)


class MemoryPatchRequest(BaseModel):
    status: Optional[Literal["OBSERVED", "RECURRING", "RESOLVED_SKILL"]] = None
    summary: Optional[str] = Field(default=None, min_length=1, max_length=1000)


@router.post("/chat", response_model=AssistantChatResponse)
@router.post("/turn", response_model=AssistantChatResponse)
async def assistant_chat(req: AssistantChatRequest, request: Request):
    user_id = _resolve_user_id(request, req.user_id)
    forward_auth = request.headers.get("Authorization")
    result = await handle_assistant_turn(
        user_id=user_id,
        message=req.message,
        mode=req.mode,
        session_id=req.session_id,
        page_context=req.page_context.model_dump() if req.page_context else None,
        forward_auth=forward_auth,
        route=request.url.path,
    )
    return AssistantChatResponse.model_validate(result)


@router.post("/confirm")
async def assistant_confirm(req: AssistantConfirmRequest, request: Request):
    user_id = _resolve_user_id(request, req.user_id)
    forward_auth = request.headers.get("Authorization")
    return await confirm_assistant_action(
        user_id=user_id,
        confirmation_token=req.confirmation_token,
        forward_auth=forward_auth,
    )


@internal_router.post("/insights", include_in_schema=False)
async def assistant_insights(req: InsightsRequest, request: Request):
    _require_internal_key(request)
    user_id = (
        (req.user_id or "").strip()
        or (request.headers.get("X-Authenticated-User-Id") or "").strip()
        or "system-analytics"
    )
    return await generate_learning_insights(
        user_id=user_id,
        system_prompt=req.system_prompt,
        user_prompt=req.user_prompt,
    )


# ---------------------------------------------------------------------------
# /settings/memory-privacy CRUD + GDPR Wipe
# ---------------------------------------------------------------------------

@router.get("/memory")
async def get_assistant_memory(
    request: Request,
    skill: Optional[str] = None,
    status_filter: Optional[str] = None,
):
    user_id = _resolve_user_id(request)
    facts = await list_memory_facts(user_id, skill=skill, status=status_filter)
    return {"facts": facts, "total": len(facts)}


@router.patch("/memory/{fact_id}")
async def patch_assistant_memory(fact_id: str, req: MemoryPatchRequest, request: Request):
    user_id = _resolve_user_id(request)
    if req.status is None and req.summary is None:
        raise HTTPException(status_code=422, detail="Provide status or summary to update.")
    try:
        updated = await update_memory_fact(user_id, fact_id, status=req.status, summary=req.summary)
    except ValueError as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
    if updated is None:
        raise HTTPException(status_code=404, detail="Memory fact not found.")
    return updated


@router.delete("/memory/{fact_id}", status_code=status.HTTP_204_NO_CONTENT)
async def delete_assistant_memory_item(fact_id: str, request: Request):
    user_id = _resolve_user_id(request)
    deleted = await delete_memory_fact(user_id, fact_id)
    if not deleted:
        raise HTTPException(status_code=404, detail="Memory fact not found.")
    return Response(status_code=status.HTTP_204_NO_CONTENT)


@router.delete("/memory")
async def wipe_assistant_memory(
    request: Request,
    skip_l3: bool = False,
    skip_qdrant: bool = False,
):
    user_id = _resolve_user_id(request)
    try:
        result = await wipe_all_assistant_memory(
            user_id,
            skip_l3=skip_l3,
            skip_qdrant=skip_qdrant,
        )
    except Exception as exc:
        logger.exception("Failed full memory wipe for user=%s", user_id)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Memory erasure failed; try again.",
        ) from exc
    l1_ok = bool(result.get("l1_l2_wiped"))
    l3_ok = skip_l3 or bool(result.get("l3_wiped"))
    qdrant_ok = skip_qdrant or bool(result.get("qdrant_wiped"))
    if not (l1_ok and l3_ok and qdrant_ok):
        return JSONResponse(status_code=status.HTTP_503_SERVICE_UNAVAILABLE, content=result)
    return result


# ---------------------------------------------------------------------------
# Telemetry Usage Ledger (UC-37)
# ---------------------------------------------------------------------------

@telemetry_router.get("/usage")
async def telemetry_usage(
    request: Request,
    user_id: Optional[str] = None,
    limit: int = 50,
):
    internal_key = request.headers.get("X-Internal-Key", "")
    expected_internal = _expected_internal_key()
    roles = {
        part.strip().upper()
        for hdr in request.headers.getlist("X-Authenticated-User-Role")
        for part in hdr.split(",")
        if part.strip()
    }
    is_admin = "ADMIN" in roles or (
        bool(expected_internal) and bool(internal_key) and hmac.compare_digest(internal_key.encode(), expected_internal.encode())
    )

    if is_admin:
        return get_usage_summary(user_id=user_id, limit=limit)

    auth_user = _resolve_user_id(request)
    return get_usage_summary(user_id=auth_user, limit=limit)
