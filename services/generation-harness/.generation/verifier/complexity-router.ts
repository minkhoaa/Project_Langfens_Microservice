import type { ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import type { TSchema } from 'typebox';

export type ComplexityTier = 'SIMPLE' | 'STANDARD' | 'HIGH';
export type RecommendedArm = 'B+' | 'C';

export interface ComplexityRoutingDecision {
  tier: ComplexityTier;
  recommendedArm: RecommendedArm;
  maxRepairs: 2;
  requireCrossFamilyBlindSolver: boolean;
  requireFactChecker: boolean;
  reason: string;
}

export function routeGenerationComplexity(input: {
  domain: string;
  questionCount?: number;
  targetCEFR?: string;
  questionTypes?: string[];
}): ComplexityRoutingDecision {
  const domain = String(input.domain || 'reading').toLowerCase();
  const count = Number(input.questionCount ?? (domain === 'grammar' ? 10 : 13));
  const cefr = String(input.targetCEFR || 'B2').toUpperCase();
  const typeCount = new Set((input.questionTypes ?? []).map((t) => String(t).toUpperCase())).size;

  const isMultiSectionFull = count >= 30;
  const isAdvancedCefr = cefr.includes('C1') || cefr.includes('C2');
  const hasHighDiversity = typeCount >= 4;

  if (domain === 'grammar' && count <= 10 && !isAdvancedCefr && typeCount <= 2) {
    return {
      tier: 'SIMPLE',
      recommendedArm: 'B+',
      maxRepairs: 2,
      requireCrossFamilyBlindSolver: true,
      requireFactChecker: false,
      reason: 'Single-pass schema + deterministic validator + blind solver suffices for bounded B1/B2 grammar drills.',
    };
  }

  if (isMultiSectionFull || (domain === 'reading' && (isAdvancedCefr || hasHighDiversity))) {
    return {
      tier: 'HIGH',
      recommendedArm: 'C',
      maxRepairs: 2,
      requireCrossFamilyBlindSolver: true,
      requireFactChecker: domain === 'reading',
      reason: 'Full multi-agent DAG with independent semantic-checker, ielts-examiner, fact-checker, and cross-family blind solver.',
    };
  }

  return {
    tier: 'STANDARD',
    recommendedArm: 'C',
    maxRepairs: 2,
    requireCrossFamilyBlindSolver: true,
    requireFactChecker: domain === 'reading' || domain === 'listening',
    reason: 'Standard multi-agent DAG with bounded R<=2 RFC 6902 repair cap and 8 psychometric gates.',
  };
}

export function createComplexityRouterTool(): ToolDefinition<TSchema, Record<string, unknown>> {
  return {
    name: 'route_generation_complexity',
    label: 'route_generation_complexity',
    description: 'RQ2.2 Complexity Router: classify generation request into SIMPLE (Arm B+) or STANDARD/HIGH (Arm C DAG) with maxRepairs=2.',
    parameters: {
      type: 'object',
      properties: {
        domain: { type: 'string', enum: ['reading', 'grammar', 'listening', 'writing', 'speaking'] },
        questionCount: { type: 'integer', minimum: 1 },
        targetCEFR: { type: 'string' },
        questionTypes: { type: 'array', items: { type: 'string' } },
      },
      required: ['domain'],
      additionalProperties: false,
    } as unknown as TSchema,
    async execute(_id, params) {
      const decision = routeGenerationComplexity((params ?? {}) as {
        domain: string;
        questionCount?: number;
        targetCEFR?: string;
        questionTypes?: string[];
      });
      return {
        content: [{ type: 'text' as const, text: JSON.stringify(decision) }],
        details: decision as unknown as Record<string, unknown>,
        structuredContent: decision as unknown as JsonValue,
        isError: false,
      };
    },
  };
}
