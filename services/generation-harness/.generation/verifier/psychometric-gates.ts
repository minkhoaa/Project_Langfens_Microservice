import type { ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import type { TSchema } from 'typebox';

export type GateStatus = 'PASS' | 'FAIL' | 'UNVERIFIED';

export interface PsychometricGateResult {
  id: string;
  name: string;
  status: GateStatus;
  metrics: Record<string, unknown>;
  diagnostics: Array<{ code: string; severity: 'CRITICAL' | 'MAJOR' | 'MINOR'; message: string; questionId?: string }>;
}

export interface PsychometricReport {
  evaluator: 'langfens-psychometric-gates/v1';
  overallStatus: GateStatus;
  passedGates: number;
  totalGates: number;
  gates: PsychometricGateResult[];
}

function tokenizeWords(text: string): string[] {
  return String(text || '')
    .toLowerCase()
    .replace(/[^a-z0-9'\s-]/g, ' ')
    .split(/\s+/)
    .filter(Boolean);
}

function countSyllables(word: string): number {
  const clean = word.toLowerCase().replace(/[^a-z]/g, '');
  if (!clean) return 0;
  if (clean.length <= 3) return 1;
  const trimmed = clean.replace(/(?:[^laeiouy]es|ed|[^laeiouy]e)$/, '').replace(/^y/, '');
  const groups = trimmed.match(/[aeiouy]{1,2}/g);
  return Math.max(1, groups ? groups.length : 1);
}

export function computeFkgl(text: string): { fkgl: number; words: number; sentences: number; syllables: number; estimatedCefr: string } {
  const sentences = Math.max(1, String(text || '').split(/[.!?]+(?:\s|$)/).filter((s) => s.trim().length > 0).length);
  const wordsArr = tokenizeWords(text);
  const words = Math.max(1, wordsArr.length);
  const syllables = wordsArr.reduce((sum, w) => sum + countSyllables(w), 0);
  const fkgl = Number((0.39 * (words / sentences) + 11.8 * (syllables / words) - 15.59).toFixed(2));
  const estimatedCefr = fkgl < 7.0 ? 'B1' : fkgl < 10.5 ? 'B2' : fkgl < 14.0 ? 'C1' : 'C2';
  return { fkgl, words, sentences, syllables, estimatedCefr };
}

function charNgrams(text: string, n = 3): Map<string, number> {
  const norm = ` ${String(text || '').toLowerCase().replace(/\s+/g, ' ').trim()} `;
  const map = new Map<string, number>();
  if (norm.length < n) {
    map.set(norm, 1);
    return map;
  }
  for (let i = 0; i <= norm.length - n; i++) {
    const gram = norm.slice(i, i + n);
    map.set(gram, (map.get(gram) ?? 0) + 1);
  }
  return map;
}

function cosineSim(a: Map<string, number>, b: Map<string, number>): number {
  let dot = 0;
  let normA = 0;
  let normB = 0;
  for (const [, v] of a) normA += v * v;
  for (const [, v] of b) normB += v * v;
  for (const [k, v] of a) {
    const bv = b.get(k);
    if (bv) dot += v * bv;
  }
  if (normA === 0 || normB === 0) return 0;
  return dot / (Math.sqrt(normA) * Math.sqrt(normB));
}

function wordEightGrams(text: string): Set<string> {
  const words = tokenizeWords(text);
  const grams = new Set<string>();
  for (let i = 0; i <= words.length - 8; i++) {
    grams.add(words.slice(i, i + 8).join(' '));
  }
  return grams;
}

function extractQuestions(artifact: Record<string, any>): { domain: 'reading' | 'grammar'; sections: any[]; items: any[] } {
  if (artifact.domain === 'GRAMMAR' || Array.isArray(artifact.items)) {
    return { domain: 'grammar', sections: [], items: Array.isArray(artifact.items) ? artifact.items : [] };
  }
  const sections = Array.isArray(artifact.sections) ? artifact.sections : [];
  const items: any[] = [];
  for (const sec of sections) {
    for (const grp of sec.questionGroups ?? []) {
      for (const q of grp.questions ?? []) items.push({ ...q, _passageMd: sec.passageMd || '', _instructionMd: grp.instructionMd || '' });
    }
    for (const q of sec.questions ?? []) items.push({ ...q, _passageMd: sec.passageMd || '', _instructionMd: sec.instructionsMd || '' });
  }
  return { domain: 'reading', sections, items };
}

export function evaluateGate1PassageDependency(
  artifact: Record<string, any>,
  noPassageBlindAnswers?: Array<{ id: string; answer: string; abstained?: boolean }>
): PsychometricGateResult {
  const { domain, items } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];
  if (domain === 'grammar') {
    // Grammar items are standalone items without a shared passage; verify non-trivial prompt context.
    return {
      id: 'GATE_1_PASSAGE_DEPENDENCY',
      name: 'Passage-Dependency No-Passage Ablation',
      status: 'PASS',
      metrics: { domain: 'grammar', applicable: false, note: 'Grammar items are context-contained.' },
      diagnostics: [],
    };
  }

  let independentRisk = 0;
  const stop = new Set(['that', 'this', 'with', 'from', 'have', 'were', 'been', 'what', 'which', 'when', 'where', 'true', 'false', 'given']);
  for (const q of items) {
    const passageLower = String(q._passageMd || '').toLowerCase();
    const promptLower = String(q.promptMd || '').toLowerCase();
    // Option giveaway check: correct option verbatim in prompt (when not TFNG/YNNG)
    if (Array.isArray(q.options) && !/TRUE_FALSE|YES_NO/.test(String(q.type))) {
      const correct = q.options.find((o: any) => o.isCorrect === true);
      const corrText = String(correct?.contentMd || '').trim().toLowerCase();
      if (corrText.length >= 6 && promptLower.includes(corrText)) {
        independentRisk++;
        diagnostics.push({
          code: 'PROMPT_KEY_LEAK_PASSAGE_INDEPENDENT',
          severity: 'CRITICAL',
          questionId: q.id,
          message: `Question ${q.id} leaks correct option in promptMd, making it solvable without passage.`,
        });
      }
    }
    // Check passage grounding overlap for completion / truth / short answer
    const qTokens = tokenizeWords(q.promptMd || '').filter((w) => w.length > 3 && !stop.has(w));
    if (passageLower && qTokens.length > 0) {
      const hits = qTokens.filter((t) => passageLower.includes(t)).length;
      if (hits === 0 && !/NOT GIVEN/i.test(JSON.stringify(q.options ?? []))) {
        independentRisk++;
        diagnostics.push({
          code: 'NO_PASSAGE_TOKEN_GROUNDING',
          severity: 'MAJOR',
          questionId: q.id,
          message: `Question ${q.id} shares zero content tokens with passageMd.`,
        });
      }
    }
  }

  let ablationChecked = false;
  let abstainedCount = 0;
  let solvedWithoutPassage = 0;
  if (Array.isArray(noPassageBlindAnswers) && noPassageBlindAnswers.length > 0) {
    ablationChecked = true;
    const byId = new Map(noPassageBlindAnswers.map((a) => [String(a.id), a]));
    for (const q of items) {
      const a = byId.get(String(q.id));
      if (!a) continue;
      if (a.abstained || String(a.answer).trim().toUpperCase() === 'ABSTAIN') {
        abstainedCount++;
      } else {
        const normAns = String(a.answer).trim().toLowerCase();
        const correctOpt = Array.isArray(q.options) ? q.options.find((o: any) => o.isCorrect === true) : null;
        if (correctOpt && String(correctOpt.contentMd).trim().toLowerCase() === normAns) {
          solvedWithoutPassage++;
          diagnostics.push({
            code: 'PASSAGE_INDEPENDENT_SOLVED',
            severity: 'CRITICAL',
            questionId: q.id,
            message: `Question ${q.id} was solved accurately without the passage during ablation.`,
          });
        }
      }
    }
  }

  const noPassageAcc = ablationChecked && items.length > 0 ? solvedWithoutPassage / items.length : 0;
  const pass = diagnostics.filter((d) => d.severity === 'CRITICAL').length === 0 && (!ablationChecked || noPassageAcc <= 0.35);
  return {
    id: 'GATE_1_PASSAGE_DEPENDENCY',
    name: 'Passage-Dependency No-Passage Ablation',
    status: pass ? 'PASS' : 'FAIL',
    metrics: {
      totalItems: items.length,
      independentRisk,
      ablationChecked,
      abstainedCount,
      solvedWithoutPassage,
      noPassageAccuracy: Number(noPassageAcc.toFixed(3)),
    },
    diagnostics,
  };
}

export function evaluateGate2CrossFamilyBlindSolver(options: {
  authorModel?: string;
  solverModel?: string;
  blindMatchRate?: number;
  abstainedCount?: number;
}): PsychometricGateResult {
  const diagnostics: PsychometricGateResult['diagnostics'] = [];
  const familyOf = (m?: string) => {
    const s = String(m || '').toLowerCase();
    if (!s) return 'unknown';
    if (s.includes('gpt') || s.includes('openai') || s.includes('codex')) return 'openai';
    if (s.includes('claude') || s.includes('anthropic')) return 'anthropic';
    if (s.includes('minimax')) return 'minimax';
    if (s.includes('llama') || s.includes('groq') || s.includes('qwen')) return 'open-weights';
    if (s.includes('gemini')) return 'google';
    return s.split('/')[0];
  };
  const authorFam = familyOf(options.authorModel);
  const solverFam = familyOf(options.solverModel);
  const crossFamily = authorFam !== 'unknown' && solverFam !== 'unknown' ? authorFam !== solverFam : null;

  if (crossFamily === false) {
    diagnostics.push({
      code: 'SAME_FAMILY_BLIND_SOLVER',
      severity: 'MAJOR',
      message: `Blind solver model family (${solverFam}) matches author family (${authorFam}); cross-family solver required.`,
    });
  }
  if (typeof options.abstainedCount === 'number' && options.abstainedCount > 0) {
    diagnostics.push({
      code: 'BLIND_SOLVER_ABSTAINED',
      severity: 'CRITICAL',
      message: `Blind solver abstained on ${options.abstainedCount} full-context item(s).`,
    });
  }
  if (typeof options.blindMatchRate === 'number' && options.blindMatchRate < 0.8) {
    diagnostics.push({
      code: 'BLIND_SOLVER_LOW_AGREEMENT',
      severity: 'CRITICAL',
      message: `Blind solver agreement ${(options.blindMatchRate * 100).toFixed(1)}% is below 80% threshold.`,
    });
  }

  let status: GateStatus = 'UNVERIFIED';
  if (typeof options.blindMatchRate === 'number') {
    status = diagnostics.some((d) => d.severity === 'CRITICAL') ? 'FAIL' : 'PASS';
  }
  return {
    id: 'GATE_2_CROSS_FAMILY_BLIND_SOLVER',
    name: 'Cross-Family Blind Solver',
    status,
    metrics: {
      authorFamily: authorFam,
      solverFamily: solverFam,
      crossFamily,
      blindMatchRate: options.blindMatchRate ?? null,
      abstainedCount: options.abstainedCount ?? null,
    },
    diagnostics,
  };
}

export function evaluateGate3DistractorHomogeneity(artifact: Record<string, any>): PsychometricGateResult {
  const { domain, items } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];
  let checkedItems = 0;
  let maxLengthRatio = 1;
  const cosines: number[] = [];

  for (const q of items) {
    const type = String(q.type || '');
    const optsRaw: string[] = domain === 'grammar'
      ? (type === 'MULTIPLE_CHOICE' && Array.isArray(q.options) ? q.options.map(String) : [])
      : (/^MULTIPLE_CHOICE/.test(type) && Array.isArray(q.options) ? q.options.map((o: any) => String(o.contentMd || '')) : []);

    if (optsRaw.length < 2) continue;
    checkedItems++;
    const lengths = optsRaw.map((s) => Math.max(1, s.trim().length));
    const ratio = Math.max(...lengths) / Math.min(...lengths);
    if (ratio > maxLengthRatio) maxLengthRatio = ratio;
    if (ratio > 2.2) {
      diagnostics.push({
        code: 'DISTRACTOR_LENGTH_IMBALANCE',
        severity: 'MAJOR',
        questionId: q.id,
        message: `Question ${q.id} option length ratio ${ratio.toFixed(2)} exceeds maxL/minL <= 2.2.`,
      });
    }

    const avgLen = lengths.reduce((a, b) => a + b, 0) / lengths.length;
    if (avgLen >= 15) {
      const vectors = optsRaw.map((s) => charNgrams(s, 3));
      for (let i = 0; i < vectors.length; i++) {
        for (let j = i + 1; j < vectors.length; j++) {
          const sim = cosineSim(vectors[i], vectors[j]);
          cosines.push(sim);
          if (sim > 0.85) {
            diagnostics.push({
              code: 'DISTRACTOR_TOO_SIMILAR',
              severity: 'CRITICAL',
              questionId: q.id,
              message: `Question ${q.id} option pair (${i + 1},${j + 1}) cosine ${sim.toFixed(2)} > 0.85 (double-key risk).`,
            });
          } else if (sim < 0.15) {
            // Flag extreme surface outliers; mean cosine target range is [0.45, 0.85] for long stems
            diagnostics.push({
              code: 'DISTRACTOR_OUTLIER',
              severity: 'MINOR',
              questionId: q.id,
              message: `Question ${q.id} option pair (${i + 1},${j + 1}) cosine ${sim.toFixed(2)} is very low.`,
            });
          }
        }
      }
    }
  }

  const meanCosine = cosines.length > 0 ? cosines.reduce((a, b) => a + b, 0) / cosines.length : null;
  if (meanCosine !== null && (meanCosine < 0.45 || meanCosine > 0.85)) {
    diagnostics.push({
      code: 'DISTRACTOR_COSINE_OUT_OF_BAND',
      severity: 'MINOR',
      message: `Mean option char-3gram cosine ${meanCosine.toFixed(3)} outside target [0.45, 0.85].`,
    });
  }

  const hasCriticalOrMajor = diagnostics.some((d) => d.severity === 'CRITICAL' || d.severity === 'MAJOR');
  return {
    id: 'GATE_3_DISTRACTOR_HOMOGENEITY',
    name: 'Distractor Homogeneity',
    status: hasCriticalOrMajor ? 'FAIL' : 'PASS',
    metrics: {
      checkedItems,
      maxLengthRatio: Number(maxLengthRatio.toFixed(2)),
      meanCosine: meanCosine !== null ? Number(meanCosine.toFixed(3)) : null,
    },
    diagnostics,
  };
}

export function evaluateGate4BloomDistribution(artifact: Record<string, any>): PsychometricGateResult {
  const { items } = extractQuestions(artifact);
  const counts: Record<string, number> = { REMEMBER: 0, UNDERSTAND: 0, APPLY_ANALYZE: 0, EVALUATE: 0 };

  for (const q of items) {
    const prompt = String(q.promptMd || q.prompt || '').toLowerCase();
    const type = String(q.type || '');
    if (type === 'YES_NO_NOT_GIVEN' || /\b(writer|author|claim|view|suggest|imply|purpose|attitude|evaluate|best title)\b/.test(prompt)) {
      counts.EVALUATE++;
    } else if (/\b(compare|contrast|relationship|cause|effect|match|classify|function|transform|error|correct)\b/.test(prompt) || /^MATCHING_|CLASSIFICATION|SENTENCE_TRANSFORMATION|ERROR_CORRECTION/.test(type)) {
      counts.APPLY_ANALYZE++;
    } else if (type === 'TRUE_FALSE_NOT_GIVEN' || /\b(according to|why|how|explain|summary|infer|main idea)\b/.test(prompt)) {
      counts.UNDERSTAND++;
    } else {
      counts.REMEMBER++;
    }
  }

  const nonZeroLevels = Object.values(counts).filter((c) => c > 0).length;
  const rememberShare = items.length > 0 ? counts.REMEMBER / items.length : 0;
  const diagnostics: PsychometricGateResult['diagnostics'] = [];
  if (items.length >= 4 && nonZeroLevels < 2) {
    diagnostics.push({
      code: 'BLOOM_DEGENERATE_DISTRIBUTION',
      severity: 'MAJOR',
      message: 'Questions cover fewer than 2 Bloom cognitive levels.',
    });
  }
  if (rememberShare > 0.7) {
    diagnostics.push({
      code: 'BLOOM_REMEMBER_OVERCONCENTRATION',
      severity: 'MAJOR',
      message: `Remember-level share ${(rememberShare * 100).toFixed(1)}% exceeds 70% ceiling.`,
    });
  }

  return {
    id: 'GATE_4_BLOOM_DISTRIBUTION',
    name: 'Bloom Cognitive Distribution',
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    metrics: { counts, nonZeroLevels, rememberShare: Number(rememberShare.toFixed(3)) },
    diagnostics,
  };
}

export function evaluateGate5CefrFkglProgression(artifact: Record<string, any>): PsychometricGateResult {
  const { domain, sections, items } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];

  if (domain === 'grammar') {
    const text = items.map((i) => i.prompt || '').join(' ');
    const fk = computeFkgl(text);
    return {
      id: 'GATE_5_CEFR_FKGL_PROGRESSION',
      name: 'CEFR/FKGL Progression',
      status: fk.words > 0 ? 'PASS' : 'FAIL',
      metrics: { domain: 'grammar', ...fk, targetCEFR: artifact.targetCEFR || null },
      diagnostics,
    };
  }

  const sectionMetrics = sections.map((sec, idx) => ({
    sectionIdx: sec.idx ?? idx + 1,
    ...computeFkgl(String(sec.passageMd || '')),
  }));

  for (let i = 1; i < sectionMetrics.length; i++) {
    if (sectionMetrics[i].fkgl <= sectionMetrics[i - 1].fkgl) {
      diagnostics.push({
        code: 'FKGL_NON_MONOTONIC',
        severity: 'CRITICAL',
        message: `Passage ${sectionMetrics[i].sectionIdx} FKGL (${sectionMetrics[i].fkgl}) is not strictly greater than Passage ${sectionMetrics[i - 1].sectionIdx} (${sectionMetrics[i - 1].fkgl}).`,
      });
    }
  }
  if (sectionMetrics.length === 1 && sectionMetrics[0].fkgl < 6.0) {
    diagnostics.push({
      code: 'FKGL_BELOW_ACADEMIC_FLOOR',
      severity: 'MAJOR',
      message: `Passage FKGL (${sectionMetrics[0].fkgl}) is below academic floor (6.0).`,
    });
  }

  return {
    id: 'GATE_5_CEFR_FKGL_PROGRESSION',
    name: 'CEFR/FKGL Progression',
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    metrics: { sections: sectionMetrics },
    diagnostics,
  };
}

export function evaluateGate6KeyBalance(artifact: Record<string, any>): PsychometricGateResult {
  const { domain, items } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];
  const positions: string[] = [];

  for (const q of items) {
    if (domain === 'grammar') {
      if (q.type === 'MULTIPLE_CHOICE' && Array.isArray(q.options)) {
        const idx = q.options.findIndex((o: string) => String(o).trim().toLowerCase() === String(q.key || '').trim().toLowerCase());
        if (idx >= 0) positions.push(String.fromCharCode(65 + idx));
      }
    } else if (/^(?:MULTIPLE_CHOICE_SINGLE|MULTIPLE_CHOICE_SINGLE_IMAGE|TRUE_FALSE_NOT_GIVEN|YES_NO_NOT_GIVEN)$/.test(String(q.type))) {
      const idx = (q.options ?? []).findIndex((o: any) => o.isCorrect === true);
      if (idx >= 0) positions.push(String.fromCharCode(65 + idx));
    }
  }

  let maxConsecutive = 0;
  let run = 0;
  let prev = '';
  const freq = new Map<string, number>();
  for (const p of positions) {
    run = p === prev ? run + 1 : 1;
    prev = p;
    if (run > maxConsecutive) maxConsecutive = run;
    freq.set(p, (freq.get(p) ?? 0) + 1);
  }
  const maxShare = positions.length > 0 ? Math.max(...freq.values()) / positions.length : 0;

  if (maxConsecutive > 2) {
    diagnostics.push({
      code: 'KEY_BALANCE_CONSECUTIVE_LIMIT',
      severity: 'CRITICAL',
      message: `${maxConsecutive} consecutive choice items share the same answer position (limit <= 2).`,
    });
  }
  if (positions.length >= 4 && maxShare > 0.45) {
    diagnostics.push({
      code: 'KEY_BALANCE_DOMINANT_POSITION',
      severity: 'CRITICAL',
      message: `Single answer position share ${(maxShare * 100).toFixed(1)}% exceeds 45% ceiling.`,
    });
  }

  return {
    id: 'GATE_6_KEY_BALANCE',
    name: 'Answer Key Balance',
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    metrics: { choiceCount: positions.length, positions, maxConsecutive, maxShare: Number(maxShare.toFixed(3)) },
    diagnostics,
  };
}

export function evaluateGate7FactualPlagiarismGuard(
  artifact: Record<string, any>,
  sourceTexts: string[] = []
): PsychometricGateResult {
  const { domain, sections } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];

  if (domain === 'grammar' || sections.length === 0) {
    return {
      id: 'GATE_7_FACTUAL_PLAGIARISM_GUARD',
      name: 'Factual Integrity & 8-Gram Plagiarism Guard',
      status: 'PASS',
      metrics: { domain, maxEightGramOverlap: 0, sourceCount: sourceTexts.length },
      diagnostics: [],
    };
  }

  const passageText = sections.map((s) => String(s.passageMd || '')).join(' ');
  const passageGrams = wordEightGrams(passageText);
  let maxOverlap = 0;

  for (let i = 0; i < sourceTexts.length; i++) {
    const srcGrams = wordEightGrams(sourceTexts[i]);
    if (passageGrams.size === 0 || srcGrams.size === 0) continue;
    let shared = 0;
    for (const g of passageGrams) {
      if (srcGrams.has(g)) shared++;
    }
    const overlap = shared / passageGrams.size;
    if (overlap > maxOverlap) maxOverlap = overlap;
  }

  if (maxOverlap >= 0.05) {
    diagnostics.push({
      code: 'PLAGIARISM_8GRAM_OVERLAP_EXCEEDED',
      severity: 'CRITICAL',
      message: `Passage 8-gram overlap ${(maxOverlap * 100).toFixed(2)}% meets or exceeds 5.0% limit.`,
    });
  }

  return {
    id: 'GATE_7_FACTUAL_PLAGIARISM_GUARD',
    name: 'Factual Integrity & 8-Gram Plagiarism Guard',
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    metrics: {
      passageEightGrams: passageGrams.size,
      sourceCount: sourceTexts.length,
      maxEightGramOverlap: Number(maxOverlap.toFixed(4)),
    },
    diagnostics,
  };
}

export function evaluateGate8PedagogicalHygiene(artifact: Record<string, any>): PsychometricGateResult {
  const { domain, items } = extractQuestions(artifact);
  const diagnostics: PsychometricGateResult['diagnostics'] = [];

  for (const q of items) {
    const prompt = String(q.promptMd || q.prompt || '');
    const explanation = String(q.explanationMd || q.explanation || '');
    const opts: string[] = domain === 'grammar'
      ? (Array.isArray(q.options) ? q.options.map(String) : [])
      : (Array.isArray(q.options) ? q.options.map((o: any) => String(o.contentMd || '')) : []);

    for (const opt of opts) {
      if (/^(?:all|none)\s+of\s+the\s+above$/i.test(opt.trim())) {
        diagnostics.push({
          code: 'HYGIENE_FORBIDDEN_META_OPTION',
          severity: 'CRITICAL',
          questionId: q.id,
          message: `Question ${q.id} uses disallowed meta-option "${opt}".`,
        });
      }
    }

    if (/\b(?:not|except)\b/.test(prompt) && !/\b(?:NOT|EXCEPT|Not Given)\b/.test(prompt)) {
      diagnostics.push({
        code: 'HYGIENE_UNEMPHASIZED_NEGATIVE_STEM',
        severity: 'MINOR',
        questionId: q.id,
        message: `Question ${q.id} uses lowercase negative cue in stem; prefer explicit emphasis.`,
      });
    }

    if (explanation.trim().length < 15) {
      diagnostics.push({
        code: 'HYGIENE_MISSING_EXPLANATION',
        severity: 'MAJOR',
        questionId: q.id,
        message: `Question ${q.id} lacks a substantive explanation (>= 15 chars).`,
      });
    }
  }

  const criticalOrMajor = diagnostics.some((d) => d.severity === 'CRITICAL' || d.severity === 'MAJOR');
  return {
    id: 'GATE_8_PEDAGOGICAL_HYGIENE',
    name: 'Pedagogical Hygiene',
    status: criticalOrMajor ? 'FAIL' : 'PASS',
    metrics: { checkedItems: items.length, issueCount: diagnostics.length },
    diagnostics,
  };
}

export function evaluateAllPsychometricGates(
  artifact: Record<string, any>,
  options: {
    authorModel?: string;
    solverModel?: string;
    blindMatchRate?: number;
    abstainedCount?: number;
    noPassageBlindAnswers?: Array<{ id: string; answer: string; abstained?: boolean }>;
    sourceTexts?: string[];
  } = {}
): PsychometricReport {
  const gates: PsychometricGateResult[] = [
    evaluateGate1PassageDependency(artifact, options.noPassageBlindAnswers),
    evaluateGate2CrossFamilyBlindSolver(options),
    evaluateGate3DistractorHomogeneity(artifact),
    evaluateGate4BloomDistribution(artifact),
    evaluateGate5CefrFkglProgression(artifact),
    evaluateGate6KeyBalance(artifact),
    evaluateGate7FactualPlagiarismGuard(artifact, options.sourceTexts ?? []),
    evaluateGate8PedagogicalHygiene(artifact),
  ];

  const hasFail = gates.some((g) => g.status === 'FAIL');
  const hasUnverified = gates.some((g) => g.status === 'UNVERIFIED');
  const overallStatus: GateStatus = hasFail ? 'FAIL' : hasUnverified ? 'UNVERIFIED' : 'PASS';
  const passedGates = gates.filter((g) => g.status === 'PASS').length;

  return {
    evaluator: 'langfens-psychometric-gates/v1',
    overallStatus,
    passedGates,
    totalGates: gates.length,
    gates,
  };
}

export function createPsychometricTools(): ToolDefinition<TSchema, Record<string, unknown>>[] {
  return [
    {
      name: 'evaluate_psychometric_gates',
      label: 'evaluate_psychometric_gates',
      description: 'Run all 8 deterministic psychometric gates (passage dependency, cross-family blind solver, distractor homogeneity, Bloom distribution, CEFR/FKGL progression, key balance, 8-gram plagiarism guard, pedagogical hygiene) on exam.json.',
      parameters: {
        type: 'object',
        properties: {
          file: { type: 'string', description: 'Relative path to exam artifact (default: exam.json).' },
          authorModel: { type: 'string' },
          solverModel: { type: 'string' },
          blindMatchRate: { type: 'number' },
          abstainedCount: { type: 'integer' },
          sourceTexts: { type: 'array', items: { type: 'string' } },
        },
        additionalProperties: false,
      } as unknown as TSchema,
      async execute(_id, params, _signal, _onUpdate, ctx) {
        const p = (params ?? {}) as {
          file?: string;
          authorModel?: string;
          solverModel?: string;
          blindMatchRate?: number;
          abstainedCount?: number;
          sourceTexts?: string[];
        };
        const filePath = resolve(ctx.cwd, p.file || 'exam.json');
        if (!existsSync(filePath)) {
          const fail = {
            evaluator: 'langfens-psychometric-gates/v1',
            overallStatus: 'FAIL',
            passedGates: 0,
            totalGates: 8,
            error: `File not found: ${filePath}`,
            gates: [],
          };
          return {
            content: [{ type: 'text' as const, text: JSON.stringify(fail) }],
            details: fail,
            structuredContent: fail as unknown as JsonValue,
            isError: true,
          };
        }
        const artifact = JSON.parse(readFileSync(filePath, 'utf8')) as Record<string, any>;
        const report = evaluateAllPsychometricGates(artifact, p);
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(report) }],
          details: report as unknown as Record<string, unknown>,
          structuredContent: report as unknown as JsonValue,
          isError: report.overallStatus === 'FAIL',
        };
      },
    },
  ];
}
