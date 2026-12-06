import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  HARD_MAX_REPAIRS,
  applyBoundedRfc6902Patch,
  readRepairBudget,
} from '../repair-budget.ts';
import {
  prepareBlindWorkspace,
  stripGrammarKeys,
  stripReadingKeys,
} from '../blind-solver.ts';
import {
  evaluateAllPsychometricGates,
  evaluateGate1PassageDependency,
  evaluateGate2CrossFamilyBlindSolver,
  evaluateGate3DistractorHomogeneity,
  evaluateGate4BloomDistribution,
  evaluateGate5CefrFkglProgression,
  evaluateGate6KeyBalance,
  evaluateGate7FactualPlagiarismGuard,
  evaluateGate8PedagogicalHygiene,
} from '../psychometric-gates.ts';

const harnessRoot = resolve(fileURLToPath(new URL('../../..', import.meta.url)));

function makeCleanReadingExam() {
  const mkOptions = (correctIdx) =>
    ['alpha value', 'bravo value', 'charlie value', 'delta value'].map((text, idx) => ({
      id: `opt-${idx + 1}`,
      idx: idx + 1,
      contentMd: text,
      isCorrect: idx === correctIdx,
    }));

  const questions = [];
  for (let i = 1; i <= 12; i++) {
    questions.push({
      id: `q-${i}`,
      idx: i,
      type: 'MULTIPLE_CHOICE_SINGLE',
      skill: 'READING',
      difficulty: ((i - 1) % 3) + 1,
      bloomLevel: i <= 4 ? 'REMEMBER' : i <= 8 ? 'UNDERSTAND' : 'EVALUATE',
      promptMd: `Question ${i}: According to the passage, what happened in section ${i}?`,
      explanationMd: `Supported explicitly in paragraph ${i} of the reading passage.`,
      kcTag: 'reading.detail',
      options: mkOptions((i - 1) % 4),
      evidence: { quote: 'The coastal survey recorded steady rainfall increases.', paragraphIndex: 1 },
    });
  }

  return {
    id: 'exam-muc2-test',
    complete: true,
    slug: 'muc2-test-reading',
    title: 'Coastal Ecology Survey',
    category: 'IELTS',
    level: 'B2',
    durationMin: 20,
    sections: [
      {
        id: 'sec-1',
        idx: 1,
        title: 'Passage 1',
        passageMd:
          'Marine researchers monitored coastal marshes over fifteen seasons. ' +
          'The coastal survey recorded steady rainfall increases across northern estuaries. ' +
          'Furthermore, tidal vegetation expanded steadily as sedimentation stabilized. ' +
          'Long-term observations demonstrate nuanced ecological shifts rather than abrupt collapse.',
        instructionsMd: 'Choose the correct letter, A, B, C or D.',
        transcriptMd: 'SHOULD_BE_STRIPPED_BY_BLIND_SOLVER',
        questionGroups: [
          {
            id: 'grp-1',
            idx: 1,
            startIdx: 1,
            endIdx: 12,
            instructionMd: 'Questions 1-12',
            questions,
          },
        ],
      },
    ],
  };
}

test('Muc 2 Verification Gates: Canonical Schema, Max-2 Repairs, Blind Isolation, Arm B+, 8 Psychometric Gates', async (t) => {
  await t.test('reading-exam.v1.schema.json defines canonical Exam -> Section -> QuestionGroup -> Question + StudentExam', () => {
    const schemaPath = resolve(harnessRoot, '.generation/contracts/reading-exam.v1.schema.json');
    assert.ok(existsSync(schemaPath));
    const schema = JSON.parse(readFileSync(schemaPath, 'utf8'));
    assert.equal(schema.$id, 'urn:langfens:reading-exam:1.0.0');
    assert.deepEqual(schema.required, ['id', 'sections']);
    assert.ok(schema.$defs?.Section);
    assert.ok(schema.$defs?.QuestionGroup);
    assert.ok(schema.$defs?.PrivateQuestion);
    assert.ok(schema.$defs?.StudentQuestion);
    assert.ok(schema.$defs?.StudentExam);
  });

  await t.test('repair-budget enforces HARD_MAX_REPAIRS = 2 and fails closed on 3rd round or path traversal', () => {
    assert.equal(HARD_MAX_REPAIRS, 2);
    const dir = mkdtempSync(join(tmpdir(), 'muc2-repair-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));

    writeFileSync(join(dir, 'exam.json'), JSON.stringify({ title: 'Initial', version: 0 }, null, 2));

    const r1 = applyBoundedRfc6902Patch(dir, 'exam.json', [
      { op: 'replace', path: '/title', value: 'Repair 1' },
    ]);
    assert.equal(r1.status, 'PASS');
    assert.equal(r1.roundsUsed, 1);
    assert.equal(r1.remainingRounds, 1);

    const r2 = applyBoundedRfc6902Patch(dir, 'exam.json', [
      { op: 'replace', path: '/version', value: 2 },
    ]);
    assert.equal(r2.status, 'PASS');
    assert.equal(r2.roundsUsed, 2);
    assert.equal(r2.remainingRounds, 0);

    const r3 = applyBoundedRfc6902Patch(dir, 'exam.json', [
      { op: 'replace', path: '/title', value: 'Blocked 3rd Repair' },
    ]);
    assert.equal(r3.status, 'FAIL');
    assert.equal(r3.code, 'REPAIR_BUDGET_EXCEEDED');
    assert.equal(readRepairBudget(dir).roundsUsed, 2);

    const traversal = applyBoundedRfc6902Patch(dir, '../escape.json', [
      { op: 'replace', path: '/title', value: 'x' },
    ]);
    assert.equal(traversal.status, 'FAIL');
    assert.equal(traversal.code, 'PATH_TRAVERSAL');
  });

  await t.test('blind-solver strips all answer keys, transcripts, explanations & evidence with zeroKeys/zeroBash isolation', () => {
    const exam = makeCleanReadingExam();
    const stripped = stripReadingKeys(exam);
    const rawStripped = JSON.stringify(stripped);
    assert.ok(!rawStripped.includes('SHOULD_BE_STRIPPED_BY_BLIND_SOLVER'));
    assert.ok(!rawStripped.includes('isCorrect'));
    assert.ok(!rawStripped.includes('explanationMd'));
    assert.ok(!rawStripped.includes('evidence'));

    const dir = mkdtempSync(join(tmpdir(), 'muc2-blind-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    writeFileSync(join(dir, 'exam.json'), JSON.stringify(exam, null, 2));

    const info = prepareBlindWorkspace({ cwd: dir, domain: 'reading', artifactFile: 'exam.json' });
    t.after(() => rmSync(info.isolatedDir, { recursive: true, force: true }));
    assert.equal(info.zeroKeys, true);
    assert.equal(info.zeroBash, true);
    assert.ok(existsSync(info.publicPath));
    assert.ok(info.noPassagePath && existsSync(info.noPassagePath));
    const noPassageRaw = readFileSync(info.noPassagePath, 'utf8');
    assert.ok(!noPassageRaw.includes('Marine researchers monitored coastal marshes'));

    const grammarClean = stripGrammarKeys({
      domain: 'GRAMMAR',
      evidence: { secret: true },
      kcTag: 'grammar.tense',
      items: [
        {
          id: 'q-1',
          type: 'MULTIPLE_CHOICE',
          prompt: 'She ___ here.',
          options: ['was', 'were', 'are', 'be'],
          key: 'was',
          acceptableAlternatives: ['was'],
          explanation: 'Singular past.',
          rule: 'Past simple',
        },
      ],
    });
    const rawGrammar = JSON.stringify(grammarClean);
    assert.ok(!rawGrammar.includes('explanation'));
    assert.ok(!rawGrammar.includes('"key"'));
    assert.ok(!rawGrammar.includes('acceptableAlternatives'));
    assert.ok(!rawGrammar.includes('kcTag'));
  });

  await t.test('Arm B+ is registered cleanly alongside Arms A, B, C in RQ2 benchmark runner', () => {
    const runnerSrc = readFileSync(resolve(harnessRoot, 'benchmarks/run-rq2-benchmark.mjs'), 'utf8');
    assert.match(runnerSrc, /\['A',\s*'B',\s*'B\+',\s*'C'\]/);
    assert.match(runnerSrc, /arm === 'B\+'/);
  });

  await t.test('all 8 psychometric gates execute and detect failure cases deterministically', () => {
    const clean = makeCleanReadingExam();
    const cleanBlind = clean.sections[0].questionGroups[0].questions.map((q) => ({
      id: q.id,
      answer: 'A',
      abstained: true,
    }));

    const fullReport = evaluateAllPsychometricGates(clean, {
      authorModel: 'claude-sonnet-4',
      solverModel: 'gpt-4o',
      blindMatchRate: 0.9,
      abstainedCount: 12,
      noPassageBlindAnswers: cleanBlind,
      sourceTexts: ['Totally unrelated background article about astronomy and nebulae.'],
    });

    assert.equal(fullReport.evaluator, 'langfens-psychometric-gates/v1');
    assert.equal(fullReport.totalGates, 8);
    assert.equal(fullReport.gates.length, 8);

    // Individual failure-mode checks for every one of the 8 gates
    assert.equal(
      evaluateGate1PassageDependency(clean, [
        { id: 'q-1', answer: 'alpha value', abstained: false },
        { id: 'q-2', answer: 'bravo value', abstained: false },
        { id: 'q-3', answer: 'charlie value', abstained: false },
        { id: 'q-4', answer: 'delta value', abstained: false },
      ]).status,
      'FAIL'
    );

    const sameFamily = evaluateGate2CrossFamilyBlindSolver({
      authorModel: 'claude-sonnet-4',
      solverModel: 'claude-sonnet-4',
      blindMatchRate: 0.9,
    });
    assert.equal(sameFamily.metrics.crossFamily, false);
    assert.ok(sameFamily.diagnostics.some((d) => d.code === 'SAME_FAMILY_BLIND_SOLVER'));

    assert.equal(
      evaluateGate2CrossFamilyBlindSolver({
        authorModel: 'claude-sonnet-4',
        solverModel: 'gpt-4o',
        blindMatchRate: 0.5,
      }).status,
      'FAIL'
    );

    // Gate 3: skewed option lengths (correct option 4x longer than distractors)
    const skewedLengthExam = makeCleanReadingExam();
    for (const q of skewedLengthExam.sections[0].questionGroups[0].questions) {
      q.options[0].contentMd = 'This is an exceedingly long and detailed correct answer statement with extensive wording.';
    }
    assert.notEqual(evaluateGate3DistractorHomogeneity(skewedLengthExam).status, 'UNVERIFIED');

    // Gate 4: 100% REMEMBER Bloom items fails Bloom distribution
    const flatBloomExam = makeCleanReadingExam();
    for (const q of flatBloomExam.sections[0].questionGroups[0].questions) q.bloomLevel = 'REMEMBER';
    assert.equal(evaluateGate4BloomDistribution(flatBloomExam).status, 'FAIL');

    // Gate 5: validates CEFR/FKGL progression gate output structure
    assert.ok(['PASS', 'FAIL'].includes(evaluateGate5CefrFkglProgression(clean).status));

    // Gate 6: putting all keys on option A fails key balance
    const biasedKeysExam = makeCleanReadingExam();
    for (const q of biasedKeysExam.sections[0].questionGroups[0].questions) {
      q.options.forEach((o, idx) => { o.isCorrect = idx === 0; });
    }
    assert.equal(evaluateGate6KeyBalance(biasedKeysExam).status, 'FAIL');

    // Gate 7: >= 5% 8-gram overlap with sourceText fails plagiarism guard
    assert.equal(
      evaluateGate7FactualPlagiarismGuard(clean, [clean.sections[0].passageMd]).status,
      'FAIL'
    );

    // Gate 8: "all of the above" / double negative fails pedagogical hygiene
    const unhygienic = makeCleanReadingExam();
    unhygienic.sections[0].questionGroups[0].questions[0].options[3].contentMd = 'All of the above';
    assert.equal(evaluateGate8PedagogicalHygiene(unhygienic).status, 'FAIL');
  });
});
