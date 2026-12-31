import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { evaluateExamArtifact, evaluateRq2ReadingArtifact, RQ2_READING_EVALUATOR } from '../../reading/evaluator.ts';
import { evaluateArtifactGates } from '../../../benchmarks/evaluate-rq2-gates.mjs';
import { evaluateSingleArtifact } from '../../../benchmarks/evaluate-blind.mjs';
import { runSequentialReview } from '../../../benchmarks/rq2-self-review.mjs';

const sample = JSON.parse(readFileSync(new URL('../../reading/test/fixtures/evaluator-13q.v1.json', import.meta.url), 'utf8'));
const gates = (artifact, options) => evaluateArtifactGates('reading', 'SUCCESS', JSON.stringify(artifact), options);
const revision = (round, verdict, code = '') => ({
  sha256: 'revision-' + round, verdict, score: verdict === 'PASS' ? 100 : 70,
  flawCount: verdict === 'PASS' ? 0 : 1,
  evaluation: { flaws: code ? [{ code }] : [] },
});

test('X01 v2 RQ2 rejects multiple slots/scoring structure but legacy remains unchanged', () => {
  const bad = structuredClone(sample);
  const question = bad.sections[0].questionGroups.flatMap(g => g.questions).find(q => q.idx === 12);
  question.promptMd += '; another amount [14].';
  question.blankAcceptTexts['14'] = ['500'];
  const legacy = gates(bad, {profile:'legacy-v1'});
  const strict = gates(bad);
  assert.equal(legacy.rules.status, 'PASS');
  assert.equal(strict.contract.status, 'FAIL');
  assert.ok(strict.contract.codes.includes('PILOT_MARK_COUNT'));
  assert.ok(strict.contract.codes.includes('PILOT_UNSUPPORTED_SCORING_STRUCTURE'));
  assert.equal(strict.rules.status, 'SKIPPED');
  assert.equal(evaluateRq2ReadingArtifact(bad).verdict, 'FAIL');
  assert.equal(evaluateSingleArtifact('reading', bad).verdict, 'FAIL');
  assert.equal(gates(sample).rules.status, 'PASS');
  assert.equal(evaluateExamArtifact(sample).verdict, 'PASS');
  console.log('X01 synthetic 13 questions/14 slots: legacy rules=', legacy.rules.status,
    'RQ2 v2 contract=', strict.contract.status, strict.contract.codes, 'valid control PASS');
});

test('X02 v2 enforces inclusive passage boundaries on both sides; old profile unchanged', () => {
  for (const words of [749, 750, 950, 951, 1056]) {
    const exam = structuredClone(sample);
    const tokens = exam.sections[0].passageMd.trim().split(/\s+/);
    exam.sections[0].passageMd = tokens.slice(0, words).concat(Array(Math.max(0, words - tokens.length)).fill('word')).join(' ');
    const value = evaluateRq2ReadingArtifact(exam);
    const tooShort = value.flaws.some(f => f.code === 'PASSAGE_TOO_SHORT');
    const tooLong = value.flaws.some(f => f.code === 'PASSAGE_TOO_LONG');
    assert.equal(value.evaluator, RQ2_READING_EVALUATOR);
    assert.equal(value.metrics.passageWordCount, words);
    assert.equal(tooShort, words < 750);
    assert.equal(tooLong, words > 950);
    assert.equal(value.rubricSummary.passageSubstantive, words >= 750 && words <= 950);
    if (tooShort || tooLong) assert.equal(value.verdict, 'FAIL');
    if (words >= tokens.length) {
      assert.equal(evaluateExamArtifact(exam).verdict, 'PASS');
      assert.equal(gates(exam).rules.status, words <= 950 ? 'PASS' : 'FAIL');
    }
    console.log('X02 words=', words, 'length-valid=', value.rubricSummary.passageSubstantive,
      'length-error=', tooShort ? 'PASSAGE_TOO_SHORT' : tooLong ? 'PASSAGE_TOO_LONG' : 'none');
  }
});

test('X03 B+ stops on latest PASS, uses current flaws and leaves B policy unchanged', async () => {
  const initial = { status: 'SUCCESS', examData: { id: 'fixture' }, revision: revision(0, 'FAIL', 'FIRST') };
  const calls = [];
  const options = {
    initial, maxRepairs: 2, repairInvalidJson: true, canSpend: () => true,
    runRound: async (round, _error, current) => {
      calls.push({ round, flaws: current.revision.evaluation.flaws.map(f => f.code) });
      return { status: 'SUCCESS', examData: { id: 'fixture', round } };
    },
    recordRevision: round => revision(round, 'PASS'),
  };
  const bPlus = await runSequentialReview({ ...options, stopOnPass: true });
  assert.equal(bPlus.current.revision.verdict, 'PASS');
  assert.deepEqual(calls, [{round:1,flaws:['FIRST']}]);
  console.log('X03 B+ FAIL → PASS calls=', calls);
  calls.length = 0;
  const initiallyPass = await runSequentialReview({ ...options, stopOnPass: true, initial: { ...initial, revision: revision(0, 'PASS') } });
  assert.deepEqual(initiallyPass.actions, []);
  assert.deepEqual(calls, []);
  const second = await runSequentialReview({ ...options, stopOnPass:true,
    recordRevision: round => round === 1 ? revision(1, 'FAIL', 'NEW_ONLY') : revision(2,'PASS'),
  });
  assert.deepEqual(calls, [{round:1,flaws:['FIRST']}, {round:2,flaws:['NEW_ONLY']}]);
  assert.equal(second.current.revision.verdict, 'PASS');
  console.log('X03 B+ second repair receives only latest flaws=', calls);
  calls.length = 0;
  await runSequentialReview(options);
  assert.equal(calls.length, 2); // B runs review policy, even if deterministic gate PASS
  console.log('X03 Arm B unchanged: calls=', calls.length);
});
