import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { evaluateExamArtifact } from '../evaluator.ts';

const corpusUrl = new URL('./fixtures/fault-corpus.v1.json', import.meta.url);
const corpus = JSON.parse(readFileSync(fileURLToPath(corpusUrl), 'utf8'));

test('Fault Corpus Benchmark - Evaluator Sensitivity & Specificity', async (t) => {
  await t.test('evaluates all clean baseline cases with 100% specificity (5/5 PASS)', () => {
    assert.equal(corpus.cleanCases.length, 5, 'Must contain exactly 5 clean test cases');

    let passCount = 0;
    for (const c of corpus.cleanCases) {
      const result = evaluateExamArtifact(c.artifact, 13);
      assert.equal(result.verdict, 'PASS', `Clean case ${c.id} must pass, got flaws: ${JSON.stringify(result.flaws)}`);
      assert.equal(result.metrics.questionCount, 13, `Clean case ${c.id} must have exactly 13 questions`);
      assert.equal(result.flaws.length, 0, `Clean case ${c.id} must have 0 flaws`);
      assert.ok(result.score >= 80, `Clean case ${c.id} must score >= 80, got ${result.score}`);
      passCount++;
    }

    const specificity = (passCount / corpus.cleanCases.length) * 100;
    assert.equal(specificity, 100, `Specificity must be 100%, achieved ${specificity}%`);
  });

  await t.test('detects all 10 targeted flaws with 100% sensitivity (10/10 FAIL with expected codes)', () => {
    assert.equal(corpus.flawedCases.length, 10, 'Must contain exactly 10 flawed test cases');

    let caughtCount = 0;
    for (const f of corpus.flawedCases) {
      const result = evaluateExamArtifact(f.artifact, 13);
      assert.equal(result.verdict, 'FAIL', `Flawed case ${f.id} must FAIL`);

      const hasExpectedCode = result.flaws.some(
        flaw => flaw.code === f.expectedFlawCode || flaw.code.includes(f.expectedFlawCode)
      );

      assert.ok(
        hasExpectedCode,
        `Flawed case ${f.id} must emit expected flaw code "${f.expectedFlawCode}". Emitted: [${result.flaws.map(x => x.code).join(', ')}]`
      );

      caughtCount++;
    }

    const sensitivity = (caughtCount / corpus.flawedCases.length) * 100;
    assert.equal(sensitivity, 100, `Sensitivity must be 100%, achieved ${sensitivity}%`);
  });

  await t.test('each flaw case has valid metadata and distinct identifiers', () => {
    const ids = new Set();
    for (const item of [...corpus.cleanCases, ...corpus.flawedCases]) {
      assert.ok(item.id, 'Every case must have an id');
      assert.ok(!ids.has(item.id), `Duplicate id found: ${item.id}`);
      ids.add(item.id);
      assert.ok(item.description, `Case ${item.id} must have description`);
    }
  });
});
