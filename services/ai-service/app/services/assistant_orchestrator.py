"""Unified /assistant orchestrator (4 modes, exam lock guard, 11 tools, 3-tier memory, insights)."""

from __future__ import annotations

import asyncio
import json
import logging
import os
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
    get_l2_state,
    get_l2_summary,
    is_ai_memory_consented,
    list_memory_facts,
    record_memory_observation,
    set_l2_state,
    set_l2_summary,
)
from app.services.assistant_tools import (
    ActionClaimUnavailable,
    claim_pending_action,
    dispatch_tool,
    verify_pending_action_token,
)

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
    """Reject support requests while the authenticated learner has any active attempt.

    Client page context is supplementary; omitted/stale context cannot bypass the
    server-owned current-attempt check. A supplied exam ID must also be GRADED.
    """
    page_context = page_context or {}
    surface = str(page_context.get("surface") or "").strip().lower()
    entity_id = str(page_context.get("entityId") or page_context.get("entity_id") or "").strip()

    def blocked() -> HTTPException:
        return HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="EXAM_IN_PROGRESS")

    if surface == "exam_in_progress" or (surface in _EXAM_SURFACES and not entity_id):
        raise blocked()

    attempt_url = (settings.attempt_service_url or "").rstrip("/")
    if not attempt_url:
        raise blocked()

    headers = {"X-Authenticated-User-Id": user_id}
    bridge_key = (os.getenv("INTERNAL_SERVICE_BRIDGE_KEY") or settings.internal_service_bridge_key or "").strip()
    if bridge_key:
        headers["X-Service-Bridge-Key"] = bridge_key
    if forward_auth:
        headers["Authorization"] = forward_auth

    def response_data(resp: httpx.Response) -> dict:
        if resp.status_code != 200:
            raise blocked()
        body = resp.json()
        inner = body.get("data", body) if isinstance(body, dict) else None
        if not isinstance(inner, dict):
            raise blocked()
        return inner

    try:
        async with httpx.AsyncClient(timeout=3.0) as client:
            current = await client.get(f"{attempt_url}/api/attempt/active-status", headers=headers)
            # Only an authoritative, explicit boolean false permits assistance.
            if response_data(current).get("hasActiveAttempt") is not False:
                raise blocked()
            if surface in _EXAM_SURFACES:
                resp = await client.get(f"{attempt_url}/api/attempt/{entity_id}", headers=headers)
                attempt_status = str(response_data(resp).get("status") or "").strip().upper()
                if attempt_status != "GRADED":
                    raise blocked()
    except HTTPException:
        raise
    except Exception as exc:
        logger.warning("Exam guard failed closed: %s", type(exc).__name__)
        raise blocked() from exc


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


_L2_SUMMARY_MAX_CHARS = 1100
_L2_MIN_TURNS_FOR_SUMMARY = 6
_L2_REFRESH_DELTA_TURNS = 4


def _compact_l2_extractive(prev_summary: str, new_turns: list[dict[str, Any]], max_chars: int = _L2_SUMMARY_MAX_CHARS) -> str:
    """Tail-preserving extractive compaction fallback when small-LLM rolling summary is unavailable."""
    snippets = [
        f"{str(t.get('role', 'user')).upper()}: {sanitize_untrusted_xml(str(t.get('content', '')), max_len=160)}"
        for t in new_turns
        if str(t.get("content", "")).strip()
    ]
    new_chunk = "; ".join(snippets)
    if not prev_summary:
        return new_chunk[-max_chars:].lstrip("; |")
    if not new_chunk:
        return prev_summary[:max_chars]

    combined = f"{prev_summary} | {new_chunk}".strip(" |")
    if len(combined) <= max_chars:
        return combined
    new_budget = min(len(new_chunk), int(max_chars * 0.7))
    trimmed_new = new_chunk[-new_budget:].lstrip("; ")
    prev_budget = max(0, max_chars - len(trimmed_new) - 3)
    if prev_budget <= 20:
        return trimmed_new[:max_chars]
    trimmed_prev = prev_summary[-prev_budget:].lstrip("; |")
    return f"{trimmed_prev} | {trimmed_new}".strip(" |")[:max_chars]


async def _maybe_refresh_l2(user_id: str, session_id: str, l1_turns: list[dict[str, Any]]) -> str:
    """Refresh L2 structured rolling summary using a monotonic turn cursor (D02)."""
    state = get_l2_state(user_id, session_id)
    prev_summary = state["summary"] or get_l2_summary(user_id, session_id)
    total_turns = max(int(state["total_turns"]), len(l1_turns))
    summarized_turns = int(state["summarized_turns"])

    if total_turns < _L2_MIN_TURNS_FOR_SUMMARY:
        return prev_summary
    if (total_turns - summarized_turns) < _L2_REFRESH_DELTA_TURNS:
        return prev_summary

    older = l1_turns[:-4]
    if not older:
        return prev_summary

    unsummarized = [
        t for t in older
        if int(t.get("seq") or 0) == 0 or int(t.get("seq") or 0) > summarized_turns
    ]
    if not unsummarized:
        unsummarized = older

    turn_lines = "\n".join(
        f"- {str(t.get('role', 'user')).upper()}: {sanitize_untrusted_xml(str(t.get('content', '')), max_len=200)}"
        for t in unsummarized
    )

    updated_summary = ""
    try:
        llm_out = await llm_service.generate(
            prompt_template="",
            variables={},
            messages=[
                {
                    "role": "system",
                    "content": (
                        "Summarize the IELTS tutoring session state concisely in <= 120 words. "
                        "Preserve: (1) learner goals/target band, (2) specific grammar/vocab/pronunciation errors, "
                        "(3) key topics & decisions. Return JSON: {\"summary\": \"...\"}."
                    ),
                },
                {
                    "role": "user",
                    "content": f"Prior summary:\n{prev_summary or '(none)'}\n\nNew turns to fold in:\n{turn_lines}",
                },
            ],
            model_size="small",
            expect_json=True,
            max_tokens=240,
            temperature=0.2,
            user_id=user_id,
            route="/internal/assistant/l2-summary",
        )
        if isinstance(llm_out, dict):
            candidate = str(llm_out.get("summary") or llm_out.get("text") or "").strip()
            if candidate and not candidate.startswith("{"):
                updated_summary = candidate[:_L2_SUMMARY_MAX_CHARS]
    except Exception as exc:
        logger.debug("L2 structured rolling summary fell back to tail-preserving compaction: %s", exc)

    if not updated_summary:
        updated_summary = _compact_l2_extractive(prev_summary, unsummarized, max_chars=_L2_SUMMARY_MAX_CHARS)

    max_folded_seq = max((int(t.get("seq") or 0) for t in unsummarized), default=0)
    next_cursor = max(summarized_turns, max_folded_seq, total_turns - 4)
    set_l2_state(
        user_id,
        session_id,
        summary=updated_summary,
        total_turns=total_turns,
        summarized_turns=next_cursor,
    )
    return updated_summary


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
    l3_facts = (
        await list_memory_facts(user_id)
        if await is_ai_memory_consented(user_id, forward_auth=forward_auth)
        else []
    )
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

    await enforce_exam_guard(user_id=user_id, page_context=None, forward_auth=forward_auth)
    try:
        claimed = await asyncio.to_thread(claim_pending_action, payload)
    except ActionClaimUnavailable as exc:
        raise HTTPException(status_code=status.HTTP_503_SERVICE_UNAVAILABLE, detail=str(exc)) from exc
    if not claimed:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Confirmation token already used or expired.")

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
