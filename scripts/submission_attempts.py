"""Crash-safe successor intents. No network or authorization is implicit here.

The caller supplies read-only authoritative reconciliation and one dispatch
function. A committed intent is never dispatched again, even if the process
crashed before sending. This sacrifices availability rather than risk billing
an uncertain request twice. Historical marker bytes are never rewritten.
"""
from __future__ import annotations

import hashlib
import json
import math
import os
from pathlib import Path
import sqlite3
import time
from urllib.parse import quote
from uuid import UUID


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False)


def digest(value):
    return hashlib.sha256(canonical(value).encode()).hexdigest()


def _read_attempt_rows_read_only(ledger):
    uri = "file:" + quote(str(Path(ledger).resolve()), safe="/") + "?mode=ro"
    try:
        with sqlite3.connect(uri, uri=True, timeout=30) as db:
            return db.execute("SELECT attempt_id, state, job_id FROM attempts").fetchall()
    except sqlite3.Error as error:
        raise RuntimeError("A submission ledger is corrupt or unreadable; no successor permitted") from error


def assert_fresh_attempt_id(marker_path, attempt_id, *, allowed_marker_path=None, allowed_marker_hash=None, authorization=None, payload=None):
    marker_path = Path(marker_path)
    if str(UUID(attempt_id)) != attempt_id:
        raise ValueError("Canonical new attempt UUID required")
    known_jobs = set()
    candidates = [marker_path, *sorted(marker_path.parent.glob(marker_path.name + ".successor-*.json"))]
    for candidate in candidates:
        try:
            content = json.loads(candidate.read_bytes())
        except (OSError, json.JSONDecodeError) as error:
            raise RuntimeError("A submission history marker is corrupt or unreadable") from error
        if content.get("job_id"):
            known_jobs.add(str(content["job_id"]))
        ledger = Path(str(candidate) + ".attempts.sqlite3")
        if ledger.exists():
            uri = "file:" + quote(str(ledger.resolve()), safe="/") + "?mode=ro"
            try:
                with sqlite3.connect(uri, uri=True, timeout=30) as db:
                    rows = db.execute("SELECT attempt_id, state, job_id, marker_hash, authorization, payload FROM attempts").fetchall()
            except sqlite3.Error as error:
                raise RuntimeError("A submission ledger is corrupt or unreadable; no successor permitted") from error
            for prior_id, state, job_id, marker_hash, auth_json, payload_json in rows:
                exact_reentry = (str(prior_id) == attempt_id and candidate == allowed_marker_path and
                    allowed_marker_hash == marker_hash and authorization is not None and payload is not None and
                    auth_json == canonical(authorization) and payload_json == canonical(payload))
                if str(prior_id) == attempt_id and not exact_reentry:
                    raise RuntimeError("Attempt/job UUID was previously used; successor identity must be fresh")
                if job_id and not (exact_reentry and str(job_id) == attempt_id):
                    known_jobs.add(str(job_id))
    if attempt_id in known_jobs:
        raise RuntimeError("Attempt/job UUID was previously used; successor identity must be fresh")


def prepare_successor_marker(marker_path, predecessor_attempt_id):
    """Derive an immutable, exclusive predecessor reference without rewriting history."""
    marker_path = Path(marker_path)
    root_raw = marker_path.read_bytes()
    root = json.loads(root_raw)
    root_hash = hashlib.sha256(root_raw).hexdigest()
    if str(UUID(predecessor_attempt_id)) != predecessor_attempt_id:
        raise ValueError("Canonical predecessor attempt UUID required")
    matches = []
    candidates = [marker_path, *sorted(marker_path.parent.glob(marker_path.name + ".successor-*.json"))]
    for candidate in candidates:
        ledger = Path(str(candidate) + ".attempts.sqlite3")
        if not ledger.exists():
            continue
        rows = _read_attempt_rows_read_only(ledger)
        row = next((item for item in rows if item[0] == predecessor_attempt_id), None)
        if row:
            matches.append((candidate, row[1], row[2]))
    if len(matches) != 1:
        raise RuntimeError("Predecessor attempt must have exactly one durable submission ledger row")
    predecessor_marker, state, predecessor_job = matches[0]
    if state != "SUBMITTED" or not predecessor_job:
        raise RuntimeError("Only a durably SUBMITTED predecessor may have a successor")
    if predecessor_attempt_id == root.get("submission_attempt_id") and root.get("job_id") != predecessor_job:
        raise RuntimeError("Predecessor ledger identity does not match immutable root marker")
    predecessor_marker_hash = hashlib.sha256(predecessor_marker.read_bytes()).hexdigest()
    successor_marker = Path(str(marker_path) + f".successor-{predecessor_attempt_id}.json")
    body = canonical({"status": "PREDECESSOR_REFERENCE", "job_id": predecessor_job,
        "predecessor_attempt_id": predecessor_attempt_id, "ancestor_marker_sha256": root_hash,
        "predecessor_marker_sha256": predecessor_marker_hash}).encode("utf-8") + b"\n"
    try:
        fd = os.open(successor_marker, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    except FileExistsError:
        if successor_marker.read_bytes() != body:
            raise RuntimeError("Immutable predecessor reference differs from the existing chain marker")
    else:
        try:
            with os.fdopen(fd, "wb") as stream:
                stream.write(body)
                stream.flush()
                os.fsync(stream.fileno())
            directory = os.open(successor_marker.parent, os.O_RDONLY | os.O_DIRECTORY)
            try:
                os.fsync(directory)
            finally:
                os.close(directory)
        except BaseException:
            raise
    return successor_marker, hashlib.sha256(body).hexdigest(), predecessor_marker_hash


def submit_successor_intent(marker_path, attempt_id, authorization, payload, source_sha, reconcile, send, predecessor_attempt_id=None):
    marker_path = Path(marker_path)
    if str(UUID(attempt_id)) != attempt_id:
        raise ValueError("Canonical new attempt UUID required")
    if predecessor_attempt_id is not None and attempt_id == predecessor_attempt_id:
        raise RuntimeError("Attempt/job UUID was previously used; successor identity must be fresh")
    ancestor_hash = hashlib.sha256(marker_path.read_bytes()).hexdigest()
    if predecessor_attempt_id is not None:
        marker_path, derived_marker_hash, predecessor_marker_hash = prepare_successor_marker(marker_path, predecessor_attempt_id)
        if (authorization.get("ancestor_marker_sha256") != ancestor_hash or
            authorization.get("predecessor_marker_sha256") != predecessor_marker_hash or
            authorization.get("historical_marker_sha256") != derived_marker_hash):
            raise RuntimeError("Authorization does not bind the immutable predecessor chain marker")
    target_marker_hash = hashlib.sha256(marker_path.read_bytes()).hexdigest()
    root_marker_path = (marker_path if predecessor_attempt_id is None else
        Path(str(marker_path).removesuffix(f".successor-{predecessor_attempt_id}.json")))
    assert_fresh_attempt_id(root_marker_path, attempt_id, allowed_marker_path=marker_path,
        allowed_marker_hash=target_marker_hash, authorization=authorization, payload=payload)
    raw = marker_path.read_bytes()  # missing/corrupt history is NOT permission
    marker_hash = hashlib.sha256(raw).hexdigest()
    marker = json.loads(raw)
    if str(UUID(attempt_id)) != attempt_id:
        raise ValueError("Canonical new attempt UUID required")
    now = time.time()
    if (authorization.get("action") != "SUBMIT_SUCCESSOR" or not authorization.get("authorized_by") or
        authorization.get("attempt_id") != attempt_id or authorization.get("historical_marker_sha256") != marker_hash or
        authorization.get("payload_sha256") != digest(payload) or authorization.get("source_sha") != source_sha or
        authorization.get("policy_id") != "acceptance_5_4_4_v1" or payload.get("acceptancePolicy") != "acceptance_5_4_4_v1" or
        authorization.get("execution_profile_id") != "quality_first_13q_v1" or payload.get("executionProfile") != "quality_first_13q_v1" or
        (predecessor_attempt_id is not None and authorization.get("predecessor_attempt_id") != predecessor_attempt_id) or
        (predecessor_attempt_id is None and authorization.get("predecessor_attempt_id") is not None) or
        not isinstance(authorization.get("expires_at"), (float, int)) or not now < authorization["expires_at"] < now + 86400):
        raise RuntimeError("Explicit unexpired authorization bound to this attempt, history, payload and source is required")
    if not marker.get("job_id"):
        raise RuntimeError("Uncertain predecessor identity requires authoritative reconciliation; no successor permitted")

    ledger = Path(str(marker_path) + ".attempts.sqlite3")
    with sqlite3.connect(ledger, timeout=30, isolation_level=None) as db:
        db.execute("PRAGMA synchronous=FULL")
        db.execute("CREATE TABLE IF NOT EXISTS attempts (attempt_id TEXT PRIMARY KEY, marker_hash TEXT UNIQUE NOT NULL, authorization TEXT NOT NULL, payload TEXT NOT NULL, proof TEXT NOT NULL, state TEXT NOT NULL, job_id TEXT, created REAL NOT NULL)")
        db.execute("CREATE TABLE IF NOT EXISTS audit (seq INTEGER PRIMARY KEY AUTOINCREMENT, attempt_id TEXT NOT NULL, event TEXT NOT NULL, evidence TEXT NOT NULL, at REAL NOT NULL)")
        # Directory entry durability matters on the first intent, not only SQLite pages.
        directory = os.open(ledger.parent, os.O_RDONLY | os.O_DIRECTORY)
        try:
            os.fsync(directory)
        finally:
            os.close(directory)
        db.execute("BEGIN IMMEDIATE")
        try:
            if marker_path.read_bytes() != raw:
                raise RuntimeError("Historical marker changed while authorizing successor")
            existing = db.execute("SELECT attempt_id, authorization, payload, state, job_id FROM attempts WHERE marker_hash=? OR attempt_id=?", (marker_hash, attempt_id)).fetchone()
            if existing:
                if existing[:3] != (attempt_id, canonical(authorization), canonical(payload)):
                    raise RuntimeError("A successor already owns this historical intent or attempt identity")
                if existing[3] == "SUBMITTED" and existing[4]:
                    db.execute("COMMIT")
                    return existing[4]
                raise RuntimeError("Submission intent is unresolved; reconcile it, never redispatch or create a successor")
            proof = reconcile(marker["job_id"])
            required = ("job_epoch", "run_epoch", "job_cancel_version", "run_cancel_version", "unresolved_operations",
                "job_lease_owner", "run_lease_owner", "job_lease_until", "run_lease_until")
            if not isinstance(proof, dict) or any(k not in proof for k in required):
                raise RuntimeError("Incomplete authoritative terminal reconciliation")
            expected = {"Failed": "FAILED", "Cancelled": "CANCELLED", "NeedsSources": "NEEDS_SOURCES"}
            if (str(proof.get("job_id")) != marker["job_id"] or proof.get("job_status") not in expected or
                proof.get("run_status") != expected[proof["job_status"]] or
                type(proof["unresolved_operations"]) is not int or proof["unresolved_operations"] != 0 or
                any(type(proof[k]) is not int or proof[k] < 1 for k in ("job_epoch", "run_epoch")) or
                proof["job_epoch"] != proof["run_epoch"] or
                any(type(proof[k]) is not int or proof[k] < 0 for k in ("job_cancel_version", "run_cancel_version")) or
                proof["job_cancel_version"] != proof["run_cancel_version"] or
                proof["job_lease_owner"] is not None or proof["run_lease_owner"] is not None or
                any(v is not None and (not isinstance(v, (int, float)) or not math.isfinite(v) or v >= now) for v in (proof["job_lease_until"], proof["run_lease_until"]))):
                raise RuntimeError("Predecessor is not provably terminal with reconciled operations and matching fences")
            db.execute("INSERT INTO attempts VALUES (?, ?, ?, ?, ?, 'INTENT', NULL, ?)",
                (attempt_id, marker_hash, canonical(authorization), canonical(payload), canonical(proof), now))
            db.execute("INSERT INTO audit(attempt_id,event,evidence,at) VALUES (?, 'INTENT', ?, ?)",
                (attempt_id, canonical({"authorization_sha256": digest(authorization), "proof_sha256": digest(proof), "marker_sha256": marker_hash}), now))
            db.execute("COMMIT")
        except BaseException:
            if db.in_transaction:
                db.execute("ROLLBACK")
            raise
        try:
            job_id = send(payload, attempt_id)
            if not isinstance(job_id, str) or not job_id:
                raise RuntimeError("Missing authoritative submitted job identity")
        except Exception as error:
            db.execute("BEGIN IMMEDIATE")
            db.execute("UPDATE attempts SET state='UNCERTAIN' WHERE attempt_id=? AND state='INTENT'", (attempt_id,))
            db.execute("INSERT INTO audit(attempt_id,event,evidence,at) VALUES (?, 'UNCERTAIN', ?, ?)", (attempt_id, canonical({"error": str(error)}), time.time()))
            db.execute("COMMIT")
            raise
        db.execute("BEGIN IMMEDIATE")
        db.execute("UPDATE attempts SET state='SUBMITTED', job_id=? WHERE attempt_id=? AND state='INTENT'", (job_id, attempt_id))
        db.execute("INSERT INTO audit(attempt_id,event,evidence,at) VALUES (?, 'SUBMITTED', ?, ?)", (attempt_id, canonical({"job_id": job_id}), time.time()))
        db.execute("COMMIT")
        return job_id
