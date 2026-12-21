import json
import logging
from datetime import datetime, timezone
from uuid import uuid4

from cachetools import TTLCache

from app.config import settings
from app.schemas import RoleplayScenario

logger = logging.getLogger(__name__)

SESSION_TTL_SECONDS = 60 * 60 * 2
_REDIS_KEY_PREFIX = "roleplay:session:"

VALID_MODES = ("roleplay", "socratic", "ielts_mock")
IELTS_FSM_SEQUENCE = (
    "PART_1",
    "PART_2_PREP",
    "PART_2_MONOLOGUE",
    "PART_2_FOLLOWUP",
    "PART_3_PROBING",
    "DEBRIEF",
)
# User turns spent in each stage before automatically advancing to next stage
_IELTS_STAGE_TURN_BUDGET: dict[str, int] = {
    "PART_1": 2,
    "PART_2_PREP": 1,
    "PART_2_MONOLOGUE": 1,
    "PART_2_FOLLOWUP": 1,
    "PART_3_PROBING": 2,
    "DEBRIEF": 999,
}

SUMMARY_INTERVAL_TURNS = 6

try:
    import redis
except Exception:
    redis = None

_redis_client = None
_redis_disabled = False
_memory_sessions = TTLCache(maxsize=10000, ttl=SESSION_TTL_SECONDS)


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _session_key(session_id: str) -> str:
    return f"{_REDIS_KEY_PREFIX}{session_id}"


def _connect_redis():
    global _redis_client
    global _redis_disabled

    if _redis_disabled:
        return None
    if redis is None:
        _redis_disabled = True
        return None
    if _redis_client is not None:
        return _redis_client

    try:
        _redis_client = redis.Redis(
            host=settings.redis_host,
            port=settings.redis_port,
            password=settings.redis_password or None,
            ssl=settings.redis_ssl,
            ssl_cert_reqs="none" if settings.redis_ssl else None,
            decode_responses=True,
            socket_timeout=1,
            socket_connect_timeout=1,
        )
        _redis_client.ping()
        return _redis_client
    except Exception as exc:
        logger.warning(
            "Cannot connect to Redis at %s:%s, using in-memory session store: %s",
            settings.redis_host,
            settings.redis_port,
            exc,
        )
        _redis_disabled = True
        _redis_client = None
        return None


def _persist_session(session: dict) -> None:
    redis_client = _connect_redis()
    if redis_client is not None:
        redis_client.setex(_session_key(session["session_id"]), SESSION_TTL_SECONDS, json.dumps(session))
        return

    _memory_sessions[session["session_id"]] = session


def create_session(user_id: str, scenario: RoleplayScenario, mode: str = "roleplay") -> dict:
    normalized_mode = (mode or "roleplay").strip().lower()
    if normalized_mode not in VALID_MODES:
        normalized_mode = "roleplay"

    session_id = str(uuid4())
    started_at = _utc_now_iso()
    opening_turn = {
        "speaker": "agent",
        "text": scenario.opening_prompt,
        "turn_index": 1,
        "timestamp": started_at,
    }

    session = {
        "session_id": session_id,
        "user_id": user_id,
        "scenario_slug": scenario.slug,
        "mode": normalized_mode,
        "fsm_state": "PART_1" if normalized_mode == "ielts_mock" else None,
        "fsm_stage_turns": 0,
        "scaffolding_tier": 1 if normalized_mode == "socratic" else None,
        "summary": "",
        "summary_turn_count": 0,
        "started_at": started_at,
        "updated_at": started_at,
        "turns": [opening_turn],
    }
    _persist_session(session)
    return session


def get_session(session_id: str) -> dict | None:
    redis_client = _connect_redis()
    if redis_client is not None:
        payload = redis_client.get(_session_key(session_id))
        if payload is None:
            return None
        redis_client.expire(_session_key(session_id), SESSION_TTL_SECONDS)
        return json.loads(payload)

    return _memory_sessions.get(session_id)


def append_turn(session_id: str, speaker: str, text: str) -> tuple[dict | None, dict | None]:
    session = get_session(session_id)
    if session is None:
        return None, None

    turn = {
        "speaker": speaker,
        "text": text,
        "turn_index": len(session["turns"]) + 1,
        "timestamp": _utc_now_iso(),
    }
    session["turns"].append(turn)
    session["updated_at"] = turn["timestamp"]

    if session.get("mode") == "ielts_mock" and speaker == "user":
        stage = session.get("fsm_state") or "PART_1"
        stage_turns = int(session.get("fsm_stage_turns") or 0) + 1
        budget = _IELTS_STAGE_TURN_BUDGET.get(stage, 2)
        if stage_turns >= budget:
            idx = IELTS_FSM_SEQUENCE.index(stage) if stage in IELTS_FSM_SEQUENCE else 0
            if idx + 1 < len(IELTS_FSM_SEQUENCE):
                session["fsm_state"] = IELTS_FSM_SEQUENCE[idx + 1]
                session["fsm_stage_turns"] = 0
            else:
                session["fsm_stage_turns"] = stage_turns
        else:
            session["fsm_stage_turns"] = stage_turns

    _persist_session(session)
    return session, turn


def advance_ielts_fsm(session_id: str) -> dict | None:
    session = get_session(session_id)
    if session is None or session.get("mode") != "ielts_mock":
        return session
    stage = session.get("fsm_state") or "PART_1"
    idx = IELTS_FSM_SEQUENCE.index(stage) if stage in IELTS_FSM_SEQUENCE else 0
    if idx + 1 < len(IELTS_FSM_SEQUENCE):
        session["fsm_state"] = IELTS_FSM_SEQUENCE[idx + 1]
        session["fsm_stage_turns"] = 0
        session["updated_at"] = _utc_now_iso()
        _persist_session(session)
    return session


def update_scaffolding_tier(session_id: str, tier: int) -> dict | None:
    session = get_session(session_id)
    if session is None:
        return None
    session["scaffolding_tier"] = max(1, min(3, int(tier)))
    session["updated_at"] = _utc_now_iso()
    _persist_session(session)
    return session


def update_session_summary(session_id: str, summary: str, covered_turn_count: int) -> dict | None:
    session = get_session(session_id)
    if session is None:
        return None
    session["summary"] = (summary or "").strip()[:1200]
    session["summary_turn_count"] = int(covered_turn_count)
    session["updated_at"] = _utc_now_iso()
    _persist_session(session)
    return session
