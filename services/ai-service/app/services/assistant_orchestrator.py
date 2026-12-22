"""Unified /assistant orchestrator (4 modes, exam lock guard, 11 tools, 3-tier memory, insights)."""

from __future__ import annotations

import json
import logging
import re
from typing import Any
from uuid import uuid4

import httpx
from fastapi import HTTPException, status

from app.config import settings
from app.prompts.assistant_prompt import (
    ASSISTANT_MODES,
    build_assistant_messages,
    tool_results_have_error,
)
from app.prompts.roleplay_prompt import sanitize_untrusted_xml
from app.services import llm_service, search_service
from app.services.assistant_memory_service import (
    append_l1_turn,
    get_l1_window,
    get_l2_summary,
    list_memory_facts,
    record_memory_observation,
    set_l2_summary,
)
from app.services.assistant_tools import dispatch_tool, verify_pending_action_token

logger = logging.getLogger(__name__)

_EXAM_SURFACES = frozenset({
    "exam",
    "attempt",
    "exam_taking",
    "exam_in_progress",
    "writing_exam",
    "speaking_exam",
    "reading_exam",
    "listening_exam",
})


def _extract_json_dict(data: object) -> dict[str, Any] | None:
    if isinstance(data, dict) and "text" not in data:
        return data
    raw = data.get("text", "") if isinstance(data, dict) else str(data)
    match = re.search(r"\{.*\}", str(raw), re.DOTALL)
    if match:
        try:
            parsed = json.loads(match.group(0))
            if isinstance(parsed, dict):
                return parsed
        except Exception:
            return None
    return None


async def enforce_exam_guard(
    *,
    user_id: str,
    page_context: dict[str, Any] | None,
    forward_auth: str | None = None,
) -> None:
    """
    Server-enforced anti-cheating guard:
    If PageContextEnvelope references an active attempt whose status != GRADED,
    reject with HTTP 403 EXAM_IN_PROGRESS.
    """
    if not page_context:
        return

    surface = str(page_context.get("surface") or "").strip().lower()
    entity_id = str(page_context.get("entityId") or page_context.get("entity_id") or "").strip()

    if surface == "exam_in_progress":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")

    if surface not in _EXAM_SURFACES:
        return

    if not entity_id:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")

    attempt_url = (settings.attempt_service_url or "").rstrip("/")
    if not attempt_url:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")

    headers = {"X-Authenticated-User-Id": user_id}
    if settings.gateway_internal_auth_secret:
        headers["X-Gateway-Internal-Secret"] = settings.gateway_internal_auth_secret
    if forward_auth:
        headers["Authorization"] = forward_auth

    try:
        async with httpx.AsyncClient(timeout=3.0) as client:
            resp = await client.get(f"{attempt_url}/api/attempt/{entity_id}", headers=headers)
    except Exception as exc:
        logger.warning("Exam guard failed closed because attempt-service is unreachable: %s", exc)
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS") from exc

    if resp.status_code != 200:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")

    body = resp.json()
    attempt_obj = body.get("data") if isinstance(body, dict) and isinstance(body.get("data"), dict) else body
    attempt_status = str((attempt_obj or {}).get("status") or "").strip().upper()
    if attempt_status != "GRADED":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")


async def _retrieve_rag_context(query: str) -> tuple[str, list[dict[str, Any]]]:
    cleaned = (query or "").strip()
    if len(cleaned) < 4:
        return "", []
    try:
        hits = await search_service.search(
            collection=settings.qdrant_collection_grammar,
            query=cleaned[:400],
            top_k=3,
        )
    except Exception as exc:
        logger.debug("Assistant RAG lookup skipped: %s", exc)
        return "", []

    min_score = getattr(settings, "min_grammar_rag_score", 0.43)
    grounded = [h for h in hits if float(getattr(h, "score", 0.0)) >= min_score]
    if not grounded:
        return "", []

    lines = []
    citations = []
    for h in grounded[:3]:
        excerpt = sanitize_untrusted_xml(h.text, max_len=320)
        lines.append(f"[{h.id}] (score={h.score:.2f}) {excerpt}")
        citations.append({"id": h.id, "score": round(float(h.score), 4), "excerpt": excerpt[:200]})
    return "\n".join(lines), citations


async def _maybe_refresh_l2(user_id: str, session_id: str, l1_turns: list[dict[str, Any]]) -> str:
    summary = get_l2_summary(user_id, session_id)
    if len(l1_turns) < 6 or len(l1_turns) % 6 != 0:
        return summary

    older = l1_turns[:-4]
    if not older:
        return summary
    snippets = [f"{t['role'].upper()}: {sanitize_untrusted_xml(t['content'], max_len=200)}" for t in older]
    merged = f"{summary} | {'; '.join(snippets)}".strip(" |")[:1100]
    set_l2_summary(user_id, session_id, merged)
    return merged


async def handle_assistant_turn(
    *,
    user_id: str,
    message: str,
    mode: str = "tutor",
    session_id: str | None = None,
    page_context: dict[str, Any] | None = None,
    forward_auth: str | None = None,
    route: str = "/api/v1/assistant/chat",
) -> dict[str, Any]:
    await enforce_exam_guard(user_id=user_id, page_context=page_context, forward_auth=forward_auth)

    active_mode = (mode or "tutor").strip().lower()
    if active_mode not in ASSISTANT_MODES:
        active_mode = "tutor"

    sid = (session_id or "").strip() or str(uuid4())
    l1_history = get_l1_window(user_id, sid)
    l2_summary = get_l2_summary(user_id, sid)
    l3_facts = await list_memory_facts(user_id)
    rag_context, citations = await _retrieve_rag_context(message)

    messages, _ = build_assistant_messages(
        mode=active_mode,
        user_message=message,
        l1_history=l1_history,
        l2_summary=l2_summary,
        l3_facts=l3_facts,
        rag_context=rag_context,
        page_context=page_context,
        allow_tool_calls=True,
    )

    try:
        raw_out = await llm_service.generate(
            prompt_template="",
            variables={},
            messages=messages,
            expect_json=True,
            max_tokens=1024,
            temperature=0.3,
            user_id=user_id,
            route=route,
        )
    except Exception as exc:
        logger.error("Assistant Groq generation failed: %s", exc)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Assistant LLM service is temporarily unavailable.",
        ) from exc

    parsed = _extract_json_dict(raw_out)
    if not parsed:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Assistant LLM returned an invalid response.",
        )

    tool_results: list[dict[str, Any]] = []
    pending_action: dict[str, Any] | None = None
    final_parsed = parsed

    if parsed.get("action") == "call_tool":
        raw_name = parsed.get("tool_name") or parsed.get("name") or parsed.get("tool")
        raw_args = (
            parsed.get("tool_args")
            if "tool_args" in parsed
            else parsed.get("arguments")
            if "arguments" in parsed
            else parsed.get("args")
        )
        if isinstance(raw_name, str) and raw_name.strip():
            dispatch_out = await dispatch_tool(
                tool_name=raw_name.strip(),
                args=raw_args if isinstance(raw_args, (dict, str)) else {},
                authenticated_user_id=user_id,
                forward_auth=forward_auth,
                confirmed=False,
            )
            if "pending_action" in dispatch_out:
                pending_action = dispatch_out["pending_action"]
            else:
                tool_results.append(dispatch_out)
                synth_messages, _ = build_assistant_messages(
                    mode=active_mode,
                    user_message=message,
                    l1_history=l1_history,
                    l2_summary=l2_summary,
                    l3_facts=l3_facts,
                    rag_context=rag_context,
                    page_context=page_context,
                    tool_results=tool_results,
                    allow_tool_calls=False,
                )
                synth_ok = False
                try:
                    synth_raw = await llm_service.generate(
                        prompt_template="",
                        variables={},
                        messages=synth_messages,
                        expect_json=True,
                        max_tokens=1024,
                        temperature=0.25,
                        user_id=user_id,
                        route=route,
                    )
                    synth_parsed = _extract_json_dict(synth_raw)
                    if synth_parsed and str(synth_parsed.get("reply") or "").strip():
                        final_parsed = synth_parsed
                        synth_ok = True
                except Exception as exc:
                    logger.warning("Assistant tool synthesis fallback: %s", exc)
                if not synth_ok and tool_results_have_error(tool_results):
                    err_text = next(
                        (
                            str(tr.get("error") or (tr.get("result") or {}).get("error"))
                            for tr in tool_results
                            if isinstance(tr, dict) and (tr.get("error") or (isinstance(tr.get("result"), dict) and tr["result"].get("error")))
                        ),
                        "the requested action could not be completed",
                    )
                    final_parsed = {
                        "reply": f"I could not complete that action ({err_text}). Please check the required details and try again.",
                        "abstained": False,
                    }

    reply_text = str(final_parsed.get("reply") or "").strip()[:2000]
    if not reply_text and pending_action:
        reply_text = (
            f"Please confirm running `{pending_action['tool_name']}` "
            "using the confirmation control."
        )
    if not reply_text:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Assistant produced an empty reply.",
        )

    observed_fact = final_parsed.get("observed_fact")
    if isinstance(observed_fact, dict) and observed_fact.get("canonical_key") and observed_fact.get("summary"):
        try:
            await record_memory_observation(
                user_id,
                skill=str(observed_fact.get("skill") or "speaking"),
                topic=str(observed_fact.get("topic") or "general"),
                fact_type=str(observed_fact.get("fact_type") or "weakness"),
                canonical_key=str(observed_fact["canonical_key"]),
                summary=str(observed_fact["summary"]),
                session_id=sid,
                forward_auth=forward_auth,
                enforce_consent=True,
            )
        except Exception as exc:
            logger.debug("Optional observed_fact recording skipped: %s", exc)

    append_l1_turn(user_id, sid, "user", message)
    updated_l1 = append_l1_turn(user_id, sid, "assistant", reply_text)
    await _maybe_refresh_l2(user_id, sid, updated_l1)

    return {
        "session_id": sid,
        "mode": active_mode,
        "reply": reply_text,
        "abstained": bool(final_parsed.get("abstained", False)),
        "citations": citations,
        "tool_results": tool_results,
        "pending_action": pending_action,
        "memory_facts_count": len(l3_facts),
    }


async def confirm_assistant_action(
    *,
    user_id: str,
    confirmation_token: str,
    forward_auth: str | None = None,
) -> dict[str, Any]:
    try:
        payload = verify_pending_action_token(confirmation_token, user_id)
    except PermissionError as exc:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail=str(exc)) from exc
    except ValueError as exc:
        raise HTTPException(status_code=status.HTTP_400_BAD_REQUEST, detail=str(exc)) from exc

    return await dispatch_tool(
        tool_name=payload["tool"],
        args=payload.get("args", {}),
        authenticated_user_id=user_id,
        forward_auth=forward_auth,
        confirmed=True,
    )


async def generate_learning_insights(
    *,
    user_id: str,
    system_prompt: str,
    user_prompt: str,
) -> dict[str, Any]:
    """Groq-backed analytics insights endpoint consumed by attempt-service AiInsightsService."""
    sys_msg = (
        f"{(system_prompt or 'You are an expert IELTS learning analytics advisor.').strip()}\n\n"
        "Respond ONLY with a single valid JSON object matching:\n"
        "{\n"
        '  "summary": "...",\n'
        '  "trendAnalysis": "...",\n'
        '  "recommendations": ["..."],\n'
        '  "focusAreas": [{"skill": "...", "area": "...", "reason": "...", "priority": 1}]\n'
        "}"
    )
    try:
        raw = await llm_service.generate(
            prompt_template="{prompt}",
            variables={"prompt": user_prompt},
            system_prompt=sys_msg,
            expect_json=True,
            max_tokens=900,
            temperature=0.3,
            user_id=user_id,
            route="/internal/v1/assistant/insights",
        )
    except Exception as exc:
        logger.error("assistant insights generation failed: %s", exc)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="AI insights service is temporarily unavailable.",
        ) from exc

    parsed = _extract_json_dict(raw)
    if not parsed or not str(parsed.get("summary") or "").strip():
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="AI insights generation returned invalid output.",
        )

    focus_areas_in = parsed.get("focusAreas") or parsed.get("focus_areas") or []
    focus_areas = []
    for item in focus_areas_in[:6]:
        if isinstance(item, dict):
            focus_areas.append({
                "skill": str(item.get("skill") or "General"),
                "area": str(item.get("area") or ""),
                "reason": str(item.get("reason") or ""),
                "priority": int(item.get("priority") or 1),
            })

    recs = parsed.get("recommendations")
    recommendations = [str(r) for r in recs[:6]] if isinstance(recs, list) else []

    return {
        "summary": str(parsed.get("summary") or "").strip(),
        "trendAnalysis": str(parsed.get("trendAnalysis") or parsed.get("trend_analysis") or "").strip(),
        "recommendations": recommendations,
        "focusAreas": focus_areas,
    }
