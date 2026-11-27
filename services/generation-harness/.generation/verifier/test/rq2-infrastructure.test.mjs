import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { verifyFrozenDatasets, collectJobTelemetry } from '../../../benchmarks/run-rq2-benchmark.mjs';
import { analyzeRunDirectory, bootstrapCI, mcnemarTest } from '../../../benchmarks/analyze-rq2-results.mjs';
import { evaluateArtifactGates, evaluateRunGates } from '../../../benchmarks/evaluate-rq2-gates.mjs';
import { inspectReviewDraft, runSequentialReview } from '../../../benchmarks/rq2-self-review.mjs';

const harnessRoot = resolve(fileURLToPath(new URL('../../..', import.meta.url)));

test('RQ2 Infrastructure - Frozen Manifest, Telemetry, Bounded Repair, Blind Eval & Paired Analysis', async (t) => {
  await t.test('verifyFrozenDatasets validates SHA-256 locks and zero pilot/main/robustness leakage', () => {
    const res = verifyFrozenDatasets();
    assert.equal(res.status, 'FROZEN_VERIFIED');
    assert.equal(res.errors.length, 0);
    assert.equal(res.checks.length, 5);
    assert.ok(res.checks.every(c => c.ok));
  });

  await t.test('collectJobTelemetry aggregates parent + child sessions without streaming duplication', () => {
    const dir = mkdtempSync(join(tmpdir(), 'rq2-telemetry-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    const sessionsDir = join(dir, 'sessions');
    const childDir = join(sessionsDir, 'parent-session/child-1/run-1');
    mkdirSync(childDir, { recursive: true });

    // Parent session JSONL
    writeFileSync(join(sessionsDir, '2026-11-18_parent.jsonl'), [
      JSON.stringify({ type: 'session', id: 'sess-parent' }),
      JSON.stringify({
        type: 'message',
        id: 'm1',
        message: {
          role: 'assistant',
          stopReason: 'toolUse',
          content: [{ type: 'toolCall', id: 'tc-1', name: 'subagent', arguments: {} }],
          usage: { input: 1000, output: 200, cacheRead: 500, cacheWrite: 0, totalTokens: 1700, cost: { total: 0.0025 } },
        },
      }),
      JSON.stringify({
        type: 'message',
        id: 'm2',
        message: {
          role: 'assistant',
          stopReason: 'stop',
          content: [{ type: 'toolCall', id: 'tc-2', name: 'validate_exam', arguments: {} }],
          usage: { input: 500, output: 100, cacheRead: 0, cacheWrite: 0, totalTokens: 600, cost: { total: 0.0010 } },
        },
      }),
      JSON.stringify({
        type: 'message',
        id: 'm3',
        message: { role: 'toolResult', toolCallId: 'tc-2', toolName: 'validate_exam', isError: false },
      }),
    ].join('\n'));

    // The child session, transcript, and event log overlap.
    const childResponse = {
      role: 'assistant',
      stopReason: 'stop',
      provider: 'openai-codex',
      responseId: 'child-provider-response',
      content: [],
      usage: { input: 400, output: 150, cacheRead: 0, cacheWrite: 0, totalTokens: 550, cost: { total: 0.0005 } },
    };
    writeFileSync(join(childDir, 'session.jsonl'), [
      JSON.stringify({ type: 'session', id: 'sess-child-1' }),
      JSON.stringify({ type: 'auto_retry_start' }),
      JSON.stringify({
        type: 'message',
        id: 'cm1',
        message: childResponse,
      }),
    ].join('\n'));
    writeFileSync(join(childDir, 'child_transcript.jsonl'), JSON.stringify({
      type: 'message',
      id: 'dup',
      message: { role: 'assistant', usage: { input: 99999, output: 99999, totalTokens: 199998 } },
    }));

    const eventDir = join(dir, 'runtime', 'async-subagent-runs', 'child-1');
    mkdirSync(eventDir, { recursive: true });
    writeFileSync(join(eventDir, 'events.jsonl'), JSON.stringify({ type: 'message_end', message: childResponse }));

    const tel = collectJobTelemetry({ sessionsDir, runtimeDir: dir, modelId: 'gpt-6-luna' });
    assert.equal(tel.tokens.input, 1900);
    assert.equal(tel.tokens.output, 450);
    assert.equal(tel.tokens.cacheRead, 500);
    assert.equal(tel.tokens.total, 2850);
    assert.equal(tel.costSource, 'provider_reported');
    assert.ok(Math.abs(tel.costUsd - 0.004) < 1e-9);
    assert.equal(tel.modelCalls, 3);
    assert.equal(tel.retries, 1);
    assert.equal(tel.subagentCalls, 1);
    assert.equal(tel.validationCalls.length, 1);
    assert.equal(tel.validationCalls[0].status, 'PASS');
  });

  await t.test('run-rq2-benchmark offline run preserves revisions, receipts, blind eval, failures & paired analysis', () => {
    const outDir = mkdtempSync(join(tmpdir(), 'rq2-run-'));
    t.after(() => rmSync(outDir, { recursive: true, force: true }));

    const runRes = spawnSync(
      process.execPath,
      [
        'benchmarks/run-rq2-benchmark.mjs',
        '--domain=all',
        '--suite=pilot',
        '--limit=2',
        '--max-repairs=2',
        '--offline',
        '--simulate-failures',
        `--out-dir=${outDir}`,
      ],
      { cwd: harnessRoot, encoding: 'utf8', timeout: 30000 }
    );
    assert.equal(runRes.status, 0, `Runner failed:\n${runRes.stdout}\n${runRes.stderr}`);

    // Verify manifest, config, paired results, summary
    assert.ok(existsSync(join(outDir, 'experiment-config.json')));
    assert.ok(existsSync(join(outDir, 'manifest.json')));
    assert.ok(existsSync(join(outDir, 'paired-results.json')));
    assert.ok(existsSync(join(outDir, 'run-summary.json')));

    const summary = JSON.parse(readFileSync(join(outDir, 'run-summary.json'), 'utf8'));
    assert.equal(summary.freezeStatus, 'FROZEN_VERIFIED');
    assert.equal(summary.totalJobs, 12); // 2 reading + 2 grammar * 3 arms
    assert.equal(summary.blindParityMismatches, 0);

    // Verify blind evaluation files contain NO arm labels in blind-inputs.json
    const blindInputsRaw = readFileSync(join(outDir, 'blind-eval/blind-inputs.json'), 'utf8');
    const blindInputs = JSON.parse(blindInputsRaw);
    assert.equal(blindInputs.length, 12);
    assert.equal(blindInputs.every(x => !('arm' in x) && !('requestId' in x)), true);
    assert.ok(existsSync(join(outDir, 'blind-eval/blind-key.json')));
    assert.ok(existsSync(join(outDir, 'blind-eval/blind-results.json')));

    // Verify identical prompt & schema across A/B/C for READ-PILOT-01
    const pA = readFileSync(join(outDir, 'jobs/READ-PILOT-01-arm-a/prompt.txt'), 'utf8');
    const pB = readFileSync(join(outDir, 'jobs/READ-PILOT-01-arm-b/prompt.txt'), 'utf8');
    const pC = readFileSync(join(outDir, 'jobs/READ-PILOT-01-arm-c/prompt.txt'), 'utf8');
    assert.equal(pA, pB);
    assert.equal(pB, pC);
    assert.ok(existsSync(join(outDir, 'jobs/READ-PILOT-01-arm-a/schema.json')));
    assert.ok(existsSync(join(outDir, 'jobs/READ-PILOT-01-arm-c/schema.json')));

    // Verify Arm C bounded repair trajectory (rev-0 flawed -> rev-1 PASS)
    const armCResult = JSON.parse(readFileSync(join(outDir, 'jobs/READ-PILOT-01-arm-c/result.json'), 'utf8'));
    assert.equal(armCResult.correctionEffectiveness.initialVerdict, 'FAIL');
    assert.equal(armCResult.correctionEffectiveness.finalVerdict, 'PASS');
    assert.equal(armCResult.correctionEffectiveness.repairedToPass, true);
    assert.ok(armCResult.correctionEffectiveness.scoreGain > 0);
    assert.ok(existsSync(join(outDir, 'revisions/READ-PILOT-01-arm-c/rev-0.json')));
    assert.ok(existsSync(join(outDir, 'revisions/READ-PILOT-01-arm-c/rev-0.eval.json')));
    assert.ok(existsSync(join(outDir, 'revisions/READ-PILOT-01-arm-c/rev-1.json')));
    assert.ok(existsSync(join(outDir, 'revisions/READ-PILOT-01-arm-c/rev-1.eval.json')));
    assert.ok(existsSync(join(outDir, 'jobs/READ-PILOT-01-arm-c/execution-receipt.json')));
    assert.ok(existsSync(join(outDir, 'jobs/READ-PILOT-01-arm-c/repair-history.json')));

    // Verify simulated timeout jobs (READ-PILOT-02 and GRAM-PILOT-02) are included as FAIL with score 0
    const paired = JSON.parse(readFileSync(join(outDir, 'paired-results.json'), 'utf8'));
    assert.equal(paired['READ-PILOT-02'].arms.A.status, 'TIMED_OUT');
    assert.equal(paired['READ-PILOT-02'].arms.A.evaluation.verdict, 'FAIL');
    assert.equal(paired['READ-PILOT-02'].arms.A.evaluation.score, 0);
    assert.equal(paired['GRAM-PILOT-02'].arms.A.status, 'TIMED_OUT');

    // Run paired statistical analysis and verify outputs
    const analysis = analyzeRunDirectory(outDir);
    assert.equal(analysis.summary.totalRequests, 4);
    assert.equal(analysis.summary.readingRequests, 2);
    assert.equal(analysis.summary.grammarRequests, 2);
    assert.equal(analysis.summary.overall.reliability.A.timedOut, 2);
    assert.equal(analysis.summary.overall.reliability.C.repairedToPass, 4);
    assert.ok(existsSync(analysis.reportPath));
    assert.ok(existsSync(analysis.summaryJsonPath));
    assert.ok(existsSync(analysis.armCsvPath));
    assert.ok(existsSync(analysis.triadCsvPath));

    const stageReport = evaluateRunGates(outDir);
    assert.equal(stageReport.executionMode, 'OFFLINE');
    assert.equal(stageReport.semanticReview, 'NOT_EVALUATED');
    assert.deepEqual(stageReport.strata.all.byArm.A.json, { passed: 2, failed: 0, skipped: 2, scheduled: 4 });
    assert.equal(stageReport.strata.all.pairs['C-A'].pairedRequests, 4);
    assert.equal(stageReport.strata.all.pairs['C-A'].gates.json.deltaPoints, 50);
    assert.equal(stageReport.strata.all.selfReview.initialReadable, 4);
  });

  await t.test('separates malformed JSON, Grammar schema errors, and duplicate options', () => {
    const corpus = JSON.parse(readFileSync(new URL('./fixtures/verifier-corpus-120.v1.json', import.meta.url), 'utf8'));
    const clean = corpus.cases.find(item => item.domain === 'GRAMMAR' && item.category === 'clean').artifact;
    const evaluate = (data) => evaluateArtifactGates('grammar', 'SUCCESS', JSON.stringify(data));
    assert.equal(evaluate(clean).rules.status, 'PASS');

    const invalidJson = evaluateArtifactGates('grammar', 'INVALID_JSON', '{"explanation":"line 1\nline 2"}');
    assert.equal(invalidJson.execution.status, 'PASS');
    assert.deepEqual(invalidJson.json, { status: 'FAIL', codes: ['INVALID_JSON'] });
    assert.equal(invalidJson.contract.status, 'SKIPPED');

    const invalidSchema = structuredClone(clean);
    invalidSchema.itemCount = 9;
    assert.equal(evaluate(invalidSchema).contract.status, 'FAIL');
    assert.equal(evaluate(invalidSchema).rules.status, 'SKIPPED');

    const duplicateOptions = structuredClone(clean);
    const item = duplicateOptions.items.find(question => question.type === 'MULTIPLE_CHOICE');
    item.options[1] = item.options[0];
    const rulesFailure = evaluate(duplicateOptions);
    assert.equal(rulesFailure.contract.status, 'PASS');
    assert.ok(rulesFailure.rules.codes.includes('CHOICE_COLLISION_DUPLICATE_TEXT'));
  });

  await t.test('Arm B syntax repair shares the existing round and budget limits', async () => {
    const inspect = (raw) => inspectReviewDraft(raw, () => null);
    const malformed = inspect('{"explanation":"line 1\nline 2"}');
    const valid = inspect('{"explanation":"line 1\\nline 2"}');
    assert.equal(malformed.status, 'INVALID_JSON');
    assert.match(malformed.syntaxError, /Malformed JSON/);
    assert.equal(valid.status, 'SUCCESS');
    const recordRevision = (round, draft) => ({
      sha256: draft.examData ? JSON.stringify(draft.examData) : null,
      invalidJsonSha256: draft.invalidJson,
      verdict: draft.status === 'SUCCESS' ? 'PASS' : 'FAIL',
      score: draft.status === 'SUCCESS' ? 100 : 0,
      flawCount: draft.status === 'SUCCESS' ? 0 : 1,
    });
    const initial = { ...malformed, revision: recordRevision(0, malformed) };
    const errors = [];
    const options = {
      initial, maxRepairs: 2, canSpend: () => true, recordRevision,
      runRound: async (round, error) => { errors.push(error); return valid; },
    };
    const strict = await runSequentialReview({ ...options, repairInvalidJson: false });
    assert.equal(strict.current.status, 'INVALID_JSON');
    assert.equal(strict.actions.length, 0);
    const recovered = await runSequentialReview({ ...options, repairInvalidJson: true });
    assert.equal(recovered.current.status, 'SUCCESS');
    assert.deepEqual(recovered.actions.map(action => action.type), ['syntax_repair', 'self_review']);
    assert.deepEqual(errors, [malformed.syntaxError, undefined]);
    const maxOne = await runSequentialReview({ ...options, maxRepairs: 1, repairInvalidJson: true });
    assert.equal(maxOne.actions.length, 1);
    const notAnExam = inspect('null');
    const parseable = await runSequentialReview({
      ...options, initial: { ...notAnExam, revision: recordRevision(0, notAnExam) }, repairInvalidJson: true,
    });
    assert.equal(parseable.actions.length, 0);
    const budgetExhausted = await runSequentialReview({ ...options, repairInvalidJson: true, canSpend: () => false });
    assert.equal(budgetExhausted.current.status, 'INVALID_JSON');
    assert.equal(budgetExhausted.actions[0].reason, 'BUDGET_LIMIT_REACHED');

    const invalidFinal = await runSequentialReview({
      ...options, initial: { ...valid, revision: recordRevision(0, valid) },
      repairInvalidJson: false, runRound: async () => malformed,
    });
    assert.equal(invalidFinal.current.status, 'INVALID_JSON');
    assert.equal(invalidFinal.current.examData, null);
  });

  await t.test('run-rq2-benchmark enforces budget cap cleanly', () => {
    const outDir = mkdtempSync(join(tmpdir(), 'rq2-budget-'));
    t.after(() => rmSync(outDir, { recursive: true, force: true }));

    const runRes = spawnSync(
      process.execPath,
      [
        'benchmarks/run-rq2-benchmark.mjs',
        '--domain=reading',
        '--suite=pilot',
        '--limit=2',
        '--offline',
        '--max-budget-usd=0.005',
        `--out-dir=${outDir}`,
      ],
      { cwd: harnessRoot, encoding: 'utf8', timeout: 30000 }
    );
    assert.equal(runRes.status, 0, runRes.stderr);
    const manifest = JSON.parse(readFileSync(join(outDir, 'manifest.json'), 'utf8'));
    assert.ok(manifest.jobs.some(j => j.status === 'BUDGET_EXCEEDED'), 'Expected later jobs to be skipped with BUDGET_EXCEEDED');
  });

  await t.test('statistical helpers: exact McNemar, seeded bootstrap CI, and signed negative deltas', () => {
    // Exact binomial McNemar for small discordant count (b=6, c=0 -> 2 * 0.5^6 = 0.03125)
    const a = [false, false, false, false, false, false, true, true];
    const b = [true, true, true, true, true, true, true, true];
    const mc = mcnemarTest(a, b);
    assert.equal(mc.method, 'exact_binomial');
    assert.ok(Math.abs(mc.pValue - 0.03125) < 1e-9, `Expected 0.03125, got ${mc.pValue}`);
    assert.equal(mc.significant, true);

    // Large discordant count (b=25, c=5 -> chi2_edwards)
    const aLarge = [...Array(25).fill(false), ...Array(5).fill(true)];
    const bLarge = [...Array(25).fill(true), ...Array(5).fill(false)];
    const mcLarge = mcnemarTest(aLarge, bLarge);
    assert.equal(mcLarge.method, 'chi2_edwards');
    assert.ok(mcLarge.pValue < 0.001, `Expected p < 0.001, got ${mcLarge.pValue}`);

    // Seeded bootstrap CI is deterministic
    const ci1 = bootstrapCI([10, 20, 30, 40, 50], 2000, 20261118);
    const ci2 = bootstrapCI([10, 20, 30, 40, 50], 2000, 20261118);
    assert.deepEqual(ci1, ci2);

    // Negative delta & incomplete job inclusion in analyzeRunDirectory
    const dir = mkdtempSync(join(tmpdir(), 'rq2-neg-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    writeFileSync(join(dir, 'manifest.json'), JSON.stringify({
      arms: ['A', 'B', 'C'],
      jobs: [
        { requestId: 'R1', domain: 'reading', arm: 'A' },
        { requestId: 'R1', domain: 'reading', arm: 'B' },
        { requestId: 'R1', domain: 'reading', arm: 'C' },
      ],
    }));
    writeFileSync(join(dir, 'paired-results.json'), JSON.stringify({
      R1: {
        requestId: 'R1',
        domain: 'reading',
        arms: {
          A: { requestId: 'R1', domain: 'reading', arm: 'A', status: 'SUCCESS', wallMs: 1000, evaluation: { verdict: 'PASS', score: 100 } },
          B: { requestId: 'R1', domain: 'reading', arm: 'B', status: 'SUCCESS', wallMs: 1000, evaluation: { verdict: 'FAIL', score: 40 } },
          // C intentionally omitted to test INCOMPLETE inclusion
        },
      },
    }));
    const out = analyzeRunDirectory(dir);
    assert.equal(out.summary.overall.reliability.C.incomplete, 1);
    assert.equal(out.summary.overall.passRate.deltaCA, -100);
    assert.match(out.markdown, /-100\.0%/);
  });
});
