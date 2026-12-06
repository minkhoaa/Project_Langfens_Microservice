import asyncio
import hashlib
import logging
import math
import time
from dataclasses import dataclass
from itertools import batched
from pathlib import Path

from threading import Lock
from typing import Annotated
from uuid import NAMESPACE_URL, uuid5

from httpx import HTTPError
from pydantic import BaseModel, ConfigDict, Field, JsonValue, StringConstraints
from qdrant_client import QdrantClient, models
from qdrant_client.http.exceptions import ApiException, UnexpectedResponse
from requests import RequestException

from app.config import settings
from app.services import cache_service, embedding_service
from app.services.qdrant_factory import get_qdrant_client

logger = logging.getLogger(__name__)

BATCH_SIZE = 100
UPSERT_ATTEMPTS = 3
_INGESTION_LOCK = Lock()
_NonBlank = Annotated[str, StringConstraints(strict=True, pattern=r"\S")]


class KBIngestionError(Exception):
    """The curated corpus could not be prepared or verified."""


class KBIngestionBusy(Exception):
    """Another ingestion is already running in this process."""


class KBManifestEntry(BaseModel):
    model_config = ConfigDict(extra="forbid")

    file: _NonBlank
    record_count: Annotated[int, Field(strict=True, gt=0)]
    sha256: Annotated[str, StringConstraints(strict=True, pattern=r"^[0-9a-f]{64}$")]


class KBManifest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    version: _NonBlank
    provenance: _NonBlank
    license: _NonBlank
    collections: dict[str, KBManifestEntry]
    reference_packs: dict[str, KBManifestEntry] = Field(default_factory=dict)


class _Document(BaseModel):
    id: _NonBlank
    text: _NonBlank
    metadata: dict[str, JsonValue]


@dataclass(frozen=True)
class _Collection:
    name: str
    indexes: dict[str, models.PayloadSchemaType]

COLLECTIONS = {
    "writing_samples": _Collection(settings.qdrant_collection_writing, {
        "band_overall": models.PayloadSchemaType.FLOAT,
        "task_type": models.PayloadSchemaType.KEYWORD,
        "level": models.PayloadSchemaType.KEYWORD,
        "parent_id": models.PayloadSchemaType.KEYWORD,
        "criterion": models.PayloadSchemaType.KEYWORD,
    }),
    "grammar_knowledge": _Collection(settings.qdrant_collection_grammar, {
        "source_dataset": models.PayloadSchemaType.KEYWORD,
        "task": models.PayloadSchemaType.KEYWORD,
    }),
    "reading_samples": _Collection(settings.qdrant_collection_reading, {
        "question_type": models.PayloadSchemaType.KEYWORD,
        "skill": models.PayloadSchemaType.KEYWORD,
        "band_signal": models.PayloadSchemaType.FLOAT,
    }),
    "listening_samples": _Collection(settings.qdrant_collection_listening, {
        "section": models.PayloadSchemaType.KEYWORD,
        "topic": models.PayloadSchemaType.KEYWORD,
    }),
}


def _data_dir() -> Path:
    return Path(settings.data_dir) / "rag"


def load_manifest() -> KBManifest:
    """Read packaged metadata without touching the embedding service or Qdrant."""
    try:
        manifest = KBManifest.model_validate_json((_data_dir() / "MANIFEST.json").read_bytes())
    except (OSError, ValueError) as exc:
        raise KBIngestionError("Unable to read the KB manifest") from exc
    if manifest.collections.keys() != COLLECTIONS.keys():
        raise KBIngestionError("KB manifest must describe all and only the curated collections")
    for stem, entry in manifest.collections.items():
        if entry.file != f"{stem}.jsonl":
            raise KBIngestionError(f"Unexpected corpus filename for {stem}")
    return manifest

def _read_documents(data_dir: Path, entry: KBManifestEntry) -> list[_Document]:
    digest = hashlib.sha256()
    documents = []
    try:
        with (data_dir / entry.file).open("rb") as corpus:
            for line in corpus:
                digest.update(line)
                if line.strip():
                    documents.append(_Document.model_validate_json(line))
    except (OSError, ValueError) as exc:
        raise KBIngestionError(f"Unable to read corpus {entry.file}") from exc
    if digest.hexdigest() != entry.sha256 or len(documents) != entry.record_count:
        raise KBIngestionError(f"Manifest checksum or record count does not match {entry.file}")
    if len({doc.id for doc in documents}) != len(documents):
        raise KBIngestionError(f"Duplicate document IDs in {entry.file}")
    return documents

def live_counts() -> dict[str, int]:
    client = get_qdrant_client()
    return {
        spec.name: client.count(spec.name, exact=True).count if client.collection_exists(spec.name) else 0
        for spec in COLLECTIONS.values()
    }


def _ensure_collection(client: QdrantClient, spec: _Collection, info: models.CollectionInfo | None) -> None:
    if info is None:
        client.create_collection(
            collection_name=spec.name,
            vectors_config=models.VectorParams(size=settings.ollama_embed_dimensions, distance=models.Distance.COSINE),
        )
    for field, schema_type in spec.indexes.items():
        existing = info.payload_schema.get(field) if info else None
        if existing is not None and existing.data_type == schema_type:
            continue
        _require_completed(client.create_payload_index(
            collection_name=spec.name, field_name=field, field_schema=schema_type, wait=True,
        ), spec.name)

def _embed_documents(documents: list[_Document]) -> list[models.PointStruct]:
    points = []
    for batch in batched(documents, BATCH_SIZE):
        try:
            vectors = asyncio.run(embedding_service.embed_texts([doc.text for doc in batch]))
        except (RequestException, HTTPError, RuntimeError) as exc:
            raise KBIngestionError("Unable to generate KB embeddings") from exc
        if len(vectors) != len(batch):
            raise KBIngestionError("Embedding service returned an incomplete batch")
        for doc, vector in zip(batch, vectors, strict=True):
            if (
                not isinstance(vector, list)
                or len(vector) != settings.ollama_embed_dimensions
                or not all(isinstance(value, (float, int)) and math.isfinite(value) for value in vector)
            ):
                raise KBIngestionError(f"Invalid embedding for {doc.id}")
            points.append(models.PointStruct(
                id=str(uuid5(NAMESPACE_URL, doc.id)),
                vector=vector,
                payload={**doc.metadata, "text": doc.text, "doc_id": doc.id},
            ))
    return points


def _require_completed(result: models.UpdateResult, collection: str) -> None:
    if result.status != models.UpdateStatus.COMPLETED:
        raise KBIngestionError(f"Qdrant did not complete an update to {collection}")


def _upsert(client: QdrantClient, collection: str, points: list[models.PointStruct]) -> None:
    for batch in batched(points, BATCH_SIZE):
        for attempt in range(UPSERT_ATTEMPTS):
            try:
                result = client.upsert(collection_name=collection, points=list(batch), wait=True)
            except ApiException as exc:
                if isinstance(exc, UnexpectedResponse) and exc.status_code in range(400, 500):
                    raise
                if attempt + 1 == UPSERT_ATTEMPTS:
                    raise
                logger.warning("Qdrant upsert failed for %s (attempt %s): %s", collection, attempt + 1, exc)
                time.sleep(2**attempt)
            else:
                _require_completed(result, collection)
                break


def _verify_and_prune(
    client: QdrantClient, pending: dict[str, list[models.PointStruct]], clean: bool,
) -> dict[str, int]:
    intended = {
        name: models.HasIdCondition(has_id=[point.id for point in points])
        for name, points in pending.items()
    }
    # Verify every new collection's IDs before removing any old point.
    for name, condition in intended.items():
        present = client.count(name, count_filter=models.Filter(must=[condition]), exact=True).count
        if present != len(condition.has_id):
            raise KBIngestionError(f"Qdrant did not store every expected point for {name}")

    counts = {}
    for name, condition in intended.items():
        expected = len(condition.has_id)
        actual = client.count(name, exact=True).count
        if clean and actual > expected:
            _require_completed(client.delete(
                collection_name=name, points_selector=models.Filter(must_not=[condition]), wait=True,
            ), name)
            actual = client.count(name, exact=True).count
        if actual != expected:
            raise KBIngestionError(f"Unexpected exact point count after ingesting {name}")
        counts[name] = actual
    return counts

def _apply_points(
    client: QdrantClient, pending: dict[str, list[models.PointStruct]], clean: bool,
) -> dict[str, int]:
    try:
        for name, points in pending.items():
            _upsert(client, name, points)
        return _verify_and_prune(client, pending, clean)
    finally:
        # A partial upsert can also change writing results even when refresh fails.
        writing = COLLECTIONS["writing_samples"].name
        if writing in pending:
            cache_service.invalidate_prefix(cache_service.reassembly_prefix(writing))


def _run_ingestion(clean: bool) -> dict[str, int]:
    names = {spec.name for spec in COLLECTIONS.values()}
    if len(names) != len(COLLECTIONS) or settings.qdrant_collection_speaking_memory in names:
        raise KBIngestionError("The curated KB requires distinct collection names")

    client = get_qdrant_client()
    existing = {
        name: client.get_collection(name) for name in names if client.collection_exists(name)
    }
    targets = COLLECTIONS if clean else {
        stem: spec for stem, spec in COLLECTIONS.items()
        if spec.name not in existing or client.count(spec.name, exact=True).count == 0
    }
    if not clean:
        for spec in COLLECTIONS.values():
            if spec.name in existing:
                _ensure_collection(client, spec, existing[spec.name])
    if not targets:
        return {}

    manifest = load_manifest()
    directory = _data_dir()
    documents = {
        spec.name: _read_documents(directory, manifest.collections[stem]) for stem, spec in targets.items()
    }
    # Stage all embeddings first so an embedding outage cannot modify the live corpus.
    pending = {name: _embed_documents(docs) for name, docs in documents.items()}
    for spec in targets.values():
        if clean or spec.name not in existing:
            _ensure_collection(client, spec, existing.get(spec.name))
    return _apply_points(client, pending, clean)


def run_ingestion(*, clean: bool = False) -> dict[str, int]:
    """Ingest empty collections at startup, or refresh only the curated KB."""
    if not _INGESTION_LOCK.acquire(blocking=False):
        raise KBIngestionBusy
    try:
        start = time.monotonic()
        counts = _run_ingestion(clean or settings.force_reingest)
        logger.info("KB ingestion finished in %.1fs; exact counts: %s", time.monotonic() - start, counts)
        return counts
    finally:
        _INGESTION_LOCK.release()
