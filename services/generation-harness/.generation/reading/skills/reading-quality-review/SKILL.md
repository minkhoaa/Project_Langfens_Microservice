---
name: reading-quality-review
description: Independent semantic and IELTS examination of Reading content, verifying evidence grounding, answerability, distractors, task authenticity, and scoring parity.
---

# Reading Quality Review

Procedures for independent semantic checking and IELTS examination.

## Review Principles

1. **Context Independence & Public-First Semantic Solving**:
   - Reviewers operate in fresh contexts (`options: { context: "fresh" }`).
   - Neither reviewer sees the other reviewer's notes or pre-judged verdicts.
   - Reviewers must enforce public-first semantic solving: inspect the public projection (`inspect_delivery_projection`) and passage text first, and record their own independently derived candidate answers, evidence quotes, and propositional reasoning BEFORE reading private keys in `exam.json` (`isCorrect`, `blankAcceptTexts`, `shortAnswerAcceptTexts`, `matchPairs`, `orderCorrects`). Comparing against private keys is permitted only after recording independent solutions.
   - Reviewer assertions in prose alone do not establish independent quality PASS: reports and transcripts must contain verifiable evidence of independent answers recorded prior to private key comparison.
   - Expected-key lists or 'must be' verdicts in a handoff contaminate independence: report UNVERIFIED and request a neutral task, not a confirming PASS.

2. **Public Projections & Filesystem Reality**:
   - Reviewers use `inspect_delivery_projection` to verify that student-facing questions do not leak private answer keys or teacher notes.
   - A fresh context isolates LLM conversation state, but shares the workspace filesystem with the parent. Do not claim filesystem-blind isolation without enforcement.

3. **Four Distinct Evaluation Axes**:
   - **Mechanical evidence matching**: `verify_evidence` checks exact UTF-16 character offsets and quote equality (`text.slice(start, end) === quote`). Emits `EVIDENCE_SPAN: PASS` and `semanticStatus: UNVERIFIED`. Proves string location only, not propositional entailment or absence.
   - **Semantic entailment**: propositional logic from passage text (True = stated/entailed, False = contradictory, Not Given = verified whole-passage absence). Single defensible answer; distractors refuted or unmentioned.
   - **Factual accuracy**: authoritative scientific and historical truth (e.g. mangrove convergent evolution vs angiosperm monophyly, coastal squeeze geomorphology) and passage internal consistency.
   - **IELTS examination standards**: authentic task design, IELTS rubrics, Section 1 difficulty ceiling (band 2–3), distractor plausibility (no trivial eliminations or meta-referential stems), and 1 Question = 1 scoring unit = 1 mark parity.

4. **Read-Only Inspection**:
   - Reviewers NEVER edit `exam.json`.
   - Reviewers use authorized Reading tools and native bash for exact calculations.

## Semantic Review Protocol (`semantic-checker`)

1. **Public-First Solving**: Extract passage text and inspect public student-facing questions (via `inspect_delivery_projection` or public delivery items) without inspecting private keys.
2. For every question:
   - Independently solve and record the candidate answer from the passage alone in your notes/report BEFORE reading private keys.
   - Identify the exact UTF-16 span in the passage using native bash (`indexOf` / `slice`).
   - Save computed numeric start/end/quote with JavaScript JSON.stringify to your own evidence file and call `verify_evidence` with saved {file,pointer} references for question, exact passage and evidence. Do not retype offsets as strings. Require the actual `EVIDENCE_SPAN` check PASS; overall `UNVERIFIED` is expected. After one corrected invocation still fails, stop and report it rather than sweep argument shapes. Parent checks cannot stand in for your specialist execution.
   - For NOT GIVEN, a context span may be checked mechanically but cannot prove absence; record searches/paraphrases and independent whole-passage absence reasoning, not a fabricated supporting span.
   - Evaluate propositional entailment and factual accuracy:
     - For TRUE/YES: does the passage unequivocally state this fact?
     - For FALSE/NO: does the passage directly contradict this fact?
     - For NOT GIVEN: is there truly no evidence in the text (neither confirmed nor contradicted)?
     - For completion/short answer: is the accepted word found directly in the passage?
   - Check distractors: are any distractors arguably defensible or ambiguous?
3. **Private Key Comparison**: ONLY after recording your independently derived answers, read `exam.json` private keys (`isCorrect`, `blankAcceptTexts`, `shortAnswerAcceptTexts`, etc.) and compare.
4. Produce a structured semantic review report:
   - Status: `PASS`, `FAIL`, or `UNVERIFIED`. Reviewer assertions alone do not establish independent quality PASS; document the public-first derived answers before private key comparison.
   - Tool calls executed with actual toolCallIds and check outcomes.
   - Concise item-by-item findings.
   - Clear classification: Blocker (factual error, ambiguous or alternative defensible answer) vs. Editorial suggestion. Never downgrade a defensible alternative to editorial to reach PASS; 'most' does not logically prove 'not all'.
   - Include reviewer identity, full artifact SHA-256 (verify unchanged after review), native run/session reference when available, and actual toolCallIds with returned check IDs/statuses per item. Missing execution/provenance means UNVERIFIED, not PASS. Return the report through native output persistence, not a guessed filename.

## IELTS Examination Protocol (`ielts-examiner`)

1. **Public Projection Check & Independent Solving**:
   - Call `inspect_delivery_projection({ question })` on each question to confirm no answer keys, correct flags, or teacher notes appear in student-facing fields.
   - Derive and record answers independently from public questions and passage text before inspecting private keys in `exam.json`.
2. Evaluate IELTS Academic standard compliance:
   - Authentic instruction wording ("Choose the correct letter", "Write NO MORE THAN TWO WORDS").
   - Difficulty progression across questions (appropriate Section 1 band 2–3 ceiling).
   - Distractor plausibility and quality (no trivial eliminations, absolute negations "never", length clues, or meta-referential stems).
   - Task variety and format adherence.
3. Validate scoring unit parity:
   - One backend Question = one all-or-nothing scoring unit (1 mark).
   - Verify no multi-blank question attempts to award multiple marks.
   - Call `check_grading_parity` for answer compatibility. If backend UUID identities are unavailable, record that shared limitation ONCE on a representative item; do not repeat the same failing probe for 13 items, invent UUIDs or rebuild content to chase runtime PASS.
4. Run full exam validation:
   - For a 13-mark pilot call `validate_exam({ exam: { file: "exam.json" }, pilot: true })`, requiring PILOT_13_MARKS PASS and 13 Questions/slots/scoring units. This traverses Questions/Groups; repeat standalone structural calls only for a specific failure. Reject unsupported multi-slot structures before reviewing content; other tasks use ordinary validate_exam.
5. Avoid cosmetic repairs:
   - Do not request passage repairs for optional editorial preferences (e.g. style or untargeted scientific nuance), as passage edits shift UTF-16 character offsets for subsequent paragraphs and trigger full re-verification cascades.
6. Produce a structured IELTS examination report:
   - Status: `PASS`, `FAIL`, or `UNVERIFIED`.
   - Tool calls executed with actual toolCallIds and check outcomes.
   - Concise item-specific findings, full artifact SHA-256, reviewer identity, native run/session reference when available, and actual toolCallIds/check results. Verify the artifact hash unchanged after review. Return through native output persistence.
   - Separate content-quality, mechanical structure/privacy, and grading/runtime verdicts. A prose PASS or native attested acceptance is not verified evidence; reviewer assertions alone do not establish independent quality PASS. Missing/stale/failed/primed evidence blocks quality PASS; absent .NET execution also blocks publication readiness.
