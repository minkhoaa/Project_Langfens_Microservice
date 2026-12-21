# Phase 7 — Groq-Only Pre-flight and Full Live Evaluation (Level 3)

> **Historical Pre-Calibration Snapshot:** These metrics record the Phase 7 pre-calibration baseline *prior* to Worker 1D/1B calibration repairs (contextual grammar RAG query, removal of writing citation backfill, IELTS Task 1 `<150` word cap, Reading/Listening RAG activation, and ERRANT $F_{0.5}$ scoring). Do not cite these numbers as post-calibration performance.

**Status: COMPLETE (historical pre-calibration run; all 4 live suites completed with 0 provider/generation errors).** All non-Groq cloud LLM providers (Gemini, Cerebras, MiniMax) were removed; cloud inference now uses **Groq only** (4 rotated API keys, `openai/gpt-oss-20b` + `openai/gpt-oss-120b`), while embeddings/ASR/acoustic models remain local (`bge-m3`, Whisper, ENS3).

## Root-Cause Fixes Applied Before Rerun

1. **Fixed Groq HTTP 400 `json_validate_failed` (`groq_service.py`, `writing_grade_criterion.py`, `grade_service.py`):**
   - Reasoning models (`openai/gpt-oss-20b`, `openai/gpt-oss-120b`) default to `reasoning_effort="medium"` and exhaust small token budgets on hidden thinking tokens before emitting JSON. Now pass `reasoning_effort="low"` and `max_completion_tokens`, raised `_estimate_band_with_llm` budget from `128` → `1024`, and unescaped literal `{{`/`}}` braces in `build_grade_prompt_criterion`.
   - Added balanced JSON recovery (`_extract_json_object` via `json.JSONDecoder.raw_decode`) directly from `failed_generation`, fallback to plain JSON mode (`response_format` dropped + strict JSON system prompt), and a hard retry cap of 2 attempts (eliminating 6× retry storms).
2. **Bulk Request Batching (`grammar_service.py`, `routers/grammar.py`, `eval_grammar.py`, `eval_rag.py`):**
   - `explain_batch()` now packs up to 6 edits per Groq call with deduplicated KB rules and per-`edit_id` fallback (100% wire-compatible).
   - Added `detect_batch()` and `POST /api/v1/grammar/batch-detect` (packing up to 6 texts / 4,000 chars per call with per-`case_id` fallback).
   - `eval_grammar.py` (36 cases) dropped from ~65+ calls to ~10 bulk calls; `eval_rag.py --full` (28 queries) dropped from 28 calls to ~6 bulk calls.
3. **Roleplay Chat Migrated to Groq (`roleplay_chat_service.py`):**
   - Replaced `ChatGoogleGenerativeAI` with `llm_service.generate(..., expect_json=True, max_tokens=1024)` and removed `langchain-google-genai` and all `gemini_*` settings.

## Full Live Results (Isolated Ephemeral Qdrant + Redis + Ollama `bge-m3`)

| Suite | Completion | Key Metrics | Notes & Honest Diagnostics |
|---|---:|---|---|
| [Pre-flight](groq_preflight.json) | **1/1** (`ok: true`) | Latency **653.77 ms** (`openai/gpt-oss-20b`) | 4/4 Groq keys active; curated KB ingested **132/132** points. |
| [Writing Eval](WRITING_EVAL_REPORT.md) | **20/20** (100.0%) | Overall MAE **1.50** (`ta` 1.50, `cc` 1.57, `lr` 1.00, `gr` 1.52); within ±0.5: **25.0%** (5/20); within ±1.0: **50.0%** (10/20); P50 **9.76 s**, P95 **33.05 s**; Citation resolution **100.0%** (**269/269**, 0 fallback, **80/80** criteria cited) | Signed bias = **-1.50** (15 under-scored, 5 exact, 0 over-scored): zero RAG-anchoring inflation, conservative scoring bias on `gpt-oss`. |
| [Grammar Eval](GRAMMAR_EVAL_REPORT.md) | **36/36** detect, **27/27** explain (0 failed) | Clean FP rate **0.0%** (**0/8**); Explanation grounding **100.0%** (**27/27**); Strict exact-span+replacement micro P **33.3%**, R **29.0%**, F0.5 **32.4%** (Subject-verb F0.5 **73.5%**, Tense **50.0%**) | All **18/18** exact-match FPs overlap a ground-truth error span (wider phrase or valid alternative fix); zero off-target or clean false alarms (**27/31 = 87.1%** span-level localization, **27/27 = 100%** span-level precision). |
| [RAG Full Eval](RAG_EVAL_REPORT.md) | **28/28** retrieval + **28/28** generation (0 errors) | Retrieval: Overall R@1 **65.0%**, R@3 **85.0%**, R@5 **90.0%**, MRR@5 **0.743** (Writing R@1 **100%**, MRR **1.000**; Grammar R@5 **83.3%**). Generation: Writing **8/8** grounded pass, **4/4** OOS refused; Grammar **9/12** grounded pass, **12/12** citations resolved, **0/4** OOS refused. Simulated outage: **PASS**. | Grammar OOS queries scored cosine **0.360–0.426** with `bge-m3`, just above `min_grammar_rag_score = 0.35`, causing retrieval attachment on OOS grammar prompts — concrete threshold-calibration finding for future tuning. |
| [Roleplay Live Smoke](roleplay_live_smoke.json) | **3/3** turns (`ok: true`) | Latency **521.6–959.1 ms/turn** (**3.94 s** total); **0** template fallbacks; rotated Groq keys #1 → #2 → #3 | Verified end-to-end through FastAPI gateway-auth middleware on Groq with zero Gemini dependency. |

## Verification & Cleanup

- Offline `services/ai-service` pytest (`-m "not live"`): **292 passed, 0 failed** (2 skipped, 12 live deselected).
- All ephemeral `kltn-qa-{qdrant,redis,ollama}` containers removed on exit; pre-existing Docker containers, volumes, and frozen ENS3/Feedback v2 artifacts were untouched.
