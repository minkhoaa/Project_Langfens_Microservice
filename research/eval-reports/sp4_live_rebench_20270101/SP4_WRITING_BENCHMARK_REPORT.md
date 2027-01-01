# Scientific Evaluation Report: Live 35-Essay IELTS Writing Grader Evaluation

**Benchmark Run ID:** `sp4_live_rebench_20270101`  
**Mode:** `live` (production two-stage IELTS Writing grader with live hybrid RAG retrieval)  
**Evaluation Corpus:** 35 internal IELTS Writing essays (`15` Task 1 + `20` Task 2; internal reference bands 4.5–9.0, not yet independently double-marked by certified IELTS examiners)  
**Anti-Leakage Check:** Passed (`35` evaluation essays verified against `120` writing corpus chunks, SHA-256 `275afcf9c58dbabbeb7ad66511eafce726da1bb24b6b2afce37db18e50b2da9d`, minimum shared contiguous span `12` words, `0` matches).  
**Primary Raw Receipts:** [writing_eval_results.json](writing_35/writing_eval_results.json), [WRITING_EVAL_REPORT.md](writing_35/WRITING_EVAL_REPORT.md), [writing_human_review.csv](writing_35/writing_human_review.csv).

---

## 1. System Configuration and Evaluation Protocol

The evaluated two-stage IELTS Writing grader uses `gpt-oss-120b` for preliminary band estimation followed by `gpt-oss-20b` for four-criterion scoring (`Task Achievement/Response`, `Coherence & Cohesion`, `Lexical Resource`, `Grammatical Range & Accuracy`), paired with hybrid BGE-M3 + BM25 + RRF retrieval and deterministic lexical-overlap citation filtering ($\ge 0.08$ content-word overlap). Operational safeguards include per-model overload backoff isolated from the service-wide circuit breaker, schema-completeness retries for omitted criterion scores, cross-criterion retrieval diversification (selecting up to 2 task-matched band-aligned writing samples within $\pm 2.0$ bands while preferring unused essays across criteria, plus grammar rules for Grammatical Range & Accuracy), and paced evaluation execution with bounded transient-error retries.

---

## 2. Live Results Across 35 Internal Essays

### 2.1. Overall Outcomes (`N = 35` Essays)

| Metric | Result | Denominator |
| :--- | :---: | :--- |
| **Completion rate** | **100.00% (`35/35`)** | 35 attempted essays |
| **Overall MAE** | **0.7429 band** | 35 completed essays |
| **Task Achievement / Response MAE** | 0.7714 band | 35 completed essays |
| **Coherence & Cohesion MAE** | 0.7571 band | 35 completed essays |
| **Lexical Resource MAE** | 0.8857 band | 35 completed essays |
| **Grammatical Range & Accuracy MAE** | 0.7857 band | 35 completed essays |
| **Within ±0.5 band** | **65.71% (`23/35`)** | 35 completed essays |
| **Within ±1.0 band** | **71.43% (`25/35`)** | 35 completed essays |
| **P50 latency** | 10,136.8 ms (`10.14 s`) | 35 attempted essays |
| **P95 latency** | 15,966.2 ms (`15.97 s`) | 35 attempted essays |
| **Verified citations emitted** | **71 (`71/71` = 100.0% resolved, `0` fallback)** | Emitted citations |
| **Criteria with verified citations** | **50.71% (`71/140`)** | `4 × 35` criterion slots |

### 2.2. Breakdown by Task Type (`Task 1` vs. `Task 2`)

| Cohort | Completed | Overall MAE | Within ±0.5 | Within ±1.0 | Criteria with Citations | P50 Latency |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Task 1 (`n = 15`)** | **`15/15` (100.00%)** | 0.9333 | `9/15` (60.00%) | `9/15` (60.00%) | **`36/60` (60.00%)** | 9,308.6 ms |
| **Task 2 (`n = 20`)** | **`20/20` (100.00%)** | 0.6000 | `14/20` (70.00%) | `16/20` (80.00%) | **`35/80` (43.75%)** | 10,956.7 ms |
| **All essays (`n = 35`)** | **`35/35` (100.00%)** | **0.7429** | **`23/35` (65.71%)** | **`25/35` (71.43%)** | **`71/140` (50.71%)** | **10,136.8 ms** |

Per-criterion citation coverage across all 35 essays (`140` criterion slots): Task Achievement/Response `22/35 (62.86%)`, Coherence & Cohesion `11/35 (31.43%)`, Lexical Resource `13/35 (37.14%)`, Grammatical Range & Accuracy `25/35 (71.43%)`.

---

## 3. Methodological Limitations and Interpretation

1. **Internal reference bands & blind-review preparation:** Reference scores in the 35-essay evaluation set are internal benchmarks not yet double-marked by certified IELTS examiners. The exported `writing_35/writing_human_review.csv` retains original essay identifiers (which encode reference band labels) and nested predicted criterion band scores; before blind human review handoff, identifiers must be replaced with randomized opaque IDs and nested criterion scores stripped.
2. **Completion semantics:** The `35/35 (100.0%)` completion rate is measured under the configured paced evaluation workflow with bounded retries; per-essay JSON receipts record final outcomes rather than attempt counts, so single-attempt completion without retries is not independently established.
3. **Resolved citation ≠ semantic faithfulness:** `100.00% (71/71)` citation resolution confirms every emitted citation maps to a retrieved corpus chunk and passes the `0.08` content-word overlap filter (`0` fallback links), not examiner-verified semantic faithfulness.
4. **Task 1 vs. Task 2 error gap:** Task 1 overall MAE (`0.9333`) is higher than Task 2 (`0.6000`). Relying on textual chart descriptions without visual chart grounding is a plausible factor, though not isolated by a controlled image-vs-text experiment.
5. **Raw receipt header note:** The frozen JSON receipt `writing_35/writing_eval_results.json` carries a static header label referencing `"Task 2 essays"`; direct inspection of all 35 essay records confirms the payload contains `15` `TASK_1` and `20` `TASK_2` essays.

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
python3 app/eval/eval_writing.py \
  --mode live \
  --pacing-seconds 2.0 \
  --out-dir ../../research/eval-reports/sp4_live_rebench_repro/writing_35
```

### Artifact Integrity Verification

```bash
sha256sum \
  research/eval-reports/sp4_live_rebench_20270101/SP4_WRITING_BENCHMARK_REPORT.md \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/WRITING_EVAL_REPORT.md \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/writing_eval_results.json \
  research/eval-reports/sp4_live_rebench_20270101/writing_35/writing_human_review.csv
```
