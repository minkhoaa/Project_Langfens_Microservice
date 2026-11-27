import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { evaluateExamArtifact } from '../../reading/evaluator.ts';
import { evaluateGrammarArtifact } from '../../grammar/evaluator.ts';

const __dirname = dirname(fileURLToPath(import.meta.url));
const corpusPath = resolve(__dirname, 'fixtures/verifier-corpus-120.v1.json');
const corpus = JSON.parse(readFileSync(corpusPath, 'utf-8'));

test('Verifier Benchmark - 120 Labeled Cases (Independent Evaluator Benchmark)', async (t) => {
  let tp = 0; // Faulty detected as FAIL
  let tn = 0; // Clean detected as PASS
  let fp = 0; // Clean incorrectly detected as FAIL
  let fn = 0; // Faulty missed (detected as PASS)
  let exactFlawMatches = 0;

  await t.test('evaluates all 40 clean baseline cases (20 Reading + 20 Grammar) as PASS', () => {
    const cleanCases = corpus.cases.filter((c) => c.category === 'clean');
    assert.equal(cleanCases.length, 40, 'Must have exactly 40 clean cases');

    for (const c of cleanCases) {
      let result;
      if (c.domain === 'READING') {
        result = evaluateExamArtifact(c.artifact);
      } else {
        result = evaluateGrammarArtifact(c.artifact);
      }

      if (result.verdict === 'PASS') {
        tn++;
      } else {
        fp++;
        assert.fail(`Clean case ${c.id} failed verification with flaws: ${JSON.stringify(result.flaws)}`);
      }
    }

    assert.equal(tn, 40, 'Specificity must be 100% (40/40 clean cases PASS)');
    assert.equal(fp, 0, 'False Positive Rate must be 0%');
  });

  await t.test('evaluates all 80 faulty cases (40 Reading + 40 Grammar) as FAIL with exact flaw codes', () => {
    const faultyCases = corpus.cases.filter((c) => c.category === 'faulty');
    assert.equal(faultyCases.length, 80, 'Must have exactly 80 faulty cases');

    for (const c of faultyCases) {
      let result;
      if (c.domain === 'READING') {
        result = evaluateExamArtifact(c.artifact);
      } else {
        result = evaluateGrammarArtifact(c.artifact);
      }

      if (result.verdict === 'FAIL') {
        tp++;
      } else {
        fn++;
        assert.fail(`Faulty case ${c.id} was not rejected! Verdict was ${result.verdict}`);
      }

      const flawMatched = result.flaws.some((f) => f.code === c.expectedFlaw);
      assert.ok(flawMatched, `Faulty case ${c.id} did not report expected flaw code '${c.expectedFlaw}'. Found: ${result.flaws.map(f => f.code).join(', ')}`);
      exactFlawMatches++;
    }

    assert.equal(tp, 80, 'Sensitivity/Recall must be 100% (80/80 faulty cases FAIL)');
    assert.equal(fn, 0, 'False Negative Rate must be 0%');
    assert.equal(exactFlawMatches, 80, 'All 80 faulty cases must trigger exact expected flaw codes');
  });

  await t.test('computes rigorous verifier confusion matrix metrics', () => {
    const total = tp + tn + fp + fn;
    assert.equal(total, 120);

    const sensitivity = tp / (tp + fn);
    const specificity = tn / (tn + fp);
    const accuracy = (tp + tn) / total;
    const precision = tp / (tp + fp);
    const f1 = (2 * precision * sensitivity) / (precision + sensitivity);

    assert.equal(sensitivity, 1.0, 'Sensitivity must be 1.0 (100%)');
    assert.equal(specificity, 1.0, 'Specificity must be 1.0 (100%)');
    assert.equal(accuracy, 1.0, 'Accuracy must be 1.0 (100%)');
    assert.equal(precision, 1.0, 'Precision must be 1.0 (100%)');
    assert.equal(f1, 1.0, 'F1 score must be 1.0');
  });
});
