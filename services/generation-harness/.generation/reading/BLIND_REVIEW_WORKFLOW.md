# Reading completion evidence and prepared blind review

**Preparation only. Do not dispatch in an offline task.** No new agent, tool, workflow engine or provider is required. Use the existing native `parallel` resource and the existing `semantic-checker` / `ielts-examiner` profiles.

## Target

- Private r4 artifact SHA-256: `4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54`
- Public r4 projection SHA-256: `c2cc490d88ef72ee8fac9f57b63f098ad7e922552eeeb31c4b05021334960932`
- Passage SHA-256: `681a4acc35f0b7e8f305abc494eea96dafae31f6bcb7764f0de1948cbe4def5e`

Use verified byte copies of these files, never regenerated questions, old reports or author explanations. Keep historical workspace files read-only by convention. Prepare a NEW workspace and separate existing output directories for the two reviewers. Public input paths can be shared; output paths must differ. Do not put old derivations/reports, author history or keys in their fresh prompts. Do not read the private artifact merely to hash it in either reviewer before persistence; the opaque target hash is supplied by the parent.

## Smallest dispatch (requires separate operator approval for inference)

One native call, `async:true`, `options:{context:"fresh",outputMode:"file-only"}`, `output:"review.json"`:

```json
{
  "workflow": "parallel",
  "async": true,
  "output": "review.json",
  "options": {"context": "fresh", "outputMode": "file-only"},
  "args": {"tasks": [
    {"agent": "semantic-checker", "cwd": "/NEW/reading-workspace", "task": "<neutral semantic brief below, with actual absolute paths>"},
    {"agent": "ielts-examiner", "cwd": "/NEW/reading-workspace", "task": "<neutral examiner brief below, with actual absolute paths>"}
  ]}
}
```

This is documentation, NOT an execution request. After acceptance, return control for native completion notifications. Do not poll, sleep, `bg_wait`, invent report paths, or use a second scheduler. Read actual returned `outputReference` / `savedOutputPath`, session and metadata paths. Native run IDs and JSONL **session header IDs are different identities**; record both.

### Neutral brief for each role

1. Identify your role, the full private-artifact hash and public-projection hash above. Give the exact public projection and passage paths, your own unique absolute derivations output path, and the private artifact path **only as a post-checkpoint resource**. Do not supply expected answers, a desired verdict, another review, or parent rationale.
2. First read the entire public projection and passage using `read`, without offset/limit. Loading your explicitly selected Reading skill files is also allowed. Before persistence, do not invoke Reading tools (they accept private canonical Questions), search the repository, inspect histories, or execute arbitrary bash. `inspect_delivery_projection` is a private-to-public transformation, NOT a safe reader of an already public paper; the parent has already projected it.
3. Independently derive ALL 13 answers from public content. For each record supply `id`, `answer`, `reason` and preferably `quote` (NOT GIVEN requires whole-passage absence reasoning, not a fabricated quote). Include alternatives, uncertainty and factual/IELTS concerns. Do not just copy keys after opening private JSON.
4. Persist a UTF-8 JSON derivation document:

   ```json
   {"reviewer":"semantic-checker", "artifactSha256":"<full r4 hash>", "projectionSha256":"<full public hash>", "derivations":[{"id":"q01","answer":"<independently solved>","reason":"<entailment/contradiction/absence reasoning>","quote":"<actual passage quote if applicable>"}]}
   ```

   Use `ielts-examiner` for that role. All q01–q13 are required. Session ID may be omitted here: the parent binds it from native session metadata rather than asking a model to invent it.
5. These profiles have bash, not write. Use exactly:

   ```text
   printf %s '<the entire JSON, shell-single-quoted>' > '<assigned absolute derivations path>'
   ```

   Shell-escape each embedded single quote as `'\''`. The domain helper `derivationPersistenceCommand(path, content)` specifies the exact encoding. This narrow command is auditable without interpreting arbitrary programs. No `cd`, command substitution, extra commands, mkdir, heredoc or guessed persistence marker. Parent prepares the directory first. The native successful **toolResult**, not a toolCall or final prose, is the checkpoint. A failed write blocks review provenance. Do not batch persistence and private reads in one assistant response: private calls must occur after the successful persistence result is observed.
6. ONLY after that checkpoint, inspect the frozen private artifact and compare keys with your prior answers. Perform the existing authorized Reading checks on frozen `{file,pointer}` inputs. The semantic checker checks entailment, ambiguity, genuine absence and factual consistency for all 13. The examiner checks task authenticity, distractors, instructions, difficulty and scoring; at most one representative local grading-parity probe. A mechanical PILOT_13_MARKS PASS is separate from overall completion. Do not attempt to make completion PASS while the parent's other review/evidence is pending.
7. Persist your separate final JSON report at the native-assigned output path using the same exact `printf %s` form. Include `reviewer`, `artifactSha256`, `projectionSha256`, `derivationsSha256`, `verdict` (`PASS`, `FAIL` or `UNVERIFIED`) and `items:[{id,verdict,toolCallIds,findings}]` for all 13 items. Hash the already-persisted derivations after the checkpoint. Preserve material blockers and alternatives; do not rewrite the derivations after seeing keys. No artifact edits. A final report must be persisted before the session ends.

## Parent collection and runtime manifest

After BOTH native children have finished, freeze/archive native workflow receipts, launch task text, output mappings, agent/profile identity and raw session JSONL, without modifying the originals. Check fresh-context launch metadata and read the initial task text for answer priming. Confirm every per-item toolCallId and result against native entries. Check public-read → successful derivation persistence → first private-key access → report persistence ordering. A fresh conversation and a correctly ordered log do not prove quality; inspect all actual reasoning and resolve substantive disagreements.

Use the native session-header `id` as `sessionId`, not the workflow child `runId`. Hash the final report, derivations and complete transcript bytes **after the child is terminal**; transcripts change while running. This avoids circular transcript hashing inside its own report.

Write a NEW `reading.completion.json` in the runtime cwd:

```json
{
  "artifactPath": "exam.r4.json",
  "expectedArtifactSha256": "4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54",
  "deliveryProjectionPath": "exam.delivery.json",
  "expectedProjectionSha256": "c2cc490d88ef72ee8fac9f57b63f098ad7e922552eeeb31c4b05021334960932",
  "passagePath": "passage.md",
  "semanticReport": {
    "sessionId": "<actual native session header id>",
    "reportPath": "<actual native output path>", "reportSha256": "<actual bytes hash>",
    "derivationsPath": "<actual persisted path>", "derivationsSha256": "<actual bytes hash>",
    "transcriptPath": "<actual native JSONL path>", "transcriptSha256": "<actual bytes hash>"
  },
  "examinerReport": {
    "sessionId": "<other actual native session header id>",
    "reportPath": "<other actual native output path>", "reportSha256": "<actual bytes hash>",
    "derivationsPath": "<other actual persisted path>", "derivationsSha256": "<actual bytes hash>",
    "transcriptPath": "<other actual native JSONL path>", "transcriptSha256": "<actual bytes hash>"
  }
}
```

Paths in this manifest resolve against runtime cwd; absolute paths are recommended for the two output bundles. Then invoke existing `validate_exam({exam:{file:"exam.r4.json"},pilot:true})`. Inspect `data.completionGate`, not a reviewer prose PASS. The extension also recomputes and appends an authoritative visible `reading-completion` entry at native `agent_before_settle`; JSON CLI exposes `entry_appended`. No continuation/provider request is requested by this hook. Direct mechanical `domain.call` remains usable without pretending to perform runtime completion.

## Reading-local .NET evidence binding

From repository root, with restored local dependencies available, run only the offline test recorder into a NEW directory:

```bash
GENERATION_HARNESS_OFFLINE=1 node services/generation-harness/.generation/reading/bench/record-backend-evidence.mjs /absolute/NEW/dotnet-results
```

This runs the full unfiltered Attempt suite with `--no-restore`, not a JS grader or a reported result. It records real wall-clock execution times, exit code/signal, SDK, raw stdout/stderr/TRX, current source/restored dependency hashes and test-output binary hashes. The reader requires all 11 current named r4 tests and at least the current 284-test full-suite baseline to pass without skips/failures. Inputs are checked before/after execution. Add the printed reference explicitly to a NEW workspace manifest:

```json
"backendEvidence": {"receiptPath":"/absolute/NEW/dotnet-results/receipt.json","receiptSha256":"<actual recorder hash>"}
```

No narrative `verdict:PASS`, inline exit code or prior report substitutes for these files. The binding pins r4 independently of the manifest's claimed identity. Missing/malformed/corrupt files, wrong command/exit/identity, changed source/dependencies/binaries, mismatched TRX execution window, future timestamps and receipts older than 24 hours fail closed. Rebuilds can invalidate binary hashes; record fresh evidence rather than editing a receipt. This is **unsigned local machine evidence**, not cryptographic proof of execution against a malicious file author. Replay/tamper resistance assumes the operator trusts this checkout and recording process; no signed CI/remote-attestation or production publisher exists here.

`publicationReady` is always false and `publicationIntegration` is `NOT_IMPLEMENTED`. No publication API/job consumes it in this repository. The two runtime consumers recompute from current files, not previous `reading-completion` entries. They do not watch asynchronous children: after both native terminal completion notifications, collect/hash receipts and invoke validation again. A saved report or a launch receipt while a child is still running is not completed review. The transcript reader rejects a trace ending in an unfinished tool cycle rather than a normally stopped assistant turn; the parent must additionally verify native **terminal** status/result and workflow receipts, resolved model/thinking, fresh-context launch metadata and raw trace identity. A stopped assistant turn alone cannot prove that the native process is terminal. Do not normalize or reconstruct genuine JSONL histories.

## Limitations and remaining acceptance

- OS filesystem isolation is **NOT ENFORCED** here. Different directories, fresh contexts, tool allowlists and transcript inspection are not a sandbox. Bash/extensions run with host permissions. No container/chroot/DAC boundary was provisioned or tested. A later operator-approved native runner launcher could enforce a real sandbox; it is not implemented or claimed in this task.
- Hashes authenticate byte identity, not who authored a file. Locally writable manifests/transcripts are not signed attestations. The gate conservatively rejects arbitrary pre-checkpoint shell/tools and edited/compacted traces, but cannot establish that all thoughts were independent or that no out-of-band filesystem access occurred. Fresh launch/anti-priming and substantive quality checks remain human acceptance gates.
- The optional `backendEvidence` manifest member consumes a hash-bound local execution receipt (see below). Legacy manifests still load, but absent evidence stays UNVERIFIED. `backendFixtureParity` and the backward-compatible `backendParity` alias cover EF Core InMemory fixture parity ONLY. `backendRuntimeEvidence` remains UNVERIFIED: neither a local receipt nor native `acceptance.evidenceStatus=attested` establishes PostgreSQL/API, staging or production acceptance.
- Overall completion/publication remains UNVERIFIED / false, not PRODUCTION_READY. Staging transport, backend integration, delivery rendering and genuine new independent review acceptance are still required. Scripted faux reviewer fixtures test plumbing ONLY and are not quality evidence.
