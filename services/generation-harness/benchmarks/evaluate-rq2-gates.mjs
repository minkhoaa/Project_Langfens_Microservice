#!/usr/bin/env node
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Compile } from 'typebox/compile';
import { evaluateExamArtifact, getCanonicalContext } from '../.generation/reading/evaluator.ts';
import { validateExam } from '../.generation/reading/hierarchy.ts';
import { createReport } from '../.generation/reading/support.ts';
import { evaluateGrammarArtifact } from '../.generation/grammar/evaluator.ts';
import { mcnemarTest } from './analyze-rq2-results.mjs';

const grammarSchemaBytes = readFileSync(new URL(
  '../.generation/grammar/contracts/grammar-types.v1.schema.json', import.meta.url,
));
const grammarSchema = Compile(JSON.parse(grammarSchemaBytes.toString('utf8')));
const gateNames = ['execution', 'json', 'contract', 'rules'];
const finishedStatuses = new Set(['SUCCESS', 'INVALID_JSON', 'MISSING_ARTIFACT']);
const passed = () => ({ status: 'PASS' });
const failed = (codes) => ({ status: 'FAIL', codes: [...new Set(codes)] });

function checkContract(domain, artifact) {
  if (domain === 'grammar') {
    return [...grammarSchema.Errors(artifact)].map(error => 'SCHEMA:' + (error.instancePath || '/'));
  }
  const context = getCanonicalContext();
  const report = createReport(context);
  const { questionCount } = validateExam(context, report, artifact);
  const errors = report.finish().diagnostics
    .filter(diagnostic => diagnostic.status === 'FAIL' || diagnostic.status === 'ERROR')
    .map(diagnostic => diagnostic.code);
  if (questionCount !== 13) errors.push('QUESTION_COUNT_MISMATCH');
  return errors;
}

export function evaluateArtifactGates(domain, status, text) {
  if (domain !== 'reading' && domain !== 'grammar') throw new Error('Unknown RQ2 domain: ' + domain);
  const gates = Object.fromEntries(gateNames.map(name => [name, { status: 'SKIPPED' }]));
  if (!finishedStatuses.has(status)) {
    gates.execution = failed([status]);
    return gates;
  }
  gates.execution = passed();
  if (text === null) {
    gates.json = failed(['MISSING_ARTIFACT']);
    return gates;
  }
  let artifact;
  try {
    artifact = JSON.parse(text);
  } catch {
    gates.json = failed(['INVALID_JSON']);
    return gates;
  }
  gates.json = passed();
  const errors = checkContract(domain, artifact);
  if (errors.length) {
    gates.contract = failed(errors);
    return gates;
  }
  gates.contract = passed();
  const evaluation = domain === 'reading' ? evaluateExamArtifact(artifact) : evaluateGrammarArtifact(artifact);
  gates.rules = evaluation.verdict === 'PASS'
    ? passed() : failed(evaluation.flaws.map(flaw => flaw.code));
  return gates;
}

function readArtifact(runDir, jobId) {
  try {
    return readFileSync(join(runDir, 'jobs', jobId, 'exam.json'), 'utf8');
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
    return null;
  }
}

function summarizeJobs(jobs) {
  return Object.fromEntries(gateNames.map(gate => {
    const outcomes = jobs.map(job => job.gates[gate].status);
    return [gate, {
      passed: outcomes.filter(value => value === 'PASS').length,
      failed: outcomes.filter(value => value === 'FAIL').length,
      skipped: outcomes.filter(value => value === 'SKIPPED').length,
      scheduled: outcomes.length,
    }];
  }));
}

function readSelfReview(runDir, jobId, status) {
  const receipt = JSON.parse(readFileSync(join(runDir, 'jobs', jobId, 'execution-receipt.json'), 'utf8'));
  const initial = receipt.revisions?.[0];
  let initialDraft = 'UNOBSERVED';
  if (initial?.actionType === 'initial_generation') {
    if (initial.sha256) initialDraft = 'READABLE';
    else if (initial.invalidJsonSha256) initialDraft = initial.syntaxError ? 'INVALID_JSON' : 'READABLE';
    else if (status === 'INVALID_JSON' && receipt.repairRoundsUsed === 0) {
      initialDraft = 'INVALID_JSON';
    }
  }
  return {
    initialDraft,
    syntaxRepairRounds: (receipt.repairActions ?? []).filter(action => action.type === 'syntax_repair').length,
  };
}

function summarizeSelfReview(jobs) {
  const reviews = jobs.filter(job => job.selfReview);
  const invalid = reviews.filter(job => job.selfReview.initialDraft === 'INVALID_JSON');
  const attempted = invalid.filter(job => job.selfReview.syntaxRepairRounds > 0);
  return {
    scheduled: reviews.length,
    initialReadable: reviews.filter(job => job.selfReview.initialDraft === 'READABLE').length,
    initialInvalidJson: invalid.length,
    initialUnobserved: reviews.filter(job => job.selfReview.initialDraft === 'UNOBSERVED').length,
    initialInvalidWithRepairAttempt: attempted.length,
    initialInvalidRecoveredJson: attempted.filter(job => job.gates.json.status === 'PASS').length,
    initialInvalidRecoveredRules: attempted.filter(job => job.gates.rules.status === 'PASS').length,
  };
}

function comparePairs(jobs) {
  const requests = new Map();
  for (const job of jobs) {
    const key = job.domain + ':' + job.requestId;
    if (!requests.has(key)) requests.set(key, {});
    requests.get(key)[job.arm] = job;
  }
  return Object.fromEntries([['C', 'A'], ['C', 'B'], ['C', 'B+'], ['B+', 'B'], ['B', 'A']].map(([x, y]) => {
    const compared = [...requests.values()].filter(pair => pair[x] && pair[y]);
    const gates = Object.fromEntries(gateNames.map(gate => {
      const xs = compared.map(pair => pair[x].gates[gate].status === 'PASS');
      const ys = compared.map(pair => pair[y].gates[gate].status === 'PASS');
      const gain = xs.filter((pass, index) => pass && !ys[index]).length;
      const loss = ys.filter((pass, index) => pass && !xs[index]).length;
      const { pValue, method } = mcnemarTest(xs, ys);
      return [gate, { gain, loss, deltaPoints: compared.length ? 100 * (gain - loss) / compared.length : null,
        pValue: compared.length ? pValue : null, method: compared.length ? method : null }];
    }));
    return [x + '-' + y, { pairedRequests: compared.length, gates }];
  }));
}

export function evaluateRunGates(runDir) {
  const manifest = JSON.parse(readFileSync(join(runDir, 'manifest.json'), 'utf8'));
  const config = JSON.parse(readFileSync(join(runDir, 'experiment-config.json'), 'utf8'));
  const contractHashes = {
    'reading-schema': getCanonicalContext().hash,
    'grammar-schema': createHash('sha256').update(grammarSchemaBytes).digest('hex'),
  };
  for (const [name, digest] of Object.entries(contractHashes)) {
    if (config.frozenHashes?.[name] !== digest) throw new Error('Run contract does not match: ' + name);
  }
  if (manifest.jobs.length !== manifest.totalScheduledJobs ||
      new Set(manifest.jobs.map(job => job.jobId)).size !== manifest.jobs.length) {
    throw new Error('The manifest must include each scheduled job exactly once.');
  }
  const jobs = manifest.jobs.map(({ jobId, requestId, domain, arm, status }) => {
    if (!/^[a-z0-9-]+$/i.test(jobId)) throw new Error('Invalid job ID: ' + jobId);
    const text = finishedStatuses.has(status) ? readArtifact(runDir, jobId) : null;
    const gates = evaluateArtifactGates(domain, status, text);
    const selfReview = arm === 'B' ? readSelfReview(runDir, jobId, status) : undefined;
    return { jobId, requestId, domain, arm, status, gates, selfReview };
  });
  const strata = Object.fromEntries(['all', ...new Set(jobs.map(job => job.domain))].map(domain => {
    const group = domain === 'all' ? jobs : jobs.filter(job => job.domain === domain);
    const byArm = Object.fromEntries(manifest.arms.map(arm => [
      arm, summarizeJobs(group.filter(job => job.arm === arm)),
    ]));
    return [domain, { byArm, pairs: comparePairs(group), selfReview: summarizeSelfReview(group) }];
  }));
  return {
    evaluator: 'langfens-rq2-gates/v1',
    runId: manifest.runId,
    executionMode: config.executionMode,
    repairInvalidJson: config.repairInvalidJson ?? false,
    contractHashes,
    gates: gateNames,
    semanticReview: 'NOT_EVALUATED',
    strata,
    jobs,
  };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const dir = process.argv.find(arg => arg.startsWith('--dir='))?.slice(6);
  const out = process.argv.find(arg => arg.startsWith('--out='))?.slice(6);
  if (!dir) throw new Error('Usage: node benchmarks/evaluate-rq2-gates.mjs --dir=<runDir> [--out=<file>]');
  const report = JSON.stringify(evaluateRunGates(resolve(dir)), null, 2);
  if (out) writeFileSync(out, report + '\n', { flag: 'wx' });
  else console.log(report);
}
