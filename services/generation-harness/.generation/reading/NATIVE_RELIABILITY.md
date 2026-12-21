# Native tool/delegation reliability — offline evidence

## Scope and baseline

Read `BENCHMARK_MINIMAX_THINKING.md`, all eight metrics JSON files and all 74 supplied JSONL files (8,951 rows). Replay deduplicates mirrored calls by toolCallId and counts assistant responses only in canonical session message records: **790 calls, 481 responses**.

`benchmarks/reliability-before.json` was captured **before production edits**, including the operator's pre-existing uncommitted profile/launcher changes. `benchmarks/reliability-after.json` replays the same immutable corpus. HEAD is not identical to that starting baseline. No recorded shell command or delegation is executed by replay; no credentials, network, live provider or paid model is used.

## Root causes, not the report's assumptions

1. **Undeclared parallel argument structure.** Native `packages/generation-subagents/src/extension/schemas.ts` declares workflow `args` as a generic object; `workflows/workflow-resources.ts` / the structured-workflow parser later require `args.tasks` to be a non-empty array of `{agent,task,cwd?,model?}`. Synthetic `tasks:{item:[...]}`, JSON strings, empty arrays and missing task fields pass the original declaration but fail the native resolver. **There are zero recorded workflow calls** in the supplied JSONL, hence no recorded parallel-wrapper failure, guide-retry sequence or measured 120–160-second serialization penalty to reproduce. Those claims in the report are unsupported by this corpus.
2. **Adapter declaration loss, not demonstrated array rewriting.** MiniMax uses the ordinary Anthropic Messages adapter. Its non-strict `convertTools` emits only root `properties` and `required`, discarding root conditionals. An in-memory SDK/SSE test confirms that it preserves nested declarations and incoming arrays or `{item:...}` objects exactly. There is no evidence that the adapter turns arrays into wrappers; provider-internal generation cannot be established from post-adapter traces. A root conditional must be restored at the public payload boundary to survive this adapter without restricting unrelated workflow args.
3. **Builder discoverability, not permissive validation.** Verbatim replay finds **16 wire-invalid builder calls**: six missing `difficulty`, seven numeric entries in `blankAcceptTexts` arrays, and three unsupported fields on the fixed-type short-answer builder. See `test/fixtures/minimax-tool-failures.json` for exact source paths, lines, toolCallIds and diagnostics. E.g. `call_KTWswj7cWUsKVyu7MJHqY5mR` omits difficulty; `call_01a191cbfb50715ebd24163e` supplies `[2019]`; `call_g0SWVJUBQn9VlnJ0AruOXA1M` supplies an unsupported short-answer `type`. Required fields and string-array constraints already existed, but descriptions listed only common required fields and lacked complete wire examples. **Option idx is deliberately assigned by builders**, not a missing caller field. Missing single-choice type is covered as a synthetic negative, not mislabeled as a recorded failure.
4. **Skill discovery mistaken for preloading.** `--skill` provides discovery metadata, not the complete entry protocol. The parent performed **30 skill reads across 18 assistant responses**, not invariably four sequential turns per run. The launcher now supplies only the entry protocol using existing `--append-system-prompt`; specialist skills remain discoverable and are loaded by their owners when applicable.
5. **Model-directed waiting despite existing native completion.** The corpus has **20 model-issued bg_wait calls in 20 responses**. These are mostly blocking dependency waits, not evidence of repeated rapid polling or broken notifications. Guidance now explicitly ends the assistant turn after accepted async dispatch and lets native completion/headless draining continue. No wait tool, notification, parallel mechanism or completion gate is disabled.
6. **Invalid file-only handoff example.** Native integration reproduced another concrete example defect: `options.outputMode:"file-only"` without `output` fails both review launches. The example now binds `output:"review.md"`; native workflow routing gives each reviewer a distinct per-key path. This is a synthetic example regression, not a failure falsely attributed to the recorded calls.

The supplied metric snapshots contain 374 responses, whereas the final canonical traces contain 481. The benchmark runner resolves its timeout before process-tree settlement, scans transcript mirrors without per-message deduplication and classifies every path containing `run-` as a child. Its whole-request duration is also labeled “modelReasoningMs”; blocking waits are included in “toolExecutionMs”. These inputs cannot support the report's exact reasoning/local-overhead percentages or a like-for-like latency comparison. The benchmark runner and original evidence are left untouched.

## Minimal production/profile changes

- `.generation/extensions/reading.ts`: public `context_with_system` declaration projection adds an **only-if workflow=parallel** schema; `before_provider_request` restores that conditional on Anthropic `input_schema`. Registered native schemas, execution and arguments are not mutated. Other named resources and raw scripts retain arbitrary args, including non-array fields named `tasks`.
- `.generation/reading/creation.ts`: annotations on the six existing parameter schemas, accurate required-field descriptions and six small executable wire examples. No validation/defaulting/coercion changes.
- `scripts/runtime.mjs`: append the existing entry skill through the existing bootstrap flag. The operator's pre-existing offline-environment override is preserved, not introduced here.
- `SYSTEM.md` and `skills/using-reading-superpowers/SKILL.md`: skip redundant entry/role preflight reads, prefer native async parallel reviews with explicit fresh contexts and valid file-only output, and end turns instead of waiting. Sequential independent execution remains available; failed invocations still stop after the existing bounded correction rule.

All existing tools, four agent definitions, four skill identities, validators and completion gates remain. No package under `packages/` changed; no dependency, new tool, coordinator, runtime, retry engine or provider implementation was added. Review independence and UNVERIFIED fail-closed behavior are retained.

## Before/after offline replay

| Measurement | Before | After |
|---|---:|---:|
| Recorded builder calls accepted at strict wire preparation | 122/138 | 122/138 |
| Recorded malformed builder calls rejected | 16/16 | 16/16 |
| Explicit test-only corrected inputs accepted at wire preparation | 16/16 | 16/16 |
| Synthetic malformed parallel cases erroneously accepted by declaration | 4/4 | 0/4 |
| Valid parallel pair accepted by declaration and native resolver | 1/1 | 1/1 |
| Complete builder examples available / executing without FAIL or ERROR | none | 6/6 |
| Reading tool inventory | 13 | 13 |
| Serialized Reading declarations, bytes | 35,706 | 38,839 |
| Six builder declarations, bytes | 11,586 | 14,719 |
| Subagent parameter schema, bytes | 2,079 | 2,749 |
| SYSTEM + eagerly supplied entry source text, bytes | 6,559 | 17,251 |
| Historical canonical model responses | 481 | 481 |
| Historical recorded total tokens, including cache | 24,481,415 | 24,481,415 |

Unchanged acceptance is intentional: malformed calls are **not** silently repaired or newly accepted. Test-only corrections do not assert semantic correctness. The unchanged historical responses/tokens are not a claimed after-generation improvement: replay does not regenerate model decisions.

**Token overhead:** declaration additions cost 3,803 serialized bytes (3,133 Reading + 670 Subagent schema), approximately **951 tokens only under a bytes/4 proxy**. Eager protocol plus SYSTEM guidance adds 10,692 source bytes, approximately **2,673 proxy tokens**. Builder-only proxy rises from 2,897 to 3,680. These are exact byte measurements and explicitly approximate token budgets, **not MiniMax tokenizer measurements**. No net token savings are claimed; eager loading trades a larger fixed prefix for avoiding model-directed entry reads. Existing skill catalogs and unrelated tool declarations remain.

## Native async integration (fresh offline execution)

The regression runs the real Reading CLI, native parallel workflow, two fresh subprocess sessions, real authorized Reading tools, managed per-key output files and native completion notifications. Only model output is supplied by an offline faux fixture. The fixture provider is explicitly registered as a required child extension for this test; production provider/agent configuration is unchanged.

A filesystem-notification barrier requires both reviewers to start before either can proceed, proving concurrent execution without a sleep/poll loop. The test checks fresh single-user contexts, no parent-private history or other review findings, distinct successful toolCallIds, distinct saved output paths and completion notifications. It does not treat scripted reviewer prose as quality evidence.

Latest full-suite run:
- **2/2 independent reviewers completed**, one native parallel dispatch.
- Semantic Checker executed `verify_evidence`; IELTS Examiner executed `inspect_delivery_projection`; both saved separate reports via authorized bash.
- **3 parent + 3 semantic + 3 examiner = 9 faux model responses**; **zero bg_wait/status polling, zero skill preflight reads**. This is a bounded runtime demonstration, not a forecast for autonomous MiniMax generation.
- Actual fixture declarations: parent 42,621 bytes, Semantic Checker 19,466, IELTS Examiner 18,635. Prompt bytes: parent 20,414, Semantic Checker 6,862, IELTS Examiner 6,776.
- Final fixture verdict remains **UNVERIFIED**. No live content-quality, latency, reasoning-budget or cost improvement is established.

Other recorded evidence/reference errors, quoted offsets, shell module-format mistakes and semantic failures remain fail-closed; they are not disguised as successful repairs.

## Reproduction and verification

From `services/generation-harness`:

```bash
GENERATION_HARNESS_OFFLINE=1 node .generation/reading/bench/tool-replay.mjs
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs --test .generation/reading/test/tool-reliability.test.mjs
GENERATION_HARNESS_OFFLINE=1 npm run typecheck
GENERATION_HARNESS_OFFLINE=1 npm test
```

Verified red/green for declaration shape, builder examples and bootstrap. The arbitrary raw-script `tasks` case also caught an overbroad initial schema hint, which was replaced by the conditional projection. Native integration caught the missing output binding. Fragmented in-memory Anthropic SSE replay verifies no array/wrapper coercion and preservation of all six builder required fields/descriptions in serialized requests.

Final `npm test`: **87 harness + 153 Reading + 3,491 Subagents passing**, zero failures; **13 existing skips**. Both root typecheck and Reading's strict TypeScript compilation pass. `git diff --check` is clean. An earlier full run caught a new extension TSchema property-access typing error (corrected); one intermediate suite invocation hit the command's 120-second limit and was rerun with sufficient time. The final full run completed successfully.

No live provider calls, deployment, publication, commits or pushes were performed. No claim of live latency or quality improvement is authorized by these results.
