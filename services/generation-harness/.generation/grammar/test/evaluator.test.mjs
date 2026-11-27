import test from 'node:test';
import assert from 'node:assert/strict';
import { evaluateGrammarArtifact } from '../evaluator.ts';

function createValidGrammarExam() {
  return {
    version: '2.0.0',
    domain: 'GRAMMAR',
    title: 'Advanced Inversion and Conditional Syntax in Academic Discourse',
    targetCEFR: 'B2-C1',
    theme: 'Academic Writing & Rhetoric',
    instructions: 'Complete each of the following 10 academic grammar questions following the specific instructions provided.',
    itemCount: 10,
    items: [
      {
        id: 'q-1',
        type: 'MULTIPLE_CHOICE',
        rule: 'Inversion after negative adverbials (Seldom, Rarely)',
        prompt: 'Seldom ______ such profound shifts in atmospheric pressure recorded within a 24-hour cycle.',
        options: ['have', 'has', 'were', 'had been'],
        key: 'have',
        explanation: 'Negative fronting with "Seldom" triggers auxiliary-subject inversion with present perfect auxiliary "have".'
      },
      {
        id: 'q-2',
        type: 'MULTIPLE_CHOICE',
        rule: 'Inverted third conditional (Had + subject + past participle)',
        prompt: '______ the thermal insulation been installed earlier, the cryogenic loss would have been prevented.',
        options: ['Had', 'Were', 'Should', 'If'],
        key: 'Had',
        explanation: 'Inverted conditional replacing "If the thermal insulation had been" begins with auxiliary "Had".'
      },
      {
        id: 'q-3',
        type: 'MULTIPLE_CHOICE',
        rule: 'Cleft sentences for information focus (It-cleft)',
        prompt: 'It was the abrupt drop in salinity ______ triggered the collapse of the estuarine ecosystem.',
        options: ['that', 'which', 'what', 'where'],
        key: 'that',
        explanation: 'Standard it-cleft requires "that" to introduce the relative clause following the cleft focus.'
      },
      {
        id: 'q-4',
        type: 'MULTIPLE_CHOICE',
        rule: 'Passive voice with reporting verbs and perfect infinitive',
        prompt: 'The subterranean aquifer is reported ______ dried out during the mid-Holocene arid period.',
        options: ['to have', 'having', 'that it had', 'to be'],
        key: 'to have',
        explanation: 'Reporting verbs in personal passive take perfect infinitive "to have + past participle" for prior time reference.'
      },
      {
        id: 'q-5',
        type: 'SENTENCE_TRANSFORMATION',
        rule: 'Conditionals with inversion replacing if',
        prompt: 'If the treaty should fail to secure ratification, border tariffs will be reinstated immediately. (Rewrite beginning with "Should...")',
        key: 'Should the treaty fail to secure ratification',
        explanation: 'Formal inverted first conditional replaces "If...should" with "Should + subject + bare infinitive".'
      },
      {
        id: 'q-6',
        type: 'SENTENCE_TRANSFORMATION',
        rule: 'Negative inversion with Not only',
        prompt: 'The expedition mapped the coastline and discovered two uncharted archipelagos. (Rewrite beginning with "Not only...")',
        key: 'Not only did the expedition map the coastline, but it also discovered',
        explanation: 'Negative adverbial "Not only" triggers auxiliary inversion "did the expedition map".'
      },
      {
        id: 'q-7',
        type: 'ERROR_CORRECTION',
        rule: 'Mandative subjunctive verb form',
        prompt: 'The regulatory commission recommended that the chemical plant ceases its effluent discharge immediately.',
        key: 'cease',
        explanation: 'Mandative subjunctive in formal that-clauses requires bare infinitive "cease" regardless of singular subject.'
      },
      {
        id: 'q-8',
        type: 'ERROR_CORRECTION',
        rule: 'Participle clause subject alignment (dangling participle)',
        prompt: 'Having analysed the fossilised pollen, the climatic model was adjusted by the research team.',
        key: 'Having analysed the fossilised pollen, the research team adjusted the climatic model',
        explanation: 'Dangling participle resolved by making "the research team" the grammatical subject of the main clause.'
      },
      {
        id: 'q-9',
        type: 'GAP_FILL',
        rule: 'Prepositional relative clause with quantifier',
        prompt: 'The survey examined thirty distinct specimens, five ______ were found to contain microplastic polymers.',
        key: 'of which',
        explanation: 'Quantifier phrase "five of which" is the required relative connector referring back to non-human specimens.'
      },
      {
        id: 'q-10',
        type: 'GAP_FILL',
        rule: 'Mixed hypothetical conditional',
        prompt: 'Had the ancient canal system not been restored in 2018, modern irrigation ______ now be completely unviable.',
        key: 'would',
        explanation: 'Mixed conditional (past hypothetical condition with present result) requires "would now be".'
      }
    ]
  };
}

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
