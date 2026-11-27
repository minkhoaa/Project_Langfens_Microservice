---
name: reading-verification
description: Evidence-based verification gates, targeted repair routing for detected flaws, revalidation of modified components, and completion readiness criteria.
---

# Reading Verification

Verification gates, targeted repair routing, and completion readiness criteria.

## Completion Gates Checklist

The workflow cannot report `PASS` or readiness without concrete proof across all six gates:

| Gate | Verification Check | Required Evidence | Tool Used |
|---|---|---|---|
| **Gate 1: Structure** | Canonical schema & hierarchy | Zero structural FAIL or ERROR; for the 13-mark pilot also require PILOT_13_MARKS PASS: complete artifact, embedded passage and 13 independently scored one-slot Questions | `validate_exam` with `pilot:true` |
| **Gate 2: Evidence** | Passage quote & span grounding | Exact UTF-16 start/end matching passage text for all keys (`EVIDENCE_SPAN` PASS; mechanical matching does not prove semantic entailment, contradiction or NOT GIVEN absence) | `verify_evidence` |
| **Gate 3: Projection** | Privacy & public delivery | Zero leaked answer keys, notes, or private flags in public view (`inspect_delivery_projection` PASS). Fresh context is not OS filesystem isolation; do not claim blind isolation without enforcement. | `inspect_delivery_projection` |
| **Gate 4: Parity** | Scoring & grading format | Serialization and grading compatibility verified. When backend UUID identities are unavailable, test at most once to document the limitation; do not repeat across all items. | `check_grading_parity` |
| **Gate 5: Independent Reviews** | Quality review sign-off | Both independent reports: reviewer, full artifact SHA-256, native child run/session reference, public-first derived answers before private key comparison, actual toolCallIds/check results, findings and unresolved issues; cross-check against native transcripts/metadata, not reviewer self-attestation alone | `subagent` persisted reports + native transcripts |
| **Gate 6: Evidence Preservation** | Durable artifacts | `exam.json`, review reports, and execution metrics preserved in workspace | `write` / filesystem |

## Runtime completion boundary

`validate_exam` consumes an existing `reading.completion.json` from runtime cwd for both full exams and pilots; `pilot:true` additionally requires the pilot completion boundary even without a manifest. It returns the existing provenance gate as `data.completionGate`. Use a root saved artifact reference; inline/reconstructed or substituted targets cannot complete verification. The Reading extension also appends a visible, durable `reading-completion` verdict at native `agent_before_settle`, even when a model skips validation. JSON CLI emits it as `entry_appended`. A reviewer prose PASS or process exit 0 is not this verdict. Missing/stale reports, absent derivations, wrong SHA-256 bindings and private reads before a successful native persistence result remain UNVERIFIED or FAIL. Keep STRUCTURE, SEMANTIC, IELTS, FACTUAL_VERIFICATION, BACKEND_PARITY and REVIEW_PROVENANCE separate.

The external factual stage is mandatory. Delegate `fact-checker` independently with the same frozen public projection and all passages, not answer keys or other reviews. Bind `factualReport` to the native returned sessionId/sessionFile plus exact report/transcript hashes. Its structured claim report must follow `agents/fact-checker.md`: exact artifact/projection/passage hashes, complete claim coverage declaration, agreeing verdicts, and citations bound to successful `retrieve_source` results by retrievalId, URL, full content hash and exact excerpt hash. The gate audits all public reads, successful source results, report persistence and normal terminal state. Missing/stale/fabricated/incomplete evidence is UNVERIFIED. `FACTUAL_NATIVE_TRANSCRIPT: PASS` means plumbing audit only. Mock fixtures, injected mocks and unsigned local transcripts cannot establish real external evidence or independent factual sign-off; factual publication readiness remains UNVERIFIED. A controlled live review requires separate operator approval, a provider budget and an exact-host allowlist; this checklist does not grant them.

See `../../BLIND_REVIEW_WORKFLOW.md` for the prepared native two-reviewer protocol, exact evidence manifest and persistence command. During blind solving, read only the public projection and passage and persist all 13 derivations BEFORE private canonical tools or key access. Native transcript verification is not OS filesystem isolation. An optional hash-bound `backendEvidence` reference now imports a fresh full-suite .NET execution receipt with raw TRX and current source/binary hashes. `backendFixtureParity` (`backendParity` legacy alias) is EF Core InMemory ONLY; `backendRuntimeEvidence` remains UNVERIFIED without PostgreSQL/API integration. No inline/narrative PASS suffices. Publication remains false (`publicationIntegration: NOT_IMPLEMENTED`); do not repeat grading or inference just to chase PASS. After asynchronous reviewers are terminal, preserve native receipts/configuration and recompute from current files: old completion entries and launch receipts are not authority.

## Targeted Repair Protocol

When a reviewer reports a material flaw (FAIL or Blocker finding):
1. **Route to the Responsible Author**:
   - Passage flaw (unsupported fact, internal contradiction, insufficient text) -> `passage-author`. Do not dispatch passage repairs for optional editorial preferences (e.g. style or untargeted scientific nuance). A passage edit invalidates all subsequent passage offsets, forcing an expensive full-suite span recomputation and re-verification cascade.
   - Question flaw (ambiguous key, bad distractor, missing marker, format error) -> `question-author`.
2. **Targeted Handoff**:
   - Send only the specific finding: question index/ID, issue description, suggested correction.
   - Do NOT transfer full chat transcripts or re-author untouched items.
3. **Revalidate Changed Components**:
   - Author repairs only the affected item in `exam.json`.
   - Validate modified question with `validate_question`.
   - Validate exam structure with `validate_exam`.
   - Do NOT restart successful stages (e.g. if question 4 was repaired, do not re-author the passage or questions 1-3).
4. **Targeted Re-Review**:
   - Re-request review ONLY from the reviewer who flagged the issue, and re-review ONLY the changed items and their evidence spans.
   - If both reviewers flagged issues on the item, both re-review.
5. **Iteration Cap**:
   - Maximum 2 material repair rounds per generation workflow, counting rollbacks. Optional editorial suggestions do not trigger another author/review cycle. A defensible alternative answer is material, never editorial.
   - If defects persist after 2 iterations, stop immediately with `BLOCKED: <unresolved issues>`.
   - Unproductive looping is strictly prohibited.

## Fail-Closed / Unverified Stop Rule

- Distinguish four distinct quality axes: (1) mechanical evidence matching (`verify_evidence` UTF-16 substring matching only, always reports semanticStatus UNVERIFIED); (2) semantic entailment (propositional truth, contradiction, whole-passage absence reasoning for Not Given); (3) factual accuracy (authoritative scientific and historical facts; passage internal consistency); and (4) IELTS examination standards (authentic task design, rubrics, Section 1 difficulty ceiling, distractor plausibility, 13-mark scoring parity).
- No quality PASS from prose, structural PASS or native `acceptance.evidenceStatus=attested`. Reviewer assertions in prose alone do not establish independent quality PASS: transcripts and reports must show public-first derivation before private key comparison. Missing, stale, primed, failed or unverifiable specialist reports block quality PASS. Do not feed expected answers or verdict cues to reviewers; parent-run validation cannot repair a specialist's missing execution.
- Native output persistence (`output` + `outputMode: "file-only"`) preserves reports without reviewer write authority or copying full reports through every context. Inspect the returned output/session/metadata references; do not guess paths. Fresh context is not filesystem isolation or proof of blind review. Do not claim filesystem-blind isolation without physical enforcement.
- Group instructions are available in validate_exam, not standalone validate_question. WORD_LIMIT_CONTEXT_UNAVAILABLE alone is not an artifact defect. Keep successful stages; do not regenerate or reverse cosmetic instruction edits merely to obtain an impossible overall PASS.
- After one corrected invocation still fails, stop the capability UNVERIFIED and preserve diagnostics. Missing backend identities are a shared blocker, not 13 reasons to retry parity. Test parity at most once on a representative item.
- If any gate fails or quality cannot be established:
  - Stop immediately with `BLOCKED` or `UNVERIFIED`.
  - Report the exact blocking reason, failed check, and unresolved findings.
  - Never fabricate evidence, invent UUIDs, or claim publication approval from structure alone.
