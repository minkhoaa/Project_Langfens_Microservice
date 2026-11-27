import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import { createNativeFixture } from './native-helpers.mjs';
import {
  evaluateCompletionGate,
  verifyReportBinding,
  verifyNativeReview,
  derivationPersistenceCommand
} from '../provenance.ts';

const workspace = new URL('./fixtures/r4/', import.meta.url);
const artifactHash = '4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54';
const projectionHash = 'c2cc490d88ef72ee8fac9f57b63f098ad7e922552eeeb31c4b05021334960932';
const hash = p => createHash('sha256').update(readFileSync(p)).digest('hex');

function inputs(f) {
  for (const name of ['exam.r4.json', 'exam.delivery.json', 'passage.md']) {
    copyFileSync(new URL(name, workspace), join(f.cwd, name));
  }
}

function manifest(f, extra = {}) {
  const m = {
    artifactPath: 'exam.r4.json',
    expectedArtifactSha256: artifactHash,
    deliveryProjectionPath: 'exam.delivery.json',
    expectedProjectionSha256: projectionHash,
    passagePath: 'passage.md',
    ...extra
  };
  writeFileSync(join(f.cwd, 'reading.completion.json'), JSON.stringify(m));
  return m;
}

const gateOf = r => r.details.data.completionGate;

// Helper to generate a valid native review fixture
async function createReviewFixture(t, parent, role, {
  model = 'minimax/MiniMax-M2.7',
  verdict = 'PASS',
  artifactSha = artifactHash,
  projSha = projectionHash,
  premature = false,
  failedWrite = false,
  shell = false,
  interrupt = false,
  rawMarkdownReport = false
} = {}) {
  const f = await createNativeFixture(t);
  const sessionId = f.session.sessionManager.getSessionId();
  const derivationsPath = join(parent.cwd, `${role}-derivations.json`);
  const reportPath = join(parent.cwd, `${role}-report.${rawMarkdownReport ? 'md' : 'json'}`);
  const base = { reviewer: role, sessionId, artifactSha256: artifactSha, projectionSha256: projSha };

  const derivations = {
    ...base,
    derivations: Array.from({ length: 13 }, (_, i) => ({
      id: `q${String(i + 1).padStart(2, '0')}`,
      answer: 'SCRIPTED PROVENANCE ANSWER',
      reason: 'Scripted derivation reasoning for deterministic regression testing.'
    }))
  };
  const derivationContent = JSON.stringify(derivations);

  await f.invoke('read', { path: join(parent.cwd, 'exam.delivery.json') });
  await f.invoke('read', { path: join(parent.cwd, 'passage.md') });

  if (premature) {
    await f.invoke('read', { path: join(parent.cwd, 'exam.r4.json') });
  }

  if (failedWrite) {
    await f.invoke('bash', { command: `false # ${derivationsPath}` });
    writeFileSync(derivationsPath, derivationContent);
  } else if (shell) {
    await f.invoke('bash', { command: derivationPersistenceCommand(derivationsPath, derivationContent) });
  } else {
    await f.invoke('write', { path: derivationsPath, content: derivationContent });
  }

  await f.invoke('read', { path: join(parent.cwd, 'exam.r4.json') });

  let reportContent;
  if (rawMarkdownReport) {
    reportContent = `# IELTS Review\nReviewer: ${role}\nVerdict: ${verdict}\nArtifact SHA-256: ${artifactSha}\n`;
  } else {
    const report = {
      ...base,
      verdict,
      derivationsSha256: hash(derivationsPath),
      items: derivations.derivations.map(({ id }) => ({ id, verdict }))
    };
    reportContent = JSON.stringify(report);
  }

  if (shell) {
    await f.invoke('bash', { command: derivationPersistenceCommand(reportPath, reportContent) });
  } else {
    await f.invoke('write', { path: reportPath, content: reportContent });
  }

  const entries = f.session.sessionManager.getEntries();
  if (interrupt) {
    // Simulate interrupted execution by leaving stopReason undefined/not 'stop' or truncating
    const lastMsgIdx = entries.findLastIndex(e => e.type === 'message');
    if (lastMsgIdx >= 0 && entries[lastMsgIdx].message) {
      delete entries[lastMsgIdx].message.stopReason;
    }
  }

  const transcriptPath = join(parent.cwd, `${role}-session.jsonl`);
  const transcriptLines = [
    JSON.stringify({ type: 'session', version: 3, id: sessionId, cwd: f.cwd, model, timestamp: Date.now() }),
    ...entries.map(e => JSON.stringify(e))
  ];
  writeFileSync(transcriptPath, transcriptLines.join('\n') + '\n');

  return {
    sessionId,
    reportPath,
    reportSha256: hash(reportPath),
    derivationsPath,
    derivationsSha256: hash(derivationsPath),
    transcriptPath,
    transcriptSha256: hash(transcriptPath)
  };
}

test('matching revision and valid evidence -> PASS / verified receipt with full metadata', async t => {
  const f = await createNativeFixture(t);
  inputs(f);
  const semanticReport = await createReviewFixture(t, f, 'semantic-checker', { model: 'minimax/MiniMax-M2.7', shell: true });
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner', { model: 'minimax/MiniMax-M2.7' });

  manifest(f, { semanticReport, examinerReport });
  const result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));

  assert.equal(result.axes.structure, 'PASS');
  assert.equal(result.axes.semantic, 'PASS');
  assert.equal(result.axes.ieltsExamination, 'PASS');
  assert.equal(result.axes.reviewProvenance, 'PASS');

  // Verify receipt details
  const receipts = result.provenance.reviewers;
  assert.equal(receipts.length, 2);

  const [semReceipt, exReceipt] = receipts;
  assert.equal(semReceipt.reviewer, 'semantic-checker');
  assert.equal(semReceipt.verdict, 'PASS');
  assert.equal(semReceipt.artifactSha256, artifactHash);
  assert.equal(semReceipt.projectionSha256, projectionHash);
  assert.equal(semReceipt.sessionId, semanticReport.sessionId);
  assert.ok(semReceipt.transcriptSha256);
  assert.ok(semReceipt.derivationsSha256);
  assert.ok(semReceipt.reportSha256);
  assert.equal(semReceipt.model, 'minimax/MiniMax-M2.7');
  assert.ok(semReceipt.timestamp);

  assert.equal(exReceipt.reviewer, 'ielts-examiner');
  assert.equal(exReceipt.verdict, 'PASS');
  assert.equal(exReceipt.artifactSha256, artifactHash);
  assert.equal(exReceipt.projectionSha256, projectionHash);
  assert.equal(exReceipt.sessionId, examinerReport.sessionId);
});

test('revision mismatch in report or derivations -> UNVERIFIED / REVISION_MISMATCH', async t => {
  const f = await createNativeFixture(t);
  inputs(f);

  // Review created for a different/stale artifact revision
  const staleArtifactSha = 'a'.repeat(64);
  const semanticReport = await createReviewFixture(t, f, 'semantic-checker', { artifactSha: staleArtifactSha });
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner');

  manifest(f, { semanticReport, examinerReport });
  const result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));

  assert.equal(result.axes.semantic, 'UNVERIFIED');
  assert.notEqual(result.axes.reviewProvenance, 'PASS');
  assert.ok(result.diagnostics.some(d => d.code === 'REVISION_MISMATCH'), 'must emit REVISION_MISMATCH diagnostic');
});

test('missing reviewer receipt in options -> UNVERIFIED / REVIEW_EVIDENCE_MISSING', async t => {
  const f = await createNativeFixture(t);
  inputs(f);

  // Examiner report missing entirely
  const semanticReport = await createReviewFixture(t, f, 'semantic-checker');
  manifest(f, { semanticReport });

  const result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));

  assert.equal(result.axes.semantic, 'PASS');
  assert.equal(result.axes.ieltsExamination, 'UNVERIFIED');
  assert.equal(result.axes.reviewProvenance, 'UNVERIFIED');
  assert.ok(result.diagnostics.some(d => d.code === 'REVIEW_EVIDENCE_MISSING'), 'must emit REVIEW_EVIDENCE_MISSING diagnostic');
});

test('forged, tampered, or incomplete receipt -> UNVERIFIED / appropriate diagnostic code', async t => {
  const f = await createNativeFixture(t);
  inputs(f);

  const semanticReport = await createReviewFixture(t, f, 'semantic-checker');
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner');

  // Case 1: Tampered report hash in manifest
  manifest(f, {
    semanticReport: { ...semanticReport, reportSha256: 'f'.repeat(64) },
    examinerReport
  });
  let res = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(res.axes.semantic, 'UNVERIFIED');
  assert.ok(res.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_REPORT'));

  // Case 2: Tampered derivations content
  const origDerivations = readFileSync(semanticReport.derivationsPath, 'utf8');
  writeFileSync(semanticReport.derivationsPath, origDerivations + ' ');
  manifest(f, { semanticReport, examinerReport });
  res = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(res.axes.semantic, 'UNVERIFIED');
  assert.ok(res.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_DERIVATIONS'));
  writeFileSync(semanticReport.derivationsPath, origDerivations);

  // Case 3: Loose markdown report instead of structured JSON report
  const rawMdReport = await createReviewFixture(t, f, 'semantic-checker', { rawMarkdownReport: true });
  manifest(f, { semanticReport: rawMdReport, examinerReport });
  res = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(res.axes.semantic, 'UNVERIFIED');
  assert.ok(res.diagnostics.some(d => d.code === 'REPORT_NOT_STRUCTURED_JSON'));
});

test('corrected 40Q artifact without new reviewer execution -> UNVERIFIED (historical Markdown cannot certify)', async t => {
  // Test verifyReportBinding rejecting mismatched artifact hashes
  const orig40QHash = '8022b0218f5024ddee4ddd9e53c6f985a562da3d50574d911a27b039fefee0fd';
  const corrected40QHash = '6b1b70e6aca7e82d51de79609f757112ab548b329e9c4b71ef6b7c857152ca6c';

  // Historical Markdown report binding claim to old hash
  const bindingCheck = verifyReportBinding({
    reviewer: 'ielts-examiner',
    artifactSha256: orig40QHash
  }, corrected40QHash, 'ielts-examiner');

  assert.equal(bindingCheck.status, 'UNVERIFIED');
  assert.equal(bindingCheck.code, 'REVISION_MISMATCH');
  assert.equal(bindingCheck.artifactSha256Matches, false);

  // Loose markdown review evidence cannot certify gate
  const f = await createNativeFixture(t);
  inputs(f);
  const semanticReport = await createReviewFixture(t, f, 'semantic-checker');
  const gateResult = evaluateCompletionGate({
    artifactPath: join(f.cwd, 'exam.r4.json'),
    expectedArtifactSha256: artifactHash,
    deliveryProjectionPath: join(f.cwd, 'exam.delivery.json'),
    expectedProjectionSha256: projectionHash,
    passagePath: join(f.cwd, 'passage.md'),
    semanticReport,
    // examinerReport is loose markdown without native structured receipt
    examinerReport: {
      reviewer: 'ielts-examiner',
      artifactSha256: orig40QHash,
      text: '# Historical 40Q Review\nAll items PASS'
    }
  });

  assert.equal(gateResult.axes.ieltsExamination, 'UNVERIFIED');
  assert.equal(gateResult.axes.reviewProvenance, 'UNVERIFIED');
  assert.ok(gateResult.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_REPORT'));
});

test('reviewer failure and interrupted execution -> UNVERIFIED / REVIEW_NOT_SETTLED', async t => {
  const f = await createNativeFixture(t);
  inputs(f);

  const semanticReport = await createReviewFixture(t, f, 'semantic-checker', { interrupt: true });
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner');

  manifest(f, { semanticReport, examinerReport });
  const result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));

  assert.equal(result.axes.semantic, 'UNVERIFIED');
  assert.equal(result.axes.reviewProvenance, 'UNVERIFIED');
  assert.ok(result.diagnostics.some(d => d.code === 'REVIEW_NOT_SETTLED'), 'must report REVIEW_NOT_SETTLED');
});

test('independent review input ordering: public read before derivations and derivations before private key', async t => {
  const f = await createNativeFixture(t);
  inputs(f);

  // Premature access trace (reading private key before derivations persisted)
  const prematureReport = await createReviewFixture(t, f, 'semantic-checker', { premature: true });
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner');

  manifest(f, { semanticReport: prematureReport, examinerReport });
  const result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));

  assert.equal(result.axes.semantic, 'UNVERIFIED');
  assert.notEqual(result.axes.reviewProvenance, 'PASS');
  assert.ok(
    result.diagnostics.some(d => d.code === 'FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS'),
    'must reject premature private key access'
  );
});

test('40Q fixture SHA-256 bindings, multi-passage verification, and fail-closed readiness', () => {
  const artifactDir = new URL('../../artifacts/ielts-academic-reading-complete-40q/', import.meta.url);
  const examPath = fileURLToPath(new URL('exam.json', artifactDir));
  const deliveryPath = fileURLToPath(new URL('exam.delivery.json', artifactDir));
  const p1Path = fileURLToPath(new URL('passage1.md', artifactDir));
  const p2Path = fileURLToPath(new URL('passage2.md', artifactDir));
  const p3Path = fileURLToPath(new URL('passage3.md', artifactDir));

  // Verify exact SHA-256 bindings specified by protocol
  const expectedExamHash = '6b1b70e6aca7e82d51de79609f757112ab548b329e9c4b71ef6b7c857152ca6c';
  const expectedDeliveryHash = '40d09d016ad1b25f4eaa48c92ab7e1b6db1c44ab72bff106115f83ac0d9ffe03';

  assert.equal(hash(examPath), expectedExamHash, 'exam.json SHA-256 mismatch');
  assert.equal(hash(deliveryPath), expectedDeliveryHash, 'exam.delivery.json SHA-256 mismatch');

  // Verify evaluateCompletionGate with multi-section passagePaths
  const gateResult = evaluateCompletionGate({
    artifactPath: examPath,
    expectedArtifactSha256: expectedExamHash,
    deliveryProjectionPath: deliveryPath,
    expectedProjectionSha256: expectedDeliveryHash,
    passagePaths: [p1Path, p2Path, p3Path],
  });

  // Delivery projection and structure match; reviews and backend evidence remain UNVERIFIED
  assert.equal(gateResult.checks.some(c => c.id === 'DELIVERY_PROJECTION_HASH' && c.status === 'PASS'), true);
  assert.equal(gateResult.axes.semantic, 'UNVERIFIED');
  assert.equal(gateResult.axes.ieltsExamination, 'UNVERIFIED');
  assert.equal(gateResult.axes.factualVerification, 'UNVERIFIED');
  assert.equal(gateResult.axes.reviewProvenance, 'UNVERIFIED');
  assert.equal(gateResult.overallStatus, 'UNVERIFIED');
  assert.equal(gateResult.publicationReady, false);
});

test('report-only factual claims cannot become native receipts, including contradictions and asserted live labels', async t => {
  const f = await createNativeFixture(t);
  inputs(f);
  const semanticReport = await createReviewFixture(t, f, 'semantic-checker');
  const examinerReport = await createReviewFixture(t, f, 'ielts-examiner');

  // Helper to create factual report
  const makeFactualReport = (claims, reportName = 'fact-checker-report.json') => {
    const reportPath = join(f.cwd, reportName);
    const content = JSON.stringify({
      reviewer: 'fact-checker',
      sessionId: 'fact-checker-session-001',
      artifactSha256: artifactHash,
      projectionSha256: projectionHash,
      verdict: claims.some(c => c.verdict === 'CONTRADICTED') ? 'FAIL' : 'PASS',
      claims,
    });
    writeFileSync(reportPath, content);
    return {
      reviewer: 'fact-checker',
      sessionId: 'fact-checker-session-001',
      reportPath,
      reportSha256: hash(reportPath),
    };
  };

  // Case 1: Report-only contradiction cannot impersonate an authenticated factual receipt.
  const contradictedReport = makeFactualReport([
    {
      claim: 'Sarooj mortar omitted slaked lime',
      verdict: 'CONTRADICTED',
      externalAccuracy: 'CONTRADICTED',
      citations: [
        {
          sourceId: 'chem-mortar',
          title: 'Chemical Analysis of Sarooj',
          publisher: 'Materials Journal',
          excerpt: 'Slaked lime is the indispensable active binder in all genuine sarooj mortars.',
          contentHash: '7f83b1657ff1fc53b92dc18148a1d65dfc2d4b1fa3d677284addd200126d9069',
          environment: 'live-network',
        },
      ],
    },
  ], 'contradicted-fact-report.json');

  manifest(f, { semanticReport, examinerReport, factualReport: contradictedReport });
  let result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(result.axes.factualVerification, 'UNVERIFIED');
  assert.equal(result.overallStatus, 'UNVERIFIED');
  assert.ok(result.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_FACTUAL_TRANSCRIPT'));

  // Case 2: Mock source citation prevents live publication certification (MOCK_SOURCE_EVIDENCE -> UNVERIFIED)
  const mockCitationReport = makeFactualReport([
    {
      claim: 'Yakhchals used nocturnal radiative cooling',
      verdict: 'SUPPORTED',
      externalAccuracy: 'SUPPORTED',
      citations: [
        {
          sourceId: 'mock-yakhchal-thermo',
          title: 'Thermal Performance of Desert Yakhchals',
          publisher: 'Journal of Architectural Heritage',
          excerpt: 'Yakhchals achieved ice formation through net radiative loss to cold skies.',
          contentHash: 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
          environment: 'offline-fixture',
        },
      ],
    },
  ], 'mock-fact-report.json');

  manifest(f, { semanticReport, examinerReport, factualReport: mockCitationReport });
  result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(result.axes.factualVerification, 'UNVERIFIED');
  assert.notEqual(result.overallStatus, 'PASS');
  assert.ok(result.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_FACTUAL_TRANSCRIPT'));

  // Case 3: caller-supplied live-network labels cannot establish external provenance
  const liveCitationReport = makeFactualReport([
    {
      claim: 'Yakhchals used nocturnal radiative cooling',
      verdict: 'SUPPORTED',
      externalAccuracy: 'SUPPORTED',
      citations: [
        {
          sourceId: 'nature-desert-cooling',
          title: 'Nocturnal Radiative Cooling in Arid Climates',
          publisher: 'Nature Climate Change',
          excerpt: 'Net longwave radiative loss allows desert structures to produce ice.',
          contentHash: 'a'.repeat(64),
          environment: 'live-network',
        },
      ],
    },
  ], 'live-fact-report.json');

  manifest(f, { semanticReport, examinerReport, factualReport: liveCitationReport });
  result = gateOf(await f.invoke('validate_exam', { exam: { file: 'exam.r4.json' }, pilot: true }));
  assert.equal(result.axes.factualVerification, 'UNVERIFIED');
  assert.equal(result.checks.some(c => c.id === 'FACTUAL_VERIFICATION' && c.status === 'PASS'), false);
  assert.ok(result.diagnostics.some(d => d.code === 'MISSING_OR_CHANGED_FACTUAL_TRANSCRIPT'));
  assert.equal(result.provenance.reviewers.some(r => r.reviewer === 'fact-checker'), false,
    'unsigned factual JSON is not converted into a verified native receipt');
  // Overall status remains UNVERIFIED; unsigned local metadata is not source verification
  assert.equal(result.overallStatus, 'UNVERIFIED');
  assert.equal(result.publicationReady, false);
});

