import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { evaluateExamArtifact } from '../evaluator.ts';

const sampleExam = JSON.parse(readFileSync(new URL('./fixtures/evaluator-13q.v1.json', import.meta.url), 'utf8'));

test('Common Evaluator - Unified Rubric Evaluation', async (t) => {
  await t.test('evaluates valid 13-question sample artifact as PASS with 0 critical flaws', () => {
    const result = evaluateExamArtifact(sampleExam, 13);
    assert.equal(result.evaluator, 'langfens-common-evaluator/v1');
    assert.equal(result.verdict, 'PASS');
    assert.equal(result.metrics.questionCount, 13);
    assert.ok(result.metrics.passageWordCount >= 500);
    assert.equal(result.flaws.filter(f => f.severity === 'CRITICAL').length, 0);
    assert.ok(result.score >= 80);
  });

  await t.test('detects QUESTION_COUNT_MISMATCH and returns FAIL when count differs', () => {
    const mutated = structuredClone(sampleExam);
    // Remove last question
    mutated.sections[0].questionGroups.at(-1).questions.pop();
    const result = evaluateExamArtifact(mutated, 13);
    assert.equal(result.verdict, 'FAIL');
    assert.equal(result.metrics.questionCount, 12);
    assert.ok(result.flaws.some(f => f.code === 'QUESTION_COUNT_MISMATCH'));
  });

  await t.test('detects CHOICE_COLLISION_DUPLICATE_TEXT when distractors collide', () => {
    const mutated = structuredClone(sampleExam);
    // Force duplicate options in a choice question
    const choiceQ = mutated.sections[0].questionGroups.flatMap(g => g.questions).find(q => Array.isArray(q.options) && q.options.length > 1);
    assert.ok(choiceQ, 'Choice question must exist in fixture');
    choiceQ.options[1].contentMd = choiceQ.options[0].contentMd;

    const result = evaluateExamArtifact(mutated, 13);
    assert.equal(result.verdict, 'FAIL');
    assert.ok(result.flaws.some(f => f.code === 'CHOICE_COLLISION_DUPLICATE_TEXT'));
    assert.ok(result.metrics.choiceCollisions > 0);
  });

  await t.test('handles completely malformed / non-JSON input gracefully as FAIL', () => {
    const result = evaluateExamArtifact('Not a JSON string {invalid', 13);
    assert.equal(result.verdict, 'FAIL');
    assert.equal(result.score, 0);
    assert.ok(result.flaws.some(f => f.code === 'INVALID_JSON'));
  });
});
