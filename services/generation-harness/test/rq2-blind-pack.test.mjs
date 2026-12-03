import './offline.mjs';
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { columns, exportBlindPack } from '../benchmarks/export-rq2-blind-pack.mjs';
import { scoreBlindPack } from '../benchmarks/score-rq2-blind-pack.mjs';
import { verifyFrozenDatasets } from '../benchmarks/run-rq2-benchmark.mjs';

test('RQ2 pack stays blind, verifies the frozen inputs and scores two independent sheets', t => {
  const dir = mkdtempSync(join(tmpdir(), 'rq2-blind-pack-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const save = (file, data) => writeFileSync(join(dir, file), JSON.stringify(data));
  const { checks } = verifyFrozenDatasets();
  const runId = 'offline-test';
  const frozenHashes = Object.fromEntries(checks.map(check => [check.name, check.actual]));
  const jobs = [];
  for (const domain of ['reading', 'grammar']) for (const arm of ['A', 'B', 'C']) {
    const requestId = `test-request-${domain}`;
    const jobId = `${requestId}-arm-${arm.toLowerCase()}`;
    const status = domain === 'grammar' && arm === 'B' ? 'INVALID_JSON' : 'SUCCESS';
    jobs.push({ jobId, requestId, domain, arm, status });
    if (status !== 'SUCCESS') continue;
    mkdirSync(join(dir, 'jobs', jobId), { recursive: true });
    if (domain === 'grammar' && arm === 'C') {
      save(`jobs/${jobId}/exam.json`, { items: [{ prompt: 'Arm C requestId: test-request-grammar' }] });
    } else {
      const item = { type: 'MULTIPLE_CHOICE', prompt: 'Choose the best wording.', options: ['One', 'Two'],
        key: 'PRIVATE-KEY', explanation: `PRIVATE-EVIDENCE from Arm ${arm}, requestId: ${requestId}`, jobId, requestId, arm };
      const question = { type: 'SENTENCE_COMPLETION', promptMd: 'Complete [1].', blankAcceptTexts: { 1: ['PRIVATE-KEY'] } };
      save(`jobs/${jobId}/exam.json`, domain === 'grammar' ? { items: [item] } : {
        sections: [{ passageMd: 'Public passage', questionGroups: [{ questions: [question] }] }],
      });
    }
  }
  save('manifest.json', { runId, totalScheduledJobs: jobs.length, jobs });
  const out = join(dir, 'pack');
  const options = { runDir: dir, outDir: out, requestsPerDomain: 1, questionsPerItem: 2 };
  save('experiment-config.json', { runId, frozenHashes: { ...frozenHashes, 'reading-schema': 'tampered' } });
  assert.throws(() => exportBlindPack(options), /five frozen input digests/);
  save('experiment-config.json', { runId, frozenHashes });
  assert.deepEqual(exportBlindPack(options), { sampled: 12, renderable: 4 });
  const secondExport = join(dir, 'second');
  exportBlindPack({ ...options, outDir: secondExport });
  const mapping = join(out, 'blind-mapping.private.json');
  const read = file => readFileSync(join(out, file), 'utf8');
  for (const file of ['blind-questions.md', 'blind-rubric-sheet.csv', 'blind-answer-keys.md', 'blind-mapping.private.json']) {
    assert.equal(read(file), readFileSync(join(secondExport, file), 'utf8'));
  }
  const ids = read('blind-rubric-sheet.csv').trim().split('\n').slice(1).map(row => row.split(',')[0]);
  assert.match(read('blind-questions.md'), /Public passage/);
  assert.match(read('blind-answer-keys.md'), /PRIVATE-KEY/);
  assert.doesNotMatch(read('blind-answer-keys.md'), /arm [-ABC]|jobId|requestId|test-request/i);
  assert.doesNotMatch(read('blind-questions.md') + read('blind-rubric-sheet.csv'), /arm [-ABC]|jobId|requestId|test-request|PRIVATE-/i);
  assert.deepEqual(read('blind-rubric-sheet.csv').trim().split('\n').slice(1), ids.map(id => id + ','.repeat(columns.length - 1)));
  const sheet = join(dir, 'rater1.csv');
  const sheet2 = join(dir, 'rater2.csv');
  const fill = (path, alternate) => writeFileSync(path, '\ufeff' + columns.join(',') + '\r\n' +
    ids.map((id, i) => `${id},"${alternate ? 'item' : 'ITEM'}, ${i}",${i % 2 ? 5 : 3},4,,5,,${i % 2 ? 'yes' : 'no'},"A note, with ""quotes""\nand newline"`).join('\r\n'));
  fill(sheet, false);
  fill(sheet2, true);
  const report = scoreBlindPack({ sheet, sheet2, mapping });
  assert.equal(report.overall.sampled, 12);
  assert.equal(report.overall.renderable, 4);
  assert.deepEqual(report.overall.unrenderable, { missing_question: 5, job_failed: 2, unsafe_or_incomplete_content: 1 });
  assert.deepEqual(report.overall.rater1.metrics.correctness_1_5, { n: 4, mean: 4 });
  assert.deepEqual(report.overall.rater2.metrics.grounding_1_5, { n: 0, mean: null });
  assert.deepEqual(report.overall.agreement.correctness_1_5, { n: 4, exact: 1, kappa: 1 });
  assert.deepEqual(report.overall.agreement.clarity_1_5, { n: 4, exact: 1, kappa: null });
  assert.deepEqual(report.overall.agreement.rater_answer, { n: 4, exact: 1 });
  assert.equal(report.byDomain.reading.renderable, 3);
  assert.equal(report.byDomainArm.grammar.B.renderable, 0);
  assert.equal(report.byArm.C.sampled, 4);
  assert.deepEqual(JSON.parse(read('blind-scores.json')), report);
  assert.match(read('blind-scores.md'), /Inter-rater agreement/);
  const single = scoreBlindPack({ sheet, mapping });
  assert.ok(!single.overall.agreement);
  writeFileSync(sheet, columns.join(',') + '\n' + `${ids[0]},,6,,,,,,`);
  assert.throws(() => scoreBlindPack({ sheet, mapping }), /1–5/);
});
