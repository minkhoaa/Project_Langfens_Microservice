import asyncio
import hashlib
import json
import logging
import math
import time
from dataclasses import dataclass
from itertools import batched
from pathlib import Path
from threading import Lock
from typing import Annotated, Any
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
_INTERNAL_PAYLOAD_KEYS = frozenset({"text", "doc_id", "kb_manifest_version", "payload_digest"})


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


def _canonical_record_digest(doc_id: str, text: str, metadata: dict[str, Any]) -> str:
    """Canonical SHA-256 digest of a single logical KB payload (independent of raw JSONL whitespace)."""
    clean_meta = {
        k: v for k, v in (metadata or {}).items()
        if k not in _INTERNAL_PAYLOAD_KEYS
    }
    blob = json.dumps(
        {"doc_id": doc_id, "text": text, "metadata": clean_meta},
        sort_keys=True,
        ensure_ascii=False,
        separators=(",", ":"),
    ).encode("utf-8")
    return hashlib.sha256(blob).hexdigest()


def _canonical_collection_digest(record_digests: list[tuple[str, str]]) -> str:
    """Deterministic SHA-256 over sorted (point_id, record_digest) pairs."""
    h = hashlib.sha256()
    for pid, rdig in sorted(record_digests, key=lambda item: item[0]):
        h.update(f"{pid}:{rdig}\n".encode("utf-8"))
    return h.hexdigest()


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


def _scroll_all_points(
    client: QdrantClient,
    collection_name: str,
    *,
    with_vectors: bool = False,
) -> list[Any]:
    points: list[Any] = []
    offset = None
    while True:
        batch, next_offset = client.scroll(
            collection_name=collection_name,
            limit=256,
            offset=offset,
            with_payload=True,
            with_vectors=with_vectors,
        )
        if batch:
            points.extend(batch)
        if next_offset is None:
            break
        offset = next_offset
    return points


def verify_live_parity(manifest: KBManifest) -> dict[str, dict[str, Any]]:
    """Verify exact count, exact point ID set, canonical live payload digest, and manifest version (D09).

    Explicitly separates raw source file SHA-256 (`source_file_sha256`) from canonical
    live Qdrant payload digest (`expected_payload_digest` vs `live_payload_digest`).
    """
    client = get_qdrant_client()
    directory = _data_dir()
    parity: dict[str, dict[str, Any]] = {}

    for stem, spec in COLLECTIONS.items():
        entry = manifest.collections[stem]
        docs = _read_documents(directory, entry)
        expected_pairs = [
            (str(uuid5(NAMESPACE_URL, doc.id)), _canonical_record_digest(doc.id, doc.text, doc.metadata))
            for doc in docs
        ]
        expected_ids = {pid for pid, _ in expected_pairs}
        expected_payload_digest = _canonical_collection_digest(expected_pairs)

        exists = client.collection_exists(spec.name)
        if not exists:
            parity[stem] = {
                "collection": spec.name,
                "status": "DRIFT",
                "expected_count": entry.record_count,
                "live_count": 0,
                "exact_count_match": False,
                "exact_id_match": False,
                "missing_ids_count": len(expected_ids),
                "extra_ids_count": 0,
                "source_file_sha256": entry.sha256,
                "expected_payload_digest": expected_payload_digest,
                "live_payload_digest": None,
                "payload_digest_match": False,
                "manifest_version": manifest.version,
                "manifest_version_match": False,
                "manifest_version_mismatch_count": 0,
                "live_manifest_versions": [],
            }
            continue

        live_pts = _scroll_all_points(client, spec.name, with_vectors=False)
        live_ids: set[str] = set()
        live_pairs: list[tuple[str, str]] = []
        live_versions: set[str] = set()
        version_mismatch_count = 0
        for pt in live_pts:
            pid = str(pt.id)
            live_ids.add(pid)
            payload = dict(pt.payload or {})
            doc_id = str(payload.get("doc_id") or pid)
            text = str(payload.get("text") or "")
            ver = payload.get("kb_manifest_version")
            if isinstance(ver, str) and ver.strip():
                live_versions.add(ver)
            # A set of nonempty versions is diagnostic only: dropping absent,
            # null or blank stamps hid unversioned points among versioned ones.
            if not isinstance(ver, str) or ver != manifest.version:
                version_mismatch_count += 1
            live_pairs.append((pid, _canonical_record_digest(doc_id, text, payload)))

        live_count = len(live_pts)
        missing_ids = expected_ids - live_ids
        extra_ids = live_ids - expected_ids
        live_payload_digest = _canonical_collection_digest(live_pairs)

        exact_count_match = live_count == entry.record_count
        exact_id_match = (len(missing_ids) == 0 and len(extra_ids) == 0)
        payload_digest_match = (live_payload_digest == expected_payload_digest)
        manifest_version_match = live_count > 0 and version_mismatch_count == 0
        synced = exact_count_match and exact_id_match and payload_digest_match and manifest_version_match

        parity[stem] = {
            "collection": spec.name,
            "status": "SYNCED" if synced else "DRIFT",
            "expected_count": entry.record_count,
            "live_count": live_count,
            "exact_count_match": exact_count_match,
            "exact_id_match": exact_id_match,
            "missing_ids_count": len(missing_ids),
            "extra_ids_count": len(extra_ids),
            "source_file_sha256": entry.sha256,
            "expected_payload_digest": expected_payload_digest,
            "live_payload_digest": live_payload_digest,
            "payload_digest_match": payload_digest_match,
            "manifest_version": manifest.version,
            "manifest_version_match": manifest_version_match,
            "manifest_version_mismatch_count": version_mismatch_count,
            "live_manifest_versions": sorted(live_versions),
        }

    return parity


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


def _embed_documents(documents: list[_Document], *, manifest_version: str = "") -> list[models.PointStruct]:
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
            payload: dict[str, Any] = {
                **doc.metadata,
                "text": doc.text,
                "doc_id": doc.id,
                "payload_digest": _canonical_record_digest(doc.id, doc.text, doc.metadata),
            }
            if manifest_version:
                payload["kb_manifest_version"] = manifest_version
            points.append(models.PointStruct(
                id=str(uuid5(NAMESPACE_URL, doc.id)),
                vector=vector,
                payload=payload,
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
    # Verify every new collection's IDs AND canonical payload digests before removing any old point (D10).
    for name, points in pending.items():
        condition = intended[name]
        present = client.count(name, count_filter=models.Filter(must=[condition]), exact=True).count
        if present != len(condition.has_id):
            raise KBIngestionError(f"Qdrant did not store every expected point for {name}")

        expected_digests = {
            str(p.id): _canonical_record_digest(
                str((p.payload or {}).get("doc_id") or p.id),
                str((p.payload or {}).get("text") or ""),
                dict(p.payload or {}),
            )
            for p in points
        }
        stored = client.retrieve(name, ids=[p.id for p in points], with_payload=True, with_vectors=False)
        if len(stored) != len(points):
            raise KBIngestionError(f"Qdrant retrieve mismatch verifying payload digests for {name}")
        for pt in stored:
            pl = dict(pt.payload or {})
            actual_digest = _canonical_record_digest(
                str(pl.get("doc_id") or pt.id),
                str(pl.get("text") or ""),
                pl,
            )
            if actual_digest != expected_digests.get(str(pt.id)):
                raise KBIngestionError(f"Payload digest mismatch after upsert for {name} point {pt.id}")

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


def _snapshot_collections(client: QdrantClient, names: list[str]) -> dict[str, list[models.PointStruct]]:
    """Capture pre-refresh points of curated collections so partial multi-collection upsert failures can roll back (D10)."""
    snapshots: dict[str, list[models.PointStruct]] = {}
    for name in names:
        if not client.collection_exists(name):
            continue
        pts = _scroll_all_points(client, name, with_vectors=True)
        snapshots[name] = [
            models.PointStruct(id=pt.id, vector=pt.vector, payload=dict(pt.payload or {}))
            for pt in pts
            if pt.vector is not None
        ]
    return snapshots


def _rollback_collections(
    client: QdrantClient,
    snapshots: dict[str, list[models.PointStruct]],
    modified_names: list[str],
    expected_new_ids: dict[str, list[str]],
) -> list[str]:
    """Best-effort rollback of curated collections touched before a mid-refresh failure.

    Returns the list of collection names whose rollback failed (Qdrant does not provide
    multi-collection ACID transactions; any rollback failure leaves DRIFT detectable on /kb/status).
    """
    failed_rollbacks: list[str] = []
    for name in modified_names:
        if name == settings.qdrant_collection_speaking_memory:
            continue
        try:
            prev_pts = snapshots.get(name, [])
            prev_ids = {str(p.id) for p in prev_pts}
            extra_new_ids = [pid for pid in expected_new_ids.get(name, []) if pid not in prev_ids]
            if prev_pts:
                _upsert(client, name, prev_pts)
            if extra_new_ids:
                client.delete(
                    collection_name=name,
                    points_selector=models.PointIdsList(points=extra_new_ids),
                    wait=True,
                )
        except Exception as rollback_exc:
            failed_rollbacks.append(name)
            logger.warning("Best-effort KB rollback failed for collection %s: %s", name, rollback_exc)
    return failed_rollbacks


def _apply_points(
    client: QdrantClient, pending: dict[str, list[models.PointStruct]], clean: bool,
) -> dict[str, int]:
    snapshots = _snapshot_collections(client, list(pending.keys())) if clean else {}
    modified: list[str] = []
    expected_new_ids = {name: [str(p.id) for p in pts] for name, pts in pending.items()}
    try:
        for name, points in pending.items():
            modified.append(name)
            _upsert(client, name, points)
        return _verify_and_prune(client, pending, clean)
    except Exception as exc:
        if clean and modified:
            failed_rb = _rollback_collections(client, snapshots, modified, expected_new_ids)
            if failed_rb:
                logger.error("KB refresh aborted with incomplete best-effort rollback on: %s", failed_rb)
        if isinstance(exc, (KBIngestionError, ApiException, OSError, ValueError)):
            raise
        raise KBIngestionError(f"KB refresh failed mid-apply: {exc}") from exc
    finally:
        # A partial upsert can also change writing results even when refresh fails.
        writing = COLLECTIONS["writing_samples"].name
        if writing in pending:
            cache_service.invalidate_prefix(cache_service.reassembly_prefix(writing))


def _run_ingestion(clean: bool, *, skip_if_synced: bool = False) -> dict[str, int]:
    names = {spec.name for spec in COLLECTIONS.values()}
    if len(names) != len(COLLECTIONS) or settings.qdrant_collection_speaking_memory in names:
        raise KBIngestionError("The curated KB requires distinct collection names")

    client = get_qdrant_client()
    manifest = load_manifest()

    if skip_if_synced and clean:
        parity = verify_live_parity(manifest)
        if all(item["status"] == "SYNCED" for item in parity.values()):
            logger.info("KB already 100% synced (exact count + IDs + payload digest); skipping unnecessary reingest")
            return {COLLECTIONS[stem].name: item["live_count"] for stem, item in parity.items()}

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

    directory = _data_dir()
    documents = {
        spec.name: _read_documents(directory, manifest.collections[stem]) for stem, spec in targets.items()
    }
    # Stage all embeddings first so an embedding outage cannot modify the live corpus.
    pending = {
        name: _embed_documents(docs, manifest_version=manifest.version)
        for name, docs in documents.items()
    }
    for spec in targets.values():
        if clean or spec.name not in existing:
            _ensure_collection(client, spec, existing.get(spec.name))
    return _apply_points(client, pending, clean)


def run_ingestion(*, clean: bool = False, skip_if_synced: bool = False) -> dict[str, int]:
    """Ingest empty collections at startup, or refresh only the curated KB."""
    if not _INGESTION_LOCK.acquire(blocking=False):
        raise KBIngestionBusy
    try:
        start = time.monotonic()
        counts = _run_ingestion(clean or settings.force_reingest, skip_if_synced=skip_if_synced)
        logger.info("KB ingestion finished in %.1fs; exact counts: %s", time.monotonic() - start, counts)
        return counts
    finally:
        _INGESTION_LOCK.release()
