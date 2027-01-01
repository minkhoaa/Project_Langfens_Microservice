#!/usr/bin/env node
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { evaluateExamArtifact, evaluateRq2ReadingArtifact, RQ2_READING_EVALUATOR } from '../.generation/reading/evaluator.ts';
import { evaluateGrammarArtifact, evaluateRq2GrammarArtifact, RQ2_GRAMMAR_EVALUATOR } from '../.generation/grammar/evaluator.ts';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const runsBaseDir = join(harnessRoot, 'benchmarks/runs');

export function createSeededRng(seed = 20261118) {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export function evaluateSingleArtifact(domain, examData, failureStatus = 'MISSING_ARTIFACT', { profile = 'rq2-v2' } = {}) {
  if (!['rq2-v2', 'legacy-v1'].includes(profile)) throw new Error('Unknown profile: ' + profile);
  if (!examData) {
    return {
      evaluator: domain === 'reading'
        ? (profile === 'rq2-v2' ? RQ2_READING_EVALUATOR : 'langfens-common-evaluator/v1')
        : (profile === 'rq2-v2' ? RQ2_GRAMMAR_EVALUATOR : 'langfens-grammar-evaluator/v1'),
      verdict: 'FAIL',
      score: 0,
      flaws: [{ code: failureStatus, severity: 'CRITICAL', message: `Artifact unavailable (${failureStatus})` }],
      metrics: {},
      rubricSummary: {
        formatCompliance: false,
        ...(domain === 'reading' ? { hierarchyValid: false, passageSubstantive: false } : { itemsComplete: false, explanationsSubstantive: false }),
        keysWellFormed: false,
        distractorsDistinct: false,
      },
      dimensions: {
        correctness: 0,
        clarity: 0,
        answerability: 0,
        grounding: 0,
        ambiguity: 0,
      },
    };
  }
  return domain === 'reading'
    ? (profile === 'rq2-v2' ? evaluateRq2ReadingArtifact(examData) : evaluateExamArtifact(examData))
    : (profile === 'rq2-v2' ? evaluateRq2GrammarArtifact(examData) : evaluateGrammarArtifact(examData));
}

/**
 * Strips arm/request identifiers, shuffles deterministically, evaluates blindly,
 * and writes blind-inputs.json, blind-key.json, and blind-results.json.
 */
export function runBlindEvaluation({ runDir, entries, seed = 20261118, profile = 'rq2-v2' }) {
  const blindDir = join(runDir, 'blind-eval');
  mkdirSync(blindDir, { recursive: true });

  const rng = createSeededRng(seed);
  const indexed = entries.map((entry, idx) => ({ entry, sortKey: rng(), origIdx: idx }));
  indexed.sort((a, b) => a.sortKey - b.sortKey || a.origIdx - b.origIdx);

  const blindInputs = [];
  const blindKey = {
    seed,
    generatedAt: new Date().toISOString(),
    totalItems: indexed.length,
    mapping: {},
  };

  indexed.forEach(({ entry }, idx) => {
    const blindId = `BLIND-${String(idx + 1).padStart(4, '0')}`;
    blindInputs.push({
      blindId,
      domain: entry.domain,
      status: entry.status,
      artifact: entry.examData ?? null,
    });
    blindKey.mapping[blindId] = {
      jobId: entry.jobId,
      requestId: entry.requestId,
      topic: entry.topic,
      domain: entry.domain,
      arm: entry.arm,
    };
  });

  const blindInputsPath = join(blindDir, 'blind-inputs.json');
  const blindKeyPath = join(blindDir, 'blind-key.json');
  writeFileSync(blindInputsPath, JSON.stringify(blindInputs, null, 2));
  writeFileSync(blindKeyPath, JSON.stringify(blindKey, null, 2));

  // Evaluate strictly from blindInputs (no arm/request metadata visible)
  const blindResults = {};
  for (const item of blindInputs) {
    const evalStart = Date.now();
    const evaluation = evaluateSingleArtifact(item.domain, item.artifact, item.status, { profile });
    const evalDurationMs = Date.now() - evalStart;
    blindResults[item.blindId] = {
      blindId: item.blindId,
      domain: item.domain,
      evalDurationMs,
      evaluation,
    };
  }

  const blindResultsPath = join(blindDir, 'blind-results.json');
  writeFileSync(blindResultsPath, JSON.stringify(blindResults, null, 2));

  // Unblind
  const unblindedByJobId = {};
  for (const [blindId, meta] of Object.entries(blindKey.mapping)) {
    unblindedByJobId[meta.jobId] = {
      blindId,
      ...meta,
      ...blindResults[blindId],
    };
  }

  return {
    blindDir,
    blindInputsPath,
    blindKeyPath,
    blindResultsPath,
    unblindedByJobId,
  };
}

// CLI entrypoint
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const runId = args.find(a => a.startsWith('--run='))?.slice(6);
  const dirArg = args.find(a => a.startsWith('--dir='))?.slice(6);
  const seedArg = parseInt(args.find(a => a.startsWith('--seed='))?.slice(7) || '20261118', 10);

  const runDir = dirArg ? resolve(dirArg) : runId ? join(runsBaseDir, runId) : null;
  if (!runDir || !existsSync(join(runDir, 'manifest.json'))) {
    console.error('Usage: node benchmarks/evaluate-blind.mjs --run=<runId> | --dir=<runDir>');
    process.exit(1);
  }

  const manifest = JSON.parse(readFileSync(join(runDir, 'manifest.json'), 'utf8'));
  const entries = [];
  for (const job of manifest.jobs || []) {
    const jobDir = join(runDir, 'jobs', job.jobId);
    const examPath = join(jobDir, 'exam.json');
    let examData = null;
    if (existsSync(examPath)) {
      try {
        examData = JSON.parse(readFileSync(examPath, 'utf8'));
      } catch {}
    }
    entries.push({
      jobId: job.jobId,
      requestId: job.requestId,
      topic: job.topic || '',
      domain: job.domain,
      arm: job.arm,
      status: job.status,
      examData,
    });
  }

  const configPath = join(runDir, 'experiment-config.json');
  const config = existsSync(configPath) ? JSON.parse(readFileSync(configPath, 'utf8')) : {};
  const profile = config.evaluators?.reading === RQ2_READING_EVALUATOR ? 'rq2-v2' : 'legacy-v1';
  const out = runBlindEvaluation({ runDir, entries, seed: seedArg, profile });
  let mismatches = 0;
  if (existsSync(join(runDir, 'paired-results.json'))) {
    const paired = JSON.parse(readFileSync(join(runDir, 'paired-results.json'), 'utf8'));
    for (const job of manifest.jobs || []) {
      const recorded = paired[job.requestId]?.arms?.[job.arm]?.evaluation;
      const blind = out.unblindedByJobId[job.jobId]?.evaluation;
      if (recorded && blind && (recorded.verdict !== blind.verdict || recorded.score !== blind.score)) {
        mismatches++;
      }
    }
  }

  console.log(`Blind evaluation complete for ${entries.length} artifacts.`);
  console.log(`  Inputs:  ${out.blindInputsPath}`);
  console.log(`  Key:     ${out.blindKeyPath}`);
  console.log(`  Results: ${out.blindResultsPath}`);
  console.log(`  Parity mismatches vs paired-results.json: ${mismatches}`);
  if (mismatches > 0) process.exit(1);
}
