"""Cost guardrails, per-user usage ledger telemetry, and fallback mechanisms."""

from __future__ import annotations

import contextvars
import json
import logging
import threading
import time
from collections import deque
from dataclasses import dataclass, field
from datetime import datetime, timezone
from enum import Enum
from typing import Any
from uuid import uuid4

from app.config import settings

logger = logging.getLogger(__name__)

# Request-scoped telemetry context set by middleware
request_user_var: contextvars.ContextVar[str | None] = contextvars.ContextVar("request_user_id", default=None)
request_route_var: contextvars.ContextVar[str | None] = contextvars.ContextVar("request_route", default=None)

_LEDGER_REDIS_KEY = "ai:usage:ledger"
_LEDGER_MAX_RECORDS = 2000
_ledger_lock = threading.Lock()
_ledger_records: deque[dict[str, Any]] = deque(maxlen=_LEDGER_MAX_RECORDS)
_redis_client = None
_redis_disabled = False


def _get_redis():
    global _redis_client, _redis_disabled
    if _redis_disabled:
        return None
    if _redis_client is not None:
        return _redis_client
    try:
        import redis
        client = redis.Redis(
            host=settings.redis_host,
            port=settings.redis_port,
            password=settings.redis_password or None,
            ssl=settings.redis_ssl,
            ssl_cert_reqs="none" if settings.redis_ssl else None,
            decode_responses=True,
            socket_timeout=1,
            socket_connect_timeout=1,
        )
        client.ping()
        _redis_client = client
        return _redis_client
    except Exception:
        _redis_disabled = True
        return None


def estimate_tokens_cost(prompt_tokens: int, completion_tokens: int) -> float:
    in_cost = (max(0, prompt_tokens) / 1000.0) * getattr(settings, "groq_cost_per_1k_input_tokens", 0.0001)
    out_cost = (max(0, completion_tokens) / 1000.0) * getattr(settings, "groq_cost_per_1k_output_tokens", 0.0002)
    return round(in_cost + out_cost, 8)


def record_usage(
    *,
    provider: str = "groq",
    model: str = "",
    route: str | None = None,
    user_id: str | None = None,
    prompt_tokens: int = 0,
    completion_tokens: int = 0,
    total_tokens: int | None = None,
    latency_ms: float = 0.0,
    success: bool = True,
    error: str | None = None,
) -> dict[str, Any]:
    effective_user = user_id or request_user_var.get() or "system"
    effective_route = route or request_route_var.get() or "internal"
    total = total_tokens if total_tokens is not None else (prompt_tokens + completion_tokens)
    cost = estimate_tokens_cost(prompt_tokens, completion_tokens) if success else 0.0

    entry = {
        "id": str(uuid4()),
        "timestamp": datetime.now(timezone.utc).isoformat(),
        "user_id": effective_user,
        "route": effective_route,
        "provider": provider,
        "model": model,
        "prompt_tokens": int(prompt_tokens),
        "completion_tokens": int(completion_tokens),
        "total_tokens": int(total),
        "estimated_cost_usd": cost,
        "latency_ms": round(float(latency_ms), 2),
        "success": bool(success),
        "error": error[:200] if error else None,
    }

    with _ledger_lock:
        _ledger_records.append(entry)

    client = _get_redis()
    if client is not None:
        try:
            pipe = client.pipeline()
            pipe.rpush(_LEDGER_REDIS_KEY, json.dumps(entry))
            pipe.ltrim(_LEDGER_REDIS_KEY, -_LEDGER_MAX_RECORDS, -1)
            pipe.execute()
        except Exception as exc:
            logger.debug("Redis usage ledger write failed: %s", exc)

    return entry


def get_usage_summary(user_id: str | None = None, limit: int = 50) -> dict[str, Any]:
    records: list[dict[str, Any]] = []
    client = _get_redis()
    if client is not None:
        try:
            raw_items = client.lrange(_LEDGER_REDIS_KEY, -_LEDGER_MAX_RECORDS, -1)
            records = [json.loads(item) for item in raw_items]
        except Exception:
            records = []

    if not records:
        with _ledger_lock:
            records = list(_ledger_records)

    if user_id:
        records = [r for r in records if r.get("user_id") == user_id]

    total_calls = len(records)
    success_calls = sum(1 for r in records if r.get("success", True))
    error_count = total_calls - success_calls
    total_prompt_tokens = sum(int(r.get("prompt_tokens", 0)) for r in records)
    total_completion_tokens = sum(int(r.get("completion_tokens", 0)) for r in records)
    total_tokens = sum(int(r.get("total_tokens", 0)) for r in records)
    total_cost_usd = round(sum(float(r.get("estimated_cost_usd", 0.0)) for r in records), 6)
    avg_latency_ms = round(
        sum(float(r.get("latency_ms", 0.0)) for r in records) / total_calls, 2
    ) if total_calls else 0.0

    by_provider: dict[str, dict[str, Any]] = {}
    by_route: dict[str, dict[str, Any]] = {}
    for r in records:
        prov = r.get("provider", "unknown")
        p_bucket = by_provider.setdefault(prov, {"calls": 0, "tokens": 0, "cost_usd": 0.0, "errors": 0})
        p_bucket["calls"] += 1
        p_bucket["tokens"] += int(r.get("total_tokens", 0))
        p_bucket["cost_usd"] = round(p_bucket["cost_usd"] + float(r.get("estimated_cost_usd", 0.0)), 6)
        if not r.get("success", True):
            p_bucket["errors"] += 1

        rt = r.get("route", "unknown")
        r_bucket = by_route.setdefault(rt, {"calls": 0, "tokens": 0, "cost_usd": 0.0, "errors": 0})
        r_bucket["calls"] += 1
        r_bucket["tokens"] += int(r.get("total_tokens", 0))
        r_bucket["cost_usd"] = round(r_bucket["cost_usd"] + float(r.get("estimated_cost_usd", 0.0)), 6)
        if not r.get("success", True):
            r_bucket["errors"] += 1

    safe_limit = max(1, min(int(limit), 200))
    return {
        "total_calls": total_calls,
        "success_calls": success_calls,
        "error_count": error_count,
        "total_prompt_tokens": total_prompt_tokens,
        "total_completion_tokens": total_completion_tokens,
        "total_tokens": total_tokens,
        "total_cost_usd": total_cost_usd,
        "avg_latency_ms": avg_latency_ms,
        "by_provider": by_provider,
        "by_route": by_route,
        "recent_records": list(reversed(records[-safe_limit:])),
    }


def reset_usage_ledger() -> None:
    with _ledger_lock:
        _ledger_records.clear()
    client = _get_redis()
    if client is not None:
        try:
            client.delete(_LEDGER_REDIS_KEY)
        except Exception:
            pass


class FallbackLevel(Enum):
    """Fallback level based on cost threshold."""
    NORMAL = "normal"
    DEGRADED = "degraded"
    FALLBACK = "fallback"


@dataclass
class CostRecord:
    """Record of a single API call cost."""
    timestamp: datetime
    operation: str
    cost: float
    success: bool


@dataclass
class CostTracker:
    """Tracks API costs per submission."""
    records: list[CostRecord] = field(default_factory=list)
    _cumulative_cost: float = 0.0

    def add_call(self, operation: str, cost: float, success: bool = True) -> None:
        record = CostRecord(
            timestamp=datetime.now(timezone.utc),
            operation=operation,
            cost=cost,
            success=success,
        )
        self.records.append(record)
        if success:
            self._cumulative_cost += cost
        logger.info(
            "AI API call tracked: operation=%s cost=%.6f success=%s cumulative=%.6f",
            operation, cost, success, self._cumulative_cost,
        )

    @property
    def total_cost(self) -> float:
        return self._cumulative_cost

    @property
    def call_count(self) -> int:
        return len(self.records)

    def get_fallback_level(self, threshold: float = 0.50) -> FallbackLevel:
        if self._cumulative_cost >= threshold:
            return FallbackLevel.FALLBACK
        elif self._cumulative_cost >= threshold * 0.7:
            return FallbackLevel.DEGRADED
        return FallbackLevel.NORMAL

    def should_use_fallback(self, threshold: float = 0.50) -> bool:
        return self.get_fallback_level(threshold) == FallbackLevel.FALLBACK

    def reset(self) -> None:
        self.records.clear()
        self._cumulative_cost = 0.0


@dataclass
class RateLimiter:
    """Token bucket rate limiter for API calls."""
    requests_per_minute: int = 100
    _requests: list[float] = field(default_factory=list)

    def __post_init__(self) -> None:
        self.window_size = 60.0

    def is_allowed(self) -> tuple[bool, dict[str, Any]]:
        now = time.time()
        cutoff = now - self.window_size
        self._requests = [req_time for req_time in self._requests if req_time > cutoff]
        current_count = len(self._requests)
        remaining = max(0, self.requests_per_minute - current_count)
        info = {
            "current": current_count,
            "limit": self.requests_per_minute,
            "remaining": remaining,
            "reset_in": self.window_size - (now - self._requests[0]) if self._requests else 0,
        }
        if current_count >= self.requests_per_minute:
            return False, info
        self._requests.append(now)
        return True, info

    def get_status(self) -> dict[str, Any]:
        now = time.time()
        cutoff = now - self.window_size
        current_count = len([t for t in self._requests if t > cutoff])
        return {
            "current": current_count,
            "limit": self.requests_per_minute,
            "remaining": max(0, self.requests_per_minute - current_count),
            "window_seconds": self.window_size,
        }

    def reset(self) -> None:
        self._requests.clear()


class CostGuardrails:
    """Combined cost tracking, rate limiting, and fallback logic."""

    def __init__(
        self,
        cost_per_submission_threshold: float = 0.50,
        requests_per_minute: int = 100,
    ):
        self.cost_tracker = CostTracker()
        self.rate_limiter = RateLimiter(requests_per_minute=requests_per_minute)
        self.cost_threshold = cost_per_submission_threshold

    def check_rate_limit(self) -> tuple[bool, dict[str, Any]]:
        return self.rate_limiter.is_allowed()

    def record_api_call(self, operation: str, cost: float, success: bool = True) -> FallbackLevel:
        self.cost_tracker.add_call(operation, cost, success)
        return self.cost_tracker.get_fallback_level(self.cost_threshold)

    def should_fallback(self) -> bool:
        return self.cost_tracker.should_use_fallback(self.cost_threshold)

    def get_fallback_level(self) -> FallbackLevel:
        return self.cost_tracker.get_fallback_level(self.cost_threshold)

    def get_status(self) -> dict[str, Any]:
        return {
            "cost": {
                "total": self.cost_tracker.total_cost,
                "calls": self.cost_tracker.call_count,
                "threshold": self.cost_threshold,
                "level": self.get_fallback_level().value,
            },
            "rate_limit": self.rate_limiter.get_status(),
        }

    def reset(self) -> None:
        self.cost_tracker.reset()
        self.rate_limiter.reset()


_guardrails: CostGuardrails | None = None


def get_guardrails() -> CostGuardrails:
    global _guardrails
    if _guardrails is None:
        _guardrails = CostGuardrails()
    return _guardrails


def reset_guardrails() -> None:
    global _guardrails
    if _guardrails is not None:
        _guardrails.reset()
