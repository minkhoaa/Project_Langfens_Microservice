import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Compile } from 'typebox/compile';
import { buildPrompt, buildReviewPrompt, verifyExtended100Datasets, verifyFrozenDatasets } from '../../../benchmarks/run-rq2-benchmark.mjs';
import { analyzeRunDirectory } from '../../../benchmarks/analyze-rq2-results.mjs';
import { evaluateArtifactGates } from '../../../benchmarks/evaluate-rq2-gates.mjs';
import { countGrammarGapBlanks, evaluateGrammarArtifact, evaluateRq2GrammarArtifact, RQ2_GRAMMAR_EVALUATOR } from '../../grammar/evaluator.ts';
import { createValidGrammarExam } from '../../grammar/test/fixture.mjs';

const harnessRoot = resolve(fileURLToPath(new URL('../../..', import.meta.url)));

test('SP #3 Metadata Normalization: Prompts, Canonical Schemas, Strict Import Rules & 4-Arm Wiring', async (t) => {
  await t.test('Reading prompts explicitly enforce QuestionGroup metadata, bounds, single [1] blank, and Title Case TFNG', () => {
    const readingBlueprints = JSON.parse(
      readFileSync(resolve(harnessRoot, '.generation/reading/requests/reading-blueprints.v1.json'), 'utf8')
    );
    const req = readingBlueprints.suites.pilot.requests[0];
    const prompt = buildPrompt('reading', req, readingBlueprints);
    const reviewPrompt = buildReviewPrompt('reading', 1, 2);

    for (const text of [prompt, reviewPrompt]) {
      assert.match(text, /reading-exam\.v1\.schema\.json/);
      assert.match(text, /instructionMd/);
      assert.match(text, /startIdx/);
      assert.match(text, /endIdx/);
      assert.match(text, /NEVER add "title"|forbidden "title"/i);
      assert.match(text, /instructionsMd/);
      assert.match(text, /NO MORE THAN TWO WORDS/);
      assert.match(text, /"True".*"False".*"Not Given"/);
      assert.match(text, /\[1\]/);
      assert.match(text, /750–950/);
    }
    assert.match(prompt, /startIdx: 1, endIdx: 5/);
    assert.match(prompt, /startIdx: 6, endIdx: 9/);
    assert.match(prompt, /startIdx: 10, endIdx: 13/);
  });

  await t.test('Grammar prompts explicitly enforce single-blank ___ rule and additionalProperties: false', () => {
    const grammarBlueprints = JSON.parse(
      readFileSync(resolve(harnessRoot, '.generation/grammar/requests/grammar-blueprints.v1.json'), 'utf8')
    );
    const req = grammarBlueprints.suites.pilot.requests[0];
    const prompt = buildPrompt('grammar', req);
    const reviewPrompt = buildReviewPrompt('grammar', 1, 2);

    for (const text of [prompt, reviewPrompt]) {
      assert.match(text, /additionalProperties: false/);
      assert.match(text, /GAP_FILL/);
      assert.match(text, /EXACTLY ONE.*___/i);
      assert.match(text, /__/);
      assert.match(text, /omit "options"/i);
    }
  });

  await t.test('reading-exam.v1.schema.json requires operational QuestionGroup bounds and rejects title/instructionsMd', () => {
    const schema = JSON.parse(
      readFileSync(resolve(harnessRoot, '.generation/contracts/reading-exam.v1.schema.json'), 'utf8')
    );
    const validator = Compile(schema);
    const valid13q = JSON.parse(
      readFileSync(resolve(harnessRoot, '.generation/reading/test/fixtures/evaluator-13q.v1.json'), 'utf8')
    );
    assert.equal(validator.Check(valid13q), true, 'Canonical 13q fixture must satisfy reading-exam.v1.schema.json');

    // Reject missing startIdx/endIdx (operational import blocker from Table 5.5)
    const missingBounds = structuredClone(valid13q);
    delete missingBounds.sections[0].questionGroups[0].startIdx;
    assert.equal(validator.Check(missingBounds), false, 'QuestionGroup without startIdx must fail schema');

    // Reject forbidden group title (main FIELD_UNKNOWN defect in historical Arms A/B)
    const withTitle = structuredClone(valid13q);
    withTitle.sections[0].questionGroups[0].title = 'Questions 1-4';
    assert.equal(validator.Check(withTitle), false, 'QuestionGroup with title must fail schema');

    // Reject plural instructionsMd instead of singular instructionMd
    const withPlural = structuredClone(valid13q);
    delete withPlural.sections[0].questionGroups[0].instructionMd;
    withPlural.sections[0].questionGroups[0].instructionsMd = 'Questions 1-4';
    assert.equal(validator.Check(withPlural), false, 'QuestionGroup with plural instructionsMd must fail schema');

    // All 5 clean fault-corpus fixtures must pass
    const faultCorpus = JSON.parse(
      readFileSync(resolve(harnessRoot, '.generation/reading/test/fixtures/fault-corpus.v1.json'), 'utf8')
    );
    for (const c of faultCorpus.cleanCases) {
      assert.equal(validator.Check(c.artifact), true, `Clean fixture ${c.id} must satisfy reading-exam.v1.schema.json`);
    }
  });

  await t.test('RQ2 v2 Grammar evaluator enforces single-blank GAP_FILL import rule while keeping legacy v1 unchanged', () => {
    const clean = createValidGrammarExam();
    const v2Clean = evaluateRq2GrammarArtifact(clean);
    assert.equal(v2Clean.evaluator, RQ2_GRAMMAR_EVALUATOR);
    assert.equal(v2Clean.verdict, 'PASS');
    assert.equal(v2Clean.flaws.length, 0);

    // Multi-blank GAP_FILL (17 historical exams in Mục 5.4.2) -> FAIL in rq2-v2, PASS in legacy-v1
    const multiBlank = structuredClone(clean);
    multiBlank.items[8].prompt = 'The survey examined ___ specimens, five ___ were contaminated.';
    assert.deepEqual(countGrammarGapBlanks(multiBlank.items[8].prompt), { canonicalCount: 2, malformedTwoUnderscoreCount: 0 });
    assert.equal(evaluateGrammarArtifact(multiBlank).verdict, 'PASS', 'legacy-v1 must stay unchanged for historical replay');
    const v2Multi = evaluateRq2GrammarArtifact(multiBlank);
    assert.equal(v2Multi.verdict, 'FAIL');
    assert.ok(v2Multi.flaws.some(f => f.code === 'GAP_FILL_BLANK_FORMAT'));
    assert.equal(evaluateArtifactGates('grammar', 'SUCCESS', JSON.stringify(multiBlank), { profile: 'rq2-v2' }).rules.status, 'FAIL');
    assert.equal(evaluateArtifactGates('grammar', 'SUCCESS', JSON.stringify(multiBlank), { profile: 'legacy-v1' }).rules.status, 'PASS');

    // Two-underscore blank (__) -> FAIL in rq2-v2
    const twoUnderscore = structuredClone(clean);
    twoUnderscore.items[9].prompt = 'Had funding been approved, modern irrigation __ now be viable.';
    assert.deepEqual(countGrammarGapBlanks(twoUnderscore.items[9].prompt), { canonicalCount: 0, malformedTwoUnderscoreCount: 1 });
    assert.equal(evaluateRq2GrammarArtifact(twoUnderscore).verdict, 'FAIL');
    assert.ok(evaluateRq2GrammarArtifact(twoUnderscore).flaws.some(f => f.code === 'GAP_FILL_BLANK_FORMAT'));
  });

  await t.test('Frozen v1 & extended-100 dataset hashes remain FROZEN_VERIFIED and 4-arm offline run copies reading-exam.v1.schema.json to ALL arms', () => {
    const freeze = verifyFrozenDatasets();
    assert.equal(freeze.status, 'FROZEN_VERIFIED');
    assert.equal(freeze.checks.length, 5);
    assert.ok(freeze.checks.every(c => c.ok));

    const ext100 = verifyExtended100Datasets();
    assert.equal(ext100.status, 'FROZEN_VERIFIED');
    assert.equal(ext100.checks.length, 8);
    assert.ok(ext100.checks.every(c => c.ok));
    assert.equal(ext100.readingBlueprints.suites.extended100.requests.length, 100);
    assert.equal(ext100.grammarBlueprints.suites.extended100.requests.length, 100);

    const outDir = mkdtempSync(join(tmpdir(), 'rq2-sp3-4arm-'));
    t.after(() => rmSync(outDir, { recursive: true, force: true }));

    const runRes = spawnSync(
      process.execPath,
      [
        'benchmarks/run-rq2-benchmark.mjs',
        '--domain=all',
        '--suite=pilot',
        '--arm=ALL4',
        '--limit=1',
        '--offline',
        `--out-dir=${outDir}`,
      ],
      { cwd: harnessRoot, encoding: 'utf8', timeout: 30000 }
    );
    assert.equal(runRes.status, 0, `4-arm runner failed:\n${runRes.stdout}\n${runRes.stderr}`);

    // Verify reading-exam.v1.schema.json ($id urn:langfens:reading-exam:1.0.0) is copied to ALL Reading arms (A, B, B+, C)
    for (const slug of ['a', 'b', 'b-plus', 'c']) {
      const schemaFile = join(outDir, `jobs/READ-PILOT-01-arm-${slug}/schema.json`);
      assert.ok(existsSync(schemaFile), `Missing schema.json for arm ${slug}`);
      const copied = JSON.parse(readFileSync(schemaFile, 'utf8'));
      assert.equal(copied.$id, 'urn:langfens:reading-exam:1.0.0', `Arm ${slug} must receive reading-exam.v1.schema.json`);
      assert.ok(copied.$defs?.QuestionGroup?.required?.includes('startIdx'));
      assert.ok(copied.$defs?.QuestionGroup?.required?.includes('endIdx'));
      assert.ok(copied.$defs?.QuestionGroup?.required?.includes('instructionMd'));
    }

    // Verify analyzer renders 4-arm B+ Markdown + CSV
    const analysis = analyzeRunDirectory(outDir);
    assert.equal(analysis.summary.overall.hasBPlus, true);
    assert.match(analysis.markdown, /Arm B\+ \(Schema\+Validator\)/);
    const armCsv = readFileSync(analysis.armCsvPath, 'utf8');
    assert.match(armCsv, /READING,B\+,/);
    assert.match(armCsv, /GRAMMAR,B\+,/);
  });
});
