# Project_Langfens_Microservice

> Distributed IELTS platform — 13 .NET 10/FastAPI/Node services with RabbitMQ outbox and Qdrant RAG

[![CI](https://img.shields.io/github/actions/workflow/status/minkhoaa/Project_Langfens_Microservice/ci-cd.yaml?branch=generation-harness&style=flat-square&label=ci&color=18181B)](https://github.com/minkhoaa/Project_Langfens_Microservice/actions/workflows/ci-cd.yaml)

## Problem & Scope

Langfens pairs deterministic IELTS exam delivery and grading with criterion-scoped AI essay evaluation, grammar explanation, offline phoneme-level pronunciation diagnostics (RQ1), and contract-verified exam generation (RQ2). Built by a two-developer undergraduate thesis team (`KLTN0127`, UIT–VNUHCM), Tu Minh Khoa authored ~97.7% of commits (`1,056 / 1,081` across all refs; `533 / 546` on `generation-harness`) and owns all 10 .NET 10 services, `_shared` libraries, YARP gateway, Aspire `AppHost`, Docker Compose, CI/CD, Node/TypeScript `generation-harness`, RQ1 ENS3 integration, RAG/Writing/Grammar pipelines, and evaluation suites; collaborator (`julynguyen247`) contributed early speaking roleplay scenarios, `qwen_service.py`, `models/qwen25-lora/`, `models/pronunciation-scorer-v2/`, and early fixes through June 2026. Active development lives on `generation-harness` (`master` is 212 commits diverged from an earlier September 2026 merge-base), while the Next.js frontend is maintained separately in `langfens-fe-app`.

## Architecture

```mermaid
flowchart LR
    Client["Client / Next.js FE"] -->|"HTTPS / WS"| Gateway["gateway/api-gateway (YARP)"]

    Gateway --> Auth["auth-service (.NET 10)"]
    Gateway --> Exam["exam-service (HTTP + gRPC)"]
    Gateway --> Attempt["attempt-service (Graders)"]
    Gateway --> Writing["writing-service (CircuitBreaker)"]
    Gateway --> Speaking["speaking-service (Whisper.net)"]
    Gateway --> Dict["dictionary-service (pg_trgm)"]
    Gateway --> Vocab["vocabulary-service (SM-2)"]
    Gateway --> Course["course-service"]
    Gateway --> Game["gamification-service"]
    Gateway --> AI["ai-service (Python FastAPI)"]
    Gateway --> Harness["generation-harness (Node 24)"]

    Attempt <-->|"gRPC + X-Internal-Key"| Exam
    Writing <-->|"EF Outbox + RabbitMQ"| Attempt
    Speaking <-->|"EF Outbox + RabbitMQ"| Attempt
    Vocab -->|"EF Outbox"| Game
    Auth -->|"RabbitMQ"| Email["email-service (SMTP)"]

    Writing --> AI
    Speaking --> AI
    Speaking --> MinIO["MinIO S3 (24h TTL)"]
    AI --> Qdrant["Qdrant (5 Collections)"]
    AI --> Ollama["Ollama (bge-m3)"]
    AI --> Groq["Groq (gpt-oss-20b / 120b)"]
    AI --> Redis["Redis 7.4"]
    Auth --> Redis
```

The platform runs **13 runtime components** (`api-gateway`, 10 ASP.NET Core 10.0 microservices, Python 3.12 FastAPI `ai-service`, and Node 24 TypeScript `generation-harness`) backed by **9 PostgreSQL databases** (`email-service` is stateless). See [ARCHITECTURE.md](./ARCHITECTURE.md) for component boundaries, data flows, and ADRs, and [research/CHECKPOINT.md](./research/CHECKPOINT.md) for frozen RQ1/RQ2 handoff notes.

## Verified Metrics & Benchmarks

| Metric / Check | Result | Scope & Conditions | Reproduce |
|---|---|---|---|
| **.NET Solution & Unit Tests** | **447 passed**, 2 skipped, 0 failed | Offline Release build (`0` errors) + `attempt-service.Tests` (`370/370`), `speaking-service.Tests` (`65/65`, 2 real-model tests skipped), `api-gateway.Tests` (`7/7`), `platform-security.Tests` (`5/5`) on .NET SDK 11.0.100 targeting `net10.0` | `dotnet build Project_Langfens_Microservice.sln -c Release && dotnet test services/attempt-service.Tests/attempt-service.Tests.csproj -c Release` |
| **`ai-service` Offline Pytest** | **337 passed**, 2 skipped, 12 deselected | Python 3.12 CPU env, `DISABLE_INGESTION_ON_STARTUP=true`, `ENVIRONMENT=test`; excludes `@pytest.mark.live` | `cd services/ai-service && DISABLE_INGESTION_ON_STARTUP=true ENVIRONMENT=test .venv/bin/python -m pytest -m "not live"` |
| **Red-Team & Privacy Gate** | **20/20 passed** (18.99s) | Offline FastAPI `TestClient`: 5 prompt-injection, 5 IDOR/exam-lock, 5 fail-closed OOS, 5 GDPR/memory-wipe cases | `DISABLE_INGESTION_ON_STARTUP=true services/ai-service/.venv/bin/python -m pytest scripts/e2e/test_va_redteam_and_privacy.py -v` |
| **`generation-harness` Offline Suite** | **3,544 passed**, 13 skipped, **0 tsc errors** | `GENERATION_HARNESS_OFFLINE=1`, Node v24.21.0; includes `259/259` `.generation/{reading,grammar,verifier}` contract/gate tests + `18/18` RQ2 verifier suite (`120/120` cases, `F1 = 1.000` in `159.78 ms` on i5-12450H / 31 GiB RAM) | `cd services/generation-harness && GENERATION_HARNESS_OFFLINE=1 npm run build && npm run typecheck && GENERATION_HARNESS_OFFLINE=1 npm test` |
| **Isolated Stack Integration (`QA-01`)** | **91/91 passed** | Local loopback stack across 5 scenarios: Reading `37/37`, Grammar `21/21`, Roleplay `24/24`, Curated KB `5/5` (`132` Qdrant points), Qdrant outage `4/4` fail-closed (`kb_unavailable`) | See [QA01_INTEGRATION_REPORT.md](./research/eval-reports/QA01_INTEGRATION_REPORT.md) |
| **Criterion-Scoped RAG** | **R@5 90.0%**, MRR@5 `0.743`, OOS **8/8 (100%)** | Live (`28` queries, Ollama `bge-m3` + Groq `openai/gpt-oss-20b`): R@1 `65.0%`, R@3 `85.0%`; Writing R@1/3/5 `100.0%`; `min_grammar_rag_score = 0.43`; simulated Qdrant outage `kb_unavailable` | See [RAG_EVAL_REPORT.md](./research/eval-reports/RAG_EVAL_REPORT.md) |
| **Writing Task 2 Grader** | **MAE 1.40**, **20/20** completion | Live (`20` golden essays): within `±0.5` band `35.00% (7/20)`, within `±1.0` band `60.00% (12/20)`, `P50 7,617.88 ms`, `P95 43,029.93 ms`, `272/272 (100%)` citation resolution | See [WRITING_EVAL_REPORT.md](./research/eval-reports/WRITING_EVAL_REPORT.md) |
| **Grammar Detection & GEE** | Clean FP **0.0% (0/8)**, **F0.5 32.4%** | Live (`36` cases): `27/27 (100%)` grounded explanations; strict character-offset+text exact match micro P `33.3%` / R `29.0%` (Subject-verb F0.5 `73.5%`, Tense `50.0%`) | See [GRAMMAR_EVAL_REPORT.md](./research/eval-reports/GRAMMAR_EVAL_REPORT.md) |
| **Whisper STT Baseline** | **WER 13.18%**, **CER 6.39%** | `faster-whisper:base` CPU `int8`, `beam_size=5`, `vad_filter=True` across `100` L2-English utterances (`971` ref words): `P50 690.85 ms`, `P95 779.93 ms` | See [WHISPER_WER_REPORT.md](./research/eval-reports/WHISPER_WER_REPORT.md) |
| **RQ1 Acoustic MDD (`ENS3`)** | **66.24%** Held-6 / **69.02%** EpaDB strict F1 | Frozen `S0_clean_ens3_o5_o4` (`clean_11`, `test_sealed_opened: false`): `64.83%` spontaneous Held-6, `92.23%` TIMIT control; GTX 1650 `P50 155.8 ms` / CPU `P50 1,791.1 ms`; WAV replay parity `491/491` targets, `506/506` gaps | See [BUNDLE_CARD.json](./research/pronunciation-rq1/evidence/BUNDLE_CARD.json) & [DEPLOY_VERIFICATION.json](./research/pronunciation-rq1/evidence/DEPLOY_VERIFICATION.json) |
| **RQ2 Multi-Agent Generation** | Verifier **120/120 (`F1 = 1.000`)**; Arm C **54/60 (90.0%)** | Live (`60` reqs x 3 arms = `180` jobs, `openai-codex/gpt-6-luna`, `$1.94`): Arm A `27/60 (45.0%)`, Arm B `25/60 (41.7%)`. Reading A/B `0/30` ran `--no-extensions` without the hierarchy schema; Grammar B reached `30/30` on syntax-repair re-run | See [RQ2_BENCHMARK_REPORT.md](./services/generation-harness/benchmarks/RQ2_BENCHMARK_REPORT.md) & [RQ2_MAIN_LIVE_REPORT.md](./services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md) |

## Quick Start

**Prerequisites:** .NET 10+ SDK, Python 3.12 (`uv` or `venv`), Node.js >= 22.19 (tested on v24.21.0), and Docker (for full stack runs).

```bash
# 1. Build .NET solution and run offline .NET tests
dotnet build Project_Langfens_Microservice.sln --configuration Release
dotnet test services/attempt-service.Tests/attempt-service.Tests.csproj --configuration Release
dotnet test services/speaking-service.Tests/speaking-service.Tests.csproj --configuration Release
dotnet test gateway/api-gateway.Tests/api-gateway.Tests.csproj --configuration Release
dotnet test services/platform-security.Tests/platform-security.Tests.csproj --configuration Release

# 2. Run ai-service offline suite and red-team/privacy checks
cd services/ai-service
uv venv --python 3.12 .venv && uv pip install --python .venv/bin/python -r requirements-dev.txt
DISABLE_INGESTION_ON_STARTUP=true ENVIRONMENT=test .venv/bin/python -m pytest -m "not live"
DISABLE_INGESTION_ON_STARTUP=true .venv/bin/python -m pytest ../../scripts/e2e/test_va_redteam_and_privacy.py -v
cd ../..

# 3. Build, typecheck, and run generation-harness offline tests
cd services/generation-harness
npm ci && npm run build && npm run typecheck
GENERATION_HARNESS_OFFLINE=1 npm test
cd ../..

# 4. Run full local stack via .NET Aspire (requires Docker + deploy/envs/*.env secrets)
dotnet run --project AppHost/AppHost.csproj
```

## Known Limitations

- **Uncompleted human evaluations:** `writing_human_review.csv` (`0/20`), `grammar_gee_review.csv` (`0/27`), `rq2-blind-pack` (`0/99`), and the `EXP-6` Vietnamese speaker cohort (`0` ratings) remain unrated; `pronunciation_band.py` outputs `calibrated_ielts_band: None`.
- **Host-mounted acoustic weights:** `koel-ens3` (`~1.26 GB` `koel/model.safetensors`) is gitignored and host-mounted (`ENS3_MODEL_HOST_DIR`); clean clones require provisioning those weights to run live ENS3 pronunciation inference.
- **External LLM & embedding dependencies:** `use_local_lora` defaults to `False` (`models/qwen25-lora/` is mounted only in `deploy/compose.local.yaml`); production grading relies on Groq (`openai/gpt-oss-20b` / `120b`) and an active Ollama instance serving `bge-m3`.
- **Branch divergence & latency:** `master` (`2a41286e`) is 212 commits diverged from `generation-harness` (`2e00001`); live Writing Task 2 `P95` latency (`43,029.93 ms`) and strict exact-offset Grammar `F0.5` (`32.4%`) reflect multi-criterion LLM latency and single-reference exact-span strictness.
