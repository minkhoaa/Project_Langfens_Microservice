import { readFileSync, existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export interface EvaluationFlaw {
  code: string;
  severity: 'CRITICAL' | 'MAJOR' | 'MINOR';
  message: string;
  path?: string;
  questionId?: string;
}

export type Status = 'PASS' | 'FAIL' | 'UNVERIFIED';

export const RQ2_GRAMMAR_EVALUATOR = 'langfens-rq2-grammar-evaluator/v2' as const;
export type GrammarEvaluatorId = 'langfens-grammar-evaluator/v1' | typeof RQ2_GRAMMAR_EVALUATOR;

export interface GrammarEvaluationResult {
  evaluator: GrammarEvaluatorId;
  verdict: Status;
  score: number;
  flaws: EvaluationFlaw[];
  metrics: {
    itemCount: number;
    choiceCollisions: number;
    missingKeys: number;
    unmatchedKeys: number;
    missingExplanations: number;
    missingRules: number;
    structuralErrors: number;
  };
  rubricSummary: {
    formatCompliance: boolean;
    itemsComplete: boolean;
    keysWellFormed: boolean;
    distractorsDistinct: boolean;
    explanationsSubstantive: boolean;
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
 * Counts canonical single-blank markers (3+ underscores or [blank]) and detects malformed 2-underscore blanks
 * to enforce compatibility with backend SENTENCE_COMPLETION import (adapter.mjs replaces /_{3,}|\[blank\]/gi -> [1]).
 */
export function countGrammarGapBlanks(prompt: string): { canonicalCount: number; malformedTwoUnderscoreCount: number } {
  if (typeof prompt !== 'string') return { canonicalCount: 0, malformedTwoUnderscoreCount: 0 };
  const canonicalMatches = prompt.match(/_{3,}|\[blank\]/gi) ?? [];
  const malformedTwoMatches = prompt.match(/(?<!_)__(?!_)/g) ?? [];
  return {
    canonicalCount: canonicalMatches.length,
    malformedTwoUnderscoreCount: malformedTwoMatches.length,
  };
}

const EXPECTED_GRAMMAR_DISTRIBUTION: Record<string, number> = {
  MULTIPLE_CHOICE: 4,
  SENTENCE_TRANSFORMATION: 2,
  ERROR_CORRECTION: 2,
  GAP_FILL: 2,
};

export interface GrammarItem {
  id: string;
  type: 'MULTIPLE_CHOICE' | 'SENTENCE_TRANSFORMATION' | 'ERROR_CORRECTION' | 'GAP_FILL';
  rule: string;
  prompt: string;
  options?: string[];
  key: string;
  acceptableAlternatives?: string[];
  explanation: string;
}

export interface GrammarArtifact {
  version: string;
  domain: string;
  title: string;
  targetCEFR: string;
  theme: string;
  instructions: string;
  itemCount: number;
  items: GrammarItem[];
}

/**
 * Objective, deterministic evaluation of an IELTS Grammar exercise artifact.
 * Evaluates against the unified RQ2 rubric with strict sensitivity to structural,
 * semantic, key validity, and distractor collisions.
 */
export function evaluateGrammarArtifact(
  input: string | Record<string, unknown>,
  expectedCount = 10,
  { strictImport = false }: { strictImport?: boolean } = {},
): GrammarEvaluationResult {
  const evaluator: GrammarEvaluatorId = strictImport ? RQ2_GRAMMAR_EVALUATOR : 'langfens-grammar-evaluator/v1';
  let artifact: Record<string, any>;
  if (typeof input === 'string') {
    try {
      artifact = JSON.parse(input);
    } catch (err) {
      return {
        evaluator,
        verdict: 'FAIL',
        score: 0,
        flaws: [{ code: 'INVALID_JSON', severity: 'CRITICAL', message: (err as Error).message }],
        metrics: {
          itemCount: 0,
          choiceCollisions: 0,
          missingKeys: 0,
          unmatchedKeys: 0,
          missingExplanations: 0,
          missingRules: 0,
          structuralErrors: 1
        },
        rubricSummary: {
          formatCompliance: false,
          itemsComplete: false,
          keysWellFormed: false,
          distractorsDistinct: false,
          explanationsSubstantive: false
        },
        dimensions: {
          correctness: 0,
          clarity: 0,
          answerability: 0,
          grounding: 0,
          ambiguity: 0
        }
      };
    }
  } else {
    artifact = input;
  }

  const flaws: EvaluationFlaw[] = [];
  let structuralErrors = 0;
  let choiceCollisions = 0;
  let missingKeys = 0;
  let unmatchedKeys = 0;
  let missingExplanations = 0;
  let missingRules = 0;

  // 1. Root structure checks
  if (typeof artifact !== 'object' || artifact === null || Array.isArray(artifact)) {
    flaws.push({ code: 'INVALID_ROOT', severity: 'CRITICAL', message: 'Artifact root must be an object' });
    return createResult(evaluator, flaws, 0, 0, 0, 0, 0, 0, 1);
  }

  if (artifact.domain !== 'GRAMMAR') {
    flaws.push({
      code: 'DOMAIN_MISMATCH',
      severity: 'CRITICAL',
      message: `Expected domain 'GRAMMAR', got '${artifact.domain}'`,
      path: '/domain'
    });
    structuralErrors++;
  }

  if (!artifact.title || typeof artifact.title !== 'string' || artifact.title.length < 5) {
    flaws.push({ code: 'INVALID_TITLE', severity: 'MAJOR', message: 'Missing or short title', path: '/title' });
  }

  if (!artifact.targetCEFR || typeof artifact.targetCEFR !== 'string') {
    flaws.push({ code: 'INVALID_CEFR', severity: 'MINOR', message: 'Missing targetCEFR', path: '/targetCEFR' });
  }

  if (!artifact.instructions || typeof artifact.instructions !== 'string' || artifact.instructions.length < 10) {
    flaws.push({ code: 'INVALID_INSTRUCTIONS', severity: 'MAJOR', message: 'Missing or brief instructions', path: '/instructions' });
  }

  if (!Array.isArray(artifact.items)) {
    flaws.push({ code: 'ITEMS_NOT_ARRAY', severity: 'CRITICAL', message: 'items must be an array', path: '/items' });
    return createResult(evaluator, flaws, 0, 0, 0, 0, 0, 0, structuralErrors + 1);
  }

  const itemCount = artifact.items.length;
  if (itemCount !== expectedCount) {
    flaws.push({
      code: 'ITEM_COUNT_MISMATCH',
      severity: 'CRITICAL',
      message: `Expected exactly ${expectedCount} items, found ${itemCount}`,
      path: '/items'
    });
    structuralErrors++;
  }

  const allowedTypes = new Set(['MULTIPLE_CHOICE', 'SENTENCE_TRANSFORMATION', 'ERROR_CORRECTION', 'GAP_FILL']);
  const seenIds = new Set<string>();
  const typeCounts: Record<string, number> = {
    MULTIPLE_CHOICE: 0,
    SENTENCE_TRANSFORMATION: 0,
    ERROR_CORRECTION: 0,
    GAP_FILL: 0,
  };

  // 2. Validate each item
  for (let i = 0; i < artifact.items.length; i++) {
    const item = artifact.items[i];
    const path = `/items/${i}`;

    if (typeof item !== 'object' || item === null) {
      flaws.push({ code: 'INVALID_ITEM', severity: 'CRITICAL', message: `Item at index ${i} is not an object`, path });
      structuralErrors++;
      continue;
    }

    const qId = item.id || `item-${i + 1}`;
    if (!item.id || typeof item.id !== 'string') {
      flaws.push({ code: 'MISSING_ID', severity: 'MAJOR', message: `Item at index ${i} lacks an id`, path: `${path}/id` });
    } else if (seenIds.has(item.id)) {
      flaws.push({ code: 'DUPLICATE_ITEM_ID', severity: 'CRITICAL', message: `Duplicate item id '${item.id}'`, path: `${path}/id`, questionId: qId });
      structuralErrors++;
    } else {
      seenIds.add(item.id);
    }

    if (!item.type || !allowedTypes.has(item.type)) {
      flaws.push({
        code: 'INVALID_ITEM_TYPE',
        severity: 'CRITICAL',
        message: `Invalid or missing type '${item.type}'`,
        path: `${path}/type`,
        questionId: qId
      });
      structuralErrors++;
    } else {
      typeCounts[item.type] = (typeCounts[item.type] ?? 0) + 1;
    }

    if (!item.rule || typeof item.rule !== 'string' || item.rule.trim().length < 5) {
      flaws.push({
        code: 'MISSING_RULE',
        severity: 'CRITICAL',
        message: `Missing or vague grammar rule target`,
        path: `${path}/rule`,
        questionId: qId
      });
      missingRules++;
    }

    if (!item.prompt || typeof item.prompt !== 'string' || item.prompt.trim().length < 10) {
      flaws.push({
        code: 'INVALID_PROMPT',
        severity: 'MAJOR',
        message: `Prompt is missing or too short (< 10 chars)`,
        path: `${path}/prompt`,
        questionId: qId
      });
    }

    if (!item.key || typeof item.key !== 'string' || item.key.trim().length === 0) {
      flaws.push({
        code: 'MISSING_KEY',
        severity: 'CRITICAL',
        message: `Missing or empty answer key`,
        path: `${path}/key`,
        questionId: qId
      });
      missingKeys++;
    }

    if (!item.explanation || typeof item.explanation !== 'string' || item.explanation.trim().length < 15) {
      flaws.push({
        code: 'INSUFFICIENT_EXPLANATION',
        severity: 'CRITICAL',
        message: `Explanation missing or insufficient (< 15 chars)`,
        path: `${path}/explanation`,
        questionId: qId
      });
      missingExplanations++;
    }

    // Type-specific checks
    if (item.type === 'MULTIPLE_CHOICE') {
      if (!Array.isArray(item.options) || item.options.length !== 4) {
        flaws.push({
          code: 'INVALID_OPTIONS_COUNT',
          severity: 'CRITICAL',
          message: `MULTIPLE_CHOICE must have exactly 4 options, found ${item.options ? item.options.length : 0}`,
          path: `${path}/options`,
          questionId: qId
        });
        structuralErrors++;
      } else {
        // Distractor collision check
        const normalized = item.options.map((opt: unknown) => (typeof opt === 'string' ? opt.trim().toLowerCase() : ''));
        const uniqueSet = new Set(normalized);
        if (uniqueSet.size < item.options.length) {
          flaws.push({
            code: 'CHOICE_COLLISION_DUPLICATE_TEXT',
            severity: 'CRITICAL',
            message: `Duplicate options detected in item ${qId}`,
            path: `${path}/options`,
            questionId: qId
          });
          choiceCollisions++;
        }

        // Key must match one of the options
        if (typeof item.key === 'string' && item.key.trim().length > 0) {
          const keyNorm = item.key.trim().toLowerCase();
          const matchFound = normalized.some((opt: string) => opt === keyNorm);
          if (!matchFound) {
            flaws.push({
              code: 'KEY_NOT_IN_OPTIONS',
              severity: 'CRITICAL',
              message: `Key '${item.key}' does not match any of the provided options in item ${qId}`,
              path: `${path}/key`,
              questionId: qId
            });
            unmatchedKeys++;
          }
        }
      }
    } else if (strictImport) {
      if (item.options !== undefined) {
        flaws.push({
          code: 'UNEXPECTED_OPTIONS',
          severity: 'MAJOR',
          message: `Item ${qId} of type '${item.type}' must omit 'options' (only MULTIPLE_CHOICE allows options).`,
          path: `${path}/options`,
          questionId: qId,
        });
        structuralErrors++;
      }
      if (item.type === 'GAP_FILL' && typeof item.prompt === 'string') {
        const blanks = countGrammarGapBlanks(item.prompt);
        if (blanks.canonicalCount !== 1 || blanks.malformedTwoUnderscoreCount > 0) {
          flaws.push({
            code: 'GAP_FILL_BLANK_FORMAT',
            severity: 'CRITICAL',
            message: `GAP_FILL item ${qId} must contain exactly ONE canonical blank marker (___ or [blank]) and zero 2-underscore blanks (__); found canonical=${blanks.canonicalCount}, malformedTwoUnderscore=${blanks.malformedTwoUnderscoreCount}.`,
            path: `${path}/prompt`,
            questionId: qId,
          });
          structuralErrors++;
        }
      }
    }
  }

  if (strictImport && expectedCount === 10 && itemCount === 10) {
    for (const [itemType, expectedTypeCount] of Object.entries(EXPECTED_GRAMMAR_DISTRIBUTION)) {
      if ((typeCounts[itemType] ?? 0) !== expectedTypeCount) {
        flaws.push({
          code: 'ITEM_TYPE_DISTRIBUTION',
          severity: 'CRITICAL',
          message: `Expected ${expectedTypeCount} ${itemType} items, found ${typeCounts[itemType] ?? 0}.`,
          path: '/items',
        });
        structuralErrors++;
      }
    }
  }

  return createResult(evaluator, flaws, itemCount, choiceCollisions, missingKeys, unmatchedKeys, missingExplanations, missingRules, structuralErrors);
}

/** Versioned RQ2 v2 / operational import Grammar evaluator enforcing single-blank GAP_FILL and 4/2/2/2 distribution. */
export function evaluateRq2GrammarArtifact(input: string | Record<string, unknown>): GrammarEvaluationResult {
  return evaluateGrammarArtifact(input, 10, { strictImport: true });
}

function createResult(
  evaluator: GrammarEvaluatorId,
  flaws: EvaluationFlaw[],
  itemCount: number,
  choiceCollisions: number,
  missingKeys: number,
  unmatchedKeys: number,
  missingExplanations: number,
  missingRules: number,
  structuralErrors: number
): GrammarEvaluationResult {
  let score = 100;
  for (const flaw of flaws) {
    if (flaw.severity === 'CRITICAL') score -= 25;
    else if (flaw.severity === 'MAJOR') score -= 10;
    else if (flaw.severity === 'MINOR') score -= 5;
  }
  score = Math.max(0, Math.min(100, score));

  const criticalCount = flaws.filter(f => f.severity === 'CRITICAL').length;
  if (criticalCount > 0) {
    score = Math.min(score, 40);
  }

  const verdict: Status = criticalCount === 0 && score >= 80 ? 'PASS' : 'FAIL';
  const clamp = (n: number) => Math.max(0, Math.min(100, Math.round(n)));
  const clarityFlaws = flaws.filter(f => ['INVALID_TITLE', 'INVALID_INSTRUCTIONS', 'INVALID_PROMPT'].includes(f.code)).length;
  const duplicateIdFlaws = flaws.filter(f => f.code === 'DUPLICATE_ITEM_ID').length;

  const dimensions = {
    correctness: clamp(100 - structuralErrors * 25),
    clarity: clamp(100 - clarityFlaws * 10 - missingExplanations * 15),
    answerability: clamp(100 - missingKeys * 25 - unmatchedKeys * 25),
    grounding: clamp(100 - missingRules * 20 - missingExplanations * 10),
    ambiguity: clamp(100 - choiceCollisions * 30 - duplicateIdFlaws * 20),
  };

  return {
    evaluator,
    verdict,
    score,
    flaws,
    metrics: {
      itemCount,
      choiceCollisions,
      missingKeys,
      unmatchedKeys,
      missingExplanations,
      missingRules,
      structuralErrors
    },
    rubricSummary: {
      formatCompliance: structuralErrors === 0,
      itemsComplete: itemCount === 10 && missingKeys === 0,
      keysWellFormed: missingKeys === 0 && unmatchedKeys === 0,
      distractorsDistinct: choiceCollisions === 0,
      explanationsSubstantive: missingExplanations === 0
    },
    dimensions
  };
}
