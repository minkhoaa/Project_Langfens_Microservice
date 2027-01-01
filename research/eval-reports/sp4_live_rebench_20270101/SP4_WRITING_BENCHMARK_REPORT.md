# SP #4 Scientific Evaluation Report: Live 35-Essay Writing Grader Benchmark

**Benchmark Run ID:** `sp4_live_rebench_20270101`  
**Mode:** `live` (production two-stage IELTS Writing grader with live hybrid RAG retrieval)  
**Golden Corpus:** 35 internal IELTS Writing essays (`15` Task 1 + `20` Task 2; internal reference bands 4.5–9.0, not yet independently double-marked by IELTS examiners)  
**Anti-Leakage Check:** Passed (`35` golden essays verified against `120` writing corpus chunks, SHA-256 `275afcf9c58dbabbeb7ad66511eafce726da1bb24b6b2afce37db18e50b2da9d`, minimum shared contiguous span `12` words, `0` matches).  
**Primary Raw Receipts:** [writing_eval_results.json](writing_35/writing_eval_results.json), [WRITING_EVAL_REPORT.md](writing_35/WRITING_EVAL_REPORT.md), [writing_human_review.csv](writing_35/writing_human_review.csv).  
**Baseline Comparison Receipt:** [phase3_live_rebench_20261229/writing_35/writing_eval_results.json](../phase3_live_rebench_20261229/writing_35/writing_eval_results.json).

---

## 1. Objective and Controlled Changes

The baseline live evaluation (`2026-12-29`) revealed two operational limitations in the two-stage IELTS Writing grader:

1. **Missing-data selection bias from rate limiting:** Only `25/35 (71.43%)` essays completed on the first pass (`13/15` Task 1, `12/20` Task 2); `10/35` essays across reference bands `6.0–9.0` failed under burst token-per-minute (TPM) throttling, leaving conditional $\mathrm{MAE}_A = 0.6600$ vulnerable to missing-data bias.
2. **Low citation coverage:** Only `24/100 (24.00%)` graded criteria carried a verified evidence citation (`25/25` resolved to retrieved chunks).

To address both limitations without relaxing the deterministic lexical-overlap citation filter ($\ge 0.08$ content-word overlap) or altering the scoring rubric, four system-level mitigations were introduced:

- Per-model HTTP 429 cooldown tracking with bounded `Retry-After` waiting and rate-limit neutrality for the circuit breaker (preventing transient throttling from tripping service-wide outages).
- Schema-completeness retry when an LLM response omits required criterion scores.
- Cross-criterion RAG retrieval diversification (combining task-matched band-aligned writing samples with grammar knowledge chunks) coupled with explicit per-criterion citation grounding instructions.
- Configurable request pacing and bounded rate-limit retries in the evaluation harness (`--pacing-seconds`, `--rate-limit-retries`).

---

## 2. Paired Before-vs-After Live Results (`N = 35` Essays)

### 2.1. Overall Comparison (Baseline `2026-12-29` vs. Post-Fix `2027-01-01`)

| Metric | Baseline (`2026-12-29`) | Post-Fix (`2027-01-01`) | Delta / Ratio | Denominator |
| :--- | :---: | :---: | :---: | :--- |
| **Completion rate** | 71.43% (`25/35`) | **100.00% (`35/35`)** | +28.57 pp (`+10` essays) | 35 attempted |
| **Overall MAE (completed)** | 0.6600 | 0.7429 | +0.0829 band | 25 vs. 35 completed |
| **Task Achievement / Response MAE** | 0.7600 | 0.7714 | +0.0114 band | 25 vs. 35 completed |
| **Coherence & Cohesion MAE** | 0.6800 | 0.7571 | +0.0771 band | 25 vs. 35 completed |
| **Lexical Resource MAE** | 0.6400 | 0.8857 | +0.2457 band | 25 vs. 35 completed |
| **Grammatical Range & Accuracy MAE** | 0.7000 | 0.7857 | +0.0857 band | 25 vs. 35 completed |
| **Within ±0.5 band (of completed)** | 60.00% (`15/25`) | **65.71% (`23/35`)** | +5.71 pp | 25 vs. 35 completed |
| **Completed & within ±0.5 band (of all 35)** | 42.86% (`15/35`) | **65.71% (`23/35`)** | **+22.86 pp** | 35 attempted |
| **Within ±1.0 band (of completed)** | 80.00% (`20/25`) | 71.43% (`25/35`) | −8.57 pp (on completed) / **+14.29 pp** (`20/35 → 25/35` of all 35) | 25 vs. 35 completed |
| **P50 latency** | 9,627.1 ms | 10,136.8 ms | +509.7 ms (+5.3%) | 35 attempted |
| **P95 latency** | 14,670.2 ms | 15,966.2 ms | +1,296.0 ms (+8.8%) | 35 attempted |
| **Verified citations emitted** | 25 (`25/25` = 100.0%) | **71 (`71/71` = 100.0%)** | **2.84×** (`0` fallback links) | Emitted citations |
| **Criteria with verified citations** | 24.00% (`24/100`) | **50.71% (`71/140`)** | **+26.71 pp (`2.11×`)** | `4 ×` completed essays |

### 2.2. Breakdown by Task Type (`Task 1` vs. `Task 2`)

| Cohort | Completed | Overall MAE | Within ±0.5 (completed) | Completed & ≤ 0.5 (all) | Within ±1.0 | Criteria with Citations | P50 Latency |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Task 1 (`n = 15`) — Baseline** | `13/15` (86.67%) | 0.8077 | `7/13` (53.85%) | `7/15` (46.67%) | `9/13` (69.23%) | `10/52` (19.23%) | — |
| **Task 1 (`n = 15`) — Post-Fix** | **`15/15` (100.00%)** | 0.9333 | `9/15` (60.00%) | **`9/15` (60.00%)** | `9/15` (60.00%) | **`36/60` (60.00%)** | 9,308.6 ms |
| **Task 2 (`n = 20`) — Baseline** | `12/20` (60.00%) | 0.5000 | `8/12` (66.67%) | `8/20` (40.00%) | `11/12` (91.67%) | `14/48` (29.17%) | — |
| **Task 2 (`n = 20`) — Post-Fix** | **`20/20` (100.00%)** | 0.6000 | `14/20` (70.00%) | **`14/20` (70.00%)** | `16/20` (80.00%) | **`35/80` (43.75%)** | 10,956.7 ms |

### 2.3. Disaggregation of Previously-Failed Cohort (`n = 10`) vs. Previously-Completed Cohort (`n = 25`)

To test whether the 10 essays that failed in the baseline run (`band6_technology_01`, `band7_environment_01`, `band7_society_01`, `band7_work_01`, `band8_technology_01`, `band8_work_01`, `band9_culture_01`, `band9_society_01`, `t1_band60_process_05`, `t1_band75_process_11`) exhibited systematically higher grading error:

| Post-Fix Cohort | Completed | Overall MAE | TA/TR MAE | CC MAE | LR MAE | GRA MAE | Within ±0.5 | Within ±1.0 | Criteria Cited |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Previously completed (`n = 25`)** | `25/25` | 0.7600 | 0.7800 | 0.7800 | 0.9000 | 0.7800 | `17/25` (68.00%) | `18/25` (72.00%) | `57/100` (57.00%) |
| **Previously failed (`n = 10`)** | **`10/10`** | **0.7000** | 0.7500 | 0.7000 | 0.8500 | 0.8000 | `6/10` (60.00%) | `7/10` (70.00%) | `14/40` (35.00%) |
| **Full set (`n = 35`)** | **`35/35`** | **0.7429** | 0.7714 | 0.7571 | 0.8857 | 0.7857 | **`23/35` (65.71%)** | `25/35` (71.43%) | **`71/140` (50.71%)** |

Per-criterion citation distribution across all 35 essays (`140` criterion slots): Task Achievement/Response `22/35 (62.86%)`, Coherence & Cohesion `11/35 (31.43%)`, Lexical Resource `13/35 (37.14%)`, Grammatical Range & Accuracy `25/35 (71.43%)`.

---

## 3. Methodological Limitations and Interpretation

1. **Internal reference bands:** Reference scores in the 35-essay evaluation set are internal benchmarks and have not yet undergone blind double-marking by certified IELTS examiners. `writing_35/writing_human_review.csv` strips both reference and predicted scores so human evaluators can rate holistic band, citation faithfulness, correctness, clarity, and usefulness without anchoring bias.
2. **Resolved citation ≠ semantic faithfulness:** `100.00% (71/71)` citation resolution confirms every emitted citation maps to a retrieved corpus chunk and passes the `0.08` content-word overlap filter (`0` fallback links), not that an examiner has verified pedagogical faithfulness of every explanation.
3. **Task 1 vs. Task 2 error gap:** Task 2 overall MAE (`0.6000`, `70.0%` within ±0.5 band) remains substantially tighter than Task 1 (`0.9333`, `60.0%` within ±0.5 band), reflecting the higher difficulty of evaluating text-only summaries of charts/processes without visual chart grounding.

---

## 4. Reproducibility Guide

### Offline Self-Check (No External API Keys Required)

```bash
cd services/ai-service
pytest tests/test_eval_writing.py tests/test_writing_budget_and_resilience.py tests/test_writing_grade_criterion_prompt.py
python3 app/eval/eval_writing.py --mode mock --out-dir /tmp/writing_mock_check
```

### Live Reproduction (Requires Configured LLM & Qdrant Services)

```bash
cd services/ai-service
# Ensure Qdrant is indexed with data/rag/ and provider credentials are configured via environment variables
python3 app/eval/eval_writing.py \
  --mode live \
  --pacing-seconds 2.0 \
  --rate-limit-retries 3 \
  --out-dir ../../research/eval-reports/sp4_live_rebench_repro/writing_35
```

### Artifact Integrity Verification

```bash
sha256sum \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/WRITING_EVAL_REPORT.md \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/writing_eval_results.json \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/writing_human_review.csv
```
