import { readFileSync, existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { loadCanonical } from './contract.ts';
import { createReport } from './support.ts';
import { validateExam } from './hierarchy.ts';
import { parseMaxWords, countIeltsWords } from './rules/completion.ts';
import type { CanonicalContext, CanonicalRecord, Report, Status } from './types.ts';

const canonicalUrl = new URL('../contracts/question-types.v1.schema.json', import.meta.url);
let cachedContext: CanonicalContext | null = null;

export function getCanonicalContext(): CanonicalContext {
  if (!cachedContext) {
    cachedContext = loadCanonical(canonicalUrl);
  }
  return cachedContext;
}

export interface EvaluationFlaw {
  code: string;
  severity: 'CRITICAL' | 'MAJOR' | 'MINOR';
  message: string;
  path?: string;
  questionId?: string;
}

export const RQ2_READING_EVALUATOR = 'langfens-rq2-reading-evaluator/v2' as const;
export type ReadingEvaluatorId = 'langfens-common-evaluator/v1' | typeof RQ2_READING_EVALUATOR;

export interface CommonEvaluationResult {
  evaluator: ReadingEvaluatorId;
  verdict: Status; // 'PASS' | 'FAIL' | 'UNVERIFIED'
  score: number; // 0 to 100
  flaws: EvaluationFlaw[];
  metrics: {
    questionCount: number;
    passageWordCount: number;
    answerSlotCount: number;
    choiceCollisions: number;
    missingAnswers: number;
    ungroundedAnswers: number;
    structuralErrors: number;
  };
  rubricSummary: {
    formatCompliance: boolean;
    hierarchyValid: boolean;
    passageSubstantive: boolean;
    keysWellFormed: boolean;
    distractorsDistinct: boolean;
  };
  dimensions: {
    correctness: number;
    clarity: number;
    answerability: number;
    grounding: number;
    ambiguity: number;
  };
}

/**
 * Objective, deterministic evaluation of an IELTS Reading exam artifact under the unified rubric.
 * Applied equally to outputs from Arm A (Direct), Arm B (Sequential Self-Review), and Arm C (Multi-Agent).
 */
export function evaluateExamArtifact(
  examInput: string | CanonicalRecord,
  expectedCount = 13,
  { rq2Pilot = false }: { rq2Pilot?: boolean } = {},
): CommonEvaluationResult {
  const evaluator = rq2Pilot ? RQ2_READING_EVALUATOR : 'langfens-common-evaluator/v1';
  let exam: CanonicalRecord;
  if (typeof examInput === 'string') {
    try {
      exam = JSON.parse(examInput);
    } catch (err) {
      return {
        evaluator,
        verdict: 'FAIL',
        score: 0,
        flaws: [{ code: 'INVALID_JSON', severity: 'CRITICAL', message: (err as Error).message }],
        metrics: { questionCount: 0, passageWordCount: 0, answerSlotCount: 0, choiceCollisions: 0, missingAnswers: 0, ungroundedAnswers: 0, structuralErrors: 1 },
        rubricSummary: { formatCompliance: false, hierarchyValid: false, passageSubstantive: false, keysWellFormed: false, distractorsDistinct: false },
        dimensions: { correctness: 0, clarity: 0, answerability: 0, grounding: 0, ambiguity: 0 }
      };
    }
  } else {
    exam = examInput;
  }

  const flaws: EvaluationFlaw[] = [];
  const context = getCanonicalContext();
  const report = createReport(context);

  // 1. Structural hierarchy validation
  try {
    validateExam(context, report, exam, '/exam', rq2Pilot ? true : undefined);
  } catch (err) {
    flaws.push({ code: 'CANONICAL_VALIDATION_THREW', severity: 'CRITICAL', message: (err as Error).message });
  }

  const finishedReport = report.finish();
  const structuralErrors = finishedReport.diagnostics.filter(d => ['FAIL', 'ERROR'].includes(d.status)).length;
  for (const d of finishedReport.diagnostics) {
    if (['FAIL', 'ERROR'].includes(d.status)) {
      flaws.push({ code: d.code, severity: 'CRITICAL', message: d.message, path: typeof d.path === 'string' ? d.path : undefined });
    }
  }

  // 2. Passage and question metrics
  const sections = Array.isArray(exam.sections) ? exam.sections : [];
  if (sections.length === 0) {
    flaws.push({ code: 'EMPTY_SECTIONS', severity: 'CRITICAL', message: 'Exam contains no sections.' });
  }
  let totalPassageWords = 0;
  for (const s of sections) {
    if (typeof s.passageMd === 'string') {
      const words = s.passageMd.trim().split(/\s+/).filter(Boolean);
      totalPassageWords += words.length;
    }
  }

  const questions: Array<{ q: CanonicalRecord; g?: CanonicalRecord }> = [];
  for (const s of sections) {
    for (const g of (s.questionGroups || [])) {
      for (const q of (g.questions || [])) {
        questions.push({ q, g });
      }
    }
  }

  const questionCount = questions.length;
  if (questionCount !== expectedCount) {
    flaws.push({
      code: 'QUESTION_COUNT_MISMATCH',
      severity: 'CRITICAL',
      message: `Expected ${expectedCount} questions, but found ${questionCount}.`
    });
  }

  // Passage bounds
  // RQ2 benchmark has a single 13-mark passage and declared 750–950
  // whitespace-delimited words. Keep the general/legacy evaluator unchanged.
  if (rq2Pilot && sections.length !== 1) {
    flaws.push({ code: 'RQ2_SECTION_COUNT', severity: 'CRITICAL', message: 'RQ2 requires exactly one Reading section.' });
  }
  const minPassageWords = rq2Pilot ? 750 : 500 * Math.max(1, sections.length);
  const maxPassageWords = rq2Pilot ? 950 : 1400 * Math.max(1, sections.length);
  const passageSubstantive = totalPassageWords >= minPassageWords && totalPassageWords <= maxPassageWords;
  if (totalPassageWords < minPassageWords) {
    flaws.push({ code: 'PASSAGE_TOO_SHORT', severity: 'MAJOR', message: `Passage has only ${totalPassageWords} words (min ${minPassageWords}).` });
  } else if (rq2Pilot && totalPassageWords > maxPassageWords) {
    flaws.push({ code: 'PASSAGE_TOO_LONG', severity: 'MAJOR', message: `Passage has ${totalPassageWords} words (max ${maxPassageWords}).` });
  }

  // 3. Choice collision, completion word limits, and distractor integrity
  let choiceCollisions = 0;
  let missingAnswers = 0;
  let ungroundedAnswers = 0;
  let answerSlotCount = 0;

  const fullPassageLower = sections.map(s => s.passageMd || '').join('\n').toLowerCase();

  for (const { q, g } of questions) {
    if (q.blankAcceptTexts && typeof q.blankAcceptTexts === 'object') {
      const slots = Object.keys(q.blankAcceptTexts);
      answerSlotCount += slots.length || 1;

      // Check group or question word limit
      const limitContext = [q.promptMd, g?.instructionMd].filter((t): t is string => typeof t === 'string');
      const { maxWords } = parseMaxWords(limitContext);

      for (const [k, v] of Object.entries(q.blankAcceptTexts)) {
        const rawList = Array.isArray(v) ? v : [v];
        const alts = rawList.map(item => String(item ?? '').trim()).filter(Boolean);

        if (alts.length === 0) {
          missingAnswers++;
          flaws.push({ code: 'BLANK_ACCEPT_TEXT_EMPTY', severity: 'CRITICAL', message: `Blank ${k} has empty accept text.`, questionId: q.id });
        } else {
          // Verify at least one alternative is verbatim in the passage
          const hasVerbatim = alts.some(alt => fullPassageLower.includes(alt.toLowerCase()));
          if (!hasVerbatim) {
            ungroundedAnswers++;
            flaws.push({
              code: 'COMPLETION_ANSWER_NOT_IN_PASSAGE',
              severity: 'MAJOR',
              message: `None of the accepted answers for blank ${k} (${alts.join(', ')}) were found verbatim in passage.`,
              questionId: q.id
            });
          }

          // Verify word limit compliance
          if (maxWords !== null) {
            for (const alt of alts) {
              const words = countIeltsWords(alt);
              if (words > maxWords) {
                flaws.push({
                  code: 'WORD_LIMIT_EXCEEDED',
                  severity: 'CRITICAL',
                  message: `Accepted answer "${alt}" (${words} words) exceeds the instruction word limit of ${maxWords} words.`,
                  questionId: q.id
                });
              }
            }
          }
        }
      }
    } else if (Array.isArray(q.shortAnswerAcceptTexts) && q.shortAnswerAcceptTexts.length > 0) {
      answerSlotCount += 1;
    } else if (Array.isArray(q.options) && q.options.length > 0) {
      answerSlotCount += 1;
      const texts = q.options.map((o: CanonicalRecord) => String(o.contentMd ?? o.text ?? '').trim().toLowerCase());
      const uniqueTexts = new Set(texts.filter(Boolean));
      if (uniqueTexts.size < texts.length) {
        choiceCollisions++;
        flaws.push({ code: 'CHOICE_COLLISION_DUPLICATE_TEXT', severity: 'CRITICAL', message: 'Multiple choice options contain duplicate text.', questionId: q.id });
      }
      const correctCount = q.options.filter((o: CanonicalRecord) => o.isCorrect === true).length;
      if (correctCount === 0 && !q.isCorrect && !q.answerKey) {
        missingAnswers++;
        flaws.push({ code: 'CHOICE_NO_CORRECT_ANSWER', severity: 'CRITICAL', message: 'No option is marked as correct and no answer key supplied.', questionId: q.id });
      }
    } else if (q.matchPairs && typeof q.matchPairs === 'object') {
      answerSlotCount += Object.keys(q.matchPairs).length || 1;
    } else {
      answerSlotCount += 1;
      if (!q.isCorrect && !q.answerKey && !q.acceptedAnswers && !q.shortAnswerAcceptTexts) {
        missingAnswers++;
      }
    }
  }

  const criticalCount = flaws.filter(f => f.severity === 'CRITICAL').length;
  const majorCount = flaws.filter(f => f.severity === 'MAJOR').length;

  let score = 100 - (criticalCount * 30 + majorCount * 10);
  if (score < 0) score = 0;

  const verdict: Status = (criticalCount === 0 && majorCount === 0 && questionCount === expectedCount && structuralErrors === 0) ? 'PASS' : 'FAIL';

  const clamp = (n: number) => Math.max(0, Math.min(100, Math.round(n)));
  const wordLimitViolations = flaws.filter(f => f.code === 'WORD_LIMIT_EXCEEDED').length;
  const emptyBlanks = flaws.filter(f => f.code === 'BLANK_ACCEPT_TEXT_EMPTY').length;
  const duplicateFlaws = flaws.filter(f => f.code === 'IDENTITY_DUPLICATE' || f.code === 'QUESTION_INDEX_COVERAGE').length;
  const missingPromptsOrExplanations = questions.filter(({ q }) => !q.promptMd || typeof q.promptMd !== 'string' || !q.explanationMd || typeof q.explanationMd !== 'string').length;

  const dimensions = {
    correctness: clamp(100 - structuralErrors * 25 - (questionCount !== expectedCount ? 30 : 0) - (sections.length === 0 ? 20 : 0)),
    clarity: clamp(100 - (totalPassageWords < minPassageWords ? 15 : 0) - missingPromptsOrExplanations * 5),
    answerability: clamp(100 - missingAnswers * 25 - wordLimitViolations * 25 - emptyBlanks * 25),
    grounding: clamp(100 - ungroundedAnswers * 20 - (totalPassageWords < minPassageWords ? 15 : 0)),
    ambiguity: clamp(100 - choiceCollisions * 30 - duplicateFlaws * 20),
  };

  return {
    evaluator,
    verdict,
    score,
    flaws,
    metrics: {
      questionCount,
      passageWordCount: totalPassageWords,
      answerSlotCount,
      choiceCollisions,
      missingAnswers,
      ungroundedAnswers,
      structuralErrors,
    },
    rubricSummary: {
      formatCompliance: structuralErrors === 0,
      hierarchyValid: questionCount === expectedCount,
      passageSubstantive,
      keysWellFormed: missingAnswers === 0,
      distractorsDistinct: choiceCollisions === 0,
    },
    dimensions,
  };
}

/** Versioned benchmark-only profile; no changes to the general evaluator or 40-question contract. */
export function evaluateRq2ReadingArtifact(examInput: string | CanonicalRecord): CommonEvaluationResult {
  return evaluateExamArtifact(examInput, 13, { rq2Pilot: true });
}
