import asyncio
import hmac
import logging
import os
from typing import Annotated

from fastapi import APIRouter, Depends, Header, HTTPException, Request, Response
from pydantic import BaseModel
from qdrant_client.http.exceptions import ApiException

from app import config as app_config
from app.services import ingestion_service

logger = logging.getLogger(__name__)

_ALLOWED_GATEWAY_ROLES = frozenset({"ADMIN", "CONTENT_REVIEWER", "CONTENTREVIEWER"})
_INITIAL_KB_ADMIN_KEY = app_config.settings.kb_admin_key


def _get_settings():
    getter = getattr(app_config, "get_settings", None)
    return getter() if callable(getter) else app_config.settings


def _expected_kb_admin_key(cfg) -> str:
    cfg_val = getattr(cfg, "kb_admin_key", "") or ""
    if cfg_val != _INITIAL_KB_ADMIN_KEY:
        return cfg_val.strip()
    return (os.getenv("KB_ADMIN_KEY", "") or cfg_val).strip()


def _require_admin_key(
    request: Request,
    key: Annotated[str | None, Header(alias="X-Internal-Key")] = None,
    gateway_secret: Annotated[str | None, Header(alias="X-Gateway-Internal-Secret")] = None,
    user_role: Annotated[str | None, Header(alias="X-Authenticated-User-Role")] = None,
) -> None:
    if getattr(request.state, "kb_authorized", False):
        return

    cfg = _get_settings()
    expected_key = _expected_kb_admin_key(cfg)
    expected_gateway_secret = (
        getattr(cfg, "gateway_internal_auth_secret", "")
        or os.getenv("GATEWAY_INTERNAL_AUTH_SECRET", "")
    )

    if expected_gateway_secret:
        supplied_secrets = request.headers.getlist("X-Gateway-Internal-Secret")
        if (
            len(supplied_secrets) == 1
            and gateway_secret
            and hmac.compare_digest(gateway_secret.encode("latin-1"), expected_gateway_secret.encode("utf-8"))
        ):
            role_headers = list(request.headers.getlist("X-Authenticated-User-Role"))
            if user_role:
                role_headers.append(user_role)
            roles = {
                part.strip().upper()
                for hdr in role_headers
                for part in hdr.split(",")
                if part.strip()
            }
            if roles & _ALLOWED_GATEWAY_ROLES:
                return
            if roles:
                raise HTTPException(status_code=403, detail="KB admin authentication required.")
        elif supplied_secrets:
            raise HTTPException(status_code=403, detail="KB admin authentication required.")

    if expected_key and key and hmac.compare_digest(key.encode("latin-1"), expected_key.encode("utf-8")):
        return

    if not expected_key:
        raise HTTPException(status_code=503, detail="KB admin authentication is not configured.")

    raise HTTPException(status_code=403, detail="KB admin authentication required.")


router = APIRouter(prefix="/v1/kb", tags=["knowledge base"], dependencies=[Depends(_require_admin_key)])


class KBStatusResponse(BaseModel):
    manifest: ingestion_service.KBManifest | None
    qdrant_available: bool
    counts: dict[str, int]
    collections_parity: dict[str, dict] = {}
    overall_status: str = "OFFLINE"


class KBReingestResponse(BaseModel):
    counts: dict[str, int]
    skipped_already_synced: bool = False


@router.get("/status")
def kb_status(response: Response) -> KBStatusResponse:
    response.headers["Cache-Control"] = "no-store"
    try:
        manifest = ingestion_service.load_manifest()
    except ingestion_service.KBIngestionError as exc:
        logger.warning("KB manifest unavailable: %s", exc)
        manifest = None

    try:
        counts = ingestion_service.live_counts()
        parity = ingestion_service.verify_live_parity(manifest) if manifest is not None else {}
    except (ApiException, OSError, ValueError, ingestion_service.KBIngestionError) as exc:
        logger.warning("Qdrant unavailable for KB status: %s", exc)
        return KBStatusResponse(
            manifest=manifest,
            qdrant_available=False,
            counts={},
            collections_parity={},
            overall_status="OFFLINE",
        )

    overall = (
        "SYNCED"
        if parity and all(item.get("status") == "SYNCED" for item in parity.values())
        else "DRIFT"
    )
    return KBStatusResponse(
        manifest=manifest,
        qdrant_available=True,
        counts=counts,
        collections_parity=parity,
        overall_status=overall,
    )


@router.post("/reingest")
async def kb_reingest(force: bool = True) -> KBReingestResponse:
    try:
        counts = await asyncio.to_thread(
            ingestion_service.run_ingestion, clean=True, skip_if_synced=not force
        )
    except ingestion_service.KBIngestionBusy as exc:
        raise HTTPException(status_code=409, detail="KB ingestion is already running.") from exc
    except (ingestion_service.KBIngestionError, ApiException, OSError, ValueError) as exc:
        logger.exception("KB refresh failed")
        raise HTTPException(status_code=503, detail="The knowledge base could not be refreshed.") from exc
    return KBReingestResponse(counts=counts)
