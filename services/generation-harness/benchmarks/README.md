# LANGFENS RQ2 Benchmark — Experimental Design & Infrastructure

This directory contains the official benchmarking suite, runner, and statistical analysis scripts for **LANGFENS RQ2**: a controlled, scientifically defensible comparative evaluation of exam generation across three experimental arms and two pedagogical domains.

---

## 1. Experimental Configuration

### Pedagogical Domains
1. **Reading Comprehension**: Authentic IELTS Academic Reading test section (13 questions across 3 groups: `TRUE_FALSE_NOT_GIVEN`, `SUMMARY_COMPLETION`, `MULTIPLE_CHOICE_SINGLE` grounded in a 750–950 word passage).
2. **Grammar Exercises**: Proficiency exercise (10 items across 4 canonical types: `MULTIPLE_CHOICE`, `SENTENCE_TRANSFORMATION`, `ERROR_CORRECTION`, `GAP_FILL` with explicit rules and explanations).

### Experimental Arms
- **Arm A (Direct Single LLM)**: Zero-shot/direct generation using the foundation model without iterative revision.
- **Arm B (Single LLM + Sequential Self-Review)**: Direct generation followed by bounded, sequential self-review rounds (default maximum 2 repair rounds) prompted with the same rubric and schema.
- **Arm C (Proposed Multi-Agent)**: The Langfens native multi-agent architecture with specialized roles, deterministic validation gates, and targeted bounded repair.

### Evaluation Strata & Sample Sizes
| Stratum | Reading Requests | Grammar Requests | Total Triads ($N$) | Total Jobs ($N \times 3$) | Status |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **Pilot Benchmark** | 5 (`READ-PILOT-01..05`) | 5 (`GRAM-PILOT-01..05`) | 10 | **30 jobs** | Pre-flight validation & calibration |
| **Main Benchmark** | 30 (`READ-MAIN-01..30`) | 30 (`GRAM-MAIN-01..30`) | 60 | **180 jobs** | [Historical Main results and run hashes](evidence/RQ2_MAIN_CHECKPOINT.json) |
| **Robustness (Optional)** | 10 (`READ-ROBUST-01..10`) | 10 (`GRAM-ROBUST-01..10`) | 20 | **60 jobs** | Out-of-distribution stress testing |
| **Full 40Q Stress Test** | 3 Sections, 40 Qs | — | 3–5 runs | **3–5 runs** | End-to-end full IELTS scale validation |
| **Verifier Benchmark** | 60 cases (20 clean, 40 faulty) | 60 cases (20 clean, 40 faulty) | — | **120 cases** | Independent evaluator validation |

---

## 2. Freeze Policy & Anti-Leakage Governance

All benchmark datasets, requests, rubrics, and schemas are strictly locked prior to executing the main benchmark:
- **Master Manifest**: `.generation/manifests/datasets-manifest.v1.json` (Status: `FROZEN`)
- **Reading Blueprints**: `.generation/reading/requests/reading-blueprints.v1.json` (`sha256: 0dd3340e...`)
- **Reading Schema**: `.generation/contracts/question-types.v1.schema.json` (`sha256: 6345070a...`)
- **Grammar Blueprints**: `.generation/grammar/requests/grammar-blueprints.v1.json` (`sha256: 95e0119c...`)
- **Grammar Schema**: `.generation/grammar/contracts/grammar-types.v1.schema.json` (`sha256: f91971ca...`)
- **Verifier Corpus**: `.generation/verifier/test/fixtures/verifier-corpus-120.v1.json` (`sha256: b4f95c87...`)

### Holdout Separation
`verifyFrozenDatasets()` asserts before any benchmark run:
1. All 5 SHA-256 file hashes match the master manifest exactly.
2. Zero ID overlap across `pilot`, `main`, and `robustness` suites.
3. Zero topic overlap across suites, preventing holdout data leakage during prompt tuning or pilot exploration.

---

## 3. Infrastructure & Scientific Rigor

### Controlled Fairness
- **Identical Inputs**: All arms receive identical request topics, parameters, constraints, and schemas.
- **Identical Foundation Model**: All arms prioritize the same model (default: `openai-codex/gpt-6-luna`).
- **Unified Post-Hoc Evaluator**: The same objective rubrics (`evaluateExamArtifact` and `evaluateGrammarArtifact`) evaluate all arms after generation without favoring any arm's internal structure.

### Bounded Repair & Guardrails
- **Configurable Bounded Repair**: Default maximum 2 repair rounds (`--max-repairs=2`, env `RQ2_MAX_REPAIRS=2`).
- **Job Timeout**: Process tree killed after timeout (`--timeout=600`, default 600s).
- **Cumulative Budget Cap**: Enforces cumulative spending limit (`--max-budget-usd=50.0`). When exceeded, remaining jobs fail cleanly with `BUDGET_EXCEEDED` and zero additional cost.

### Failure Inclusion & Survivorship Bias Prevention
Failed, timed-out, crashed, budget-exceeded, and incomplete jobs are strictly retained in all statistical analyses and denominators ($N$). They receive a score of 0, `verdict: FAIL`, and are recorded with diagnostic failure codes.

### Revisions & Provenance
Every run preserves:
- Artifact revisions: `revisions/<jobId>/rev-0.json`, `rev-1.json`, etc., and matching `rev-*.eval.json`.
- Repair history: `jobs/<jobId>/repair-history.json` (before/after hashes, scores, flaws resolved).
- Execution receipt: `jobs/<jobId>/execution-receipt.json` with comprehensive telemetry (tokens, model calls, retries, cost, wall latency).

### Blind Evaluation Workflow
`benchmarks/evaluate-blind.mjs` strips the run metadata (`jobId`, `requestId`, `arm`, `topic`), deterministically shuffles artifacts using seed `20261118`, evaluates them, and reports disagreements with direct evaluations after unblinding via `blind-key.json`.

### Human blind evaluation pack

From `services/generation-harness`, using the local frozen Main run archive:

```bash
GENERATION_HARNESS_OFFLINE=1 node benchmarks/export-rq2-blind-pack.mjs
node benchmarks/score-rq2-blind-pack.mjs --sheet=/path/to/rater1.csv --sheet2=/path/to/rater2.csv \
  --mapping=../../research/eval-reports/rq2-blind-pack/blind-mapping.private.json
```

Export checks the run’s five frozen input digests and samples the same six requests per domain across all three arms. It reserves three slots per job, including failures. Use `--run-dir`, `--out-dir`, `--requests-per-domain`, or `--questions-per-item` to override defaults. Export to a fresh directory to avoid overwriting rater materials. Only the questions and blank rubric go to raters initially; see the generated protocol. Keep the pack and unblinded reports local. `--sheet2` is optional; the scorer writes Markdown and JSON beside the private mapping unless `--out-dir` is set.

### Gate outcomes and the syntax-repair comparison

Run `evaluate-rq2-gates.mjs` on the saved final artifacts of any complete RQ2 run with matching contract hashes. It reports these cumulative gates in order.

| Gate | Passing condition |
| --- | --- |
| Execution | The runner completed generation. A missing or invalid output can reach the JSON gate. |
| JSON | The saved `exam.json` exists and parses with `JSON.parse`. |
| Contract | Reading passes the canonical hierarchy checks and has 13 questions. Grammar passes the frozen artifact schema. |
| Rules | The artifact passes the existing domain rubric, which checks rules such as duplicate choices and textual grounding. |

Every gate retains the scheduled denominator. The report also gives the counts that failed the gate or skipped it after an earlier failure. For matched requests it reports the cumulative PASS difference and McNemar result at each gate. The primary outcome is PASS at the rules gate. Treat the intermediate comparisons as diagnostic. Human semantic review requires separate evidence.

| Condition | Arm B policy | Workload |
| --- | --- | --- |
| Default | An invalid initial JSON draft stops before self-review. | 60 matched Main requests across A, B and C, 180 jobs. |
| `--repair-invalid-json` | B can use an existing review round to fix an invalid saved draft. | The same locked requests, schemas, model, repair limit and execution settings. |

The flag defaults to off and is recorded in the run configuration. Both policies preserve invalid B drafts and their hashes in the revision history. A timeout or crash ends the job. An invalid final artifact receives zero regardless of earlier snapshots. The gate report counts initially invalid B drafts, attempted repairs, and recovery to valid JSON or to rules PASS. A comparison between independently generated runs can also reflect differences in the initial drafts.

The Main workload uses model API calls in live mode. The historical run took about 2 hours and 22 minutes and recorded about USD 1.94 in token-based estimates after deduplication. Offline checks use fixtures and consume no model calls. Run those checks in an isolated directory.

```sh
audit_dir=$(mktemp -d)
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs \
  benchmarks/run-rq2-benchmark.mjs --suite=pilot --domain=all --offline \
  --simulate-failures --repair-invalid-json --out-dir="$audit_dir/pilot"
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs \
  benchmarks/evaluate-rq2-gates.mjs --dir="$audit_dir/pilot" \
  --out="$audit_dir/pilot-gates.json"
GENERATION_HARNESS_OFFLINE=1 npm run benchmark:rq2:verify
```

### Paired Statistics & Analysis
`benchmarks/analyze-rq2-results.mjs` computes:
- Paired differences: $\Delta(C - A)$, $\Delta(C - B)$, $\Delta(B - A)$.
- **Student-t 95% Confidence Intervals** with appropriate degrees of freedom.
- **Seeded Non-Parametric Bootstrap 95% CIs** (10,000 resamples, fixed seed `20261118`).
- **Paired McNemar Tests**: Exact two-sided binomial test when discordant pairs $(b + c) < 25$; Edwards continuity-corrected $\chi^2$ when $(b + c) \ge 25$.
- **Cohen's $d_z$ Effect Size**: Paired standardization with verbal descriptors.
- **Economic Efficiency**: Cost per passing exam ($\text{Cost} / (\text{PassRate} / 100)$).

---

## 4. Commands & Workflow Guide

### Verification & Offline Smoke Tests
```bash
# 1. Run all unit & infrastructure tests offline (zero network)
npm test

# 2. Run independent Verifier Benchmark (120 labeled cases)
npm run benchmark:rq2:verify

# 3. Dry-run pre-flight check for Pilot (verifies freeze and prints 30 jobs)
node benchmarks/run-rq2-benchmark.mjs --suite=pilot --domain=all --dry-run

# 4. Dry-run pre-flight check for Main (verifies freeze and prints 180 jobs)
node benchmarks/run-rq2-benchmark.mjs --suite=main --domain=all --dry-run

# 5. Deterministic offline execution of Pilot (verifies full pipeline end-to-end)
node benchmarks/run-rq2-benchmark.mjs --suite=pilot --domain=all --offline

# 6. Analyze latest benchmark run and generate Markdown report + CSVs
npm run benchmark:rq2:analyze
```

### Launching Pilot Benchmark (Live)
```bash
# Executes 30 jobs (5 requests × 2 domains × 3 arms)
node benchmarks/run-rq2-benchmark.mjs \
  --suite=pilot \
  --domain=all \
  --provider=openai-codex \
  --model=gpt-6-luna \
  --timeout=600 \
  --max-repairs=2 \
  --max-budget-usd=10.0
```

### Launching a New Main Benchmark (Live — Requires Operator Go-Ahead)
```bash
# Executes 180 jobs (30 requests × 2 domains × 3 arms)
node benchmarks/run-rq2-benchmark.mjs \
  --suite=main \
  --domain=all \
  --provider=openai-codex \
  --model=gpt-6-luna \
  --timeout=600 \
  --max-repairs=2 \
  --max-budget-usd=50.0
```

### Full Exam (40Q) Stress Test
```bash
# Executes end-to-end 40-question IELTS reading exam run (target: 3–5 runs)
node benchmarks/run-40q-live-benchmark.mjs
```
