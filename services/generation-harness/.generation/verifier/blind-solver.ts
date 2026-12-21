import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import type { ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import type { TSchema } from 'typebox';

const PRIVATE_READING_KEYS = new Set([
  'isCorrect', 'explanationMd', 'blankAcceptTexts', 'blankAcceptRegex',
  'shortAnswerAcceptTexts', 'shortAnswerAcceptRegex', 'matchPairs',
  'orderCorrects', 'modelAnswers', 'evidence', 'reviews',
]);

function sha256(content: string): string {
  return createHash('sha256').update(content, 'utf8').digest('hex');
}

export function stripReadingKeys(exam: Record<string, unknown>, includePassage = true): Record<string, unknown> {
  const copy = structuredClone(exam) as Record<string, any>;
  if (Array.isArray(copy.sections)) {
    for (const sec of copy.sections) {
      if (!sec || typeof sec !== 'object') continue;
      delete sec.transcriptMd;
      if (!includePassage) {
        delete sec.passageMd;
      }
      const stripQ = (q: Record<string, any>) => {
        if (!q || typeof q !== 'object') return;
        for (const k of PRIVATE_READING_KEYS) delete q[k];
        if (Array.isArray(q.options)) {
          for (const o of q.options) {
            if (o && typeof o === 'object') delete o.isCorrect;
          }
        }
      };
      for (const g of sec.questionGroups ?? []) {
        for (const q of g.questions ?? []) stripQ(q);
      }
      for (const q of sec.questions ?? []) stripQ(q);
    }
  }
  return copy;
}

export function stripGrammarKeys(artifact: Record<string, unknown>): Record<string, unknown> {
  const copy = structuredClone(artifact) as Record<string, any>;
  delete copy.evidence;
  delete copy.kcTag;
  if (Array.isArray(copy.items)) {
    copy.items = copy.items.map((item: Record<string, any>) => {
      const clean: Record<string, unknown> = {
        id: item.id,
        type: item.type,
        prompt: item.prompt,
      };
      if (Array.isArray(item.options)) clean.options = item.options;
      return clean;
    });
  }
  return copy;
}

export interface BlindWorkspaceInfo {
  domain: 'reading' | 'grammar';
  isolatedDir: string;
  publicPath: string;
  noPassagePath?: string;
  passagePath?: string;
  publicSha256: string;
  zeroKeys: true;
  zeroBash: true;
}

export function prepareBlindWorkspace(options: {
  cwd: string;
  domain: 'reading' | 'grammar';
  artifactFile?: string;
  outDir?: string;
}): BlindWorkspaceInfo {
  const artifactPath = resolve(options.cwd, options.artifactFile || 'exam.json');
  if (!existsSync(artifactPath)) {
    throw new Error(`Artifact not found: ${artifactPath}`);
  }
  const artifact = JSON.parse(readFileSync(artifactPath, 'utf8')) as Record<string, unknown>;
  const isolatedDir = options.outDir
    ? resolve(options.cwd, options.outDir)
    : mkdtempSync(join(tmpdir(), `langfens-blind-${options.domain}-`));
  mkdirSync(isolatedDir, { recursive: true, mode: 0o700 });

  if (options.domain === 'grammar') {
    const clean = stripGrammarKeys(artifact);
    const json = JSON.stringify(clean, null, 2) + '\n';
    const publicPath = join(isolatedDir, 'public-items.json');
    writeFileSync(publicPath, json, { mode: 0o600 });
    return {
      domain: 'grammar',
      isolatedDir,
      publicPath,
      publicSha256: sha256(json),
      zeroKeys: true,
      zeroBash: true,
    };
  }

  const publicExam = stripReadingKeys(artifact, true);
  const noPassageExam = stripReadingKeys(artifact, false);
  const publicJson = JSON.stringify(publicExam, null, 2) + '\n';
  const noPassageJson = JSON.stringify(noPassageExam, null, 2) + '\n';
  const publicPath = join(isolatedDir, 'public-exam.json');
  const noPassagePath = join(isolatedDir, 'no-passage-exam.json');
  writeFileSync(publicPath, publicJson, { mode: 0o600 });
  writeFileSync(noPassagePath, noPassageJson, { mode: 0o600 });

  const passages = Array.isArray(artifact.sections)
    ? artifact.sections.map((s: any) => String(s?.passageMd || '')).filter(Boolean).join('\n\n---\n\n')
    : '';
  const passagePath = join(isolatedDir, 'passage.md');
  writeFileSync(passagePath, passages, { mode: 0o600 });

  return {
    domain: 'reading',
    isolatedDir,
    publicPath,
    noPassagePath,
    passagePath,
    publicSha256: sha256(publicJson),
    zeroKeys: true,
    zeroBash: true,
  };
}

export interface BlindAnswerEntry {
  id: string;
  answer: string;
  abstained?: boolean;
}

export function evaluateBlindAnswers(options: {
  cwd: string;
  domain: 'reading' | 'grammar';
  artifactFile?: string;
  answers: BlindAnswerEntry[];
}) {
  const artifactPath = resolve(options.cwd, options.artifactFile || 'exam.json');
  const artifact = JSON.parse(readFileSync(artifactPath, 'utf8')) as Record<string, any>;
  const byId = new Map((options.answers || []).map((a) => [String(a.id), a]));
  const norm = (v: unknown) => String(v ?? '').trim().toLowerCase().replace(/\s+/g, ' ');

  if (options.domain === 'grammar') {
    const items = Array.isArray(artifact.items) ? artifact.items : [];
    const results = items.map((item: any) => {
      const entry = byId.get(String(item.id));
      const ans = entry?.answer ?? '';
      const abstained = Boolean(entry?.abstained) || norm(ans) === 'abstain';
      const accepted = [item.key, ...(item.acceptableAlternatives ?? [])].map(norm).filter(Boolean);
      const matched = !abstained && accepted.includes(norm(ans));
      return { id: item.id, matched, abstained, blindAnswer: ans };
    });
    const matchedCount = results.filter((r: any) => r.matched).length;
    const abstainedCount = results.filter((r: any) => r.abstained).length;
    return {
      status: matchedCount === items.length && abstainedCount === 0 ? 'PASS' : 'FAIL',
      total: items.length,
      matchedCount,
      abstainedCount,
      matchRate: items.length ? matchedCount / items.length : 0,
      results,
    };
  }

  const questions: any[] = [];
  for (const s of artifact.sections ?? []) {
    for (const g of s.questionGroups ?? []) {
      for (const q of g.questions ?? []) questions.push(q);
    }
  }
  const results = questions.map((q) => {
    const entry = byId.get(String(q.id));
    const ans = entry?.answer ?? '';
    const abstained = Boolean(entry?.abstained) || norm(ans) === 'abstain';
    let matched = false;
    if (!abstained && ans) {
      if (Array.isArray(q.options) && q.options.some((o: any) => o.isCorrect === true)) {
        const correctOpts = q.options.filter((o: any) => o.isCorrect === true).map((o: any) => norm(o.contentMd));
        matched = correctOpts.includes(norm(ans));
      } else if (q.blankAcceptTexts) {
        const firstKey = Object.keys(q.blankAcceptTexts)[0];
        const accepted = (q.blankAcceptTexts[firstKey] ?? []).map(norm);
        matched = accepted.includes(norm(ans));
      } else if (Array.isArray(q.shortAnswerAcceptTexts)) {
        matched = q.shortAnswerAcceptTexts.map(norm).includes(norm(ans));
      }
    }
    return { id: q.id, idx: q.idx, matched, abstained, blindAnswer: ans };
  });
  const matchedCount = results.filter((r) => r.matched).length;
  const abstainedCount = results.filter((r) => r.abstained).length;
  return {
    status: matchedCount === questions.length && abstainedCount === 0 ? 'PASS' : 'FAIL',
    total: questions.length,
    matchedCount,
    abstainedCount,
    matchRate: questions.length ? matchedCount / questions.length : 0,
    results,
  };
}

export function createBlindSolverTools(defaultDomain: 'reading' | 'grammar'): ToolDefinition<TSchema, Record<string, unknown>>[] {
  return [
    {
      name: 'prepare_blind_workspace',
      label: 'prepare_blind_workspace',
      description: 'Create an OS-isolated 0700 directory containing only key-stripped public items (and no-passage ablation file for Reading) with zero bash and zero answer keys.',
      parameters: {
        type: 'object',
        properties: {
          domain: { type: 'string', enum: ['reading', 'grammar'] },
          artifactFile: { type: 'string' },
        },
        additionalProperties: false,
      } as unknown as TSchema,
      async execute(_id, params, _signal, _onUpdate, ctx) {
        const p = (params ?? {}) as { domain?: 'reading' | 'grammar'; artifactFile?: string };
        const info = prepareBlindWorkspace({
          cwd: ctx.cwd,
          domain: p.domain ?? defaultDomain,
          artifactFile: p.artifactFile,
        });
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(info) }],
          details: info as unknown as Record<string, unknown>,
          structuredContent: info as unknown as JsonValue,
          isError: false,
        };
      },
    },
    {
      name: 'evaluate_blind_answers',
      label: 'evaluate_blind_answers',
      description: 'Compare blind solver answers (supporting ABSTAIN) against the private artifact keys.',
      parameters: {
        type: 'object',
        properties: {
          domain: { type: 'string', enum: ['reading', 'grammar'] },
          artifactFile: { type: 'string' },
          answers: {
            type: 'array',
            items: {
              type: 'object',
              properties: {
                id: { type: 'string' },
                answer: { type: 'string' },
                abstained: { type: 'boolean' },
              },
              required: ['id', 'answer'],
              additionalProperties: false,
            },
          },
        },
        required: ['answers'],
        additionalProperties: false,
      } as unknown as TSchema,
      async execute(_id, params, _signal, _onUpdate, ctx) {
        const p = (params ?? {}) as { domain?: 'reading' | 'grammar'; artifactFile?: string; answers: BlindAnswerEntry[] };
        const res = evaluateBlindAnswers({
          cwd: ctx.cwd,
          domain: p.domain ?? defaultDomain,
          artifactFile: p.artifactFile,
          answers: p.answers,
        });
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(res) }],
          details: res as unknown as Record<string, unknown>,
          structuredContent: res as unknown as JsonValue,
          isError: false,
        };
      },
    },
  ];
}
