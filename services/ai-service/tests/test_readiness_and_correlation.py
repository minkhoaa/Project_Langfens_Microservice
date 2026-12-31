"""Tests for B03 (Correlation ID / W3C traceparent propagation) and B04 (Honest /api/ready & /api/healthz 503)."""
from __future__ import annotations

from contextlib import closing
from types import SimpleNamespace

from fastapi.testclient import TestClient
from httpx import ConnectError, MockTransport
from qdrant_client import QdrantClient

from app.main import app
from app.services import qdrant_factory


def test_ready_and_healthz_return_200_when_qdrant_healthy_and_503_when_down(monkeypatch):
    client = TestClient(app)

    # Healthy in-memory Qdrant
    with closing(QdrantClient(":memory:")) as healthy_qdrant:
        monkeypatch.setattr(qdrant_factory, "_client", healthy_qdrant)
        r_ready = client.get("/api/ready")
        assert r_ready.status_code == 200
        body = r_ready.json()
        assert body["ready"] is True
        assert body["status"] == "ready"
        assert body["checks"]["qdrant"]["status"] == "ok"

        r_hz = client.get("/api/healthz")
        assert r_hz.status_code == 200
        assert r_hz.json()["status"] == "ok"

    # Offline Qdrant -> MUST return HTTP 503 (never false 200!)
    def unavailable(request):
        raise ConnectError("Simulated Qdrant outage", request=request)

    offline = QdrantClient(url="http://qdrant.test:6333", transport=MockTransport(unavailable), check_compatibility=False)
    with closing(offline):
        monkeypatch.setattr(qdrant_factory, "_client", offline)
        r_ready_down = client.get("/api/ready")
        assert r_ready_down.status_code == 503
        body_down = r_ready_down.json()
        assert body_down["ready"] is False
        assert body_down["status"] == "not_ready"
        assert body_down["checks"]["qdrant"]["status"] == "unavailable"

        r_hz_down = client.get("/api/healthz")
        assert r_hz_down.status_code == 503
        assert r_hz_down.json()["status"] == "degraded"
        assert r_hz_down.json()["qdrant"] == "unavailable"


def test_correlation_id_and_w3c_traceparent_propagated_and_echoed():
    client = TestClient(app)
    trace_id = "4bf92f3577b34da6a3ce929d0e0e4736"
    corr_id = "corr-group2-e2e-trace-001"
    resp = client.get(
        "/api/health",
        headers={
            "X-Correlation-Id": corr_id,
            "traceparent": f"00-{trace_id}-00f067aa0ba902b7-01",
        },
    )
    assert resp.status_code == 200
    assert resp.headers.get("X-Correlation-Id") == corr_id
    assert resp.headers.get("X-Trace-Id") == trace_id
