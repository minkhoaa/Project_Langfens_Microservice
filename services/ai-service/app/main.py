import asyncio
import hmac
import logging
import os
import sys
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from contextlib import asynccontextmanager

from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse
from starlette.middleware.base import BaseHTTPMiddleware

from app import read_aloud
from app.config import settings
from app.core.cost_guardrails import request_route_var, request_user_var
from app.middleware.rate_limit import RateLimitMiddleware
from app.routers import (
    assistant,
    embed,
    grammar,
    health,
    kb,
    listening,
    reading,
    speaking,
    speaking_grade,
    speech_eval,
    vocabulary,
    writing,
    ws_voice,
)

logging.basicConfig(level=logging.INFO, format="%(levelname)s:%(name)s: %(message)s")
logger = logging.getLogger(__name__)

_ADMIN_KB_ROLES = frozenset({"ADMIN", "CONTENT_REVIEWER", "CONTENTREVIEWER"})
_INITIAL_GATEWAY_SECRET = settings.gateway_internal_auth_secret
_INITIAL_AI_INTERNAL_KEY = settings.ai_internal_key
_INITIAL_KB_ADMIN_KEY = settings.kb_admin_key


@asynccontextmanager
async def lifespan(app: FastAPI):
    if (
        settings.disable_ingestion_on_startup
        or os.getenv("PYTEST_CURRENT_TEST")
        or "pytest" in sys.modules
    ):
        yield
        return

    from app.services.ingestion_service import run_ingestion

    executor = ThreadPoolExecutor(max_workers=1)
    loop = asyncio.get_event_loop()
    asyncio.ensure_future(loop.run_in_executor(executor, run_ingestion))

    if settings.use_local_lora:
        try:
            from app.services.qwen_service import load_qwen_model

            logger.info("lifespan: pre-warming local Qwen2.5-LoRA model …")
            await load_qwen_model()
            logger.info("lifespan: Qwen2.5-LoRA model ready.")
        except Exception as exc:
            logger.error("lifespan: LoRA pre-warm failed: %s", exc, exc_info=True)

    yield
    executor.shutdown(wait=False)


app = FastAPI(title="Langfens AI Service", version="1.0.0", lifespan=lifespan)


def _auth_enforced() -> bool:
    req_flag = (os.getenv("REQUIRE_GATEWAY_AUTH") or str(settings.require_gateway_auth)).lower() == "true"
    env_val = (os.getenv("ENVIRONMENT") or settings.environment).lower()
    return req_flag or env_val == "production"


def _expected_gateway_secret() -> str:
    if settings.gateway_internal_auth_secret != _INITIAL_GATEWAY_SECRET:
        return settings.gateway_internal_auth_secret.strip()
    return (os.getenv("GATEWAY_INTERNAL_AUTH_SECRET") or settings.gateway_internal_auth_secret or "").strip()


def _valid_gateway_secret(request: Request) -> tuple[bool, bool]:
    """Return (configured, matched) for X-Gateway-Internal-Secret (gateway -> ai-service only)."""
    secret = _expected_gateway_secret()
    if not secret:
        return False, False
    supplied = request.headers.getlist("X-Gateway-Internal-Secret")
    if len(supplied) != 1:
        return True, False
    return True, hmac.compare_digest(secret.encode("utf-8"), supplied[0].encode("utf-8"))


def _expected_internal_key() -> str:
    """Backend service-to-service key (AI_INTERNAL_KEY only; never falls back to KB or pronunciation keys)."""
    if settings.ai_internal_key != _INITIAL_AI_INTERNAL_KEY:
        return settings.ai_internal_key.strip()
    return (os.getenv("AI_INTERNAL_KEY") or settings.ai_internal_key or "").strip()


def _valid_internal_key(request: Request) -> bool:
    expected = _expected_internal_key()
    if not expected:
        return False
    supplied = request.headers.getlist("X-Internal-Key")
    if len(supplied) != 1:
        return False
    return hmac.compare_digest(supplied[0].encode("utf-8"), expected.encode("utf-8"))


def _expected_kb_admin_key() -> str:
    """Knowledge-base admin key (KB_ADMIN_KEY only; never falls back to AI or pronunciation keys)."""
    if settings.kb_admin_key != _INITIAL_KB_ADMIN_KEY:
        return settings.kb_admin_key.strip()
    return (os.getenv("KB_ADMIN_KEY") or settings.kb_admin_key or "").strip()


def _valid_kb_admin_key(request: Request) -> bool:
    expected = _expected_kb_admin_key()
    if not expected:
        return False
    supplied = request.headers.getlist("X-Internal-Key")
    if len(supplied) != 1:
        return False
    return hmac.compare_digest(supplied[0].encode("utf-8"), expected.encode("utf-8"))


def _valid_pronunciation_key(request: Request) -> bool:
    expected = os.getenv("PRONUNCIATION_INTERNAL_KEY", "")
    if len(expected) < 32:
        return False
    supplied = request.headers.getlist("X-Pronunciation-Key")
    if len(supplied) != 1:
        return False
    return hmac.compare_digest(supplied[0].encode("utf-8"), expected.encode("utf-8"))


def _extract_single_user_id(request: Request) -> str | None:
    vals = request.headers.getlist("X-Authenticated-User-Id")
    if len(vals) != 1:
        return None
    uid = vals[0].strip()
    if not uid or "," in uid or len(uid) > 128:
        return None
    return uid


def _extract_user_roles(request: Request) -> set[str]:
    return {
        part.strip().upper()
        for hdr in request.headers.getlist("X-Authenticated-User-Role")
        for part in hdr.split(",")
        if part.strip()
    }


class GatewayAuthMiddleware(BaseHTTPMiddleware):
    """
    Global FastAPI auth boundary enforced when REQUIRE_GATEWAY_AUTH=true or ENVIRONMENT=production:
    - /api/health: exempt
    - /internal/pronunciation/analyze (and /api/v1/speaking/grade): X-Pronunciation-Key (PRONUNCIATION_INTERNAL_KEY only)
    - /internal/v1/assistant/*: X-Internal-Key (AI_INTERNAL_KEY only)
    - /api/v1/kb/*: X-Internal-Key (KB_ADMIN_KEY only) OR (X-Gateway-Internal-Secret + Admin/ContentReviewer role)
    - /api/v1/telemetry/*: X-Internal-Key (AI_INTERNAL_KEY only) OR valid gateway auth
    - All other routes: (X-Gateway-Internal-Secret OR X-Internal-Key [AI_INTERNAL_KEY]) + X-Authenticated-User-Id
    """

    async def dispatch(self, request: Request, call_next):
        path = request.url.path
        user_id = _extract_single_user_id(request)
        if user_id:
            request.state.user_id = user_id

        if path in ("/api/health", "/api/ready", "/api/healthz"):
            return await call_next(request)

        if not _auth_enforced():
            # Even in dev mode, reject forged/mismatched gateway secrets if supplied.
            secret_configured, secret_matched = _valid_gateway_secret(request)
            if secret_configured and request.headers.get("X-Gateway-Internal-Secret") and not secret_matched:
                return JSONResponse(status_code=403, content={"detail": "Unverified gateway identity"})
            token_u = request_user_var.set(user_id)
            token_r = request_route_var.set(path)
            try:
                return await call_next(request)
            finally:
                request_user_var.reset(token_u)
                request_route_var.reset(token_r)

        # 1. Pronunciation internal worker & speaking grade internal route
        if path in ("/internal/pronunciation/analyze", "/api/v1/speaking/grade"):
            pron_key = os.getenv("PRONUNCIATION_INTERNAL_KEY", "")
            if len(pron_key) < 32:
                return JSONResponse(
                    status_code=503,
                    content={"detail": "Internal pronunciation authentication is not configured."},
                )
            if not _valid_pronunciation_key(request):
                return JSONResponse(
                    status_code=401,
                    content={"detail": "Internal pronunciation authentication required."},
                )
            token_r = request_route_var.set(path)
            try:
                return await call_next(request)
            finally:
                request_route_var.reset(token_r)

        # 1b. Internal assistant endpoints (e.g., /internal/v1/assistant/insights) require X-Internal-Key only
        if path.startswith("/internal/v1/assistant"):
            if not _expected_internal_key():
                return JSONResponse(
                    status_code=503,
                    content={"detail": "Internal assistant authentication is not configured."},
                )
            if not _valid_internal_key(request):
                return JSONResponse(
                    status_code=403,
                    content={"detail": "Internal assistant authentication required."},
                )
            token_u = request_user_var.set(user_id)
            token_r = request_route_var.set(path)
            try:
                return await call_next(request)
            finally:
                request_user_var.reset(token_u)
                request_route_var.reset(token_r)

        # 2. KB admin routes
        if path.startswith("/api/v1/kb") or path.startswith("/api-ai/v1/kb"):
            roles = _extract_user_roles(request)
            if request.headers.get("X-Gateway-Internal-Secret") is not None:
                secret_configured, secret_matched = _valid_gateway_secret(request)
                if not secret_configured:
                    return JSONResponse(status_code=503, content={"detail": "KB admin authentication is not configured."})
                if secret_matched and (roles & _ADMIN_KB_ROLES):
                    request.state.kb_authorized = True
                    token_u = request_user_var.set(user_id)
                    token_r = request_route_var.set(path)
                    try:
                        return await call_next(request)
                    finally:
                        request_user_var.reset(token_u)
                        request_route_var.reset(token_r)
                return JSONResponse(status_code=403, content={"detail": "KB admin authentication required."})

            expected_kb_key = _expected_kb_admin_key()
            if not expected_kb_key:
                return JSONResponse(status_code=503, content={"detail": "KB admin authentication is not configured."})
            if _valid_kb_admin_key(request):
                request.state.kb_authorized = True
                token_r = request_route_var.set(path)
                try:
                    return await call_next(request)
                finally:
                    request_route_var.reset(token_r)
            return JSONResponse(status_code=403, content={"detail": "KB admin authentication required."})

        # 3. Telemetry routes (allow AI_INTERNAL_KEY or Gateway Secret + ADMIN role or standard gateway auth)
        if path.startswith("/api/v1/telemetry"):
            if _valid_internal_key(request):
                token_r = request_route_var.set(path)
                try:
                    return await call_next(request)
                finally:
                    request_route_var.reset(token_r)
            secret_configured, secret_matched = _valid_gateway_secret(request)
            roles = _extract_user_roles(request)
            if secret_configured and secret_matched and ("ADMIN" in roles):
                token_u = request_user_var.set(user_id)
                token_r = request_route_var.set(path)
                try:
                    return await call_next(request)
                finally:
                    request_user_var.reset(token_u)
                    request_route_var.reset(token_r)

        # 4. Standard routes: accept gateway proxy (GATEWAY_INTERNAL_AUTH_SECRET)
        #    or internal backend service-to-service caller (AI_INTERNAL_KEY).
        secret_configured, secret_matched = _valid_gateway_secret(request)
        internal_configured = bool(_expected_internal_key())
        has_gw_header = request.headers.get("X-Gateway-Internal-Secret") is not None
        has_internal_header = request.headers.get("X-Internal-Key") is not None

        if not secret_configured and not internal_configured:
            return JSONResponse(status_code=503, content={"detail": "Gateway internal authentication is not configured."})

        if has_gw_header:
            if not secret_configured:
                return JSONResponse(status_code=503, content={"detail": "Gateway internal authentication is not configured."})
            if not secret_matched:
                return JSONResponse(status_code=403, content={"detail": "Unverified gateway identity"})
        elif has_internal_header:
            if not internal_configured or not _valid_internal_key(request):
                return JSONResponse(status_code=403, content={"detail": "Unverified internal service identity"})
        else:
            if not secret_configured:
                return JSONResponse(status_code=503, content={"detail": "Gateway internal authentication is not configured."})
            return JSONResponse(status_code=401, content={"detail": "Gateway authentication required"})

        if not user_id:
            return JSONResponse(status_code=401, content={"detail": "Authenticated user identity required"})

        token_u = request_user_var.set(user_id)
        token_r = request_route_var.set(path)
        try:
            return await call_next(request)
        finally:
            request_user_var.reset(token_u)
            request_route_var.reset(token_r)


class RequestLoggingMiddleware(BaseHTTPMiddleware):
    async def dispatch(self, request: Request, call_next):
        incoming_corr = (request.headers.get("X-Correlation-Id") or "").strip()[:128]
        traceparent = (request.headers.get("traceparent") or "").strip()
        trace_id = ""
        if traceparent:
            parts = traceparent.split("-")
            if len(parts) >= 2 and len(parts[1]) == 32:
                trace_id = parts[1]
        correlation_id = incoming_corr or trace_id or uuid.uuid4().hex[:16]
        if not trace_id:
            trace_id = correlation_id
        request_id = correlation_id[:16]
        request.state.correlation_id = correlation_id
        request.state.trace_id = trace_id

        start = time.time()
        response = await call_next(request)
        duration_ms = (time.time() - start) * 1000
        logger.info(
            "correlation_id=%s trace_id=%s request_id=%s method=%s path=%s status=%s duration_ms=%.1f",
            correlation_id,
            trace_id,
            request_id,
            request.method,
            request.url.path,
            response.status_code,
            duration_ms,
        )
        response.headers["X-Correlation-Id"] = correlation_id
        response.headers["X-Trace-Id"] = trace_id
        response.headers["X-Request-ID"] = request_id
        return response


app.add_middleware(RateLimitMiddleware)
app.add_middleware(GatewayAuthMiddleware)
app.add_middleware(RequestLoggingMiddleware)

# Core & 1D routers
app.include_router(health.router, prefix="/api")
app.include_router(embed.router, prefix="/api")
app.include_router(writing.router, prefix="/api")
app.include_router(grammar.router, prefix="/api")
app.include_router(reading.router, prefix="/api")
app.include_router(listening.router, prefix="/api")
app.include_router(kb.router, prefix="/api")

# 1B routers
app.include_router(speaking_grade.router, prefix="/api")
app.include_router(read_aloud.router)

# 1C & 1A routers
app.include_router(speaking.router, prefix="/api")
app.include_router(speech_eval.router, prefix="/api")
app.include_router(assistant.router, prefix="/api")
app.include_router(assistant.internal_router)
app.include_router(assistant.telemetry_router, prefix="/api")
app.include_router(vocabulary.router, prefix="/api")
app.include_router(ws_voice.router)


def _configure_opentelemetry(target_app: FastAPI) -> None:
    endpoint = os.getenv("OTEL_EXPORTER_OTLP_ENDPOINT", "").strip()
    if not endpoint:
        return
    try:
        from opentelemetry import trace
        from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
        from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor
        from opentelemetry.sdk.resources import Resource
        from opentelemetry.sdk.trace import TracerProvider
        from opentelemetry.sdk.trace.export import BatchSpanProcessor

        service_name = os.getenv("OTEL_SERVICE_NAME", "ai-service").strip() or "ai-service"
        resource = Resource.create({"service.name": service_name})
        provider = TracerProvider(resource=resource)
        trace_endpoint = endpoint if endpoint.rstrip("/").endswith("/v1/traces") else f"{endpoint.rstrip('/')}/v1/traces"
        exporter = OTLPSpanExporter(endpoint=trace_endpoint)
        provider.add_span_processor(BatchSpanProcessor(exporter))
        trace.set_tracer_provider(provider)
        FastAPIInstrumentor.instrument_app(target_app, tracer_provider=provider)
        logger.info("OpenTelemetry FastAPI instrumentation enabled (endpoint=%s)", endpoint)
    except Exception as exc:
        logger.warning("Failed to configure OpenTelemetry instrumentation: %s", exc)


_configure_opentelemetry(app)
