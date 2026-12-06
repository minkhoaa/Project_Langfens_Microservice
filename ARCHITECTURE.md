# Architecture & Design Decisions — Project_Langfens_Microservice

## 1. System Topology

Langfens comprises **13 runtime components** (`gateway/api-gateway`, 10 ASP.NET Core 10.0 microservices, Python 3.12 FastAPI `ai-service`, and Node 24 TypeScript `generation-harness`) backed by **9 isolated PostgreSQL databases**, RabbitMQ (MassTransit + EF Core Outbox), Redis 7.4, Qdrant, MinIO, Ollama (`bge-m3`), and an OpenTelemetry Collector. Local orchestration uses .NET Aspire 13.3.2 (`AppHost/Program.cs`), while container deployments use three Compose topologies in `deploy/`.

```mermaid
flowchart LR
    Client["Client / Next.js FE<br/>(separate repo: langfens-fe-app)"] -->|"HTTPS / WS"| Gateway["gateway/api-gateway<br/>YARP 2.3.0 + JWKS"]

    Gateway --> Auth["services/auth-service<br/>Identity · JWKS · OTP"]
    Gateway --> Exam["services/exam-service<br/>HTTP :8080 · gRPC :8081"]
    Gateway --> Attempt["services/attempt-service<br/>Deterministic Graders"]
    Gateway --> Writing["services/writing-service<br/>Submissions · CircuitBreaker"]
    Gateway --> Speaking["services/speaking-service<br/>Whisper.net · MinIO S3"]
    Gateway --> Dict["services/dictionary-service<br/>pg_trgm GIN Search"]
    Gateway --> Vocab["services/vocabulary-service<br/>SM-2 Spaced Repetition"]
    Gateway --> Course["services/course-service<br/>Courses · Enrollments"]
    Gateway --> Game["services/gamification-service<br/>XP · Achievements"]
    Gateway -->|"X-Gateway-Internal-Secret"| AI["services/ai-service<br/>FastAPI · RAG · Groq · ENS3"]
    Gateway -->|"Admin JWT"| Harness["services/generation-harness<br/>Node 24 · RQ2 Server :5050"]

    Attempt <-->|"gRPC + X-Internal-Key"| Exam
    Attempt <-->|"RabbitMQ / MassTransit"| MQ["RabbitMQ 3"]
    Writing <-->|"EF Outbox"| MQ
    Speaking <-->|"EF Outbox"| MQ
    Vocab -->|"EF Outbox"| MQ
    Course -->|"Events"| MQ
    MQ --> Game
    MQ --> Email["services/email-service<br/>Stateless SMTP"]

    Writing -->|"HTTP + CircuitBreaker"| AI
    Speaking -->|"HTTP + X-Pronunciation-Key"| AI
    AI --> Qdrant["Qdrant Vector DB<br/>5 Collections"]
    AI --> Ollama["Ollama<br/>bge-m3 (1024-dim)"]
    AI --> Groq["Groq Cloud LLM<br/>gpt-oss-20b / 120b"]
    AI --> Redis["Redis 7.4"]
    Speaking --> MinIO["MinIO S3 (24h TTL)"]
    AI --> MinIO

    Auth --- DBAuth[("auth-db")]
    Exam --- DBExam[("exam-db")]
    Attempt --- DBAttempt[("attempt-db")]
    Writing --- DBWriting[("writing-db")]
    Speaking --- DBSpeaking[("speaking-db")]
    Dict --- DBDict[("dictionary-db")]
    Vocab --- DBVocab[("vocabulary-db")]
    Course --- DBCourse[("course-db")]
    Game --- DBGame[("gamification-db")]
```

## 2. Module Map

| Module / Path | Responsibility | Key Invariants |
|---|---|---|
| `gateway/api-gateway/` | YARP 2.3.0 reverse proxy, JWT/JWKS validation, CORS, WebSocket upgrade | Strips 6 spoofable internal/auth headers (`StrippedInboundHeaders`) on all routes; injects `X-Gateway-Internal-Secret` and `X-Authenticated-User-Id` only on AI/KB/WS routes; blocks external `/api-exams/internal/*` with `403`. |
| `services/auth-service/` | ASP.NET Core Identity, JWKS/JWT issuance, Redis OTP & sessions | Publishes `UserRegisteredSendOtp` over MassTransit; owns `auth-db` and Redis session/OTP keys. |
| `services/exam-service/` | IELTS exam authoring, draft/approve/publish provenance, HTTP + gRPC delivery | Redacts answer keys on public/attempt delivery; requires `EXAMSERVICE__INTERNAL__API__KEY` (`X-Internal-Key`) for internal HTTP/gRPC snapshots (`exam-db`). |
| `services/attempt-service/` | Attempt lifecycle, autosave, deterministic Reading/Listening graders (`Grader.cs`), placement, study plan | Consumes `writing-graded-response` and `speaking-graded-response`; enforces all-or-nothing multi-blank scoring (`AwardedPoints ∈ {0, QuestionPoints}`); owns `attempt-db`. |
| `services/writing-service/` | Writing submissions, comparative analysis, background grading worker | Keyed `CircuitBreaker` instances (`"grader"`, `"compare"`); MassTransit EF Core Outbox (`WritingDbContext`); never overwrites an existing `ComparativeAnalysisJson` (`writing-db`). |
| `services/speaking-service/` | Speaking audio upload, Whisper.net transcription, MinIO 24h object storage, pronunciation & grading jobs | `CloudinaryService.cs` retains `ICloudinaryService` for API compatibility while delegating to `SpeakingObjectStorage` (MinIO SigV4 / local fallback); `AudioDownloader` disables redirects and blocks RFC1918/link-local IPs (`speaking-db`). |
| `services/dictionary-service/` | Dictionary lookup, suggestions, bulk import | Creates `pg_trgm` GIN index `ix_dictionary_wordnorm_trgm` on `WordNorm` at startup (`Program.cs:66`); no RabbitMQ dependency (`dictionary-db`). |
| `services/vocabulary-service/` | Flashcard decks and SM-2 spaced repetition (`Sm2Scheduler.cs`) | Publishes `CardReviewedEvent` via MassTransit EF Outbox; resets failed recall (`grade < 3`) to 1-day interval (`vocabulary-db`). |
| `services/course-service/` | Courses, lessons, enrollments | Publishes course activity events over MassTransit (`course-db`). |
| `services/gamification-service/` | Event-driven XP and achievement awards | Consumes domain completion/review events from RabbitMQ (`gamification-db`). |
| `services/email-service/` | Stateless SMTP worker | Consumes `UserRegisteredSendOtp` from RabbitMQ; owns no PostgreSQL database. |
| `services/_shared/` | `Shared.Bootstrap`, `Shared.Grpc`, `Shared.PublicContracts`, `Shared.Security`, `Shared.ServiceDefaults` | Single shared source for MassTransit event contracts, proto schemas, JWT/claims parsing, and OpenTelemetry + resilience defaults. |
| `services/ai-service/` | Python 3.12 FastAPI: criterion-scoped RAG, Groq LLM grading, grammar detection, roleplay 5-layer prompt boundary, `faster-whisper` ASR, frozen Koel/ENS3 MDD | `GatewayAuthMiddleware` enforces `X-Gateway-Internal-Secret` + `X-Authenticated-User-Id` (and `X-Pronunciation-Key` >= 32 chars on pronunciation/speaking grading); ENS3 enforces SHA-256 checksums and `HF_HUB_OFFLINE=1` / `TRANSFORMERS_OFFLINE=1`. |
| `services/generation-harness/` | Node 24 TypeScript ESM workspace (`generation-ai`, `generation-agent-core`, `generation-harness-core`, `generation-subagents`), `.generation/{reading,grammar,verifier,pipelines}`, HTTP server (`scripts/server.mjs`), RQ2 benchmarks | Cross-language SHA-256 contract manifest (`sources.v1.json`) against `.NET` DTOs/graders; `evidence` mode by default on `:5050`; blind solver strips answer keys and blocks bash/network access. |
| `AppHost/` & `deploy/` | .NET Aspire 13.3.2 local orchestrator (`AppHost/Program.cs`), Docker Compose topologies (`compose.yaml`, `compose.consolidated.yaml`, `compose.local.yaml`), Nginx config, clean-room seed `MANIFEST.json` | Consolidates 9 logical DBs on 1 Postgres in `compose.consolidated.yaml` or 9 isolated `postgres:16-alpine` containers in `compose.yaml`; `compose.local.yaml` adds host port mappings and optional `models/qwen25-lora` bind mount. |
| `research/` | Frozen RQ1 ENS3 evidence (`pronunciation-rq1/evidence/BUNDLE_CARD.json`), RQ2/RAG/Writing/Grammar/Whisper evaluation reports (`eval-reports/`), and handoff checkpoint (`CHECKPOINT.md`) | Preserves negative results, confounders, and uncompleted human-eval status without post-hoc filtering. |

## 3. Architecture Decision Records (ADRs)

### ADR-001: Gateway Header Stripping & Zero-Trust Internal Service Identity
- **Context:** Downstream services (`ai-service`, `exam-service`) trust internal identity and authorization headers (`X-Authenticated-User-Id`, `X-Gateway-Internal-Secret`, `X-Internal-Key`, `X-Pronunciation-Key`). Accepting those headers from external clients or forwarding WebSocket `access_token` query parameters upstream would allow identity spoofing or JWT leakage in upstream logs.
- **Decision:** In `gateway/api-gateway/Program.cs` (`StrippedInboundHeaders`), the YARP transform unconditionally removes all six internal/auth headers on every proxied route before re-injecting `X-Authenticated-User-Id`, `X-Authenticated-User-Role`, and `X-Gateway-Internal-Secret` strictly from the validated JWT claims on `ai-api`, `ai-kb-api`, and `assistant-websocket`. External requests to `/api-exams/internal/*` are rejected with HTTP `403`, and `access_token` is stripped from upstream WebSocket query strings. On the Python side, `GatewayAuthMiddleware` (`services/ai-service/app/main.py`) validates single-value header cardinality and uses `hmac.compare_digest` for secret comparison.
- **Trade-off / Consequence:** Every direct internal service-to-service caller (e.g., `writing-service` and `speaking-service` calling `ai-service`) must hold and send `GATEWAY_INTERNAL_AUTH_SECRET` or `PRONUNCIATION_INTERNAL_KEY` (>= 32 chars). Local dev requires provisioning `deploy/envs/*.env` or `AppHost` parameters before protected endpoints respond.

### ADR-002: MassTransit EF Core Outbox, Keyed Circuit Breakers, and SSRF-Hardened Audio Ingress
- **Context:** IELTS essay grading and speaking audio evaluation take 7–45+ seconds and depend on external LLM/RAG endpoints and user-supplied or object-stored audio. Blocking HTTP request threads or publishing RabbitMQ messages outside a database transaction risks lost grading jobs or cascading thread-pool exhaustion during AI outages.
- **Decision:** `writing-service`, `speaking-service`, `attempt-service`, `vocabulary-service`, and `auth-service` decouple async grading and domain events over RabbitMQ via MassTransit with PostgreSQL EF Core Outbox (`AddEntityFrameworkOutbox<WritingDbContext>` in `services/writing-service/Program.cs`). `writing-service` isolates grader and comparison HTTP clients behind separate keyed `CircuitBreaker` state machines (`services/writing-service/Features/Helper/CircuitBreaker.cs`: 5 failures in 10s opens for 30s; 3 half-open successes close). `speaking-service` stores private 24h audio in MinIO/local storage via `SpeakingObjectStorage` (`CloudinaryService.cs` keeps the legacy interface name for backwards compatibility) and resolves audio via `AudioDownloader.cs`, which disables HTTP redirects (`AllowAutoRedirect = false`) and rejects non-HTTPS, loopback, link-local, and RFC1918 targets.
- **Trade-off / Consequence:** Eventual consistency introduces polling/status-check requirements for clients after `202 Accepted` submissions, and local disk fallback in `SpeakingObjectStorage` constrains `speaking-service` to a single replica when MinIO is not attached.

### ADR-003: Criterion-Scoped Qdrant RAG & Fail-Closed Retrieval Degradation
- **Context:** Monolithic writing prompts and ungrounded grammar explanations produced band-score drift and unsupported rules when vector search returned irrelevant chunks or when Qdrant was unavailable.
- **Decision:** `services/ai-service/app/services/per_criterion_rag.py` executes 4 parallel criterion-tuned Qdrant searches (`ta`, `cc`, `lr`, `gr` in `writing_samples`) plus a 5th `grammar_knowledge` search using Ollama `bge-m3` 1024-dimensional embeddings, bounded by `ESSAY_EXCERPT_LIMIT` and `min_grammar_rag_score = 0.43` (`services/ai-service/app/config.py`). Primary LLM inference uses Groq (`openai/gpt-oss-20b` / `120b` with multi-key rotation and balanced JSON recovery in `groq_service.py`), while local Qwen2.5-1.5B LoRA remains opt-in (`use_local_lora=False` by default, mounted only in `deploy/compose.local.yaml`). When Qdrant is unreachable or scores fall below threshold, services emit explicit `kb_unavailable` / out-of-scope refusal states with zero citations rather than fabricating grounded answers.
- **Trade-off / Consequence:** Runtime depends on an active Ollama instance with `bge-m3` pulled even when cloud LLM grading runs via Groq; P95 writing grading latency remains high (`43,029.93 ms` in the 20-essay live benchmark) due to multi-criterion LLM calls.

### ADR-004: Multi-Agent Exam Generation Harness & Cross-Language Contract Pinning (RQ2)
- **Context:** Single-pass LLM exam generation frequently violates IELTS structural constraints (duplicate distractors, answer keys exceeding word limits, answer-key leaks in student projections, or mismatches with `.NET` graders).
- **Decision:** `services/generation-harness/` isolates exam authoring as a Node 24 TypeScript ESM workspace (`generation-ai`, `generation-agent-core`, `generation-harness-core`, `generation-subagents`) supporting single-shot (Arm A), sequential self-review (Arm B), and multi-agent generation with blind solving, psychometric gates, and bounded RFC-6902 repair (`maxRepairs = 2`, Arm C). Cross-language drift between TypeScript schemas and C# DTOs/graders is policed by SHA-256 fingerprints in `services/generation-harness/.generation/reading/sources.v1.json` and `.generation/reading/test/contract.test.mjs`. The HTTP adapter (`scripts/server.mjs`) defaults to `evidence` mode (`GENERATION_HARNESS_OFFLINE=1`), preventing unapproved live LLM calls or direct DB imports.
- **Trade-off / Consequence:** Modifying `.NET` grading or exam DTOs (`Grader.cs`, `GraderHelper.cs`, `AnswerKeyBuilder.cs`, `AttemptDtos.cs`, `ProtoHelper.cs`, `AdminQuestion_Service.cs`, `AttemptService.cs`) requires re-verifying contract behavior and updating `sources.v1.json`, and multi-agent Arm C consumes roughly 7–11x more tokens and wall time than single-shot or sequential baselines.

### ADR-005: Frozen Offline Acoustic Pronunciation Diagnostics (RQ1 ENS3) Separate from IELTS Band Calibration
- **Context:** Evaluating L2 phoneme errors (`C`/`S`/`O`/`N`/`I`) requires deterministic acoustic inference without silent model drift or conflating uncalibrated phoneme error rates with official IELTS Speaking band scores.
- **Decision:** `services/ai-service/app/services/pronunciation_engine.py` enforces `HF_HUB_OFFLINE=1` and `TRANSFORMERS_OFFLINE=1` and verifies exact SHA-256 digests on `bundle_s0_clean_ens3_o5_o4.pt` (3-seed `SingleFactorV2` BiGRU ensemble, 15.94 MiB) and frozen `KoelLabs/xlsr-english-01` weights (`model.safetensors`, `config.json`) mounted from the host (`koel-ens3`). `pronunciation_band.py` requires >= 25% eligible phoneme coverage and explicitly sets `calibrated_ielts_band: None`, keeping diagnostic phoneme feedback separate from human-calibrated IELTS band claims until independent Vietnamese cohort adjudication (`EXP-6`) is collected.
- **Trade-off / Consequence:** Because `koel-ens3` (`~1.26 GB`) is gitignored and host-mounted via `ENS3_MODEL_HOST_DIR`, a clean clone without those weights cannot execute live ENS3 analysis (though `ai-service` unit tests mock the engine and pass offline).
