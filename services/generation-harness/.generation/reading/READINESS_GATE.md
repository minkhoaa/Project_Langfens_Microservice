# Controlled factual review readiness gate

## Decision

**LIVE REVIEW READY — controlled direct-URL review only.** This is an integration/test readiness decision, not scientific sign-off, network authorization, or publication approval.

**Publication: UNVERIFIED; `publicationReady: false`.** No genuine independent content review, external source retrieval, or live model inference was performed. All reviewer verdicts in tests are explicitly simulated. The native completion boundary still refuses publication readiness.

Three Luna verification lanes ran concurrently through native Pi Subagents, read-only against the dirty checkout. Their findings were integrated afterward by a single writer at a time. A fresh-context Luna reviewer subsequently found no blocking defect in the bounded readiness patch; that reviewer inspected evidence but did not independently rerun tests or review exam content.

## 1. Native registration, discovery and invocation

- The existing `.generation/extensions/reading.ts` remains unchanged by this task. It registers the 13 existing Reading/builder tools and the authoritative `agent_before_settle` completion hook.
- `agents/fact-checker.md` explicitly loads that extension **and** `source-retrieval.ts`. The latter registers `retrieve_source` using public `api.registerTool`. It is not redundantly registered in the parent Reading tool factory.
- `test/native-readiness.test.mjs` discovers the actual configured role using native `discoverAgents`, then runs it through native `executeSubagent` with a reasoning-capable faux provider. Its observed provider loadout is exactly **`bash`, `read`, `retrieve_source`**; `write`, `edit`, `subagent`, and unrelated Reading tools are absent.
- The test observes **`reasoning: minimal` in provider options**, executes `retrieve_source`, validates the returned offline-fixture provenance, and verifies successful native tool-result and normally stopped terminal transcript records. This is runtime evidence, not merely a frontmatter assertion.
- Native foreground execution is tested. A domain-specific detached/live-provider fact-checker run has not been performed. Native Subagents' own detached/runtime regressions remain separately covered.

## 2. Retrieval security implemented and tested

`source-transport.ts`, `source-retrieval.ts`, and `test/retrieval-security.test.mjs` cover:

- All resolved addresses must be valid public IPs; mixed public/private DNS answers fail closed.
- IPv4 private/internal, loopback, link-local, shared, documentation, multicast and reserved ranges; IPv6 scoped/non-global, mapped/compatible, transition and special-purpose ranges; alternate IPv4 URL encodings.
- Native HTTP(S) transport pins a validated IP using request-local lookup while retaining the original URL hostname for Host/TLS identity. Pooling is disabled. The transport cannot perform a second unvalidated DNS lookup.
- Every redirect repeats URL, authorization and DNS validation. Authorization is exact-host, never inherited by an unrelated redirect destination. Controlled live transport requires HTTPS.
- A single deadline covers DNS, response headers, redirects and body streaming. Pre-abort, cancellation while reading, noncooperative mocked operations and noncooperative cleanup are bounded. Body readers/responses are cancelled on rejection.
- Streaming byte limits reject excess bytes even with a lying Content-Length; invalid/oversized limits fail closed. Excerpts are hard-bounded independently.
- An explicit MIME allowlist, content-encoding rejection, malformed redirect handling and stable sanitized transport errors.
- Offline URL fixtures never resolve DNS. Default real transport is disabled in offline mode, even if an allowlist is present.

Tests use deterministic resolver/request/fetch/stream mocks, including the actual pinned transport's lookup seam. No external HTTP/TLS handshake was performed; real DNS, certificate validation and provider compatibility remain live capabilities to verify under separate approval.

## 3. Evidence authenticity safeguards

- Fixture and injected resolver/transport results are labelled `offline-fixture` or `injected-mock`, never genuine `live-network` evidence.
- Native source tool results include a stable `retrievalId`. Reports bind each citation to a completed successful native retrieval by that ID, URL, source metadata, full document-text hash and exact excerpt hash. Provider-rewritten tool IDs are not mistaken for native IDs.
- `factual-provenance.ts` requires exact report/transcript hashes, native session identity, artifact **and** projection bindings, all public inputs, structured claim coverage for every passage, matching verdict fields, successful report persistence, paired tool calls/results and a normally stopped transcript.
- Missing/stale/incomplete evidence, omitted environments, changed excerpts/hashes, absent retrieval results, failed persistence and report-only assertions are rejected as factual receipts. Historical Markdown PASS claims are not receipts.
- Local files and transcripts are **unsigned** and can be authored by the same OS user. Even forging both report and transcript to claim live retrieval cannot grant factual publication PASS. `FACTUAL_NATIVE_TRANSCRIPT: PASS` certifies only the local transcript/plumbing audit; it is not independent scientific truth or authenticated origin.
- Existing deterministic factual-evaluation helpers and their scenario hints are not an independent scientific reviewer. They do not authorize publication.

## 4. Exact 40Q end-to-end provenance

Frozen fixture: `.generation/artifacts/ielts-academic-reading-complete-40q/`:

| Artifact | SHA-256 |
| --- | --- |
| `exam.json` | `6b1b70e6aca7e82d51de79609f757112ab548b329e9c4b71ef6b7c857152ca6c` |
| `exam.delivery.json` | `40d09d016ad1b25f4eaa48c92ab7e1b6db1c44ab72bff106115f83ac0d9ffe03` |

The native test uses disposable byte-identical copies. It discovers and executes the actual semantic-checker, IELTS-examiner and fact-checker definitions; produces and consumes structured reports and complete native transcripts; covers all 40 question IDs and all three passages; and reaches full-exam validation and settlement.

The 66KB public delivery exceeds a single native read's limit. The audit now verifies exact native paginated/truncated read outputs and complete line coverage before successful derivation persistence. Private-key access is permitted only after that checkpoint for the two answer reviewers. Factual review consumes public inputs, not private keys.

Simulated outcome: structure/semantic/examiner/review-provenance plumbing passes; factual evidence remains UNVERIFIED because the source is mocked; overall UNVERIFIED; publicationReady=false. Adversarial cases include premature private access, an unread passage, stale bindings, incomplete claim coverage, fabricated live labels, altered citation hashes/excerpts, wrong sessions, interrupted terminals, missing results and failed persistence.

Test sessions are disposable and cleaned after assertions. The execution log records native session identifiers and transcript receipt hashes; it is not durable independent reviewer sign-off. No pre-existing artifact bytes were regenerated or rewritten. Both located 40Q artifact trees contain the corrected hashes; a separate original-hash exam file was not located, so its original hash was not independently reverified. Historical original-hash Markdown was rejected, not converted into current approval.

## 5. Authoritative completion integration

- Existing settlement recomputes the gate even if the model skips validation or falsely says PASS; JSON CLI exposes the authoritative `reading-completion` entry.
- `validate_exam` consumes an existing completion manifest for full papers as well as pilots. `pilot:true` continues to require completion evidence even without a manifest. Ordinary non-completion canonical validation is preserved.
- Manifest target substitution revokes review/factual acceptance. Missing factual evidence remains an explicit UNVERIFIED blocker.
- Native transcript audit, scientific assessment, backend fixture parity, deployed backend evidence and filesystem isolation remain separate axes. Publication integration is still NOT_IMPLEMENTED.

## 6. Final test results

Run from `services/generation-harness/`:

```sh
GENERATION_HARNESS_OFFLINE=1 \
  NODE_OPTIONS="--import $(pwd)/test/offline.mjs" npm test
GENERATION_HARNESS_OFFLINE=1 npm run typecheck
```

| Final suite | Passed | Failed | Cancelled | Skipped |
| --- | ---: | ---: | ---: | ---: |
| Harness host/config/runtime/TUI/RPC/server tests | 99 | 0 | 0 | 0 |
| All offline Reading tests, including new security/native/40Q cases | 223 | 0 | 0 | 0 |
| Native Subagents regressions | 3,491 | 0 | 0 | 13 |
| **Total** | **3,813** | **0** | **0** | **13** |

Typecheck passed: root `tsc --noEmit` and native Subagents typecheck.

The 13 native skips are exact existing environment/platform exclusions:

- Eight split-turn compaction cases: `foreground`/`runner` × `append`/`replace` × `fenced`/`structured`; isolated SDK root not configured.
- One yielded-question real Pi SDK integration: installed SDK root not configured.
- Four opposite-platform cases: case-insensitive project discovery, unsupported process-group ownership, platforms without a native start probe, and Windows output-path comparison.

Earlier failures are not hidden: the initial broad Reading command timed out after 200s in the pre-aborted retrieval test; two verification lanes' overlapping source suites were terminated after reproducing the same hang. The defect is fixed. Intermediate development tests exposed a compatibility-result thinking-field assumption and a cancelled Node stream adapter race; both were corrected. A subsequent full run failed one stale prompt-text assertion after the required-review wording changed; that assertion was updated and the complete command rerun successfully. No final failures or cancellations remain.

Local logs: `/tmp/langfens-readiness-gate/full-regression-final.log`, `typecheck-final.log`, `preservation-final.log`. These temporary logs are execution evidence, not publication authority.

## 7. Limits and controlled live-review prerequisites

Ready to schedule a **separately approved** native factual review using authoritative direct URLs and the frozen artifacts. Before that run:

1. Obtain explicit provider/budget and network approval; none is granted by this report.
2. Supply `READING_SOURCE_ALLOWED_HOSTS` as a comma-separated list of exact approved lowercase hostnames, including approved redirect destinations. Keep offline flags and guards for offline tests; do not disable them during validation. Do not use wildcards or unrestricted egress.
3. Configure the Reading profile's approved provider without copying global credentials or discovering credentials during tests.
4. Run independent fresh reviewers, preserve native returned session/report paths and bind exact hashes in `reading.completion.json`. Obtain real scientific judgments and genuine external evidence; do not reuse simulated test reports.

Live DOI-only resolution and keyword literature search are not implemented: supply approved authoritative URLs or remain UNVERIFIED. Non-text/PDF extraction is not implemented. Native tool permissions are not an OS filesystem or network sandbox; `bash` remains a broad existing capability. Human/trusted independent evidence authority and deployed backend acceptance remain outside this gate. A future live review does not automatically make publication possible: unsigned receipts still cannot confer publication readiness.

## Preservation

All task changes are confined to `.generation/reading/`. The existing extension entrypoint, Pi Core/Subagents package bytes, original/corrected artifact trees and canonical/backend contracts were preserved. The pre-task package/artifact SHA-256 manifest passes for all 5,119 recorded files after regression runs; outside-boundary tracked diffs are unchanged. No commits, pushes, deployments or external database mutations were performed. Existing offline backend-evidence tests use EF Core InMemory; they do not establish PostgreSQL/API parity.

`git diff --check` still reports the **pre-existing** trailing whitespace at `.generation/reading/projection.ts:33`; that file is byte-identical to the pre-task snapshot and was intentionally not cleaned up.
