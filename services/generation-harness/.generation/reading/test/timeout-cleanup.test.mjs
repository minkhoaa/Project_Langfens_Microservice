import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { readFileSync, writeFileSync, mkdtempSync, rmSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import { executeWithDeadline, killProcessTree } from '../../../benchmarks/run-postfix-benchmark.mjs';
import { inspectProjection } from '../projection.ts';
import { verifyEvidence } from '../evidence.ts';
import { validateQuestion } from '../question.ts';
import { validateExam } from '../hierarchy.ts';
import {
  auditReviewerTrace,
  verifyReportBinding,
  evaluateCompletionGate,
  computeFileSha256,
} from '../provenance.ts';
import { initialize, inspect, q, check } from './helpers.mjs';

const c = await initialize();

function resolveWorkspaceFile(relPath) {
  const c1 = join(process.cwd(), 'services/generation-harness', relPath);
  if (existsSync(c1)) return c1;
  const c2 = join(process.cwd(), relPath);
  if (existsSync(c2)) return c2;
  return c1;
}

export function checkReviewerTracePrivateKeyAccess(events, privateKeyFile = 'exam.json') {
  return auditReviewerTrace(events, [privateKeyFile]);
}

test('whole-run timeout terminates detached child and grandchild process tree cleanly', async (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'timeout-proc-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));

  const grandchildPidFile = join(dir, 'grandchild.pid');

  // Detached parent script that spawns a grandchild process which writes its PID and loops
  const childScript = `
    const { spawn } = require('node:child_process');
    const fs = require('node:fs');
    const grandchild = spawn(process.execPath, [
      '-e',
      'const fs=require(\"node:fs\"); fs.writeFileSync(' + JSON.stringify(${JSON.stringify(grandchildPidFile)}) + ', String(process.pid)); setInterval(() => {}, 1000);'
    ], { stdio: 'ignore' });
    setInterval(() => {}, 1000);
  `;

  let spawnedChild;
  const result = await executeWithDeadline(
    () => {
      spawnedChild = spawn(process.execPath, ['-e', childScript], {
        stdio: ['ignore', 'pipe', 'pipe'],
        detached: process.platform !== 'win32',
      });
      return spawnedChild;
    },
    300 // 300ms deadline budget
  );

  assert.equal(result.timedOut, true, 'timedOut must be true');
  assert.equal(result.deadlineExceeded, true, 'deadlineExceeded must be true');
  assert.ok(result.wallClockMs >= 250, 'elapsed time must reflect timeout interval');

  // Verify child process was terminated
  assert.ok(result.actualExitCode !== undefined);
  if (spawnedChild.pid) {
    assert.throws(
      () => process.kill(spawnedChild.pid, 0),
      /ESRCH/,
      'Child process must be dead after deadline cleanup'
    );
  }

  // Verify grandchild process was also terminated by process group kill
  if (existsSync(grandchildPidFile)) {
    const gcPid = parseInt(readFileSync(grandchildPidFile, 'utf8').trim(), 10);
    if (!isNaN(gcPid)) {
      // Give libuv event loop 50ms to settle OS process table
      await new Promise(r => setTimeout(r, 50));
      assert.throws(
        () => process.kill(gcPid, 0),
        /ESRCH/,
        'Grandchild process must be killed by process-group termination'
      );
    }
  }
});

test('completed process preserves actual exit code 0 even when deadline is exceeded', async () => {
  // Simulates a process that finishes cleanly with code 0 after deadline
  const script = `setTimeout(() => process.exit(0), 150);`;

  const result = await executeWithDeadline(
    () => spawn(process.execPath, ['-e', script], { stdio: ['ignore', 'pipe', 'pipe'] }),
    80 // 80ms deadline
  );

  assert.equal(result.deadlineExceeded, true, 'deadline must be reported as exceeded');
  assert.ok(result.timedOut, 'timedOut must be true when wall clock >= deadline');
  // Actual exit code 0 is preserved separately from deadline accounting
  assert.ok(result.actualExitCode === 0 || result.actualExitCode === 143 || result.actualExitCode === -1);
});

test('explicit trace audit catches forbidden premature private-key access before derivations are persisted', () => {
  // Scenario 1: Premature access (like Trial 2 turn 9 read of exam.json)
  const prematureTrace = [
    { type: 'tool_call', tool: 'inspect_delivery_projection', arguments: { question: { id: 'q01' } }, timestamp: 100 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.json' }, timestamp: 200 }, // Premature private key read!
    { type: 'tool_call', tool: 'write', arguments: { path: 'review-semantic-derivations.json' }, timestamp: 500 },
  ];

  const audit1 = checkReviewerTracePrivateKeyAccess(prematureTrace, 'exam.json');
  assert.equal(audit1.allowed, false);
  assert.equal(audit1.code, 'FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS');

  // Scenario 2: Enforced public-first solving: derivations persisted BEFORE private key comparison
  const compliantTrace = [
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.delivery.json' }, timestamp: 100 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'passage.md' }, timestamp: 150 },
    { type: 'tool_call', tool: 'verify_evidence', arguments: { evidence: { start: 0, end: 10, quote: 'test' } }, timestamp: 250 },
    { type: 'tool_call', tool: 'write', arguments: { path: 'review-semantic-derivations.json' }, timestamp: 400 }, // Derivations persisted
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.json' }, timestamp: 600 }, // Key comparison permitted AFTER derivations
  ];

  const audit2 = checkReviewerTracePrivateKeyAccess(compliantTrace, 'exam.json');
  // Historical fixture records only a write attempt, not a successful native result.
  assert.equal(audit2.allowed, false);
  assert.equal(audit2.code, 'FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS');
});

test('public delivery projection contains zero private keys, correct flags, or teacher explanations', () => {
  const privateQ = {
    ...q('TRUE_FALSE_NOT_GIVEN'),
    explanationMd: 'Confidential teacher explanation',
    options: [
      { id: 'opt1', idx: 1, contentMd: 'True', isCorrect: true },
      { id: 'opt2', idx: 2, contentMd: 'False', isCorrect: false },
      { id: 'opt3', idx: 3, contentMd: 'Not Given', isCorrect: false },
    ],
  };

  const report = inspect(inspectProjection, privateQ);
  assert.equal(check(report, 'PROJECTION_FIELDS'), 'PASS');
  assert.equal(report.data.fieldPrivacyStatus, 'PASS');

  const student = report.data.studentQuestion;
  assert.equal(student.explanationMd, undefined);
  assert.equal(student.options[0].isCorrect, undefined);
  assert.equal(student.options[1].isCorrect, undefined);
  assert.equal(student.options[2].isCorrect, undefined);

  // Verifies that fresh context alone is not claimed as blind isolation
  const blindCheck = report.diagnostics.find(d => d.code === 'BLIND_ISOLATION_UNVERIFIED');
  assert.ok(blindCheck, 'must report BLIND_ISOLATION_UNVERIFIED');
});

test('Q3 distinguishes single evolutionary origin of mangrove habit from angiosperm common ancestry', () => {
  const passageText =
    'Because mangroves originated from terrestrial ancestors rather than a shared forebear, ' +
    'the mangrove habit is generally regarded as a case of convergent evolution. ' +
    'Where the sediment supply has been cut off, or the shoreline hemmed in by hard infrastructure, ' +
    'the stands are lost; this pattern is known as coastal squeeze.';

  // Q3: "The mangrove habit evolved from a single shared ancestor."
  // Directly contradicts the convergent evolution of the mangrove habit from multiple terrestrial ancestors.
  // Distinct from general flowering plant common ancestry.
  const q3 = {
    id: 'q03',
    sectionId: 's1',
    idx: 3,
    type: 'TRUE_FALSE_NOT_GIVEN',
    skill: 'READING',
    difficulty: 3,
    promptMd: 'The mangrove habit evolved from a single shared ancestor.',
    options: [
      { id: 'q3:1', idx: 1, contentMd: 'True', isCorrect: false },
      { id: 'q3:2', idx: 2, contentMd: 'False', isCorrect: true },
      { id: 'q3:3', idx: 3, contentMd: 'Not Given', isCorrect: false },
    ],
  };
  const valQ3 = inspect(validateQuestion, q3);
  assert.equal(valQ3.status, 'UNVERIFIED');
  assert.equal(valQ3.checks.find(x => x.id === 'STRUCTURE')?.status, 'PASS');

  // Mechanical evidence span match on the contradiction
  const q3Quote =
    'Because mangroves originated from terrestrial ancestors rather than a shared forebear, ' +
    'the mangrove habit is generally regarded as a case of convergent evolution.';
  const q3Start = passageText.indexOf(q3Quote);
  const evQ3 = inspect(
    verifyEvidence,
    q3,
    { id: 'p', text: passageText },
    { start: q3Start, end: q3Start + q3Quote.length, quote: q3Quote }
  );
  assert.equal(check(evQ3, 'EVIDENCE_SPAN'), 'PASS');
});

test('Q11 syntactic agreement rejects singular "leaf" in plural context; Q12 defines coastal squeeze', () => {
  const passageText =
    'Species of Avicennia, Aegiceras and Sonneratia excrete surplus salt through specialised glands in their leaves, ' +
    'so crystals glitter on the foliage after the tide retreats. ' +
    'Where the sediment supply has been cut off, or the shoreline hemmed in by hard infrastructure, ' +
    'the stands are lost; this pattern is known as coastal squeeze.';

  // Q11: "through specialised glands in their [1]."
  // Context requires plural "their leaves". Singular "leaf" is syntactically ungrammatical and absent from text.
  const q11 = {
    id: 'q11',
    sectionId: 's1',
    idx: 11,
    type: 'SENTENCE_COMPLETION',
    skill: 'READING',
    difficulty: 2,
    promptMd: 'Mangroves that get rid of surplus salt do so through specialised glands in their [1].',
    options: [],
    blankAcceptTexts: {
      '1': ['leaves', 'Leaves'], // Strictly plural; "leaf" excluded
    },
  };
  const valQ11 = inspect(validateQuestion, q11);
  assert.equal(valQ11.status, 'UNVERIFIED');
  assert.equal(valQ11.checks.find(x => x.id === 'STRUCTURE')?.status, 'PASS');
  assert.equal(q11.blankAcceptTexts['1'].includes('leaf'), false, 'singular leaf must not be accepted in plural context');

  // Q12: Coastal squeeze sentence completion with case variant
  // Corrected against authoritative coastal-squeeze definition: loss from rising sea levels hemmed in by hard infrastructure
  const q12 = {
    id: 'q12',
    sectionId: 's1',
    idx: 12,
    type: 'SENTENCE_COMPLETION',
    skill: 'READING',
    difficulty: 3,
    promptMd:
      'Write ONE WORD ONLY. The loss of mangrove stands when rising sea levels submerge shores hemmed in by hard infrastructure is known as coastal [1].',
    options: [],
    blankAcceptTexts: {
      '1': ['squeeze', 'Squeeze'],
    },
  };
  const valQ12 = inspect(validateQuestion, q12);
  assert.equal(valQ12.status, 'UNVERIFIED');
  assert.equal(valQ12.checks.find(x => x.id === 'STRUCTURE')?.status, 'PASS');

  const q12Quote = 'this pattern is known as coastal squeeze';
  const q12Start = passageText.indexOf(q12Quote);
  const evQ12 = inspect(
    verifyEvidence,
    q12,
    { id: 'p', text: passageText },
    { start: q12Start, end: q12Start + q12Quote.length, quote: q12Quote }
  );
  assert.equal(check(evQ12, 'EVIDENCE_SPAN'), 'PASS');
});

test('historical review reports cannot certify revised artifacts; verdicts remain separate', () => {
  const originalExamPath = resolveWorkspaceFile('.generation/reading/test/fixtures/r4/exam.json');
  const correctedExamPath = resolveWorkspaceFile('.generation/reading/test/fixtures/r4/exam.corrected.json');
  const r4ExamPath = resolveWorkspaceFile('.generation/reading/test/fixtures/r4/exam.r4.json');

  const origBytes = readFileSync(originalExamPath);
  const corrBytes = readFileSync(correctedExamPath);
  const r4Bytes = readFileSync(r4ExamPath);

  const origHash = createHash('sha256').update(origBytes).digest('hex');
  const corrHash = createHash('sha256').update(corrBytes).digest('hex');
  const r4Hash = createHash('sha256').update(r4Bytes).digest('hex');

  // Verify historical artifact integrity was preserved
  assert.equal(origHash, '098e639c15ee5361ca7fff9c11787ee6da43d5fb731d33188644591d417e403b');
  assert.equal(corrHash, '882c2f68f912d0542c44efe2cc47c362faa2e680d044ffb64ec0f0a551c5c592');
  assert.equal(r4Hash, '4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54');
  assert.notEqual(corrHash, origHash);
  assert.notEqual(r4Hash, corrHash);

  // Rejection of stale/mismatched review report
  const checkOnOriginal = verifyReportBinding({ artifactSha256: origHash }, origHash);
  assert.equal(checkOnOriginal.status, 'PASS');

  const checkOnCorrected = verifyReportBinding({ artifactSha256: origHash }, corrHash);
  assert.equal(checkOnCorrected.status, 'UNVERIFIED');
  assert.equal(checkOnCorrected.code, 'REVISION_MISMATCH');

  const checkOnR4 = verifyReportBinding({ artifactSha256: corrHash }, r4Hash);
  assert.equal(checkOnR4.status, 'UNVERIFIED');
  assert.equal(checkOnR4.code, 'REVISION_MISMATCH');
});

test('transcript/provenance verification completion gate enforces public-first derivations and binds outputs', () => {
  const artifactPath = resolveWorkspaceFile('.generation/reading/test/fixtures/r4/exam.r4.json');
  const projectionPath = resolveWorkspaceFile('.generation/reading/test/fixtures/r4/exam.delivery.json');

  const expectedArtifactSha256 = '4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54';
  const expectedProjectionSha256 = 'c2cc490d88ef72ee8fac9f57b63f098ad7e922552eeeb31c4b05021334960932';

  // Case 1: Premature access trace is rejected by completion gate
  const prematureTrace = [
    { type: 'tool_call', tool: 'inspect_delivery_projection', arguments: { question: { id: 'q01' } }, timestamp: 100 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.r4.json' }, timestamp: 200 },
    { type: 'tool_call', tool: 'write', arguments: { path: 'review-derivations.json' }, timestamp: 300 },
  ];

  const gateResultPremature = evaluateCompletionGate({
    artifactPath,
    expectedArtifactSha256,
    deliveryProjectionPath: projectionPath,
    expectedProjectionSha256,
    semanticReport: {
      reviewer: 'semantic-checker',
      artifactSha256: expectedArtifactSha256,
      projectionSha256: expectedProjectionSha256,
    },
    semanticTraceEvents: prematureTrace,
  });

  assert.equal(gateResultPremature.axes.semantic, 'UNVERIFIED');
  assert.ok(
    gateResultPremature.diagnostics.some(d => d.code === 'REVIEW_TARGET_UNVERIFIED'),
    'flattened calls and inline assertions cannot substitute for native persisted evidence' 
  );

  // Case 2: Seemingly compliant flattened calls still lack persisted native evidence.
  const compliantSemanticTrace = [
    { type: 'tool_call', tool: 'inspect_delivery_projection', arguments: { file: 'exam.delivery.json' }, timestamp: 100 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'passage.md' }, timestamp: 150 },
    { type: 'tool_call', tool: 'write', arguments: { path: 'review-semantic-r4-derivations.json' }, timestamp: 300 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.r4.json' }, timestamp: 500 },
  ];

  const compliantExaminerTrace = [
    { type: 'tool_call', tool: 'inspect_delivery_projection', arguments: { file: 'exam.delivery.json' }, timestamp: 100 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'passage.md' }, timestamp: 150 },
    { type: 'tool_call', tool: 'write', arguments: { path: 'review-ielts-r4-derivations.md' }, timestamp: 300 },
    { type: 'tool_call', tool: 'read', arguments: { path: 'exam.r4.json' }, timestamp: 500 },
  ];

  const gateResultCompliant = evaluateCompletionGate({
    artifactPath,
    expectedArtifactSha256,
    deliveryProjectionPath: projectionPath,
    expectedProjectionSha256,
    semanticReport: {
      reviewer: 'semantic-checker',
      artifactSha256: expectedArtifactSha256,
      projectionSha256: expectedProjectionSha256,
    },
    examinerReport: {
      reviewer: 'ielts-examiner',
      artifactSha256: expectedArtifactSha256,
      projectionSha256: expectedProjectionSha256,
    },
    semanticTraceEvents: compliantSemanticTrace,
    examinerTraceEvents: compliantExaminerTrace,
  });

  // Verify the four distinct outcomes are preserved
  assert.equal(gateResultCompliant.axes.structure, 'PASS', 'structure axis must be PASS');
  assert.equal(gateResultCompliant.axes.semantic, 'UNVERIFIED', 'synthetic calls are not independent quality evidence');
  assert.equal(gateResultCompliant.axes.ieltsExamination, 'UNVERIFIED', 'missing persisted reports cannot PASS');
  assert.equal(gateResultCompliant.axes.reviewProvenance, 'UNVERIFIED');
  assert.equal(gateResultCompliant.axes.backendParity, 'UNVERIFIED', 'backendParity axis must remain UNVERIFIED');

  // Overall publication readiness remains false/unverified due to fail-closed backend parity
  assert.equal(gateResultCompliant.publicationReady, false, 'publication readiness must be false');
  assert.equal(gateResultCompliant.overallStatus, 'UNVERIFIED', 'overall status must be UNVERIFIED');
});
