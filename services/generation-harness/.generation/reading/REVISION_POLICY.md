# IELTS Reading Generation Revision & Repair Policy

This document defines the formal boundaries, revision handling, and bounded repair loop for the IELTS Reading generation workflow (Arm C and pilot runs).

---

## 1. Definition of a Repair Round

- **Unit of Measurement**: A **Repair Round** is defined as a discrete orchestration dispatch where the parent coordinator routes reviewer findings or validation defects to an authoring specialist (`passage-author` or `question-author`) to produce an updated artifact revision.
- **Independence from Raw Tool Calls**: A repair round is **not** inferred from individual tool calls, file writes, or shell commands. It begins when a targeted repair task is dispatched and concludes when the updated artifact is validated and submitted for re-review.
- **Rollbacks Count as Repairs**: Any reversion to a previous artifact state counts as a repair round. No revision may masquerade as a "no-op" reset to bypass bounds.

---

## 2. Hard Bounds on Repair Cycles

- **Maximum Bounds**: A maximum of **2 material repair rounds** are permitted per generation job (`round <= 2`).
- **Fail-Closed Gate**: If any reviewer reports unresolved material defects or if validation fails after Round 2, the workflow must stop immediately with status `UNVERIFIED` or `BLOCKED`.
- **No Infinite Loops**: Indefinite repair loops, repeated cosmetic edits, and dead-option regenerations are strictly prohibited.

---

## 3. Revision Integrity & Anti-Stale Review Policy

- **Cryptographic Hash Binding**: Every review receipt produced by `semantic-checker` or `ielts-examiner` is bound to the exact SHA-256 hash of the artifact (`exam.json`) it inspected.
- **Immediate Invalidation on Mutation**: When an author modifies `exam.json`, its SHA-256 hash changes. All existing reviewer receipts bound to previous hashes are immediately rendered **STALE** and **INVALID**.
- **No Receipt Tampering**: Under no circumstances may a parent agent or adapter doctor an old reviewer report by patching in the new SHA-256 hash. Falsifying hash bindings to preserve a PASS verdict is a research integrity violation.

---

## 4. Re-Review Policy for Controlled Pilot

- **Full Revision Re-Review**: For the controlled research pilot, when a repair modifies `exam.json`, the affected reviewer specialist must re-evaluate the **entire new revision** in a fresh context (`options: { context: "fresh" }`).
- **Deferred Item-Level Provenance**: Selective item-only review patching is deferred to future work. Full artifact re-review guarantees that localized question edits do not induce cross-item regressions, passage span offsets, or numbering collisions.
- **Public-First Solving**: Re-reviewers must continue to follow public-first derivation (solving from `exam.delivery.json` without access to private answer keys) before performing key comparison.

---

## 5. Cost Attribution & Acceptance Separation

- **Generation vs Evaluation Cost**: Reviewer runs and targeted repairs executed during Arm C remain classified as **generation cost**. The independent Common Evaluator (`evaluator.ts`), executed after all arms conclude, represents **evaluation cost**.
- **Acceptance Independence**: `researchAcceptance` (`PASS | FAIL | UNVERIFIED`) is established strictly by the Common Evaluator based on canonical schema compliance, 13-question structure, distractor distinctness, and verbatim passage grounding. Specialist receipts are treated as process evidence and do not confer an unfair scoring bonus to Arm C.
