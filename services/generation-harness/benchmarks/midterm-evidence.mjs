// Read-only evidence: no generation, transcripts, or credentials.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { evaluateArtifactGates } from './evaluate-rq2-gates.mjs';
import { verifyFrozenDatasets } from './run-rq2-benchmark.mjs';
import { evaluateExamArtifact, getCanonicalContext } from '../.generation/reading/evaluator.ts';
import { evaluateGrammarArtifact } from '../.generation/grammar/evaluator.ts';
import { inspectProjection } from '../.generation/reading/projection.ts';
import { createReport } from '../.generation/reading/support.ts';

const evidenceDir = fileURLToPath(new URL('./evidence/', import.meta.url));
const sha256 = value => createHash('sha256').update(value).digest('hex');
export const artifactDigest = artifact => sha256(JSON.stringify(artifact, null, 2)); // Receipt convention, not raw file hash.
const jobs = [
  ['READ-MAIN-02', 'b7226b887f79cf991c80de085118c1806ce2341866ce6884a123b62ef24a97f3'],
  ['GRAM-MAIN-01', '5117d9393ce8eba26fedfdd480b7bce9b6b8906398d78de07ac2400ebd90a335'],
];

function readPinned(file, expected) {
  const bytes = readFileSync(file);
  assert.equal(sha256(bytes), expected, `SHA-256 mismatch: ${file}`);
  return JSON.parse(bytes);
}

// shortcut: staff preview of two pinned artifacts; not a student delivery or publication API.
function preview(artifact, domain) {
  if (domain === 'grammar') {
    return { instructions: artifact.instructions, questions: artifact.items.map(q => ({
      number: q.id, type: q.type, prompt: q.prompt, options: q.options ?? [],
    })) };
  }
  const context = getCanonicalContext();
  const [section] = artifact.sections;
  assert.equal(artifact.sections.length, 1);
  return { instructions: section.instructionsMd, passage: section.passageMd, groups: section.questionGroups.map(g => ({
    instructions: g.instructionMd,
    questions: g.questions.map(q => {
      const { studentQuestion } = inspectProjection(context, createReport(context), q);
      assert.ok(studentQuestion, `No public projection for Q${q.idx}`);
      return { number: q.idx, type: studentQuestion.type, prompt: studentQuestion.promptMd,
        options: studentQuestion.options.map(o => o.contentMd) };
    }),
  })) };
}

export function readMidtermEvidence(sourceOverride, { artifactJobId } = {}) {
  const selected = artifactJobId
    ? jobs.filter(([requestId]) => artifactJobId === `${requestId}-arm-c`)
    : jobs;
  if (selected.length === 0) return null;
  const checkpoint = JSON.parse(readFileSync(join(evidenceDir, 'RQ2_MAIN_CHECKPOINT.json'), 'utf8'));
  const [main] = checkpoint.runs;
  readPinned(resolve(evidenceDir, checkpoint.frozen_manifest), checkpoint.frozen_manifest_sha256);
  const { checks } = verifyFrozenDatasets();
  const source = sourceOverride ? resolve(sourceOverride) : resolve(evidenceDir, main.local_run_dir);
  const saved = Object.fromEntries(Object.entries(main.local_file_sha256).map(([file, hash]) => [file, readPinned(join(source, file), hash)]));
  const config = saved['experiment-config.json'];
  assert.equal(config.executionMode, 'LIVE');
  assert.equal(config.runId, main.run_id);
  const model = `${config.provider}/${config.model}`;
  assert.equal(model, checkpoint.model);
  for (const { name, actual } of checks) assert.equal(config.frozenHashes[name], actual, name);

  const examples = selected.map(([requestId, receiptHash]) => {
    const { domain, topic, arms } = saved['paired-results.json'][requestId];
    const { jobId, evaluation, blindId, status } = arms.C;
    assert.equal(jobId, `${requestId}-arm-c`);
    assert.equal(status, 'SUCCESS');
    const jobDir = join(source, 'jobs', jobId);
    const receipt = readPinned(join(jobDir, 'execution-receipt.json'), receiptHash);
    assert.deepEqual([receipt.runId, receipt.jobId, receipt.requestId, receipt.domain, receipt.arm,
      receipt.provider, receipt.model, receipt.status, receipt.exitCode],
    [config.runId, jobId, requestId, domain, 'C', config.provider, config.model, status, 0]);
    assert.ok(receipt.telemetry.modelCalls > 0 && receipt.telemetry.subagentCalls > 0);
    const text = readFileSync(join(jobDir, 'exam.json'), 'utf8');
    const artifact = JSON.parse(text);
    assert.equal(artifactDigest(artifact), receipt.artifactSha256, 'Final artifact does not match the receipt');
    const gates = evaluateArtifactGates(domain, status, text, { profile: "legacy-v1" });
    assert.ok(Object.values(gates).every(g => g.status === 'PASS'), `${jobId}: gate not PASS`);
    const evaluate = domain === 'reading' ? evaluateExamArtifact : evaluateGrammarArtifact;
    const final = evaluate(artifact);
    const blind = saved['blind-eval/blind-results.json'][blindId].evaluation;
    assert.deepEqual([final.verdict, final.score], [evaluation.verdict, evaluation.score]);
    assert.deepEqual([final.verdict, final.score], [blind.verdict, blind.score]);
    const revisions = receipt.revisions.map(({ index, sha256: digest, verdict, score }, n) => {
      assert.equal(index, n);
      const snapshot = JSON.parse(readFileSync(join(source, 'revisions', jobId, `rev-${index}.json`), 'utf8'));
      assert.equal(artifactDigest(snapshot), digest, `Revision ${index} hash mismatch`);
      const now = evaluate(snapshot);
      assert.deepEqual([now.verdict, now.score], [verdict, score], `Revision ${index} evaluation drift`);
      return { index, verdict, score, sha256: digest, codes: [...new Set(now.flaws.map(f => f.code))] };
    });
    assert.equal(revisions.at(-1)?.sha256, receipt.artifactSha256, 'Last revision is not the final artifact');
    if (artifactJobId) return { jobId, domain, artifact, artifactSha256: receipt.artifactSha256 };
    return {
      jobId, domain, topic, title: artifact.title, created: receipt.timestamp,
      receipt_sha256: receiptHash, artifact_sha256: receipt.artifactSha256, rubric_score: final.score,
      wall_ms: receipt.wallMs, model_calls: receipt.telemetry.modelCalls, subagent_calls: receipt.telemetry.subagentCalls,
      gates: Object.fromEntries(Object.entries(gates).map(([gate, verdict]) => [gate, verdict.status])),
      revisions, preview: preview(artifact, domain),
    };
  });

  if (artifactJobId) return examples[0];
  return {
    mode: 'OFFLINE_REPLAY_OF_HISTORICAL_LIVE_RUN', run_id: config.runId, model, frozen_inputs: checks.length,
    historical_rules_pass: main.rules_pass, publication_ready: false, examples,
  };
}
