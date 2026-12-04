import { createHash } from 'node:crypto';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

// Reading-local evidence, not a service/runtime or a signed CI attestation.
export const r4Sha256 = '4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54';
export const repositoryRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../../../..');
export const attemptProject = 'services/attempt-service.Tests/attempt-service.Tests.csproj';
export const r4TestsPath = 'services/attempt-service.Tests/Helpers/Reading/ReadingExamR4GradingTests.cs';
export const maxEvidenceAgeMs = 24 * 60 * 60 * 1000;
export interface BackendEvidenceReference { receiptPath: string; receiptSha256: string }
const hashPattern = /^[a-f0-9]{64}$/;
export const hashBytes = (bytes: string | Buffer): string => createHash('sha256').update(bytes).digest('hex');
export function fileHash(path: string): string { return hashBytes(readFileSync(path)); }
function boundedText(path: string): string {
  const s = statSync(path);
  if (!s.isFile() || s.size > 16 * 1024 * 1024) throw Error('BACKEND_EVIDENCE_INVALID_FILE');
  return readFileSync(path, 'utf8');
}
function need(ok: unknown, code: string): asserts ok { if (!ok) throw Error(code); }

/** Includes current source, project inputs and restored dependency graphs, never databases/secrets. */
export function backendSourceSnapshot(): Record<string, string> {
  const files: string[] = [];
  const walk = (relative: string) => {
    for (const e of readdirSync(join(repositoryRoot, relative), { withFileTypes: true })) {
      const p = join(relative, e.name);
      if (e.isDirectory() && !['bin', 'obj', '.git', 'node_modules'].includes(e.name)) walk(p);
      else if (e.isFile() && /\.(cs|csproj|proto|props|targets|resx)$|packages\.lock\.json$/.test(e.name)) files.push(p);
    }
  };
  for (const root of ['services/attempt-service', 'services/attempt-service.Tests', 'services/exam-service', 'services/_shared']) walk(root);
  for (const e of readdirSync(repositoryRoot))
    if (/\.(sln|slnx|props|targets)$|^(global\.json|[Nn]u[Gg]et\.[Cc]onfig)$/.test(e)) files.push(e);
  // Bind the evidence policy/recorder, too. Dependency changes invalidate old receipts.
  files.push('services/generation-harness/.generation/reading/backend-evidence.ts',
    'services/generation-harness/.generation/reading/bench/record-backend-evidence.mjs');
  const assets = (relative: string) => {
    for (const e of readdirSync(join(repositoryRoot, relative), { withFileTypes: true })) {
      const p = join(relative, e.name);
      if (e.isDirectory() && !['bin', 'obj', '.git', 'node_modules'].includes(e.name)) assets(p);
      else if (e.isFile() && e.name.endsWith('.csproj')) files.push(join(relative, 'obj/project.assets.json'));
    }
  };
  for (const root of ['services/attempt-service', 'services/attempt-service.Tests', 'services/exam-service', 'services/_shared']) assets(root);
  return Object.fromEntries(files.sort().map(p => [p, fileHash(join(repositoryRoot, p))]));
}
export function backendBinarySnapshot(): Record<string, string> {
  const dir = 'services/attempt-service.Tests/bin/Debug/net10.0';
  return Object.fromEntries(readdirSync(join(repositoryRoot, dir)).filter(p => /\.(dll|json)$/.test(p)).sort()
    .map(p => [join(dir, p), fileHash(join(repositoryRoot, dir, p))]));
}
export function dotnetArguments(resultsDirectory: string): string[] {
  return ['test', attemptProject, '--no-restore', '--logger', 'trx;LogFileName=attempt.trx', '--results-directory', resultsDirectory];
}
// Narrow, fail-closed TRX reader for the local VSTest output, not a general XML interpreter.
// No entity expansion, network, or narrative/log parsing is used to award acceptance.
export function inspectAttemptTrx(xml: string): { total: number; passed: number; r4Tests: string[]; start: number; finish: number } {
  need(!/<!DOCTYPE|<!ENTITY/i.test(xml) && xml.includes('</TestRun>'), 'BACKEND_TRX_INVALID');
  const attr = (tag: string, key: string) => new RegExp(`\\b${key}="([^"]*)"`).exec(tag)?.[1];
  const summaries = [...xml.matchAll(/<ResultSummary\b[^>]*>/g)];
  const counters = [...xml.matchAll(/<Counters\b[^>]*\/>/g)];
  const times = [...xml.matchAll(/<Times\b[^>]*\/>/g)];
  need(summaries.length === 1 && attr(summaries[0]![0], 'outcome') === 'Completed' && counters.length === 1 && times.length === 1, 'BACKEND_TRX_INCOMPLETE');
  const c = counters[0]![0], total = Number(attr(c, 'total')), passed = Number(attr(c, 'passed'));
  need(Number.isInteger(total) && total >= 284 && total === passed && Number(attr(c, 'executed')) === total, 'BACKEND_SUITE_NOT_PASS');
  for (const key of ['failed', 'error', 'timeout', 'aborted', 'inconclusive', 'passedButRunAborted', 'notRunnable', 'notExecuted', 'disconnected', 'warning', 'inProgress', 'pending'])
    need(attr(c, key) === '0', 'BACKEND_SUITE_NOT_PASS');
  const results = [...xml.matchAll(/<UnitTestResult\b[^>]*>/g)].map(m => m[0]);
  need(results.length === total && results.every(t => attr(t, 'outcome') === 'Passed'), 'BACKEND_SUITE_NOT_PASS');
  need(new Set(results.map(t => attr(t, 'executionId'))).size === total && results.every(t => attr(t, 'executionId') && attr(t, 'testId')), 'BACKEND_TRX_INVALID');
  const prefix = 'attempt_service.Tests.Helpers.Reading.ReadingExamR4GradingTests.';
  const expected = [...readFileSync(join(repositoryRoot, r4TestsPath), 'utf8').matchAll(/\[Fact\]\s+public async Task (\w+)\(/g)].map(m => prefix + m[1]);
  const r4Tests = results.map(t => attr(t, 'testName') ?? '').filter(t => t.startsWith(prefix)).sort();
  need(expected.length === 11 && JSON.stringify(r4Tests) === JSON.stringify(expected.sort()), 'BACKEND_R4_TESTS_MISSING');
  const start = Date.parse(attr(times[0]![0], 'start') ?? ''), finish = Date.parse(attr(times[0]![0], 'finish') ?? '');
  need(Number.isFinite(start) && Number.isFinite(finish) && finish >= start, 'BACKEND_TRX_INVALID_TIME');
  return { total, passed, r4Tests, start, finish };
}

/** Only called on explicit hash-bound machine evidence. An inline PASS/exit-code claim is insufficient. */
export function verifyBackendEvidence(ref: BackendEvidenceReference | undefined, artifactSha256: string, now = Date.now()): ReturnType<typeof inspectAttemptTrx> {
  need(ref && typeof ref.receiptPath === 'string' && hashPattern.test(ref.receiptSha256), 'BACKEND_EVIDENCE_MISSING');
  const raw = boundedText(ref.receiptPath);
  need(hashBytes(raw) === ref.receiptSha256, 'BACKEND_RECEIPT_HASH_MISMATCH');
  const r = JSON.parse(raw), base = dirname(resolve(ref.receiptPath));
  need(r.schema === 'reading-dotnet-evidence/v1' && r.scope === 'EF_CORE_INMEMORY_FIXTURE' && r.artifactSha256 === r4Sha256 && artifactSha256 === r4Sha256, 'BACKEND_ARTIFACT_MISMATCH');
  need(r.exitCode === 0 && r.signal === null && r.command === 'dotnet' && typeof r.resultsDirectory === 'string' && JSON.stringify(r.args) === JSON.stringify(dotnetArguments(r.resultsDirectory)), 'BACKEND_EXECUTION_INVALID');
  const start = Date.parse(r.startedAt), finish = Date.parse(r.finishedAt);
  need(Number.isFinite(start) && Number.isFinite(finish) && finish >= start && finish <= now + 300_000 && start <= now && now - start <= maxEvidenceAgeMs, 'BACKEND_EVIDENCE_STALE');
  need(JSON.stringify(r.sources) === JSON.stringify(backendSourceSnapshot()), 'BACKEND_SOURCE_STALE');
  need(JSON.stringify(r.binaries) === JSON.stringify(backendBinarySnapshot()), 'BACKEND_BINARY_STALE');
  const load = (key: string) => {
    const e = r[key];
    need(e && typeof e.path === 'string' && hashPattern.test(e.sha256), 'BACKEND_EVIDENCE_INCOMPLETE');
    const text = boundedText(resolve(base, e.path));
    need(hashBytes(text) === e.sha256, 'BACKEND_EVIDENCE_HASH_MISMATCH');
    return text;
  };
  load('stdout'); load('stderr');
  const summary = inspectAttemptTrx(load('trx'));
  need(summary.start >= start - 5000 && summary.finish <= finish + 5000, 'BACKEND_TRX_STALE');
  need(typeof r.sdkVersion === 'string' && /^(?:10|11)\./.test(r.sdkVersion), 'BACKEND_SDK_MISSING');
  return summary;
}
