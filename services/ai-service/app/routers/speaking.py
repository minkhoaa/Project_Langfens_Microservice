import asyncio
import hashlib
import hmac
import inspect
import logging
import os
from typing import Any, Literal, Optional

from fastapi import APIRouter, File, Form, HTTPException, Request, UploadFile, status
from pydantic import Field

from app.config import settings
from app.schemas import (
    FeedbackDetails,
    RoleplayLLMOutput,
    RoleplayScenariosResponse,
    RoleplayStartRequest,
    RoleplayStartResponse,
    RoleplayTurnAudioResponse,
    RoleplayTurnMessage,
    RoleplayTurnRequest,
    RoleplayTurnResponse,
    RoleplayTurnWithSpeechRequest,
    RoleplayTurnWithSpeechResponse,
    WordErrorItem,
)
from app.services.heuristic_eval_service import (
    compute_overall_speaking_band,
    enforce_consistency,
)
from app.services.qwen_service import qwen_roleplay_generate
from app.services.roleplay_chat_service import (
    generate_agent_reply,
    maybe_refresh_rolling_summary,
    retrieve_coaching_rag,
)
from app.services.roleplay_scenario_service import (
    get_scenario_by_slug,
    get_scenario_by_slug_async,
    load_scenarios,
    load_scenarios_with_cms,
)
_ORIG_GET_SCENARIO_BY_SLUG = get_scenario_by_slug
_ORIG_LOAD_SCENARIOS = load_scenarios
from app.services.roleplay_session_service import (
    advance_ielts_fsm,
    append_turn,
    create_session,
    get_session,
    update_scaffolding_tier,
    update_session_summary,
)
from app.services.speaking_memory_service import (
    delete_all_user_memory,
    delete_speaking_memory,
    ensure_speaking_memory_collection,
    save_speaking_memory,
    search_speaking_memory,
    summarise_memory_for_prompt,
)
from app.services.speech_eval_service import (
    WordError,
    compare_text,
    compute_score,
    transcribe_audio,
)

logger = logging.getLogger(__name__)

router = APIRouter(prefix="/v1/speaking", tags=["Speaking Roleplay & Memory"])

_MAX_AUDIO_BYTES = 25 * 1024 * 1024  # 25 MB hard limit
_INITIAL_AI_INTERNAL_KEY = settings.ai_internal_key
_INITIAL_PROVENANCE_SECRET = settings.roleplay_provenance_secret


def _expected_ai_internal_key() -> str:
    if settings.ai_internal_key != _INITIAL_AI_INTERNAL_KEY:
        return settings.ai_internal_key.strip()
    return (os.getenv("AI_INTERNAL_KEY") or settings.ai_internal_key or "").strip()


def _expected_provenance_secret() -> str:
    """Dedicated HMAC signing secret for roleplay score provenance (isolated from gateway auth)."""
    if settings.roleplay_provenance_secret != _INITIAL_PROVENANCE_SECRET:
        return settings.roleplay_provenance_secret.strip()
    return (os.getenv("ROLEPLAY_PROVENANCE_SECRET") or settings.roleplay_provenance_secret or "").strip()


def _sign_roleplay_turn_provenance(
    user_id: str,
    session_id: str,
    turn_index: int,
    content_score: float | None,
    grammar_score: float | None,
    lexical_score: float | None,
    fluency_score: float | None,
    off_topic: bool | None,
) -> str | None:
    """Create HMAC-SHA256 provenance attestation over server-generated roleplay coaching scores (D08)."""
    secret = _expected_provenance_secret()
    if not secret:
        return None
    def _fmt(v: float | None) -> str:
        return "" if v is None else f"{float(v):.4f}"
    canonical = (
        f"{user_id}|{session_id}|{int(turn_index)}|"
        f"{_fmt(content_score)}|{_fmt(grammar_score)}|{_fmt(lexical_score)}|{_fmt(fluency_score)}|"
        f"{'' if off_topic is None else ('1' if off_topic else '0')}"
    )
    return hmac.new(secret.encode("utf-8"), canonical.encode("utf-8"), hashlib.sha256).hexdigest()


class _StartPayload(RoleplayStartRequest):
    user_id: str | None = Field(default=None, max_length=128)
    mode: Literal["roleplay", "socratic", "ielts_mock"] = "roleplay"


class _StartResponse(RoleplayStartResponse):
    mode: Literal["roleplay", "socratic", "ielts_mock"] = "roleplay"
    fsm_state: Optional[str] = None


class _TurnPayload(RoleplayTurnRequest):
    user_id: str | None = Field(default=None, max_length=128)
    advance_stage: bool = False
    scaffolding_tier: Optional[int] = Field(default=None, ge=1, le=3)


class _TurnResponse(RoleplayTurnResponse):
    feedback: FeedbackDetails = Field(default_factory=FeedbackDetails)
    coaching_payload: dict[str, Any] = Field(default_factory=dict)
    mode: str = "roleplay"
    fsm_state: Optional[str] = None
    summary: str = ""
    rag_citations: list[dict[str, Any]] = Field(default_factory=list)


class _SpeechTurnPayload(RoleplayTurnWithSpeechRequest):
    user_id: str | None = Field(default=None, max_length=128)


def _resolve_authenticated_user_id(request: Request, claimed_user_id: str | None = None) -> str:
    require_auth = (
        (os.getenv("REQUIRE_GATEWAY_AUTH") or str(settings.require_gateway_auth)).lower() == "true"
        or (os.getenv("ENVIRONMENT") or settings.environment).lower() == "production"
    )
    trusted_ids = request.headers.getlist("X-Authenticated-User-Id")
    if trusted_ids:
        gw_secret = (os.getenv("GATEWAY_INTERNAL_AUTH_SECRET") or settings.gateway_internal_auth_secret or "").strip()
        internal_key = _expected_ai_internal_key()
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

        if len(trusted_ids) != 1 or not trusted_ids[0].strip() or "," in trusted_ids[0]:
            raise HTTPException(status_code=403, detail="Invalid gateway identity")
        if claimed_user_id is not None and claimed_user_id != trusted_ids[0]:
            raise HTTPException(status_code=403, detail="User ID mismatch with authenticated identity")
        return trusted_ids[0].strip()

    if require_auth:
        raise HTTPException(status_code=401, detail="Gateway authentication required")
    if not claimed_user_id or not claimed_user_id.strip():
        raise HTTPException(status_code=422, detail="User ID is required")
    return claimed_user_id.strip()


def _compute_heuristics(
    llm: RoleplayLLMOutput,
    acoustic_score: Optional[float] = None,
) -> tuple[Optional[float], str, Optional[float], Optional[float]]:
    enforced_content = enforce_consistency(
        content_score=llm.content_score,
        off_topic=llm.off_topic,
    )
    if acoustic_score is not None:
        pron_heuristic = None
        pron_mode = "acoustic"
        band = compute_overall_speaking_band(
            content_score=enforced_content,
            grammar_score=llm.grammar_score,
            lexical_score=llm.lexical_score,
            fluency_score=llm.fluency_score,
            heuristic_pronunciation_score=acoustic_score,
            off_topic=llm.off_topic,
        ) if all(value is not None for value in (llm.content_score, llm.grammar_score, llm.lexical_score, llm.fluency_score)) else None
        llm.feedback.pronunciation = (
            f"Global acoustic estimate: {acoustic_score:.2f}. "
            "This does not identify a particular word or sound error."
        )
    else:
        pron_heuristic, pron_mode, band = None, "none", None
        llm.feedback.pronunciation = (
            "No audio-backed pronunciation result is available for this turn. "
            "Use the whole-recording analysis to inspect words and sounds; "
            "text differences alone are not pronunciation errors."
        )
    return pron_heuristic, pron_mode, band, enforced_content


def _next_socratic_tier(session: dict, utterance: str, requested_tier: int | None) -> int:
    if requested_tier is not None:
        return max(1, min(3, requested_tier))
    current = int(session.get("scaffolding_tier") or 1)
    word_count = len((utterance or "").split())
    lowered = (utterance or "").lower()
    uncertain = word_count < 6 or any(
        phrase in lowered for phrase in ("don't know", "not sure", "help", "hint", "how do i")
    )
    if uncertain:
        return min(3, current + 1)
    return 1


async def _prepare_context_and_summary(
    session: dict,
    utterance: str,
    user_id: str,
) -> tuple[str, str, list[dict]]:
    rag_context, rag_citations = await retrieve_coaching_rag(utterance)
    rolling_summary = await maybe_refresh_rolling_summary(session, user_id=user_id)
    if rolling_summary and rolling_summary != (session.get("summary") or "").strip():
        covered = max(0, len(session.get("turns") or []) - 4)
        update_session_summary(session["session_id"], rolling_summary, covered)
    return rolling_summary, rag_context, rag_citations


async def _resolve_scenario(slug: str):
    if get_scenario_by_slug is not _ORIG_GET_SCENARIO_BY_SLUG:
        res = get_scenario_by_slug(slug)
        return await res if inspect.isawaitable(res) else res
    return await get_scenario_by_slug_async(slug)


async def _resolve_all_scenarios():
    if load_scenarios is not _ORIG_LOAD_SCENARIOS:
        res = load_scenarios()
        return await res if inspect.isawaitable(res) else res
    return await load_scenarios_with_cms()


# ---------------------------------------------------------------------------
# GET /roleplay/scenarios
# ---------------------------------------------------------------------------

@router.get("/roleplay/scenarios", response_model=RoleplayScenariosResponse)
async def list_roleplay_scenarios():
    scenarios = await _resolve_all_scenarios()
    return RoleplayScenariosResponse(scenarios=scenarios, total=len(scenarios))


# ---------------------------------------------------------------------------
# POST /roleplay/start
# ---------------------------------------------------------------------------

@router.post("/roleplay/start", response_model=_StartResponse)
async def start_roleplay_session(req: _StartPayload, request: Request):
    req.user_id = _resolve_authenticated_user_id(request, req.user_id)
    scenario = await _resolve_scenario(req.scenario_slug)
    if scenario is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Scenario not found")

    try:
        ensure_speaking_memory_collection()
    except Exception as exc:
        logger.exception("start_roleplay_session: speaking memory unavailable")
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Speaking memory is temporarily unavailable.",
        ) from exc

    session = create_session(req.user_id, scenario, mode=req.mode)
    opening_turn = RoleplayTurnMessage.model_validate(session["turns"][0])

    return _StartResponse(
        session_id=session["session_id"],
        user_id=req.user_id,
        scenario=scenario,
        agent_message=opening_turn,
        mode=session.get("mode", "roleplay"),
        fsm_state=session.get("fsm_state"),
    )


# ---------------------------------------------------------------------------
# POST /roleplay/turn  —  Groq-backed text turn with 3 modes, RAG & summary
# ---------------------------------------------------------------------------

@router.post("/roleplay/turn", response_model=_TurnResponse)
async def roleplay_turn(req: _TurnPayload, request: Request):
    req.user_id = _resolve_authenticated_user_id(request, req.user_id)
    session = get_session(req.session_id)
    if session is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")
    if session["user_id"] != req.user_id:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Session does not belong to this user")

    scenario = await _resolve_scenario(session["scenario_slug"])
    if scenario is None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Scenario definition is missing")

    prior_turns = list(session["turns"])
    session, user_turn = append_turn(req.session_id, "user", req.utterance)
    if session is None or user_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    mode = session.get("mode", "roleplay")
    if req.advance_stage and mode == "ielts_mock":
        session = advance_ielts_fsm(req.session_id) or session

    scaffolding_tier = 1
    if mode == "socratic":
        scaffolding_tier = _next_socratic_tier(session, req.utterance, req.scaffolding_tier)
        session = update_scaffolding_tier(req.session_id, scaffolding_tier) or session

    rolling_summary, rag_context, rag_citations = await _prepare_context_and_summary(
        session, req.utterance, req.user_id
    )

    try:
        llm_output: RoleplayLLMOutput = await generate_agent_reply(
            scenario=scenario,
            turns=prior_turns,
            user_utterance=req.utterance,
            mode=mode,
            fsm_state=session.get("fsm_state"),
            scaffolding_tier=scaffolding_tier,
            rag_context=rag_context,
            rolling_summary=rolling_summary,
            user_id=req.user_id,
            route="/api/v1/speaking/roleplay/turn",
        )
    except RuntimeError as exc:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Roleplay service is temporarily unavailable.",
        ) from exc

    session, agent_turn = append_turn(req.session_id, "agent", llm_output.agent_reply)
    if session is None or agent_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    _, _, _, enforced_content = _compute_heuristics(llm_output, acoustic_score=None)
    coaching_payload = {
        "content_score": enforced_content,
        "grammar_score": llm_output.grammar_score,
        "fluency_score": llm_output.fluency_score,
        "lexical_score": llm_output.lexical_score,
        "off_topic": llm_output.off_topic,
        "mode": mode,
        "fsm_state": session.get("fsm_state"),
        "scaffolding_tier": session.get("scaffolding_tier"),
        "rag_citations": rag_citations,
        "summary": rolling_summary,
    }

    return _TurnResponse(
        session_id=req.session_id,
        scenario_slug=scenario.slug,
        user_message=RoleplayTurnMessage.model_validate(user_turn),
        agent_message=RoleplayTurnMessage.model_validate(agent_turn),
        turn_count=len(session["turns"]),
        feedback=llm_output.feedback,
        coaching_payload=coaching_payload,
        mode=mode,
        fsm_state=session.get("fsm_state"),
        summary=rolling_summary,
        rag_citations=rag_citations,
    )


# ---------------------------------------------------------------------------
# POST /roleplay/turn-with-speech  —  Groq + speaking memory
# ---------------------------------------------------------------------------

@router.post(
    "/roleplay/turn-with-speech",
    response_model=RoleplayTurnWithSpeechResponse,
    summary="Roleplay turn with coaching feedback (Groq + speaking memory)",
)
async def roleplay_turn_with_speech(req: _SpeechTurnPayload, request: Request):
    req.user_id = _resolve_authenticated_user_id(request, req.user_id)
    req.score = None

    session = get_session(req.session_id)
    if session is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")
    if session["user_id"] != req.user_id:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Session does not belong to this user")

    scenario = await _resolve_scenario(session["scenario_slug"])
    if scenario is None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Scenario definition is missing")

    prior_turns = list(session["turns"])
    session, user_turn = append_turn(req.session_id, "user", req.text)
    if session is None or user_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    memory_context = ""
    if req.errors:
        try:
            error_words = " ".join([e.word for e in req.errors])
            memory_hits = await search_speaking_memory(
                user_id=req.user_id,
                query_text=error_words,
                scenario_slug=scenario.slug,
                limit=5,
                forward_auth=request.headers.get("Authorization"),
            )
            memory_context = summarise_memory_for_prompt(memory_hits)
        except Exception as exc:
            logger.warning("Failed to retrieve speaking memory: %s", exc)

    rolling_summary, rag_context, _ = await _prepare_context_and_summary(
        session, req.text, req.user_id
    )

    try:
        llm_output: RoleplayLLMOutput = await generate_agent_reply(
            scenario=scenario,
            turns=prior_turns,
            user_utterance=req.text,
            mode=session.get("mode", "roleplay"),
            fsm_state=session.get("fsm_state"),
            scaffolding_tier=int(session.get("scaffolding_tier") or 1),
            errors=req.errors,
            score=req.score,
            memory_context=memory_context,
            rag_context=rag_context,
            rolling_summary=rolling_summary,
            user_id=req.user_id,
            route="/api/v1/speaking/roleplay/turn-with-speech",
        )
    except RuntimeError as exc:
        logger.error("turn-with-speech: roleplay generation failed: %s", exc)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Roleplay service is temporarily unavailable.",
        ) from exc

    session, agent_turn = append_turn(req.session_id, "agent", llm_output.agent_reply)
    if session is None or agent_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    if req.errors or (req.score is not None and req.score < 0.85):
        asyncio.ensure_future(
            save_speaking_memory(
                user_id=req.user_id,
                session_id=req.session_id,
                scenario_slug=scenario.slug,
                text=req.text,
                errors=req.errors,
                score=req.score,
                forward_auth=request.headers.get("Authorization"),
            )
        )

    pron_heuristic, pron_mode, band, enforced_content = _compute_heuristics(llm_output, acoustic_score=req.score)
    prov_sig = _sign_roleplay_turn_provenance(
        user_id=req.user_id,
        session_id=req.session_id,
        turn_index=int(user_turn.get("turn_index", 0)),
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        lexical_score=llm_output.lexical_score,
        fluency_score=llm_output.fluency_score,
        off_topic=llm_output.off_topic,
    )

    return RoleplayTurnWithSpeechResponse(
        session_id=req.session_id,
        scenario_slug=scenario.slug,
        user_message=RoleplayTurnMessage.model_validate(user_turn),
        agent_message=RoleplayTurnMessage.model_validate(agent_turn),
        turn_count=len(session["turns"]),
        feedback=llm_output.feedback,
        pronunciation_score=req.score if req.score is not None else pron_heuristic,
        pronunciation_mode=pron_mode,
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        fluency_score=llm_output.fluency_score,
        lexical_score=llm_output.lexical_score,
        off_topic=llm_output.off_topic,
        overall_speaking_band=band,
        score_provenance_sig=prov_sig,
    )


# ---------------------------------------------------------------------------
# POST /roleplay/turn-local  —  native Qwen2.5-LoRA (fails closed 503)
# ---------------------------------------------------------------------------

@router.post("/roleplay/turn-local", response_model=RoleplayTurnWithSpeechResponse)
async def roleplay_turn_local(req: _SpeechTurnPayload, request: Request):
    req.user_id = _resolve_authenticated_user_id(request, req.user_id)
    req.score = None
    from app.services import qwen_service

    if not settings.use_local_lora:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Local LoRA model is disabled. Set USE_LOCAL_LORA=true in ai.env.",
        )
    if not qwen_service._model_ready:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Local LoRA model is not loaded yet. Retry in a moment.",
        )

    session = get_session(req.session_id)
    if session is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")
    if session["user_id"] != req.user_id:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Session does not belong to this user")

    scenario = await _resolve_scenario(session["scenario_slug"])
    if scenario is None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Scenario definition is missing")

    prior_turns = list(session["turns"])
    session, user_turn = append_turn(req.session_id, "user", req.text)
    if session is None or user_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    memory_context = ""
    if req.errors:
        try:
            error_words = " ".join([e.word for e in req.errors])
            memory_hits = await search_speaking_memory(
                user_id=req.user_id,
                query_text=error_words,
                scenario_slug=scenario.slug,
                limit=5,
                forward_auth=request.headers.get("Authorization"),
            )
            memory_context = summarise_memory_for_prompt(memory_hits)
        except Exception as exc:
            logger.warning("Failed to retrieve speaking memory: %s", exc)

    llm_output: RoleplayLLMOutput = await qwen_roleplay_generate(
        scenario=scenario,
        history=prior_turns,
        user_utterance=req.text,
        errors=req.errors if req.errors else None,
        score=req.score,
        memory_context=memory_context,
    )

    if not llm_output.agent_reply or not llm_output.agent_reply.strip():
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Local roleplay model produced an empty response.",
        )

    session, agent_turn = append_turn(req.session_id, "agent", llm_output.agent_reply)
    if session is None or agent_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired")

    if req.errors or (req.score is not None and req.score < 0.85):
        asyncio.ensure_future(
            save_speaking_memory(
                user_id=req.user_id,
                session_id=req.session_id,
                scenario_slug=scenario.slug,
                text=req.text,
                errors=req.errors,
                score=req.score,
                forward_auth=request.headers.get("Authorization"),
            )
        )

    pron_heuristic, pron_mode, band, enforced_content = _compute_heuristics(llm_output, acoustic_score=req.score)
    prov_sig = _sign_roleplay_turn_provenance(
        user_id=req.user_id,
        session_id=req.session_id,
        turn_index=int(user_turn.get("turn_index", 0)),
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        lexical_score=llm_output.lexical_score,
        fluency_score=llm_output.fluency_score,
        off_topic=llm_output.off_topic,
    )

    return RoleplayTurnWithSpeechResponse(
        session_id=req.session_id,
        scenario_slug=scenario.slug,
        user_message=RoleplayTurnMessage.model_validate(user_turn),
        agent_message=RoleplayTurnMessage.model_validate(agent_turn),
        turn_count=len(session["turns"]),
        feedback=llm_output.feedback,
        pronunciation_score=req.score if req.score is not None else pron_heuristic,
        pronunciation_mode=pron_mode,
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        fluency_score=llm_output.fluency_score,
        lexical_score=llm_output.lexical_score,
        off_topic=llm_output.off_topic,
        overall_speaking_band=band,
        score_provenance_sig=prov_sig,
    )


# ---------------------------------------------------------------------------
# POST /roleplay/turn-audio  —  audio -> Whisper -> Groq (fail closed 503)
# ---------------------------------------------------------------------------

@router.post("/roleplay/turn-audio", response_model=RoleplayTurnAudioResponse)
async def roleplay_turn_audio(
    request: Request,
    session_id: str = Form(..., description="Active session ID from POST /start"),
    user_id: str | None = Form(default=None, max_length=128),
    audio: UploadFile = File(..., description="Audio file — WAV preferred, any ffmpeg format accepted"),
    language: Optional[str] = Form(default="en"),
    target: Optional[str] = Form(default=None),
) -> RoleplayTurnAudioResponse:
    user_id = _resolve_authenticated_user_id(request, user_id)

    session = get_session(session_id)
    if session is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired.")
    if session["user_id"] != user_id:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Session does not belong to this user.")

    audio_bytes = await audio.read()
    if not audio_bytes:
        raise HTTPException(status_code=status.HTTP_422_UNPROCESSABLE_ENTITY, detail="Audio file is empty.")
    if len(audio_bytes) > _MAX_AUDIO_BYTES:
        raise HTTPException(
            status_code=status.HTTP_413_REQUEST_ENTITY_TOO_LARGE,
            detail=f"Audio exceeds the 25 MB limit ({len(audio_bytes)} bytes).",
        )

    scenario = await _resolve_scenario(session["scenario_slug"])
    if scenario is None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Scenario definition is missing.")

    try:
        transcript = await asyncio.to_thread(transcribe_audio, audio_bytes, language or "en")
    except Exception as exc:
        logger.exception("turn-audio: transcription failed")
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Audio transcription is temporarily unavailable.",
        ) from exc

    if not transcript:
        raise HTTPException(
            status_code=status.HTTP_422_UNPROCESSABLE_ENTITY,
            detail="Whisper produced an empty transcript. Is the audio too short or silent?",
        )

    raw_errors: Optional[list[WordError]] = None
    score: Optional[float] = None
    try:
        if target:
            raw_errors = await asyncio.to_thread(compare_text, transcript, target)
        score = await asyncio.to_thread(compute_score, audio_bytes, transcript, target, raw_errors, True)
    except Exception as exc:
        logger.warning("turn-audio: pronunciation scoring unavailable, continuing with score=None: %s", exc)
        raw_errors = None
        score = None

    word_errors: Optional[list[WordErrorItem]] = (
        [WordErrorItem(word=e.word, type=e.type) for e in raw_errors]
        if raw_errors is not None else None
    )

    prior_turns = list(session["turns"])
    session, user_turn = append_turn(session_id, "user", transcript)
    if session is None or user_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired.")

    memory_context = ""
    if word_errors:
        try:
            error_words = " ".join(e.word for e in word_errors)
            memory_hits = await search_speaking_memory(
                user_id=user_id,
                query_text=error_words,
                scenario_slug=scenario.slug,
                limit=5,
                forward_auth=request.headers.get("Authorization"),
            )
            memory_context = summarise_memory_for_prompt(memory_hits)
        except Exception as exc:
            logger.warning("turn-audio: memory retrieval failed (non-fatal): %s", exc)

    rolling_summary, rag_context, _ = await _prepare_context_and_summary(
        session, transcript, user_id
    )

    from app.services import qwen_service as _qwen_service

    llm_output: RoleplayLLMOutput | None = None
    if settings.use_local_lora and _qwen_service._model_ready:
        candidate = await qwen_roleplay_generate(
            scenario=scenario,
            history=prior_turns,
            user_utterance=transcript,
            errors=word_errors if word_errors else None,
            score=score,
            memory_context=memory_context,
        )
        if candidate.agent_reply.strip():
            llm_output = candidate

    if llm_output is None:
        try:
            llm_output = await generate_agent_reply(
                scenario=scenario,
                turns=prior_turns,
                user_utterance=transcript,
                mode=session.get("mode", "roleplay"),
                fsm_state=session.get("fsm_state"),
                scaffolding_tier=int(session.get("scaffolding_tier") or 1),
                errors=word_errors,
                score=score,
                memory_context=memory_context,
                rag_context=rag_context,
                rolling_summary=rolling_summary,
                user_id=user_id,
                route="/api/v1/speaking/roleplay/turn-audio",
            )
        except RuntimeError as exc:
            raise HTTPException(
                status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
                detail="Roleplay service is temporarily unavailable.",
            ) from exc

    session, agent_turn = append_turn(session_id, "agent", llm_output.agent_reply)
    if session is None or agent_turn is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="Session not found or expired.")

    if word_errors or (score is not None and score < 0.85):
        asyncio.ensure_future(
            save_speaking_memory(
                user_id=user_id,
                session_id=session_id,
                scenario_slug=scenario.slug,
                text=transcript,
                errors=word_errors,
                score=score,
                forward_auth=request.headers.get("Authorization"),
            )
        )

    pron_heuristic, pron_mode, band, enforced_content = _compute_heuristics(llm_output, acoustic_score=score)
    prov_sig = _sign_roleplay_turn_provenance(
        user_id=user_id,
        session_id=session_id,
        turn_index=int(user_turn.get("turn_index", 0)),
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        lexical_score=llm_output.lexical_score,
        fluency_score=llm_output.fluency_score,
        off_topic=llm_output.off_topic,
    )

    return RoleplayTurnAudioResponse(
        session_id=session_id,
        scenario_slug=scenario.slug,
        transcript=transcript,
        word_errors=word_errors,
        user_message=RoleplayTurnMessage.model_validate(user_turn),
        agent_message=RoleplayTurnMessage.model_validate(agent_turn),
        turn_count=len(session["turns"]),
        feedback=llm_output.feedback,
        pronunciation_score=score if score is not None else pron_heuristic,
        pronunciation_mode=pron_mode,
        content_score=enforced_content,
        grammar_score=llm_output.grammar_score,
        fluency_score=llm_output.fluency_score,
        lexical_score=llm_output.lexical_score,
        off_topic=llm_output.off_topic,
        overall_speaking_band=band,
        score_provenance_sig=prov_sig,
    )


# ---------------------------------------------------------------------------
# DELETE /memory/{session_id} & DELETE /memory  —  Atomic Cascade Delete
# ---------------------------------------------------------------------------

@router.delete("/memory/{session_id}")
async def delete_session_memory(session_id: str, request: Request):
    user_id = _resolve_authenticated_user_id(request, None)
    clean_session = (session_id or "").strip()
    if not clean_session or len(clean_session) > 128:
        raise HTTPException(status_code=422, detail="Invalid session_id")

    try:
        deleted = await asyncio.to_thread(delete_speaking_memory, user_id, clean_session)
    except Exception as exc:
        logger.exception("delete_session_memory failed for user=%s session=%s", user_id, clean_session)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Speaking memory store is unavailable.",
        ) from exc

    return {"status": "deleted", "user_id": user_id, "session_id": clean_session, "deleted_count": deleted}


@router.delete("/memory")
async def wipe_all_user_memory(request: Request):
    user_id = _resolve_authenticated_user_id(request, None)
    try:
        deleted = await asyncio.to_thread(delete_all_user_memory, user_id)
    except Exception as exc:
        logger.exception("wipe_all_user_memory failed for user=%s", user_id)
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Speaking memory store is unavailable.",
        ) from exc

    return {"status": "wiped", "user_id": user_id, "deleted_count": deleted}
