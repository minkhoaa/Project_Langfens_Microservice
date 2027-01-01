import hashlib
import json
from contextlib import closing
from pathlib import Path
from unittest.mock import patch
from uuid import NAMESPACE_URL, uuid5

import pytest
from fastapi.testclient import TestClient
from httpx import ConnectError, MockTransport
from qdrant_client import QdrantClient, models
from requests import ConnectionError as RequestsConnectionError

from app.config import settings
from app.main import app
from app.services import cache_service, embedding_service, ingestion_service, qdrant_factory, search_service

COLLECTION_NAMES = ("grammar_knowledge", "writing_samples", "reading_samples", "listening_samples")
EXPECTED_COUNTS = {"grammar_knowledge": 1, "writing_samples": 5, "reading_samples": 1, "listening_samples": 1}
VECTOR = [1.0, 0.0, 0.0]
ADMIN_HEADERS = {"X-Internal-Key": "kb-test-key"}


@pytest.mark.parametrize("endpoint", ["", "https://qdrant.invalid"])
def test_qdrant_factory_disables_version_probe(monkeypatch, endpoint):
    monkeypatch.setattr(settings, "qdrant_endpoint", endpoint)
    monkeypatch.setattr(qdrant_factory, "_client", None)
    with patch.object(qdrant_factory, "QdrantClient") as client:
        assert qdrant_factory.get_qdrant_client() is client.return_value
        assert qdrant_factory.get_qdrant_client() is client.return_value
        connection = ({"url": endpoint, "api_key": settings.qdrant_api_key} if endpoint
                      else {"host": settings.qdrant_host, "port": settings.qdrant_port})
        client.assert_called_once_with(**connection, check_compatibility=False)


def _record(doc_id: str, text: str, **metadata) -> dict:
    return {
        "id": doc_id,
        "text": text,
        "metadata": {"source_ref": "Langfens test fixture", "title": doc_id, "version": "1.0.0", **metadata},
    }


def _writing_records(intro: str) -> list[dict]:
    return [
        _record(f"writing-gardens-{chunk}", text, parent_id="garden-essay", chunk_type=chunk,
                criterion=criterion, band_overall=7.0, task_type="TASK_2")
        for chunk, criterion, text in (
            ("intro", "ta", intro),
            ("body1", "cc", "Gardens give neighbours a place to meet."),
            ("body2", "lr", "Local grants can cover soil and tools."),
            ("conclusion", "gr", "Councils can share the upkeep with residents."),
        )
    ] + [
        _record("writing-trains-intro", "Railway routes connect villages.", parent_id="railway-essay",
                chunk_type="intro", criterion="lr", band_overall=7.0, task_type="TASK_2"),
    ]


def _write_corpus(data_dir: Path, *, intro: str = "Cities should make room for gardens.") -> None:
    records = {
        "grammar_knowledge": [_record("gram-sv-01", "A singular subject takes a singular verb.",
                                      source_dataset="langfens_curated_grammar_v1", task="grammar_explanation")],
        "writing_samples": _writing_records(intro),
        "reading_samples": [_record("read-mcq-01", "Check each answer against the passage.",
                                    question_type="MCQ", skill="detail", band_signal=6.0)],
        "listening_samples": [_record("listen-01", "Listen for corrections to times.",
                                      section="1", topic="scheduling")],
    }
    collections = {}
    for name, docs in records.items():
        path = data_dir / f"{name}.jsonl"
        raw = "".join(f"{json.dumps(doc)}\n" for doc in docs).encode()
        path.write_bytes(raw)
        collections[name] = {"file": path.name, "record_count": len(docs), "sha256": hashlib.sha256(raw).hexdigest()}
    manifest = {
        "version": "1.0.0", "provenance": "Original Langfens test material",
        "license": "Project test data", "collections": collections,
    }
    (data_dir / "MANIFEST.json").write_text(json.dumps(manifest), encoding="utf-8")


@pytest.fixture
def corpus(tmp_path, monkeypatch):
    monkeypatch.setattr(settings, "data_dir", str(tmp_path))
    data_dir = tmp_path / "rag"
    data_dir.mkdir()
    _write_corpus(data_dir)
    return data_dir


@pytest.fixture
def vector_db(monkeypatch):
    with closing(QdrantClient(":memory:")) as qdrant:
        monkeypatch.setattr(qdrant_factory, "_client", qdrant)
        monkeypatch.setattr(settings, "ollama_embed_dimensions", len(VECTOR))
        monkeypatch.setattr(settings, "force_reingest", False)
        monkeypatch.setattr(cache_service, "_get_redis", lambda: None)

        async def embed_docs(texts):
            return [VECTOR for _ in texts]

        async def embed_query(_query):
            return VECTOR

        monkeypatch.setattr(embedding_service, "embed_texts", embed_docs)
        monkeypatch.setattr(search_service, "embed_query", embed_query)
        yield qdrant


@pytest.fixture
def api(monkeypatch, corpus, vector_db):
    monkeypatch.setattr(settings, "kb_admin_key", "kb-test-key")
    monkeypatch.delenv("PRONUNCIATION_INTERNAL_KEY", raising=False)
    return TestClient(app)


def _seed_legacy(client, collection: str, *, point_id: int = 99):
    if not client.collection_exists(collection):
        client.create_collection(collection, vectors_config=models.VectorParams(
            size=len(VECTOR), distance=models.Distance.COSINE,
        ))
    client.upsert(collection, points=[models.PointStruct(
        id=point_id, vector=VECTOR, payload={"text": "Legacy reference entry"},
    )])


@pytest.mark.parametrize("method,path", (("GET", "status"), ("POST", "reingest")))
def test_admin_routes_fail_closed_without_a_configured_key(api, monkeypatch, method, path):
    monkeypatch.setattr(settings, "kb_admin_key", "")
    response = api.request(method, f"/api/v1/kb/{path}", headers=ADMIN_HEADERS)
    assert response.status_code == 503


@pytest.mark.parametrize("method,path", (("GET", "status"), ("POST", "reingest")))
@pytest.mark.parametrize("header", (None, "KB-test-key", "kb-test-key ", "pronunciation-test-key"))
def test_admin_routes_require_an_exact_match_and_do_not_accept_secondary_key(
    api, monkeypatch, method, path, header,
):
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", "pronunciation-test-key")
    headers = {} if header is None else {"X-Internal-Key": header}
    response = api.request(method, f"/api/v1/kb/{path}", headers=headers)
    assert response.status_code == 403


@pytest.mark.parametrize("method,path", (("GET", "status"), ("POST", "reingest")))
def test_admin_routes_fail_closed_when_kb_key_unset_even_if_other_internal_keys_exist(
    api, monkeypatch, method, path,
):
    monkeypatch.setattr(settings, "kb_admin_key", "")
    monkeypatch.delenv("KB_ADMIN_KEY", raising=False)
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", "pronunciation-test-key")
    monkeypatch.setenv("AI_INTERNAL_KEY", "ai-internal-test-key")
    for candidate in ("pronunciation-test-key", "ai-internal-test-key"):
        response = api.request(method, f"/api/v1/kb/{path}", headers={"X-Internal-Key": candidate})
        assert response.status_code == 503


def test_status_distinguishes_manifest_counts_from_live_counts(api, vector_db):
    _seed_legacy(vector_db, "grammar_knowledge")
    _seed_legacy(vector_db, "grammar_knowledge", point_id=42)

    response = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS)

    assert response.status_code == 200
    body = response.json()
    assert body["qdrant_available"] is True
    assert body["manifest"]["version"] == "1.0.0"
    assert body["manifest"]["collections"]["grammar_knowledge"]["record_count"] == 1
    assert body["counts"] == {
        "grammar_knowledge": 2, "writing_samples": 0, "reading_samples": 0, "listening_samples": 0,
    }


def test_status_keeps_manifest_and_reports_qdrant_outage(api, monkeypatch):
    def unavailable(request):
        raise ConnectError("Fixture Qdrant is unavailable", request=request)

    client = QdrantClient(url="http://qdrant.test:6333", transport=MockTransport(unavailable), check_compatibility=False)
    with closing(client) as offline_client:
        monkeypatch.setattr(qdrant_factory, "_client", offline_client)
        response = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS)

    assert response.status_code == 200
    assert response.json()["qdrant_available"] is False
    assert response.json()["manifest"]["version"] == "1.0.0"
    assert response.json()["counts"] == {}


def test_refresh_returns_503_when_qdrant_is_unavailable(api, monkeypatch):
    def unavailable(request):
        raise ConnectError("Fixture Qdrant is unavailable", request=request)

    client = QdrantClient(url="http://qdrant.test:6333", transport=MockTransport(unavailable), check_compatibility=False)
    with closing(client) as offline_client:
        monkeypatch.setattr(qdrant_factory, "_client", offline_client)
        response = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)

    assert response.status_code == 503
    assert response.json()["detail"] == "The knowledge base could not be refreshed."


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
def test_refresh_upserts_stable_document_ids_and_removes_only_stale_kb_points(api, vector_db):
    for name in COLLECTION_NAMES:
        _seed_legacy(vector_db, name)
    _seed_legacy(vector_db, "speaking_memory")

    for _ in range(2):
        response = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)
        assert response.status_code == 200
        assert response.json()["counts"] == EXPECTED_COUNTS

    point_id = str(uuid5(NAMESPACE_URL, "gram-sv-01"))
    point, = vector_db.retrieve("grammar_knowledge", [point_id])
    assert point.payload["doc_id"] == "gram-sv-01"
    assert point.payload["text"] == "A singular subject takes a singular verb."
    assert vector_db.retrieve("grammar_knowledge", [99]) == []
    other, = vector_db.retrieve("speaking_memory", [99])
    assert other.payload["text"] == "Legacy reference entry"


@pytest.mark.asyncio
async def test_search_returns_legacy_point_id_when_payload_has_no_doc_id(vector_db):
    _seed_legacy(vector_db, "grammar_knowledge")
    hit, = await search_service.search("grammar_knowledge", "grammar")
    assert hit.id == "99"


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
@pytest.mark.asyncio
async def test_writing_criterion_filter_matches_original_id_and_reassembles_only_its_parent(api, vector_db):
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200

    filters = {"criterion": "ta", "task_type": "TASK_2", "band_overall": {"gte": 6.5, "lte": 7.5}}
    chunk, = await search_service.search("writing_samples", "community gardens", filters=filters)
    essay, = await search_service.search_and_reassemble("writing_samples", "community gardens", filters=filters)

    assert chunk.id == "writing-gardens-intro"
    assert essay.parent_id == "garden-essay"
    assert essay.text == (
        "Cities should make room for gardens.\n\n"
        "Gardens give neighbours a place to meet.\n\n"
        "Local grants can cover soil and tools.\n\n"
        "Councils can share the upkeep with residents."
    )


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
def test_startup_backfills_writing_indexes_without_replacing_populated_collection(corpus, vector_db):
    _seed_legacy(vector_db, "writing_samples")

    # Local Qdrant runs filters but does not persist payload indexes. Observe the index requests.
    with patch.object(vector_db, "create_payload_index", wraps=vector_db.create_payload_index) as create_index:
        ingestion_service.run_ingestion()

    indexes = {
        call.kwargs["field_name"]: call.kwargs["field_schema"]
        for call in create_index.call_args_list
        if call.kwargs["collection_name"] == "writing_samples"
    }
    assert indexes.get("criterion") == models.PayloadSchemaType.KEYWORD
    assert indexes.get("parent_id") == models.PayloadSchemaType.KEYWORD
    assert vector_db.retrieve("writing_samples", [99])[0].payload["text"] == "Legacy reference entry"


@pytest.mark.parametrize("damaged_field", ("sha256", "record_count", "file", "duplicate_id"))
def test_invalid_manifest_or_corpus_leaves_live_data_unchanged(api, corpus, vector_db, damaged_field):
    _seed_legacy(vector_db, "writing_samples")
    manifest_path = corpus / "MANIFEST.json"
    manifest = json.loads(manifest_path.read_bytes())
    listening = manifest["collections"]["listening_samples"]
    if damaged_field == "duplicate_id":
        path = corpus / "listening_samples.jsonl"
        raw = path.read_bytes() * 2
        path.write_bytes(raw)
        listening.update(record_count=2, sha256=hashlib.sha256(raw).hexdigest())
    else:
        listening[damaged_field] = {"sha256": "0" * 64, "record_count": 2, "file": "../outside.jsonl"}[damaged_field]
    manifest_path.write_text(json.dumps(manifest), encoding="utf-8")

    response = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)

    assert response.status_code == 503
    assert vector_db.count("writing_samples", exact=True).count == 1
    assert vector_db.retrieve("writing_samples", [99])[0].payload["text"] == "Legacy reference entry"
    assert not vector_db.collection_exists("grammar_knowledge")


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
@pytest.mark.parametrize("error_type", (RequestsConnectionError, ConnectError))
def test_failed_embedding_leaves_existing_corpus_intact(api, vector_db, monkeypatch, error_type):
    _seed_legacy(vector_db, "writing_samples")

    async def fail_on_listening(texts):
        if texts == ["Listen for corrections to times."]:
            raise error_type("Fixture embedding service is unavailable")
        return [VECTOR for _ in texts]

    monkeypatch.setattr(embedding_service, "embed_texts", fail_on_listening)

    response = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)

    assert response.status_code == 503
    assert vector_db.count("writing_samples", exact=True).count == 1
    assert vector_db.retrieve("writing_samples", [99])[0].payload["text"] == "Legacy reference entry"
    assert not vector_db.collection_exists("grammar_knowledge")


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
def test_refresh_does_not_prune_any_collection_until_all_new_ids_are_verified(api, vector_db, monkeypatch):
    _seed_legacy(vector_db, "writing_samples")
    _seed_legacy(vector_db, "listening_samples")
    upsert = vector_db.upsert

    def incomplete_upsert(collection_name, points, **kwargs):
        if collection_name == "listening_samples":
            return models.UpdateResult(status=models.UpdateStatus.COMPLETED)
        return upsert(collection_name, points, **kwargs)

    monkeypatch.setattr(vector_db, "upsert", incomplete_upsert)

    response = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)

    assert response.status_code == 503
    assert vector_db.retrieve("writing_samples", [99])
    assert vector_db.retrieve("listening_samples", [99])


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
@pytest.mark.asyncio
async def test_refresh_invalidates_only_writing_reassembly_cache(api, corpus, vector_db, monkeypatch):
    class MemoryCache:
        def __init__(self):
            self.values = {}

        def get(self, key):
            return self.values.get(key)

        def setex(self, key, _ttl, data):
            self.values[key] = data

        def incr(self, key):
            self.values[key] = str(int(self.values.get(key, "0")) + 1)
            return int(self.values[key])

    redis = MemoryCache()
    monkeypatch.setattr(cache_service, "_get_redis", lambda: redis)
    cache_service.set_cached("other-feature", VECTOR, 1, {}, "other feature's cached result")
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200
    filters = {"criterion": "ta"}
    before, = await search_service.search_and_reassemble("writing_samples", "gardens", filters=filters)
    with patch.object(vector_db, "query_points", side_effect=AssertionError("The cached essay must be available")):
        cached, = await search_service.search_and_reassemble("writing_samples", "gardens", filters=filters)
    assert cached.text == before.text

    _write_corpus(corpus, intro="Councils should convert empty lots into gardens.")
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200
    after, = await search_service.search_and_reassemble("writing_samples", "gardens", filters=filters)

    assert before.text.startswith("Cities should make room for gardens.")
    assert after.text.startswith("Councils should convert empty lots into gardens.")
    assert cache_service.get_cached("other-feature", VECTOR, 1, {}) == "other feature's cached result"


# --- D09 & D10: Exact Count + ID Set + Canonical Live Payload Digest + Safe Rollback ---

@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
def test_status_detects_extra_count_mutated_payload_and_separates_source_sha_from_live_digest(api, vector_db):
    # Clean reingest -> SYNCED across all 4 collections
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200
    status_ok = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert status_ok["overall_status"] == "SYNCED"
    gram_parity = status_ok["collections_parity"]["grammar_knowledge"]
    assert gram_parity["status"] == "SYNCED"
    assert gram_parity["exact_count_match"] is True
    assert gram_parity["exact_id_match"] is True
    assert gram_parity["payload_digest_match"] is True
    assert gram_parity["source_file_sha256"] != gram_parity["live_payload_digest"]
    assert gram_parity["live_manifest_versions"] == ["1.0.0"]

    # Case 1 (D09): Extra legacy point makes live_count > expected_count -> MUST be DRIFT, NOT SYNCED!
    _seed_legacy(vector_db, "grammar_knowledge", point_id=999)
    status_extra = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert status_extra["overall_status"] == "DRIFT"
    assert status_extra["collections_parity"]["grammar_knowledge"]["status"] == "DRIFT"
    assert status_extra["collections_parity"]["grammar_knowledge"]["extra_ids_count"] == 1

    # Remove extra point, then mutate payload text of valid ID -> count & IDs match, digest MUST catch drift!
    vector_db.delete("grammar_knowledge", points_selector=models.PointIdsList(points=[999]), wait=True)
    valid_pid = str(uuid5(NAMESPACE_URL, "gram-sv-01"))
    original_payload = dict(vector_db.retrieve("grammar_knowledge", [valid_pid])[0].payload or {})
    vector_db.upsert("grammar_knowledge", points=[models.PointStruct(
        id=valid_pid,
        vector=VECTOR,
        payload={**original_payload, "text": "MUTATED CORRUPTED PAYLOAD"},
    )], wait=True)
    status_mutated = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert status_mutated["overall_status"] == "DRIFT"
    gram_mut = status_mutated["collections_parity"]["grammar_knowledge"]
    assert gram_mut["exact_count_match"] is True
    assert gram_mut["exact_id_match"] is True
    assert gram_mut["payload_digest_match"] is False
    assert gram_mut["status"] == "DRIFT"

    # Case 2 (D09): Restore exact payload text/digest, but stamp stale kb_manifest_version -> MUST be DRIFT!
    vector_db.upsert("grammar_knowledge", points=[models.PointStruct(
        id=valid_pid,
        vector=VECTOR,
        payload={**original_payload, "kb_manifest_version": "0.9.0-stale"},
    )], wait=True)
    status_stale_ver = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert status_stale_ver["overall_status"] == "DRIFT"
    gram_ver = status_stale_ver["collections_parity"]["grammar_knowledge"]
    assert gram_ver["exact_count_match"] is True
    assert gram_ver["exact_id_match"] is True
    assert gram_ver["payload_digest_match"] is True
    assert gram_ver["manifest_version_match"] is False
    assert gram_ver["status"] == "DRIFT"


@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
def test_reingest_force_false_skips_embedding_when_already_synced_and_rollback_protects_on_mid_failure(api, corpus, vector_db, monkeypatch):
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200
    _seed_legacy(vector_db, "speaking_memory", point_id=77)

    # With force=false and 100% synced parity, embed_texts must NOT be called (D10: avoid unconditional reingest).
    with patch.object(embedding_service, "embed_texts", side_effect=AssertionError("Must skip when already synced")):
        resp_skip = api.post("/api/v1/kb/reingest?force=false", headers=ADMIN_HEADERS)
        assert resp_skip.status_code == 200
        assert resp_skip.json()["counts"] == EXPECTED_COUNTS

    # Mutate source corpus, then inject failure on the 4th collection upsert -> earlier collections roll back & speaking_memory untouched!
    _write_corpus(corpus, intro="UPDATED INTRO THAT SHOULD ROLL BACK.")
    real_upsert = vector_db.upsert
    failed_once = {"triggered": False}

    def fail_on_listening(collection_name, points, **kwargs):
        if collection_name == "listening_samples" and not failed_once["triggered"]:
            failed_once["triggered"] = True
            raise RuntimeError("Simulated mid-refresh Qdrant failure")
        return real_upsert(collection_name, points, **kwargs)

    monkeypatch.setattr(vector_db, "upsert", fail_on_listening)
    resp_fail = api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS)
    assert resp_fail.status_code == 503

    # writing_samples must have rolled back to the original intro, and speaking_memory must remain intact.
    intro_pid = str(uuid5(NAMESPACE_URL, "writing-gardens-intro"))
    pt, = vector_db.retrieve("writing_samples", [intro_pid])
    assert pt.payload["text"] == "Cities should make room for gardens."
    mem_pt, = vector_db.retrieve("speaking_memory", [77])
    assert mem_pt.payload["text"] == "Legacy reference entry"



@pytest.mark.filterwarnings("ignore:Payload indexes have no effect in the local Qdrant")
@pytest.mark.parametrize("bad_stamp", ["missing", None, "", "   ", 1, "1.0.0 ", "0.9.0"])
def test_status_detects_each_invalid_manifest_stamp_and_refresh_repairs_it(api, vector_db, bad_stamp):
    assert api.post("/api/v1/kb/reingest", headers=ADMIN_HEADERS).status_code == 200
    point_id = str(uuid5(NAMESPACE_URL, "writing-gardens-intro"))
    point_payload = dict(vector_db.retrieve("writing_samples", [point_id])[0].payload)
    # There are five writing points: four correctly versioned siblings must
    # never mask the missing/invalid stamp on this one point.
    if bad_stamp == "missing":
        point_payload.pop("kb_manifest_version")
    else:
        point_payload["kb_manifest_version"] = bad_stamp
    vector_db.upsert("writing_samples", points=[models.PointStruct(
        id=point_id, vector=VECTOR, payload=point_payload,
    )], wait=True)

    result = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert result["overall_status"] == "DRIFT"
    writing = result["collections_parity"]["writing_samples"]
    assert writing["exact_count_match"] and writing["exact_id_match"] and writing["payload_digest_match"]
    assert writing["manifest_version_match"] is False
    assert writing["manifest_version_mismatch_count"] == 1
    assert all(parity["status"] == "SYNCED" for stem, parity in result["collections_parity"].items()
               if stem != "writing_samples")

    assert api.post("/api/v1/kb/reingest?force=false", headers=ADMIN_HEADERS).status_code == 200
    restored = api.get("/api/v1/kb/status", headers=ADMIN_HEADERS).json()
    assert restored["overall_status"] == "SYNCED"
    assert restored["collections_parity"]["writing_samples"]["manifest_version_mismatch_count"] == 0
