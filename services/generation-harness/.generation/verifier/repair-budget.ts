import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import type { ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import type { TSchema } from 'typebox';

export const HARD_MAX_REPAIRS = 2;

export interface JsonPatchOp {
  op: 'add' | 'remove' | 'replace' | 'move' | 'copy' | 'test';
  path: string;
  value?: unknown;
  from?: string;
}

export interface RepairBudgetState {
  maxRepairs: number;
  roundsUsed: number;
  history: Array<{
    round: number;
    timestamp: string;
    opsCount: number;
    targetFile: string;
  }>;
}

const UNSAFE_SEGMENTS = new Set(['__proto__', 'constructor', 'prototype']);

function decodePointer(pointer: string): string[] {
  if (pointer === '') return [];
  if (!pointer.startsWith('/')) {
    throw new Error(`Invalid JSON Pointer '${pointer}': must start with '/'.`);
  }
  const segments = pointer.slice(1).split('/').map((s) => s.replaceAll('~1', '/').replaceAll('~0', '~'));
  for (const seg of segments) {
    if (UNSAFE_SEGMENTS.has(seg)) {
      throw new Error(`Forbidden JSON Pointer segment '${seg}'.`);
    }
  }
  return segments;
}

function getAt(doc: unknown, segments: string[]): unknown {
  let cur: unknown = doc;
  for (const seg of segments) {
    if (Array.isArray(cur)) {
      const idx = Number(seg);
      if (!Number.isInteger(idx) || idx < 0 || idx >= cur.length) {
        throw new Error(`Array index out of bounds at '${seg}'.`);
      }
      cur = cur[idx];
    } else if (cur && typeof cur === 'object') {
      if (!Object.hasOwn(cur, seg)) {
        throw new Error(`Missing property '${seg}'.`);
      }
      cur = (cur as Record<string, unknown>)[seg];
    } else {
      throw new Error(`Cannot traverse non-container at '${seg}'.`);
    }
  }
  return cur;
}

function setAt(doc: unknown, segments: string[], value: unknown, mode: 'add' | 'replace'): void {
  if (segments.length === 0) throw new Error('Root replacement is disallowed; patch targeted paths.');
  const parent = getAt(doc, segments.slice(0, -1));
  const key = segments[segments.length - 1];
  if (Array.isArray(parent)) {
    if (mode === 'add' && key === '-') {
      parent.push(structuredClone(value));
      return;
    }
    const idx = Number(key);
    if (!Number.isInteger(idx) || idx < 0 || (mode === 'add' ? idx > parent.length : idx >= parent.length)) {
      throw new Error(`Invalid array index '${key}' for ${mode}.`);
    }
    if (mode === 'add') parent.splice(idx, 0, structuredClone(value));
    else parent[idx] = structuredClone(value);
  } else if (parent && typeof parent === 'object') {
    const obj = parent as Record<string, unknown>;
    if (mode === 'replace' && !Object.hasOwn(obj, key)) {
      throw new Error(`Target property '${key}' does not exist for replace.`);
    }
    obj[key] = structuredClone(value);
  } else {
    throw new Error(`Parent is not a container for '${key}'.`);
  }
}

function removeAt(doc: unknown, segments: string[]): unknown {
  if (segments.length === 0) throw new Error('Cannot remove root document.');
  const parent = getAt(doc, segments.slice(0, -1));
  const key = segments[segments.length - 1];
  if (Array.isArray(parent)) {
    const idx = Number(key);
    if (!Number.isInteger(idx) || idx < 0 || idx >= parent.length) {
      throw new Error(`Array index out of bounds '${key}' for remove.`);
    }
    return parent.splice(idx, 1)[0];
  }
  if (parent && typeof parent === 'object') {
    const obj = parent as Record<string, unknown>;
    if (!Object.hasOwn(obj, key)) {
      throw new Error(`Missing property '${key}' for remove.`);
    }
    const old = obj[key];
    delete obj[key];
    return old;
  }
  throw new Error(`Parent is not a container for remove at '${key}'.`);
}

export function applyRfc6902Operations(document: unknown, operations: JsonPatchOp[]): unknown {
  if (!Array.isArray(operations) || operations.length === 0) {
    throw new Error('RFC 6902 patch requires a non-empty operations array.');
  }
  const doc = structuredClone(document);
  for (const op of operations) {
    const targetSegs = decodePointer(op.path);
    switch (op.op) {
      case 'add':
        setAt(doc, targetSegs, op.value, 'add');
        break;
      case 'replace':
        setAt(doc, targetSegs, op.value, 'replace');
        break;
      case 'remove':
        removeAt(doc, targetSegs);
        break;
      case 'move': {
        if (!op.from) throw new Error('move requires from pointer.');
        const val = removeAt(doc, decodePointer(op.from));
        setAt(doc, targetSegs, val, 'add');
        break;
      }
      case 'copy': {
        if (!op.from) throw new Error('copy requires from pointer.');
        const val = getAt(doc, decodePointer(op.from));
        setAt(doc, targetSegs, val, 'add');
        break;
      }
      case 'test': {
        const actual = getAt(doc, targetSegs);
        if (JSON.stringify(actual) !== JSON.stringify(op.value)) {
          throw new Error(`RFC 6902 test failed at '${op.path}'.`);
        }
        break;
      }
      default:
        throw new Error(`Unsupported RFC 6902 op '${String((op as { op?: unknown }).op)}'.`);
    }
  }
  return doc;
}

export function readRepairBudget(cwd: string): RepairBudgetState {
  const budgetPath = resolve(cwd, '.repair-budget.json');
  if (!existsSync(budgetPath)) {
    return { maxRepairs: HARD_MAX_REPAIRS, roundsUsed: 0, history: [] };
  }
  const parsed = JSON.parse(readFileSync(budgetPath, 'utf8')) as RepairBudgetState;
  return {
    maxRepairs: HARD_MAX_REPAIRS,
    roundsUsed: Math.max(0, Number(parsed.roundsUsed) || 0),
    history: Array.isArray(parsed.history) ? parsed.history : [],
  };
}

export function applyBoundedRfc6902Patch(
  cwd: string,
  targetFile: string,
  operations: JsonPatchOp[]
): { status: 'PASS' | 'FAIL'; code?: string; message: string; roundsUsed: number; remainingRounds: number } {
  const safeTarget = resolve(cwd, targetFile);
  if (!safeTarget.startsWith(resolve(cwd))) {
    return { status: 'FAIL', code: 'PATH_TRAVERSAL', message: 'Target file must stay inside workspace.', roundsUsed: 0, remainingRounds: HARD_MAX_REPAIRS };
  }
  const budget = readRepairBudget(cwd);
  if (budget.roundsUsed >= HARD_MAX_REPAIRS) {
    return {
      status: 'FAIL',
      code: 'REPAIR_BUDGET_EXCEEDED',
      message: `Hard repair cap (${HARD_MAX_REPAIRS}) reached; no further RFC 6902 patches permitted.`,
      roundsUsed: budget.roundsUsed,
      remainingRounds: 0,
    };
  }
  if (!existsSync(safeTarget)) {
    return {
      status: 'FAIL',
      code: 'TARGET_NOT_FOUND',
      message: `Target artifact '${targetFile}' not found.`,
      roundsUsed: budget.roundsUsed,
      remainingRounds: HARD_MAX_REPAIRS - budget.roundsUsed,
    };
  }
  const current = JSON.parse(readFileSync(safeTarget, 'utf8'));
  const patched = applyRfc6902Operations(current, operations);
  writeFileSync(safeTarget, JSON.stringify(patched, null, 2) + '\n', 'utf8');

  budget.roundsUsed += 1;
  budget.history.push({
    round: budget.roundsUsed,
    timestamp: new Date().toISOString(),
    opsCount: operations.length,
    targetFile,
  });
  writeFileSync(resolve(cwd, '.repair-budget.json'), JSON.stringify(budget, null, 2) + '\n', 'utf8');

  return {
    status: 'PASS',
    message: `Applied ${operations.length} RFC 6902 operation(s) in repair round ${budget.roundsUsed}/${HARD_MAX_REPAIRS}.`,
    roundsUsed: budget.roundsUsed,
    remainingRounds: HARD_MAX_REPAIRS - budget.roundsUsed,
  };
}

export function createRfc6902PatchTool(): ToolDefinition<TSchema, Record<string, unknown>> {
  return {
    name: 'apply_rfc6902_patch',
    label: 'apply_rfc6902_patch',
    description: `Apply bounded RFC 6902 JSON Patch operations to exam.json. Hard-capped at maxRepairs=${HARD_MAX_REPAIRS} rounds per workspace.`,
    parameters: {
      type: 'object',
      properties: {
        file: { type: 'string', description: 'Relative artifact path (default: exam.json).' },
        operations: {
          type: 'array',
          minItems: 1,
          maxItems: 64,
          items: {
            type: 'object',
            properties: {
              op: { type: 'string', enum: ['add', 'remove', 'replace', 'move', 'copy', 'test'] },
              path: { type: 'string', minLength: 1 },
              from: { type: 'string' },
              value: {},
            },
            required: ['op', 'path'],
            additionalProperties: false,
          },
        },
      },
      required: ['operations'],
      additionalProperties: false,
    } as unknown as TSchema,
    async execute(_id, params, _signal, _onUpdate, ctx) {
      const p = (params ?? {}) as { file?: string; operations: JsonPatchOp[] };
      const target = p.file || 'exam.json';
      try {
        const res = applyBoundedRfc6902Patch(ctx.cwd, target, p.operations);
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(res) }],
          details: res,
          structuredContent: res as unknown as JsonValue,
          isError: res.status !== 'PASS',
        };
      } catch (err) {
        const fail = {
          status: 'FAIL',
          code: 'RFC6902_PATCH_ERROR',
          message: (err as Error).message,
        };
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(fail) }],
          details: fail,
          structuredContent: fail as unknown as JsonValue,
          isError: true,
        };
      }
    },
  };
}
