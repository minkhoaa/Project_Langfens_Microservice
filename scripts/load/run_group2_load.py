#!/usr/bin/env python3
"""Controlled local load & latency benchmark for Group 2 (B07) + E2E correlation trace capture (B03).

Runs strictly against isolated loopback servers with zero paid LLM calls and zero mutations
to shared databases. Captures host hardware specs, git commit, concurrency, RPS/throughput,
P50/P95/P99 latency, error rate, and durable async queue wait times across:
  1. AI Service FastAPI loopback (/api/ready, /api/v1/kb/status, /api/v1/writing/grade stubbed LLM)
  2. Generation Harness Node HTTP loopback (/ready, /config)
  3. .NET Exam/Attempt grading, Writing durable job worker (with queue wait), & Pronunciation dispatch
     (via opt-in isolated TestServer/InMemory benchmark harness)

Outputs:
  - research/eval-reports/group2_load_report.json
  - research/eval-reports/group2_trace_example.json
"""
from __future__ import annotations

import asyncio
import json
import math
import os
import platform
import socket
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

import httpx

ROOT = Path(__file__).resolve().parents[2]
REPORT_DIR = ROOT / "research" / "eval-reports"
REPORT_DIR.mkdir(parents=True, exist_ok=True)


def _free_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        return int(s.getsockname()[1])


def _percentile(sorted_vals: list[float], p: float) -> float:
    if not sorted_vals:
        return 0.0
    k = (len(sorted_vals) - 1) * (p / 100.0)
    f = math.floor(k)
    c = math.ceil(k)
    if f == c:
        return round(sorted_vals[int(k)], 2)
    return round(sorted_vals[f] * (c - k) + sorted_vals[c] * (k - f), 2)


def _machine_specs() -> dict:
    cpu_model = platform.processor() or "unknown"
    try:
        for line in Path("/proc/cpuinfo").read_text(encoding="utf-8", errors="ignore").splitlines():
            if line.lower().startswith("model name"):
                cpu_model = line.split(":", 1)[1].strip()
                break
    except OSError:
        pass
    mem_gb = None
    try:
        for line in Path("/proc/meminfo").read_text(encoding="utf-8", errors="ignore").splitlines():
            if line.startswith("MemTotal:"):
                kb = int(line.split()[1])
                mem_gb = round(kb / (1024 * 1024), 2)
                break
    except OSError:
        pass
    commit = "unknown"
    try:
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    except Exception:
        pass
    return {
        "os": platform.platform(),
        "kernel": platform.release(),
        "arch": platform.machine(),
        "cpu_model": cpu_model,
        "cpu_cores_logical": os.cpu_count(),
        "ram_gb": mem_gb,
        "python_version": platform.python_version(),
        "git_commit": commit,
        "timestamp_utc": datetime.now(timezone.utc).isoformat(),
    }


async def _run_http_load(
    name: str,
    url: str,
    *,
    method: str = "GET",
    headers: dict | None = None,
    json_body: dict | None = None,
    concurrency_levels: tuple[int, ...] = (1, 5, 10, 20),
    requests_per_level: int = 40,
) -> dict:
    levels = []
    for conc in concurrency_levels:
        sem = asyncio.Semaphore(conc)
        latencies: list[float] = []
        errors = 0
        statuses: dict[str, int] = {}

        async with httpx.AsyncClient(timeout=15.0) as client:
            async def one_req(i: int):
                nonlocal errors
                req_headers = dict(headers or {})
                req_headers["X-Correlation-Id"] = f"load-{name}-c{conc}-{i}"
                async with sem:
                    t0 = time.perf_counter()
                    try:
                        resp = await client.request(method, url, headers=req_headers, json=json_body)
                        dt_ms = (time.perf_counter() - t0) * 1000.0
                        latencies.append(dt_ms)
                        k = str(resp.status_code)
                        statuses[k] = statuses.get(k, 0) + 1
                        if resp.status_code >= 400:
                            errors += 1
                    except Exception:
                        dt_ms = (time.perf_counter() - t0) * 1000.0
                        latencies.append(dt_ms)
                        errors += 1
                        statuses["exception"] = statuses.get("exception", 0) + 1

            t_wall0 = time.perf_counter()
            await asyncio.gather(*(one_req(i) for i in range(requests_per_level)))
            wall_s = max(1e-6, time.perf_counter() - t_wall0)

        latencies.sort()
        levels.append({
            "concurrency": conc,
            "total_requests": requests_per_level,
            "wall_seconds": round(wall_s, 3),
            "rps": round(requests_per_level / wall_s, 2),
            "error_count": errors,
            "error_rate_pct": round((errors / max(1, requests_per_level)) * 100.0, 2),
            "p50_ms": _percentile(latencies, 50),
            "p95_ms": _percentile(latencies, 95),
            "p99_ms": _percentile(latencies, 99),
            "max_ms": round(max(latencies) if latencies else 0.0, 2),
            "status_codes": statuses,
        })
    return {"workload": name, "method": method, "url": url, "levels": levels}


def _start_ai_loopback(port: int) -> subprocess.Popen:
    """Start isolated loopback ai-service with in-memory Qdrant & stubbed zero-cost LLM grader."""
    ai_py = ROOT / "services" / "ai-service" / ".venv" / "bin" / "python"
    bootstrap = f"""
import os, asyncio
os.environ["AI_SERVICE_ENV_FILE"] = "/dev/null"
os.environ["DISABLE_INGESTION_ON_STARTUP"] = "true"
os.environ["REQUIRE_GATEWAY_AUTH"] = "false"
os.environ["RATE_LIMIT_ENABLED"] = "false"
os.environ["REDIS_HOST"] = "localhost"
os.environ["KB_ADMIN_KEY"] = "load-bench-kb-key"
import uvicorn
from qdrant_client import QdrantClient
from app.main import app
from app.services import qdrant_factory, grade_service, per_criterion_rag

qdrant = QdrantClient(":memory:")
qdrant_factory._client = qdrant

async def _stub_est(_req):
    return 6.5, {{"estimator": "load_stub"}}

async def _stub_rag(*_a, **_kw):
    return {{"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}}

async def _stub_llm(**_kw):
    await asyncio.sleep(0.015)
    return {{
        "ob": 6.5,
        "ta": {{"b": 6.5, "c": "Clear position.", "evidence_ids": []}},
        "cc": {{"b": 6.5, "c": "Coherent flow.", "evidence_ids": []}},
        "lr": {{"b": 6.5, "c": "Adequate lexis.", "evidence_ids": []}},
        "gr": {{"b": 6.5, "c": "Accurate grammar.", "evidence_ids": []}},
        "s": ["Develop supporting examples."],
        "p": "Improved paragraph sample.",
    }}

grade_service._estimate_band_with_llm = _stub_est
per_criterion_rag.retrieve = _stub_rag
grade_service.llm_service.generate = _stub_llm

uvicorn.run(app, host="127.0.0.1", port={port}, log_level="warning")
"""
    return subprocess.Popen(
        [str(ai_py), "-c", bootstrap],
        cwd=ROOT / "services" / "ai-service",
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        text=True,
    )


def _start_gen_loopback(port: int) -> subprocess.Popen:
    script = f"""
import {{ createServer }} from "./src/server/server.mjs";
const {{ server }} = createServer({{ mockMode: true }});
server.listen({port}, "127.0.0.1");
"""
    return subprocess.Popen(
        ["node", "--input-type=module", "-e", script],
        cwd=ROOT / "services" / "generation-harness",
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        text=True,
    )


async def _wait_http(url: str, timeout_s: float = 15.0) -> None:
    deadline = time.perf_counter() + timeout_s
    async with httpx.AsyncClient(timeout=2.0) as client:
        while time.perf_counter() < deadline:
            try:
                r = await client.get(url)
                if r.status_code < 500:
                    return
            except Exception:
                pass
            await asyncio.sleep(0.2)
    raise RuntimeError(f"Loopback server did not become ready at {url}")


async def _capture_e2e_trace(ai_port: int, gen_port: int) -> dict:
    """B03: Capture a live correlated multi-service trace with shared X-Correlation-Id and W3C traceparent."""
    corr_id = "corr-group2-b03-e2e-20261224"
    trace_id = "4bf92f3577b34da6a3ce929d0e0e4736"
    parent_span = "00f067aa0ba902b7"
    traceparent = f"00-{trace_id}-{parent_span}-01"
    headers = {"X-Correlation-Id": corr_id, "traceparent": traceparent}
    spans = []

    async with httpx.AsyncClient(timeout=10.0) as client:
        for service, url in [
            ("ai-service:/api/ready", f"http://127.0.0.1:{ai_port}/api/ready"),
            ("ai-service:/api/v1/writing/grade", f"http://127.0.0.1:{ai_port}/api/v1/writing/grade"),
            ("generation-harness:/ready", f"http://127.0.0.1:{gen_port}/ready"),
        ]:
            t0 = time.perf_counter()
            if "writing/grade" in url:
                resp = await client.post(
                    url,
                    headers=headers,
                    json={
                        "task": "Discuss remote work.",
                        "answer": "Remote work improves flexibility. " * 45,
                        "word_count": 270,
                        "task_type": "TASK_2",
                    },
                )
            else:
                resp = await client.get(url, headers=headers)
            dt_ms = round((time.perf_counter() - t0) * 1000.0, 2)
            spans.append({
                "hop": service,
                "http_status": resp.status_code,
                "duration_ms": dt_ms,
                "sent_correlation_id": corr_id,
                "echoed_correlation_id": resp.headers.get("x-correlation-id"),
                "sent_trace_id": trace_id,
                "echoed_trace_id": resp.headers.get("x-trace-id"),
                "correlation_matched": resp.headers.get("x-correlation-id") == corr_id,
            })

    return {
        "captured_at_utc": datetime.now(timezone.utc).isoformat(),
        "correlation_id": corr_id,
        "w3c_trace_id": trace_id,
        "traceparent": traceparent,
        "all_hops_correlated": all(s["correlation_matched"] for s in spans),
        "dotnet_gateway_and_masstransit_verified_by": [
            "gateway/api-gateway.Tests/TracingAndReadinessTests.cs::Gateway_PropagatesCorrelationId_AndEchoesTraceHeaders",
            "services/_shared/Shared.ServiceDefaults/Extensions.cs (AddSource(\"MassTransit\") + CorrelationIdDelegatingHandler)",
        ],
        "spans": spans,
        "all_trace_ids_matched": all(s["echoed_trace_id"] == trace_id for s in spans),
    }


def _run_dotnet_benchmarks() -> list[dict]:
    """Run controlled in-process .NET concurrency benchmarks for Exam/Attempt, Writing, & Pronunciation."""
    specs = [
        (
            "LANGFENS_ATTEMPT_LOAD_OUT",
            REPORT_DIR / "_attempt_load_tmp.json",
            "services/attempt-service.Tests/attempt-service.Tests.csproj",
            "FullyQualifiedName~Group2ExamAttemptLoadBenchmark",
        ),
        (
            "LANGFENS_LOAD_BENCHMARK_OUT",
            REPORT_DIR / "_writing_load_tmp.json",
            "services/writing-service.Tests/writing-service.Tests.csproj",
            "FullyQualifiedName~Group2LoadBenchmark",
        ),
        (
            "LANGFENS_PRON_LOAD_OUT",
            REPORT_DIR / "_pron_load_tmp.json",
            "services/speaking-service.Tests/speaking-service.Tests.csproj",
            "FullyQualifiedName~Group2PronunciationLoadBenchmark",
        ),
    ]
    results: list[dict] = []
    for env_key, out_file, proj, filt in specs:
        if out_file.exists():
            out_file.unlink()
        env = dict(os.environ)
        env[env_key] = str(out_file)
        proc = subprocess.run(
            ["dotnet", "test", proj, "--filter", filt, "--no-restore", "--verbosity", "minimal"],
            cwd=ROOT,
            env=env,
            capture_output=True,
            text=True,
            timeout=120,
        )
        if proc.returncode == 0 and out_file.is_file():
            results.append(json.loads(out_file.read_text(encoding="utf-8")))
            out_file.unlink(missing_ok=True)
        else:
            results.append({"project": proj, "error": (proc.stderr or proc.stdout)[-400:]})
    return results


async def main() -> None:
    ai_port = _free_port()
    gen_port = _free_port()
    ai_proc = _start_ai_loopback(ai_port)
    gen_proc = _start_gen_loopback(gen_port)
    try:
        await _wait_http(f"http://127.0.0.1:{ai_port}/api/health")
        await _wait_http(f"http://127.0.0.1:{gen_port}/health")

        trace_doc = await _capture_e2e_trace(ai_port, gen_port)
        (REPORT_DIR / "group2_trace_example.json").write_text(
            json.dumps(trace_doc, indent=2), encoding="utf-8"
        )

        workloads = [
            await _run_http_load(
                "ai_readiness_probe",
                f"http://127.0.0.1:{ai_port}/api/ready",
                concurrency_levels=(1, 5, 10, 20),
                requests_per_level=40,
            ),
            await _run_http_load(
                "ai_writing_grade_stubbed_llm",
                f"http://127.0.0.1:{ai_port}/api/v1/writing/grade",
                method="POST",
                json_body={
                    "task": "Discuss the advantages and disadvantages of remote work.",
                    "answer": "Remote work improves flexibility and lowers commuting emissions. " * 40,
                    "word_count": 280,
                    "task_type": "TASK_2",
                },
                concurrency_levels=(1, 5, 10, 20),
                requests_per_level=40,
            ),
            await _run_http_load(
                "generation_harness_readiness",
                f"http://127.0.0.1:{gen_port}/ready",
                concurrency_levels=(1, 5, 10, 20),
                requests_per_level=40,
            ),
        ]
    finally:
        for p in (ai_proc, gen_proc):
            p.terminate()
            try:
                p.wait(timeout=5)
            except subprocess.TimeoutExpired:
                p.kill()

    dotnet_bench = _run_dotnet_benchmarks()
    report = {
        "benchmark_id": "group2_b07_controlled_load_test",
        "scope_note": (
            "Controlled isolated loopback load test (zero paid external LLM calls, zero shared DB mutation). "
            "Measures local concurrency, RPS, P50/P95/P99 latency, error rate, and durable async queue wait."
        ),
        "machine": _machine_specs(),
        "http_workloads": workloads,
        "dotnet_inprocess_workloads": dotnet_bench,
    }
    out_path = REPORT_DIR / "group2_load_report.json"
    out_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"Wrote {out_path} and {REPORT_DIR / 'group2_trace_example.json'}")


if __name__ == "__main__":
    asyncio.run(main())
