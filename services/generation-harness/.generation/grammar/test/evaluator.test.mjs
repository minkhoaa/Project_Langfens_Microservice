import test from 'node:test';
import assert from 'node:assert/strict';
import { evaluateGrammarArtifact } from '../evaluator.ts';

import { createValidGrammarExam } from './fixture.mjs';

test('Grammar Evaluator - Unified Rubric Evaluation', async (t) => {
  await t.test('evaluates valid 10-item grammar exercise artifact as PASS with 0 critical flaws', () => {
    const valid = createValidGrammarExam();
    const result = evaluateGrammarArtifact(valid);

    assert.equal(result.evaluator, 'langfens-grammar-evaluator/v1');
    assert.equal(result.verdict, 'PASS');
    assert.equal(result.score, 100);
    assert.equal(result.flaws.length, 0);
    assert.equal(result.metrics.itemCount, 10);
    assert.equal(result.metrics.choiceCollisions, 0);
    assert.equal(result.metrics.missingKeys, 0);
    assert.equal(result.metrics.unmatchedKeys, 0);
    assert.equal(result.rubricSummary.formatCompliance, true);
    assert.equal(result.rubricSummary.itemsComplete, true);
  });

  await t.test('detects ITEM_COUNT_MISMATCH and returns FAIL when count differs from 10', () => {
    const invalid = createValidGrammarExam();
    invalid.items.pop(); // now 9 items
    const result = evaluateGrammarArtifact(invalid);

    assert.equal(result.verdict, 'FAIL');
    assert.ok(result.flaws.some((f) => f.code === 'ITEM_COUNT_MISMATCH'));
    assert.ok(result.score <= 40);
  });

  await t.test('detects CHOICE_COLLISION_DUPLICATE_TEXT when distractors collide', () => {
    const invalid = createValidGrammarExam();
    invalid.items[0].options = ['have', 'have', 'were', 'had been']; // duplicate 'have'
    const result = evaluateGrammarArtifact(invalid);

    assert.equal(result.verdict, 'FAIL');
    assert.ok(result.flaws.some((f) => f.code === 'CHOICE_COLLISION_DUPLICATE_TEXT'));
    assert.equal(result.metrics.choiceCollisions, 1);
  });

  await t.test('detects KEY_NOT_IN_OPTIONS when multiple choice key is missing from options', () => {
    const invalid = createValidGrammarExam();
    invalid.items[1].key = 'NonExistentOption';
    const result = evaluateGrammarArtifact(invalid);

    assert.equal(result.verdict, 'FAIL');
    assert.ok(result.flaws.some((f) => f.code === 'KEY_NOT_IN_OPTIONS'));
    assert.equal(result.metrics.unmatchedKeys, 1);
  });

  await t.test('detects MISSING_KEY when an item key is empty', () => {
    const invalid = createValidGrammarExam();
    invalid.items[4].key = '';
    const result = evaluateGrammarArtifact(invalid);

    assert.equal(result.verdict, 'FAIL');
    assert.ok(result.flaws.some((f) => f.code === 'MISSING_KEY'));
    assert.equal(result.metrics.missingKeys, 1);
  });

  await t.test('detects INSUFFICIENT_EXPLANATION as a major flaw', () => {
    const invalid = createValidGrammarExam();
    invalid.items[0].explanation = 'Too short';
    const result = evaluateGrammarArtifact(invalid);

    assert.ok(result.flaws.some((f) => f.code === 'INSUFFICIENT_EXPLANATION'));
    assert.equal(result.metrics.missingExplanations, 1);
  });

  await t.test('handles completely malformed / non-JSON input gracefully as FAIL', () => {
    const result = evaluateGrammarArtifact('{ bad-json :::');
    assert.equal(result.verdict, 'FAIL');
    assert.equal(result.score, 0);
    assert.ok(result.flaws.some((f) => f.code === 'INVALID_JSON'));
  });
});
