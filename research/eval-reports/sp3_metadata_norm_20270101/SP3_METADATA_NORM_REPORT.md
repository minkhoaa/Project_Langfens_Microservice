# RQ2 Scientific Benchmark Report: Standardized Schema Multi-Scale Live Verification (900 Generations)

**Report ID:** `sp3_metadata_norm_20270101`  
**Model Evaluated:** `openai-codex/gpt-6-luna` (catalog pricing: `$0.10`/1M input, `$0.50`/1M output, `$0.01`/1M cacheRead, `$0.125`/1M cacheWrite)  
**Arms Compared:**
- **Arm A (Direct):** Single-turn direct generation with canonical prompt and schema (`schema.json`), no self-review rounds, no domain validator tool.
- **Arm B (Sequential Self-Review):** Initial generation plus up to 2 fresh-context self-review rounds (syntax + self-check against `schema.json`), no domain validator tool.
- **Arm C (Multi-Agent):** Role-specialized multi-agent workflow (Reading: passage author, question author, reviewers; Grammar: author, independent verifier) with access to deterministic domain validation tools.

**Primary Experimental Runs (900 Total Live Generations):**
1. **Single-Unit Paired Verification (`600` live jobs):** `N = 100` Reading (13Q) requests + `N = 100` Grammar (10Q) requests × 3 arms (`A, B, C`), `0` crashes, `0` timeouts, `0` blind-evaluation parity mismatches (`600/600` verified).
2. **Full 40-Question IELTS Academic Reading Benchmark (`300` live full exams):** `N = 100` paired 3-section, 40-question (`13 + 13 + 14` single-slot marks) examinations × 3 arms (`A, B, C`), `0` crashes, `0` Arm B self-review regressions (`revPassToFail = 0`). Note: `95/100` full 40Q exams reuse passage topics from the 100 single-passage Reading set (`285/300` passages), so the two Reading corpora are evaluated separately by complexity tier rather than treated as topic-independent sets.

**Tracked Summary Artifacts:** [experiment_config_600.json](experiment_config_600.json), [run_summary_600.json](run_summary_600.json), [summary_600.json](summary_600.json), [analysis_summary_600.json](analysis_summary_600.json), [arm_summary_600.csv](arm_summary_600.csv), [paired_triads_600.csv](paired_triads_600.csv), [summary_40q_100.json](summary_40q_100.json), [paired_40q_100.csv](paired_40q_100.csv), [MANIFEST.json](MANIFEST.json).

---

## 1. Experimental Design and Common Schema Constraints

All three arms (`A, B, C`) share the same underlying model (`gpt-6-luna`), unified prompt metadata requirements, and strict canonical schema (`reading-exam.v1.schema.json` / `grammar-types.v1.schema.json`) so observed differences reflect workflow orchestration rather than schema convention drift:

1. **Canonical schema alignment across all arms:** `reading-exam.v1.schema.json` defines strict `QuestionGroup` metadata (`id`, `idx`, `sectionId`, `startIdx`, `endIdx`, singular `instructionMd`, `questions`; `additionalProperties: false`) and is supplied identically as `schema.json` to Arms A, B, and C.
2. **Operational import rules in prompts and `rq2-v2` gates:** Reading prompts and review checklists specify group metadata, inclusive `startIdx`/`endIdx` bounds, single-slot `[1]` completion markers, and Title Case `True`/`False`/`Not Given` options; Grammar prompts and the `rq2-v2` evaluator enforce single-blank (`___`) gap-fill formatting.
3. **Multi-scale native support:** All workflows natively support 10-question Grammar exams, 13-mark single-section Reading exams, and 40-question 3-section (`13 + 13 + 14`) Reading exams.

### Frozen Dataset Manifest & Integrity Locks

| Frozen Artifact | SHA-256 |
| :--- | :--- |
| `reading-blueprints` (`v1`, 30 MAIN + 10 ROBUST + 5 PILOT) | `0dd3340e24fa5ccc84db93953f5af91d91cfa60e61c463d17aaa21c4c966afa9` |
| `reading-schema` (`question-types.v1.schema.json`) | `6345070a86b3271bc2ae348a0afcb33c928b42a1b55346809cb566a21c6478c5` |
| `grammar-blueprints` (`v1`, 30 MAIN + 10 ROBUST + 5 PILOT) | `95e0119c232898d075810fd3cafe14ab50835ede2458ed8c1f02daa081b74def` |
| `grammar-schema` (`grammar-types.v1.schema.json`) | `f91971ca707b3efd06a286f2d4c67c669e24ffd1dc35118769ab1b29d0fc825b` |
| `verifier-corpus-120` | `b4f95c87ef52fc09e547b0a9cdbed9a9457ae60cadd8811881f60baf5d563e16` |
| `reading-blueprints-100` (`v2`, 100 requests: 30 MAIN + 10 ROBUST + 60 EXT) | `5188e87bc9113df219b9216cacdb27d3a5e374a606724850aa958322e09ec713` |
| `grammar-blueprints-100` (`v2`, 100 requests: 30 MAIN + 10 ROBUST + 60 EXT) | `98aa19ade40451a97707b04ed256ec8bcd601fb8f35bb6d9e430f845eee5ed31` |
| `reading-exam-schema` (`reading-exam.v1.schema.json`) | `28689d10407aa0905dc7af061a59cec3c7122731dc82779871c3c2e066f42d22` |
| `full40q-blueprints-100` (`v1`, 100 3-section 40Q exams) | `5b2e6f15ab813e2767f6d55c78577fb2756739097e7e8f9c52cfc04935524f17` |

---

## 2. Single-Unit Paired Benchmark Results (`600` Live Jobs: `N = 100` Reading 13Q + `N = 100` Grammar 10Q × 3 Arms)

Total consumption across all `600` jobs: **`172,481,659` tokens** (`24,070,365` input, `3,694,869` output, `144,716,425` cacheRead, `0` cacheWrite), catalog equivalent cost **`$5.701635`**. Blind evaluation parity across all `600` artifacts: **`0` mismatches**.

### 2.1. Primary Outcomes by Domain (`rq2-v2` Strict Gate Profile)

| Domain & Arm | Pass (`rq2-v2`) | 95% Wilson CI | Pass (`legacy-v1`) | Benchmark Import-Ready* | Initial Pass (`rev-0`) | P50 / Mean Latency (s) | Mean Calls | Tokens / Req | Total Cost (USD) | USD / Req | USD / Pass |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | ---: | ---: | ---: | ---: | ---: |
| **Reading A** (`N=100`) | `81/100` (81.0%) | [72.2%, 87.5%] | `82/100` | `81/100` (81.0%) | `81/100` | 89.1 / 92.7 | 9.56 | 86,021 | 0.401834 | 0.00402 | 0.00496 |
| **Reading B** (`N=100`) | **`98/100` (98.0%)** | **[93.0%, 99.4%]** | **`98/100`** | `98/100` (98.0%)* | `81/100` | 123.8 / 131.3 | 17.99 | 135,961 | 0.626172 | 0.00626 | **0.00639** |
| **Reading C** (`N=100`) | **`98/100` (98.0%)** | **[93.0%, 99.4%]** | **`98/100`** | `97/100` (97.0%) | `0/100` | 245.4 / 248.5 | 62.48 | 1,229,178 | 3.239028 | 0.03239 | 0.03305 |
| **Grammar A** (`N=100`) | `96/100` (96.0%) | [90.2%, 98.4%] | `99/100` | `96/100` (96.0%) | `96/100` | 35.8 / 36.2 | 4.13 | 12,244 | 0.130560 | 0.00131 | 0.00136 |
| **Grammar B** (`N=100`) | **`100/100` (100.0%)** | **[96.3%, 100.0%]** | **`100/100`** | **`100/100` (100.0%)** | `95/100` | 74.4 / 76.8 | 10.71 | 36,363 | 0.291449 | 0.00291 | **0.00291** |
| **Grammar C** (`N=100`) | **`100/100` (100.0%)** | **[96.3%, 100.0%]** | **`100/100`** | **`100/100` (100.0%)** | `99/100` | 199.8 / 213.5 | 43.94 | 225,050 | 1.012593 | 0.01013 | 0.01013 |
| **Combined A** (`N=200`) | `177/200` (88.5%) | [83.3%, 92.2%] | `181/200` | `177/200` (88.5%) | `177/200` | — / 64.5 | 6.84 | 49,133 | 0.532394 | 0.00266 | 0.00301 |
| **Combined B** (`N=200`) | **`198/200` (99.0%)** | **[96.4%, 99.7%]** | **`198/200`** | `198/200` (99.0%)* | `176/200` | — / 104.0 | 14.35 | 86,162 | 0.917620 | 0.00459 | **0.00463** |
| **Combined C** (`N=200`) | **`198/200` (99.0%)** | **[96.4%, 99.7%]** | **`198/200`** | `197/200` (98.5%) | `99/200` | — / 231.0 | 53.21 | 727,114 | 4.251621 | 0.02126 | 0.02147 |

*\*Note on production importer parity: Under the benchmark import-readiness check, Reading B achieves `98/100` vs `97/100` for C (`READ-EXT-68-arm-c` omits `instructionMd`). Under the production `AdminDraftImport.cs` validator, one passing Reading B artifact (`READ-MAIN-21-arm-b`) dropped `sections[0].title` during self-review, placing both Arm B and Arm C at most `97/100` for direct production import. In Reading, Arm C persists passages first (`rev-0`, `complete: false`, `0` questions) before delegating question authoring; `0/100` at `rev-0` reflects this staged workflow.*

### 2.2. Token Breakdown (`600` Jobs)

| Domain & Arm | Input Tokens | Output Tokens | Cache-Read Tokens | Cache-Write Tokens | Total Tokens | C / B Token Ratio |
| :--- | ---: | ---: | ---: | ---: | ---: | :---: |
| Reading A (`N=100`) | 1,254,645 | 414,071 | 6,933,377 | 0 | 8,602,093 | — |
| Reading B (`N=100`) | 2,523,092 | 537,006 | 10,535,961 | 0 | 13,596,059 | — |
| Reading C (`N=100`) | 15,170,526 | 1,315,310 | 106,432,009 | 0 | 122,917,845 | **9.04×** (`−88.9%` for B) |
| Grammar A (`N=100`) | 406,035 | 166,883 | 651,499 | 0 | 1,224,417 | — |
| Grammar B (`N=100`) | 1,084,981 | 321,301 | 2,229,996 | 0 | 3,636,278 | — |
| Grammar C (`N=100`) | 3,631,086 | 940,298 | 17,933,583 | 0 | 22,504,967 | **6.19×** (`−83.8%` for B) |
| **Total (`600` jobs)** | **24,070,365** | **3,694,869** | **144,716,425** | **0** | **172,481,659** | **8.44×** combined (`−88.2%` for B) |

### 2.3. Stratum Disaggregation (`MAIN 30`, `ROBUST 10`, `EXT 60`) and Paired Exact McNemar Tests

| Stratum | Reading A | Reading B | Reading C | Reading Exact McNemar ($b, c, p$) | Grammar A | Grammar B | Grammar C | Grammar Exact McNemar ($b, c, p$) |
| :--- | :---: | :---: | :---: | :--- | :---: | :---: | :---: | :--- |
| **MAIN (`N=30`)** | `25/30` (83.3%) | **`30/30` (100.0%)** | **`30/30` (100.0%)** | `B−A`: (5, 0, $p=0.0625$); `C−B`: (0, 0, $p=1.000$) | `28/30` (93.3%) | **`30/30` (100.0%)** | **`30/30` (100.0%)** | `B−A`: (2, 0, $p=0.500$); `C−B`: (0, 0, $p=1.000$) |
| **ROBUST (`N=10`)** | `7/10` (70.0%) | `9/10` (90.0%) | `10/10` (100.0%) | `B−A`: (3, 1, $p=0.625$); `C−B`: (1, 0, $p=1.000$) | `9/10` (90.0%) | **`10/10` (100.0%)** | **`10/10` (100.0%)** | `B−A`: (1, 0, $p=1.000$); `C−B`: (0, 0, $p=1.000$) |
| **EXT (`N=60`)** | `49/60` (81.7%) | **`59/60` (98.3%)** | `58/60` (96.7%) | `B−A`: (10, 0, $p=0.0020$); `C−B`: (1, 2, $p=1.000$) | `59/60` (98.3%) | **`60/60` (100.0%)** | **`60/60` (100.0%)** | `B−A`: (1, 0, $p=1.000$); `C−B`: (0, 0, $p=1.000$) |
| **ALL (`N=100`)** | `81/100` (81.0%) | **`98/100` (98.0%)** | **`98/100` (98.0%)** | **`B−A`: (18, 1, $p=7.63\times 10^{-5}$)**; **`C−A`: (19, 2, $p=2.21\times 10^{-4}$)**; `C−B`: (2, 2, $p=1.000$) | `96/100` (96.0%) | **`100/100` (100.0%)** | **`100/100` (100.0%)** | `B−A`: (4, 0, $p=0.125$); `C−A`: (4, 0, $p=0.125$); `C−B`: (0, 0, $p=1.000$) |

**Combined `N = 200` paired exact McNemar:** `B − A`: $b=22, c=1, p=5.722\times 10^{-6}$; `C − A`: $b=23, c=2, p=1.943\times 10^{-5}$; `C − B`: $b=2, c=2, p=1.000$.

### 2.4. Sequential 4-Gate Funnel & Arm B Self-Review Recovery (`rq2-v2`)

| Domain & Arm | Execution | JSON Valid | Contract / Schema | Domain Rules | Arm B Initial Invalid JSON Recovery |
| :--- | :---: | :---: | :---: | :---: | :--- |
| Reading A | `100/100` | `93/100` | `83/100` | `81/100` | — |
| Reading B | `100/100` | `100/100` | `98/100` | `98/100` | `7/7` invalid JSON drafts recovered to valid JSON; `6/7` passed all 4 gates (`17/19` total initial failures repaired to PASS) |
| Reading C | `100/100` | `99/100` | `98/100` | `98/100` | — |
| Grammar A | `100/100` | `99/100` | `99/100` | `96/100` | — |
| Grammar B | `100/100` | `100/100` | `100/100` | `100/100` | `3/3` invalid JSON drafts recovered; `3/3` passed all 4 gates (`5/5` total initial failures repaired to PASS) |
| Grammar C | `100/100` | `100/100` | `100/100` | `100/100` | — |

### 2.5. Failure Taxonomy (`27/600` Failures)

Zero `FIELD_UNKNOWN` group metadata errors and zero `WORD_LIMIT_MISSING` errors occurred across the 600 single-unit jobs:

- **Reading Arm A (`19/100` fails):** `7` `INVALID_JSON` (malformed/truncated single-shot JSON with no repair budget), `7` `WORD_LIMIT_EXCEEDED`, `3` schema/type errors (`READ-ROBUST-01`, `READ-ROBUST-02`, `READ-EXT-87`), `1` `PASSAGE_TOO_LONG` (`READ-EXT-42`), and `1` `COMPLETION_ANSWER_NOT_IN_PASSAGE` (`READ-EXT-64`).
- **Reading Arm B (`2/100` fails):** `READ-ROBUST-07` retained a 3-word answer exceeding the 2-word limit; `READ-EXT-65` recovered valid JSON syntax yet retained a schema/option-index defect after 2 self-review rounds.
- **Reading Arm C (`2/100` fails + `1` import-readiness gap):** `READ-EXT-43` exited without writing `exam.json` (`MISSING_ARTIFACT`); `READ-EXT-82` terminated with `0` questions (`PILOT_COMPLETENESS_REQUIRED`). In addition, `READ-EXT-68` passed `rq2-v2` (`score=100`) yet omitted `instructionMd` on its 3 question groups.
- **Grammar Arm A (`4/100` fails):** `3` `GAP_FILL_BLANK_FORMAT` (`GRAM-MAIN-15`, `GRAM-MAIN-23`, `GRAM-ROBUST-04`) plus `1` `INVALID_JSON` (`GRAM-EXT-82`).
- **Grammar Arm B & Arm C:** `0/100` failures (`100%` pass & `100%` import-ready).

### 2.6. Cost-Efficiency Summary (`N = 100` per Domain)

On both short-form domains, **Arm B matches Arm C identically on technical pass rate (`98.0%` Reading, `100.0%` Grammar; combined `99.0%`)** while sharply reducing resource usage:

- **Reading 13Q (`N = 100`):** Arm C costs **`5.17×`** Arm B per passing exam (`$0.03305` vs. `$0.00639`; Arm B saves **`80.7%`**), uses **`9.04×`** more tokens (`1.23M` vs. `136K`/req; Arm B saves **`88.9%`**), and takes **`1.98×`** P50 latency (`245.4s` vs. `123.8s`).
- **Grammar 10Q (`N = 100`):** Arm C costs **`3.47×`** Arm B per passing exam (`$0.01013` vs. `$0.00291`; Arm B saves **`71.2%`**), uses **`6.19×`** more tokens (`225K` vs. `36K`/req; Arm B saves **`83.8%`**), and takes **`2.68×`** P50 latency (`199.8s` vs. `74.4s`).
- **Combined (`N = 200`/arm):** Arm C costs **`4.63×`** Arm B (`$4.251621` vs. `$0.917620`; Arm B saves **`78.4%`**) and consumes **`8.44×`** more tokens (`145.42M` vs. `17.23M`; Arm B saves **`88.2%`**).

---

## 3. Full 40-Question IELTS Academic Reading Benchmark (`100` Exams × `3` Arms = `300` Full Exams)

All 3 arms (`A, B, C`) were evaluated across **`N = 100` paired full-length IELTS Academic Reading examinations** (`FULL40-01`..`FULL40-05`, `FULL40-006`..`FULL40-100`, frozen in `.generation/reading/requests/full40q-blueprints-100.v1.json`). Each examination comprises **3 passages (`700–950` words each, ~2,400 words total), 9 question groups, and 40 independently scored single-slot marks (`13 + 13 + 14`)** spanning `TRUE_FALSE_NOT_GIVEN`, `YES_NO_NOT_GIVEN`, `MULTIPLE_CHOICE_SINGLE`, `SUMMARY_COMPLETION`, `SENTENCE_COMPLETION`, and `SHORT_ANSWER`.

Total consumption across all `300` full exams: **`238,590,414` tokens** (`31,180,266` input, `3,274,884` output, `204,135,264` cacheRead, `0` cacheWrite), total catalog cost **`$6.796821`**, `0` crashes (`1` Arm B timeout, `2` Arm C timeouts at 600s cap).

### 3.1. Primary Outcomes (`N = 100` Paired 40-Question Exams)

| Arm | Pass & Import-Ready | 95% Wilson CI | Initial Pass (`rev-0`) | Repaired / Regressed | P50 / Mean / P95 Latency (s) | Mean Calls | Tokens / Exam | Total Cost (USD) | USD / Exam | USD / Pass |
| :--- | :---: | :---: | :---: | :---: | :---: | ---: | ---: | ---: | ---: | ---: |
| **Arm A (Direct)** | `43/100` (43.0%) | [33.7%, 52.8%] | `43/100` | `0 / 0` | 146.8 / 155.3 / 267.0 | 14.84 | 167,270 | 0.655006 | 0.00655 | 0.01523 |
| **Arm B (Self-Review)** | `66/100` (66.0%) | [56.3%, 74.5%] | `43/100` | **`+23 / 0`** | 213.1 / 217.8 / 321.2 | 25.86 | 247,377 | 0.969118 | 0.00969 | **0.01468** |
| **Arm C (Multi-Agent)** | **`84/100` (84.0%)** | **[75.6%, 89.9%]** | `84/100` | — | 311.8 / 334.1 / 506.0 | 66.92 | 1,971,257 | 5.172697 | 0.05173 | 0.06158 |

*Every passing 40-question exam across all three arms (`43/43`, `66/66`, `84/84`) satisfied `100%` operational import-readiness (note `FULL40-036-arm-c` satisfied schema and 40-mark parity with 3 question groups rather than 9). Arm B's identical `43/100` initial pass rate (`rev-0`) matches Arm A (`43/100`), confirming prompt parity; sequential self-review repaired `23/57` failing drafts with `0` PASS-to-FAIL regressions.*

### 3.2. Token Breakdown & Paired Exact McNemar Significance (`N = 100` 40Q Exams)

| Arm | Input Tokens | Output Tokens | Cache-Read Tokens | Total Tokens | Exact Paired McNemar Tests (`N = 100`) |
| :--- | ---: | ---: | ---: | ---: | :--- |
| **Arm A** | 1,542,226 | 712,114 | 14,472,675 | 16,727,015 | **`B − A` (`+23.0 pp`):** $b=35, c=12, \mathbf{p=1.09\times 10^{-3}}$ |
| **Arm B** | 3,018,367 | 918,546 | 20,800,801 | 24,737,714 | **`C − A` (`+41.0 pp`):** $b=49, c=8, \mathbf{p=2.72\times 10^{-8}}$ |
| **Arm C** | 26,619,673 | 1,644,224 | 168,861,788 | 197,125,685 | **`C − B` (`+18.0 pp`):** $b=29, c=11, \mathbf{p=6.43\times 10^{-3}}$ |
| **Total (`300` exams)** | **31,180,266** | **3,274,884** | **204,135,264** | **238,590,414** | All three pairwise differences are statistically significant at $\alpha = 0.01$. |

### 3.3. Failure Summary (`107/300` Failures) & Economic Ratios

- **Arm A (`57/100` fails):** `9` `MISSING_ARTIFACT`, `25` schema violations (including `2` option-level extra field errors in `FULL40-081` and `FULL40-090`), `13` non-verbatim completion answers, `8` `WORD_LIMIT_EXCEEDED`, `7` `MEMBERSHIP_INVALID`, `6` `EMPTY_SECTIONS`.
- **Arm B (`34/100` fails):** `10` `MISSING_ARTIFACT` + `1` `TIMED_OUT`, `17` schema errors, `5` `COMPLETION_ANSWER_NOT_IN_PASSAGE`, `5` `EMPTY_SECTIONS`, `4` `WORD_LIMIT_EXCEEDED`, `0` self-review regressions.
- **Arm C (`16/100` fails):** `5` stalled after passage authoring (`q=0`), `2` stopped at 13 questions, `2` timed out at 600s, `1` invalid JSON, and `6` authored all 40 questions with a localized defect (`2` `COMPLETION_ANSWER_NOT_IN_PASSAGE`, `1` `WORD_LIMIT_MISSING`, `1` `WORD_LIMIT_EXCEEDED`, `1` `BLANK_MARKER_DUPLICATE`, `1` `SCHEMA_UNEVALUATED_PROPERTIES`).
- **Exact Unrounded Resource Ratios (`40Q N = 100`):**
  - Arm C vs. Arm B: **`5.34×`** cost per exam (`$0.05173` vs. `$0.00969`), **`4.19×`** cost per passing exam (`$0.06158` vs. `$0.01468`; B saves **`76.2%`** per pass), **`7.97×`** tokens per exam (`1.97M` vs. `247K`; B saves **`87.5%`**), and **`1.46×`** P50 latency (`311.8s` vs. `213.1s`).
  - Arm B vs. Arm A: Arm B is `+23.0 pp` more reliable (`p = 0.00109`) and `3.6%` cheaper per passing exam (`$0.01468` vs. `$0.01523`).

### 3.4. Cross-Scale Synthesis (`900` Live Jobs: `10Q` vs. `13Q` vs. `40Q`)

1. **Complexity threshold for monolithic multi-agent benefit:** On 10-question Grammar (`100%` vs. `100%`, $p=1.000$) and 13-question single-passage Reading (`98%` vs. `98%`, $p=1.000$), single-agent self-review (`B`) matches multi-agent + verifier (`C`) at `3.47×`–`5.17×` lower cost. On monolithic 40-question 3-passage exams (~2,400 words, 9 groups, 40 marks), Arm C achieves a statistically significant reliability advantage (`84.0%` vs. `66.0%` for B, $p=6.43\times 10^{-3}$; vs. `43.0%` for A, $p=2.72\times 10^{-8}$) at `4.19×` higher cost per passing exam.
2. **Projected modular composition (candidate hypothesis — unvalidated):** Composing a 40-question IELTS Reading paper (`13 + 13 + 14` questions) from three independent single-passage Arm B runs projects $p_{13}^2 p_{14} \approx 0.98^3 \approx 94.1\%$ composite compliance under the unverified assumptions of independence and equal pass probability on the 14-question section ($p_{14}=p_{13}$), at **`31.1%–32.4%`** of Arm C's cost (`$0.01917/pass` retaining passing sections or `$0.01996/pass` under full-batch retry, i.e., `3.09×–3.21×` cheaper than C), `~4.83×` fewer tokens (`~408K` vs. `1.97M`), and an empirical parallel median latency estimate of `max(T₁, T₂, T₃) ≈ 153.2 s` (`P79.4` of Reading B) assuming zero resource contention. Direct end-to-end validation on `13 + 13 + 14` structure and cross-passage constraints remains future work.

---

## 4. Scope Boundaries and Pedagogical Limitation

All pass rates reported here verify **deterministic technical compliance and import-readiness** (`schema`, `hierarchy`, `verbatim grounding`, `word limits`, `mark parity`, `single-blank grammar format`). They do **not** measure psychometric difficulty, distractor plausibility, or pedagogical quality, which require blind human evaluation by qualified IELTS examiners using the QGEval rubric (`benchmarks/export-rq2-blind-pack.mjs`, synchronized to the 900-run artifacts before handoff).

---

## 5. Reproducibility Guide

### 5.1. Offline Verification (No Live LLM Required)

```bash
cd services/generation-harness
npm run typecheck
npm run benchmark:rq2:verify
node --test .generation/verifier/test/sp3-metadata-normalization.test.mjs
```

### 5.2. Re-Analyzing the Saved Summary Artifacts

```bash
cd services/generation-harness
node --input-type=module -e "import { verifyExtended100Datasets } from './benchmarks/run-rq2-benchmark.mjs'; console.log(verifyExtended100Datasets());"
sha256sum .generation/reading/requests/full40q-blueprints-100.v1.json
```

### 5.3. Live Reproduction (Requires Configured Model Provider Credentials)

Configure model provider credentials via the standard harness configuration CLI (`npm run config -- --help`) or environment variables, then execute:

```bash
cd services/generation-harness

# 1. Extended 600-job benchmark (100 Reading + 100 Grammar x Arms A, B, C)
node benchmarks/run-rq2-benchmark.mjs \
  --domain=all \
  --suite=extended100 \
  --arm=A,B,C \
  --provider=openai-codex \
  --model=gpt-6-luna \
  --repair-invalid-json \
  --concurrency=3 \
  --max-budget-usd=20 \
  --out-dir=benchmarks/runs/sp3-repro-600

# 2. Full 40-Question IELTS Reading Benchmark (100 exams x Arms A, B, C = 300 full exams)
for arm in A B C; do
  for idx in $(seq 1 100); do
    node benchmarks/run-40q-live-benchmark.mjs \
      --arm=$arm \
      --exam-index=$idx \
      --provider=openai-codex \
      --model=gpt-6-luna \
      --timeout=600
  done
done
```
