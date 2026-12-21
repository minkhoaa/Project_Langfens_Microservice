import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { validateQuestion } from '../question.ts';
import { validateGroup, validateExam } from '../hierarchy.ts';
import { inspectProjection, stripDuplicatedPromptOptions } from '../projection.ts';
import { countIeltsWords, parseMaxWords } from '../rules/completion.ts';
import { checkOptionStemDuplication } from '../rules/choice.ts';
import { initialize, inspect, hasCode } from './helpers.mjs';

await initialize();

const fixtureExamUrl = new URL('../../artifacts/ielts-academic-reading-complete-40q/exam.json', import.meta.url);
const fixtureExam = JSON.parse(readFileSync(fixtureExamUrl, 'utf8'));

test('Defect 1: Reject accepted answers exceeding IELTS word limits (including Q13)', () => {
 // Unit check on word counting and limit parsing
 assert.equal(countIeltsWords('commercial refrigeration units'), 3);
 assert.equal(countIeltsWords('commercial refrigeration'), 2);
 assert.equal(countIeltsWords('refrigeration units'), 2);
 assert.equal(countIeltsWords('twenty-first'), 1); // hyphenated counts as 1 in IELTS

 const parsedLimit = parseMaxWords(['Choose NO MORE THAN TWO WORDS from the passage for each answer.']);
 assert.equal(parsedLimit.maxWords, 2);
 assert.equal(parsedLimit.ambiguous, false);

 // Q13 from corrected 40Q fixture
 const g13 = fixtureExam.sections[0].questionGroups[2];
 const q13 = g13.questions[2];
 assert.equal(q13.idx, 13);
 assert.equal(q13.type, 'SHORT_ANSWER');
 assert.deepEqual(q13.shortAnswerAcceptTexts, ['refrigeration units', 'commercial refrigeration']);

 // Validating group with clean accepted list (within 2 words) -> WORD_LIMIT_EXCEEDED cleared
 const cleanReport = inspect(validateGroup, g13);
 assert.equal(hasCode(cleanReport, 'WORD_LIMIT_EXCEEDED'), false);

 // Reject when an answer exceeds the 2-word limit
 const defectiveQ13 = structuredClone(q13);
 defectiveQ13.shortAnswerAcceptTexts = ['commercial refrigeration units', 'refrigeration units', 'commercial refrigeration'];
 const defectiveGroup = structuredClone(g13);
 defectiveGroup.questions[2] = defectiveQ13;
 const groupReport = inspect(validateGroup, defectiveGroup);
 assert.equal(groupReport.status, 'FAIL');
 assert.ok(hasCode(groupReport, 'WORD_LIMIT_EXCEEDED'));

 const q13Diag = groupReport.diagnostics.find(d => d.code === 'WORD_LIMIT_EXCEEDED');
 assert.ok(q13Diag);
 assert.equal(q13Diag.status, 'FAIL');
 assert.match(q13Diag.message, /commercial refrigeration units.*exceeds.*2 words/);
});

test('Defect 2: Detect completion alternatives creating ungrammatical duplicated text (including Q20)', () => {
 const g20 = fixtureExam.sections[1].questionGroups[1];
 const q20 = g20.questions[1];
 assert.equal(q20.idx, 20);
 assert.equal(q20.type, 'SENTENCE_COMPLETION');
 assert.ok(q20.promptMd.includes('[1] whales.'));
 assert.deepEqual(q20.blankAcceptTexts, { '1': ['baleen'] });

 // Clean alternative "baleen" only -> COMPLETION_SYNTAX_DUPLICATE cleared
 const cleanReport = inspect(validateQuestion, q20);
 assert.equal(hasCode(cleanReport, 'COMPLETION_SYNTAX_DUPLICATE'), false);

 // Validating Q20 with duplicated alternative must detect trailing duplication "whales whales"
 const defectiveQ20 = structuredClone(q20);
 defectiveQ20.blankAcceptTexts = { '1': ['baleen', 'baleen whales'] };
 const r20 = inspect(validateQuestion, defectiveQ20);
 assert.equal(r20.status, 'FAIL');
 assert.ok(hasCode(r20, 'COMPLETION_SYNTAX_DUPLICATE'));

 const diag20 = r20.diagnostics.find(d => d.code === 'COMPLETION_SYNTAX_DUPLICATE');
 assert.ok(diag20);
 assert.equal(diag20.status, 'FAIL');
 assert.match(diag20.message, /baleen whales.*duplicates adjacent prompt text \("whales"\)/);

 // Leading duplication check
 const leadingDupQ = structuredClone(q20);
 leadingDupQ.promptMd = 'Deep under the ocean swam [1] in schools.';
 leadingDupQ.blankAcceptTexts = { '1': ['swam fast'] }; // prompt ends with "swam", alt starts with "swam"
 const rLead = inspect(validateQuestion, leadingDupQ);
 assert.ok(hasCode(rLead, 'COMPLETION_SYNTAX_DUPLICATE'));
});

test('Defect 3: Prevent duplicated multiple-choice options in stem and rendered option bank (Q27–Q31)', () => {
 for (let num = 27; num <= 31; num++) {
  const q = fixtureExam.sections[2].questionGroups[0].questions.find(item => item.idx === num);
  assert.ok(q, `Missing Q${num}`);

  // 1. Corrected revision stem does not duplicate options
  assert.equal(checkOptionStemDuplication(q.promptMd, q.options), false);
  assert.ok(!q.promptMd.includes('A. '));
  assert.ok(!q.promptMd.includes('B. '));
  assert.ok(!q.promptMd.includes('C. '));
  assert.ok(!q.promptMd.includes('D. '));

  // 2. Delivery projection student question has clean stem and full 4-option bank
  const projRes = inspect(inspectProjection, q);
  assert.ok(projRes.data?.studentQuestion);
  const student = projRes.data.studentQuestion;

  assert.equal(student.promptMd, q.promptMd);
  assert.equal(student.options.length, 4);
  assert.ok(student.options[0].contentMd.startsWith('A. '));
  assert.ok(student.options[1].contentMd.startsWith('B. '));
  assert.ok(student.options[2].contentMd.startsWith('C. '));
  assert.ok(student.options[3].contentMd.startsWith('D. '));

  // 3. If stem had embedded options, stem duplication is detected and stripped by projection
  const dirtyPrompt = `${q.promptMd}\n${q.options.map(o => o.contentMd).join('\n')}`;
  assert.equal(checkOptionStemDuplication(dirtyPrompt, q.options), true);
  const dirtyQ = structuredClone(q);
  dirtyQ.promptMd = dirtyPrompt;
  const valRes = inspect(validateQuestion, dirtyQ);
  assert.ok(hasCode(valRes, 'OPTION_STEM_DUPLICATE'));
  const strippedStem = stripDuplicatedPromptOptions(dirtyPrompt, q.options);
  assert.equal(strippedStem, q.promptMd);
 }

 // Non-duplicated choice questions (Q14-Q18, Q37-Q40) are untouched
 for (const num of [14, 15, 16, 17, 18, 37, 38, 39, 40]) {
  const q = fixtureExam.sections.flatMap(s => s.questionGroups).flatMap(g => g.questions).find(item => item.idx === num);
  assert.equal(checkOptionStemDuplication(q.promptMd, q.options), false);
  const stripped = stripDuplicatedPromptOptions(q.promptMd, q.options);
  assert.equal(stripped, q.promptMd);
 }
});

test('Defect 4: Verify presentation of Table, Summary, Matching Information and Matching Features against canonical representations', () => {
 // Table Completion (Q7–Q10): Markdown table with 3 columns, explicit [1] cell
 for (let num = 7; num <= 10; num++) {
  const q = fixtureExam.sections[0].questionGroups[1].questions.find(item => item.idx === num);
  assert.equal(q.type, 'TABLE_COMPLETION');
  assert.match(q.promptMd, /^\s*\|.*\|.*\n\s*\|?\s*:?-{3,}/m);
  assert.ok(q.promptMd.includes('[1]'));
  assert.equal(Object.keys(q.blankAcceptTexts).length, 1);
 }

 // Summary Completion (Q23–Q26): Prose completion with explicit [1] blank
 for (let num = 23; num <= 26; num++) {
  const q = fixtureExam.sections[1].questionGroups[2].questions.find(item => item.idx === num);
  assert.equal(q.type, 'SUMMARY_COMPLETION');
  assert.ok(q.promptMd.includes('[1]'));
  assert.equal(Object.keys(q.blankAcceptTexts).length, 1);
 }

 // Matching Information (Q14–Q18): 1-mark single choice projection with paragraph options A–F
 for (let num = 14; num <= 18; num++) {
  const q = fixtureExam.sections[1].questionGroups[0].questions.find(item => item.idx === num);
  assert.equal(q.type, 'MULTIPLE_CHOICE_SINGLE');
  assert.equal(q.options.length, 6);
  assert.deepEqual(q.options.map(o => o.contentMd), [
   'A. Paragraph A',
   'B. Paragraph B',
   'C. Paragraph C',
   'D. Paragraph D',
   'E. Paragraph E',
   'F. Paragraph F'
  ]);
  assert.equal(q.options.filter(o => o.isCorrect).length, 1);
 }

 // Matching Features (Q37–Q40): 1-mark single choice projection with researcher options A–D
 for (let num = 37; num <= 40; num++) {
  const q = fixtureExam.sections[2].questionGroups[2].questions.find(item => item.idx === num);
  assert.equal(q.type, 'MULTIPLE_CHOICE_SINGLE');
  assert.equal(q.options.length, 4);
  assert.deepEqual(q.options.map(o => o.contentMd), [
   'A. Ellen Bialystok',
   'B. Kenneth Paap',
   'C. Angela de Bruin',
   'D. Antonella Sorace'
  ]);
  assert.equal(q.options.filter(o => o.isCorrect).length, 1);
 }
});

test('Defect 5: Audit cross-entity ID reuse against backend identity and import requirements', () => {
 const qIds = new Set();
 const optIds = new Set();
 const groupIds = new Set();
 const secIds = new Set();

 for (const s of fixtureExam.sections) {
  assert.ok(!secIds.has(s.id), `Duplicate Section ID ${s.id}`);
  secIds.add(s.id);
  for (const g of s.questionGroups) {
   assert.ok(!groupIds.has(g.id), `Duplicate Group ID ${g.id}`);
   groupIds.add(g.id);
   for (const q of g.questions) {
    assert.ok(!qIds.has(q.id), `Duplicate Question ID ${q.id}`);
    qIds.add(q.id);
    for (const o of q.options || []) {
     assert.ok(!optIds.has(o.id), `Duplicate Option ID ${o.id}`);
     optIds.add(o.id);
    }
   }
  }
 }

 // Exact count verification
 assert.equal(secIds.size, 3);
 assert.equal(groupIds.size, 9);
 assert.equal(qIds.size, 40);
 assert.equal(optIds.size, 99);

 // Confirm cross-entity overlap is present across separate entity sets (demonstrating why no IDs are changed)
 assert.equal(fixtureExam.id, fixtureExam.sections[0].questionGroups[0].questions[0].id);
});
