import time

from fastapi import APIRouter
from fastapi.responses import JSONResponse

from app.config import settings
from app.services import llm_service
from app.services.qdrant_factory import get_qdrant_client

router = APIRouter()


def _check_qdrant() -> dict:
    t0 = time.perf_counter()
    try:
        client = get_qdrant_client()
        client.get_collections()
        return {"status": "ok", "latency_ms": round((time.perf_counter() - t0) * 1000.0, 2)}
    except Exception as exc:
        return {
            "status": "unavailable",
            "latency_ms": round((time.perf_counter() - t0) * 1000.0, 2),
            "detail": type(exc).__name__,
        }


def _check_redis() -> dict:
    host = (getattr(settings, "redis_host", "") or "").strip()
    if not host or host in ("localhost", "127.0.0.1", "::1"):
        return {"status": "optional_local", "configured": False}
    t0 = time.perf_counter()
    try:
        import redis
        r = redis.Redis(
            host=host,
            port=settings.redis_port,
            password=settings.redis_password or None,
            ssl=settings.redis_ssl,
            socket_connect_timeout=0.5,
            socket_timeout=0.5,
        )
        r.ping()
        return {"status": "ok", "configured": True, "latency_ms": round((time.perf_counter() - t0) * 1000.0, 2)}
    except Exception as exc:
        return {
            "status": "unavailable",
            "configured": True,
            "latency_ms": round((time.perf_counter() - t0) * 1000.0, 2),
            "detail": type(exc).__name__,
        }


@router.get("/health")
async def health():
    return {"status": "ok"}


@router.get("/ready")
async def ready():
    """B04: Honest readiness endpoint returning HTTP 503 when Qdrant dependency is unavailable."""
    qdrant = _check_qdrant()
    redis_check = _check_redis()
    llm = llm_service.get_runtime_status()
    is_ready = qdrant["status"] == "ok"
    payload = {
        "status": "ready" if is_ready else "not_ready",
        "ready": is_ready,
        "checks": {
            "qdrant": qdrant,
            "redis": redis_check,
            "llm": {"status": "ok" if llm.get("available") else "degraded", "provider": llm.get("provider")},
        },
    }
    return JSONResponse(status_code=200 if is_ready else 503, content=payload)


@router.get("/healthz")
async def healthz():
    qdrant = _check_qdrant()
    qdrant_status = qdrant["status"]
    llm = llm_service.get_runtime_status()
    is_ok = qdrant_status == "ok"
    payload = {
        "status": "ok" if is_ok else "degraded",
        "qdrant": qdrant_status,
        "llm": llm,
    }
    return JSONResponse(status_code=200 if is_ok else 503, content=payload)


@router.get("/llm-keys-status")
async def llm_keys_status():
    """Backward-compatible runtime status endpoint."""
    return llm_service.get_runtime_status()


@router.get("/llm-status")
async def llm_status():
    """Get the active LLM runtime status."""
    return llm_service.get_runtime_status()
