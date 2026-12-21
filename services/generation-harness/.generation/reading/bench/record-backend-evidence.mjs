// Offline test receipt recorder only. No reviewer/generation inference and no import-time execution.
import { spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { repositoryRoot, r4Sha256, fileHash, backendSourceSnapshot, backendBinarySnapshot,
  dotnetArguments, verifyBackendEvidence } from '../backend-evidence.ts';

if (process.env.GENERATION_HARNESS_OFFLINE !== '1') throw Error('Set GENERATION_HARNESS_OFFLINE=1');
if (process.argv.length !== 3) throw Error('Usage: node record-backend-evidence.mjs NEW_RESULTS_DIRECTORY');
const directory = resolve(process.argv[2]);
// Exclusive new directory: never overwrite historical receipts or a stale TRX.
mkdirSync(directory);
const artifact = join(repositoryRoot, 'services/generation-harness/.generation/reading/test/fixtures/r4/exam.r4.json');
if (fileHash(artifact) !== r4Sha256) throw Error('Frozen r4 identity mismatch');
const sources = backendSourceSnapshot();
const sdk = spawnSync('dotnet', ['--version'], { cwd: repositoryRoot, encoding: 'utf8', timeout: 30_000 });
if (sdk.status !== 0) throw Error('dotnet --version failed');
const args = dotnetArguments(directory), startedAt = new Date().toISOString();
const run = spawnSync('dotnet', args, { cwd: repositoryRoot, encoding: 'utf8', timeout: 180_000, maxBuffer: 32 * 1024 * 1024,
  env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE: '1' } });
const finishedAt = new Date().toISOString();
writeFileSync(join(directory, 'stdout.log'), run.stdout ?? '');
writeFileSync(join(directory, 'stderr.log'), run.stderr ?? '');
const boundFile = name => ({ path: name, sha256: fileHash(join(directory, name)) });
if (run.error || run.status !== 0) {
  writeFileSync(join(directory, 'failed-execution.json'), JSON.stringify({ args, startedAt, finishedAt, exitCode: run.status, signal: run.signal, error: String(run.error ?? '') }, null, 2));
  throw Error('dotnet test failed; no accepted receipt emitted');
}
if (JSON.stringify(sources) !== JSON.stringify(backendSourceSnapshot()) || fileHash(artifact) !== r4Sha256)
  throw Error('Inputs changed during execution; no accepted receipt emitted');
const receipt = { schema: 'reading-dotnet-evidence/v1', scope: 'EF_CORE_INMEMORY_FIXTURE',
  artifactSha256: r4Sha256, command: 'dotnet', args, resultsDirectory: directory,
  startedAt, finishedAt, exitCode: run.status, signal: run.signal, sdkVersion: sdk.stdout.trim(),
  sources, binaries: backendBinarySnapshot(), trx: boundFile('attempt.trx'), stdout: boundFile('stdout.log'), stderr: boundFile('stderr.log'),
  trust: 'Unsigned local execution receipt; not a remote attestation, PostgreSQL/API/staging or production evidence.' };
const receiptPath = join(directory, 'receipt.json');
writeFileSync(receiptPath, JSON.stringify(receipt, null, 2) + '\n', { flag: 'wx' });
const ref = { receiptPath, receiptSha256: fileHash(receiptPath) };
const summary = verifyBackendEvidence(ref, r4Sha256);
console.log(JSON.stringify({ backendEvidence: ref, summary, scope: receipt.scope }, null, 2));
// No completion manifest is modified automatically; explicitly bind this receipt in a new workspace.
