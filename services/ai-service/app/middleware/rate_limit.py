import logging
import threading
import time
from collections import defaultdict
from uuid import uuid4

from fastapi import Request, Response
from starlette.middleware.base import BaseHTTPMiddleware

from app.config import settings

logger = logging.getLogger(__name__)

ROUTE_LIMITS: dict[str, int] = {
    "/api/v1/writing/compare": 10,
    "/api/v1/grammar/explain": 20,
    "/api/v1/grammar/batch-explain": 10,
    "/api/v1/grammar/detect": 10,
    "/api/v1/grammar/batch-detect": 10,
    "/api/v1/speaking/roleplay/turn": 30,
    "/api/v1/speaking/roleplay/turn-with-speech": 20,
    "/api/v1/speaking/roleplay/turn-audio": 15,
    "/api/v1/assistant/chat": 30,
    "/api/v1/assistant/turn": 30,
    "/api/v1/assistant/confirm": 20,
    "/internal/v1/assistant/insights": 20,
}

DEFAULT_LIMIT = 60
WINDOW_SECONDS = 60
_MAX_IN_MEMORY_KEYS = 10000


class RateLimitMiddleware(BaseHTTPMiddleware):
    def __init__(self, app):
        super().__init__(app)
        self._lock = threading.Lock()
        self._requests: dict[str, list[float]] = defaultdict(list)
        self._redis = None
        self._redis_checked = False

    def _get_redis(self):
        if self._redis is not None:
            return self._redis
        if self._redis_checked:
            return None
        self._redis_checked = True
        try:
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
            self._redis = client
        except Exception as exc:
            logger.debug("RateLimitMiddleware: Redis unavailable, using in-memory fallback: %s", exc)
            self._redis = None
        return self._redis

    def _check_redis(self, key: str, limit: int, now: float) -> tuple[bool, int] | None:
        client = self._get_redis()
        if client is None:
            return None
        redis_key = f"ai:rl:{key}"
        cutoff = now - WINDOW_SECONDS
        member = f"{now}:{uuid4().hex[:8]}"
        try:
            pipe = client.pipeline()
            pipe.zremrangebyscore(redis_key, 0, cutoff)
            pipe.zcard(redis_key)
            pipe.zadd(redis_key, {member: now})
            pipe.expire(redis_key, WINDOW_SECONDS + 5)
            _, count_before, _, _ = pipe.execute()
            if int(count_before) >= limit:
                client.zrem(redis_key, member)
                return False, 0
            return True, max(0, limit - int(count_before) - 1)
        except Exception:
            self._redis = None
            return None

    def _check_memory(self, key: str, limit: int, now: float) -> tuple[bool, int]:
        cutoff = now - WINDOW_SECONDS
        with self._lock:
            if len(self._requests) > _MAX_IN_MEMORY_KEYS:
                stale_keys = [k for k, ts in self._requests.items() if not ts or ts[-1] <= cutoff]
                for k in stale_keys:
                    del self._requests[k]
                if len(self._requests) > _MAX_IN_MEMORY_KEYS:
                    self._requests.clear()

            recent = [t for t in self._requests[key] if t > cutoff]
            if len(recent) >= limit:
                self._requests[key] = recent
                return False, 0
            recent.append(now)
            self._requests[key] = recent
            return True, max(0, limit - len(recent))

    async def dispatch(self, request: Request, call_next):
        if not getattr(settings, "rate_limit_enabled", True) or request.url.path == "/api/health":
            return await call_next(request)

        path = request.url.path
        limit = ROUTE_LIMITS.get(path, getattr(settings, "rate_limit_default_per_minute", DEFAULT_LIMIT))

        # Key rate limits by authenticated user ID when available; fallback to client IP.
        user_id = getattr(request.state, "user_id", None) or request.headers.get("X-Authenticated-User-Id")
        if user_id and user_id.strip():
            subject = f"user:{user_id.strip()}"
        else:
            client_ip = request.client.host if request.client else "unknown"
            subject = f"ip:{client_ip}"

        key = f"{subject}:{path}"
        now = time.time()

        checked = self._check_redis(key, limit, now)
        if checked is None:
            allowed, remaining = self._check_memory(key, limit, now)
        else:
            allowed, remaining = checked

        if not allowed:
            return Response(
                content='{"detail":"Rate limit exceeded"}',
                status_code=429,
                media_type="application/json",
                headers={
                    "Retry-After": str(WINDOW_SECONDS),
                    "X-RateLimit-Limit": str(limit),
                    "X-RateLimit-Remaining": "0",
                },
            )

        response = await call_next(request)
        response.headers["X-RateLimit-Limit"] = str(limit)
        response.headers["X-RateLimit-Remaining"] = str(remaining)
        return response
