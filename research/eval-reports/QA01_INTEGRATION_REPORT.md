# QA-01 — isolated local-stack integration

**Phase 6 (Level 2): PASS.** 91 suite checks passed, including 58 HTTP requests. Two additional application-level RAG probes passed with Qdrant stopped. [Raw results](qa01_integration_results.json) record the HTTP status, expected status, target and latency for every request. Phase 6 used no cloud models. Phase 7 (Level 3 Groq-only live evaluations across Writing, Grammar, RAG and Roleplay) subsequently completed 100%; see [Groq Phase 7 status](GROQ_PREFLIGHT_STATUS.md).

| Scenario | Checks | HTTP responses | HTTP latency range (ms) |
|---|---:|---|---:|
| RQ2 Reading | 37/37 | 200 ×17, 401 ×2, 403 ×2, 404 ×1, 409 ×2 | 3.90–731.40 |
| RQ2 Grammar | 21/21 | 200 ×11 | 2.48–53.55 |
| Roleplay auth and history | 24/24 | 200 ×10, 204 ×1, 401 ×1, 403 ×1, 404 ×4 | 1.55–9.73 |
| Curated KB | 5/5 | 200 ×2, 403 ×2 | 1.04–37,579.69 |
| Qdrant outage | 4/4 | 200 ×1, 502 ×1 (expected) | 4.46–35.12 |

- **Reading (`READ-MAIN-02-arm-c`, 13 questions):** Gateway denied anonymous/non-admin generation and draft import. The pinned artifact was imported as a draft; the student list omitted it and detail returned 404. A repeated import returned `alreadyImported: true` with the same ID. Publishing an unapproved draft returned 409. Approving, then editing the section title, changed the revision hash and invalidated approval; publishing still returned 409. Re-approval enabled publication. Public list/detail and the initial/resumed attempt contained no answer keys. The attempt used real exam gRPC delivery. Autosave persisted all 13 answers; the `.NET` grader scored **10/13**, with every question matching the expected outcome (4/5 true–false–not given, 3/4 summary completion, 3/4 single choice).
- **Grammar (`GRAM-MAIN-01-arm-c`, 10 questions):** The pinned draft was approved and published. Public and attempt delivery were redacted. The `.NET` grader scored **6/10**: three primary answers, three accepted alternatives and four deliberate wrong answers. The artifact covers four authored types: multiple choice → `MULTIPLE_CHOICE_SINGLE`, gap fill → `SENTENCE_COMPLETION`, and sentence transformation and error correction → `SHORT_ANSWER`. All **10/10** post-submit explanations matched the artifact's rule and explanation.
- **Roleplay:** Anonymous start returned 401 and anonymous health returned 200. A caller-supplied identity header and body naming User B did not override User A's JWT (403). User A completed three text exchanges through the AI service's local fallback, then synced seven messages (three user messages and four agent messages, including the opening) to speaking-service PostgreSQL. Re-sync preserved the same ID and exactly seven messages. Completing, listing and reading the stored session confirmed three user turns and the coaching summary (fixed QA coaching input: content average 0.75 and one focus area counted three times; not a generated score). User B received 404 for read, complete and delete. Owner delete returned 204, then read returned 404. **Phase 7 Gemini smoke skipped:** no usable Gemini key loaded from `ai.env`; no Gemini request, no Ollama chat model download.
- **Curated KB:** The direct AI admin route returned 403 with a missing or wrong key. Reingest returned 200 in 37,579.69 ms. Keyed Gateway status returned `qdrant_available: true`, the same manifest and exact counts: grammar **48**, writing **64**, reading **12**, listening **8** (**132** points). Real retrieval on 20 grounded and 8 out-of-scope queries is in the [RAG report](RAG_EVAL_REPORT.md).
- **Real outage:** After Phase 7, stopping only the QA Qdrant container returned HTTP 200 for KB status with `qdrant_available: false` and empty counts, not a healthy empty index. Gateway grammar explanation returned a handled 502 without citations on the cloud-disabled AI process. A separate probe ran the production Grammar/Writing retrieval paths against the stopped Qdrant endpoint with real Ollama embeddings and cache off. Both returned `kb_unavailable` with zero hits, references or citations. Only the grammar completion was stubbed to observe the evidence status; the writing generation path did not run.
- **RQ2 blind pack:** The existing private export matched offline regeneration byte-for-byte: **99/108 renderable slots**, **9** unrenderable. The ignored pack, keys and arm mapping remain local; no human ratings were collected.

## Reproduce the QA run

Use a fresh disposable stack only. Choose unused loopback ports, run containers with `--rm --name kltn-qa-…`, and trap `EXIT` to stop the launched processes and remove only your QA containers. The test client mutates the stack and refuses non-loopback URLs, proxy use or redirects. Run once per fresh exam database.

| Component | Image / launch | Loopback port(s) used |
|---|---|---|
| PostgreSQL | `postgres:17.6`; create `exam_qa`, `attempt_qa`, `speaking_qa` | 15432 |
| RabbitMQ | `rabbitmq:4.2-management`; use fresh non-guest credentials | 15673 (AMQP), 15672 (management) |
| Redis | `redis:8.6` | 16379 |
| Qdrant | `qdrant/qdrant:latest` (server 1.20.2 in this run) | 16333 |
| Ollama | `ollama/ollama:latest` (0.40.16); `ollama-data:/mnt/ollama-models:ro`, `OLLAMA_MODELS=/mnt/ollama-models/models`, `OLLAMA_NOPRUNE=true`, `OLLAMA_NO_CLOUD=true`; require `bge-m3` already present | 11435 |
| Gateway / exam HTTP / exam gRPC / attempt / speaking / AI / generation | Run from each component directory; .NET 10, service-local Python venv, Node evidence server | 18080 / 18081 / 18082 / 18083 / 18084 / 18085 / 18086 |

The Ollama volume stores models under `models/`; using the mount root as `OLLAMA_MODELS` failed on the read-only mount. No writes to the existing volume and no model pulls were needed.

- Use ephemeral secrets. Set `JwtSettings__Issuer=kltn-qa`, `JwtSettings__Audience=kltn-qa` and the same `JwtSettings__SignKey` on gateway, generation and downstream .NET services. Supply the client key through `QA_JWT_SIGNING_KEY` (or a named env var via `--jwt-key-env`), never as an argument value. Match gateway `Gateway__InternalAuthSecret` to AI `GATEWAY_INTERNAL_AUTH_SECRET`; match `EXAMSERVICE__INTERNAL__API__KEY` on exam and attempt.
- Set `ConnectionStrings__exam-db`, `ConnectionStrings__attempt-db` and `ConnectionStrings__speaking-db` to the three fresh databases. Migrations applied: **5** exam (`20261201200755_AddExamImportProvenance`), **11** attempt, **6** speaking (`20261201200723_AddRoleplayHistory`). Point `RABBITMQ__HOST`, `RABBITMQ__PORT`, `RABBITMQ__USERNAME` and `RABBITMQ__PASSWORD` to the disposable broker for attempt and speaking. Keep `AI_SERVICE_URL` explicit on these services. Existing local Whisper TinyEn was present but not used; Cloudinary was not configured or called.
- Bind .NET processes via `ASPNETCORE_URLS=http://127.0.0.1:<port>`. For exam, also set `Kestrel__Endpoints__QaHttp__Url` and `Kestrel__Endpoints__QaGrpc__Url` to the dedicated loopback endpoints and the corresponding `__Protocols=Http1`/`Http2`. Set attempt `ExamService__GrpcAddress` and `EXAMSERVICE__EXAM__ADDRESS` accordingly. Launch gateway in `Development` for the `generation-local` route, and override each local cluster via `ReverseProxy__Clusters__<cluster>__Destinations__d1__Address`; point unused clusters to an unused loopback port.
- Set `GENERATION_SERVER_MODE=evidence` and `GENERATION_HARNESS_OFFLINE=1` for `node scripts/server.mjs` from `services/generation-harness`. Set `GENERATION_EVIDENCE_RUN_DIR` to the pinned `benchmarks/runs/rq2-all-main-live-lO1pTFax` **inside that service**. Use a disposable `GENERATION_HARNESS_RUNTIME_DIR`. The root-level directory with the same run name does not have the pinned receipts.
- Start `uvicorn app.main:app` with explicit `--host 127.0.0.1`. Set `AI_SERVICE_ENV_FILE=/dev/null`, `REQUIRE_GATEWAY_AUTH=true`, `DISABLE_INGESTION_ON_STARTUP=true`, the ephemeral `KB_ADMIN_KEY`, and `DATA_DIR` to the absolute path of `services/ai-service/data`. Set `QDRANT_HOST`, `QDRANT_PORT`, `REDIS_HOST`, `REDIS_PORT`, `OLLAMA_BASE_URL` and `OLLAMA_EMBED_MODEL` to the QA instances and model. Check speaking readiness on `/alive`; speaking Swagger returns 500 on the frozen pronunciation endpoint because Swashbuckle cannot generate a `[FromForm] IFormFile` parameter. This did not block roleplay and was not changed.

```bash
services/ai-service/.venv/bin/python scripts/e2e/kltn_qa01_suite.py --gateway-url http://127.0.0.1:18080 --ai-url http://127.0.0.1:18085
```

Run retrieval and any opt-in cloud evals while the KB is up. Stop only `kltn-qa-qdrant`, then repeat the command with `--scenario outage --out /tmp/qa01-outage.json` against the cloud-disabled AI process. Do not overwrite the full report with the standalone outage run.

## Offline checks and cleanup

- QA script: **3 passed**. AI service: **278 passed, 2 skipped** (`not live`; excluded `tests/e2e`). Attempt: **293 passed**. Speaking: **40 passed, 2 skipped**. Gateway: **2 passed**. Harness with .NET 10 first on `PATH`: **3,861 passed, 13 skipped** (117 + 253 + 3,491 passes); the initial host .NET 11 run failed the fixture's SDK-version assertion before rerun.
- Stopped the local QA processes and verified the `kltn-qa-*` container filter was empty and the QA ports no longer listened. Pre-existing container IDs and states were unchanged. No production, frozen code or frozen manifests were edited. No deployment or push.
