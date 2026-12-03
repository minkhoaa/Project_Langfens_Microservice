import asyncio
import hmac
import logging
import os
from typing import Annotated

from fastapi import APIRouter, Depends, Header, HTTPException, Response
from pydantic import BaseModel
from qdrant_client.http.exceptions import ApiException

from app.config import settings
from app.services import ingestion_service

logger = logging.getLogger(__name__)


def _require_admin_key(key: Annotated[str | None, Header(alias="X-Internal-Key")] = None) -> None:
    expected = settings.kb_admin_key or os.getenv("PRONUNCIATION_INTERNAL_KEY")
    if not expected:
        raise HTTPException(status_code=503, detail="KB admin authentication is not configured.")
    if not hmac.compare_digest((key or "").encode("latin-1"), expected.encode("utf-8")):
        raise HTTPException(status_code=403, detail="KB admin authentication required.")


router = APIRouter(prefix="/v1/kb", tags=["knowledge base"], dependencies=[Depends(_require_admin_key)])


class KBStatusResponse(BaseModel):
    manifest: ingestion_service.KBManifest | None
    qdrant_available: bool
    counts: dict[str, int]


class KBReingestResponse(BaseModel):
    counts: dict[str, int]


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
    except (ApiException, OSError, ValueError) as exc:
        logger.warning("Qdrant unavailable for KB status: %s", exc)
        return KBStatusResponse(manifest=manifest, qdrant_available=False, counts={})
    return KBStatusResponse(manifest=manifest, qdrant_available=True, counts=counts)


@router.post("/reingest")
async def kb_reingest() -> KBReingestResponse:
    try:
        counts = await asyncio.to_thread(ingestion_service.run_ingestion, clean=True)
    except ingestion_service.KBIngestionBusy as exc:
        raise HTTPException(status_code=409, detail="KB ingestion is already running.") from exc
    except (ingestion_service.KBIngestionError, ApiException, OSError, ValueError) as exc:
        logger.exception("KB refresh failed")
        raise HTTPException(status_code=503, detail="The knowledge base could not be refreshed.") from exc
    return KBReingestResponse(counts=counts)
