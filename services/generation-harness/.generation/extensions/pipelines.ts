import type { ExtensionAPI, ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import type { TSchema } from 'typebox';
import { buildListeningExamImportPayload } from '../pipelines/listening.ts';
import { buildWritingImportPayload, type ChartDataSpec, type WritingModelAnswer } from '../pipelines/writing.ts';
import { buildSpeakingImportPayload, type SpeakingGenerationInput } from '../pipelines/speaking.ts';

export function createPipelineTools(): ToolDefinition<TSchema, Record<string, unknown>>[] {
  return [
    {
      name: 'generate_listening_pipeline',
      label: 'generate_listening_pipeline',
      description: 'Synthesize Listening audio (TTS / offline deterministic WAV), verify transcript WER via Whisper ASR hook, and emit exam-service compatible Listening import JSON.',
      parameters: {
        type: 'object',
        properties: {
          title: { type: 'string' },
          level: { type: 'string' },
          sections: { type: 'array', minItems: 1 },
        },
        required: ['title', 'sections'],
        additionalProperties: true,
      } as unknown as TSchema,
      async execute(_id, params, _signal, _onUpdate, ctx) {
        const res = await buildListeningExamImportPayload(ctx.cwd, params as any);
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(res) }],
          details: res as unknown as Record<string, unknown>,
          structuredContent: res as unknown as JsonValue,
          isError: res.verification.overallStatus !== 'PASS',
        };
      },
    },
    {
      name: 'generate_writing_pipeline',
      label: 'generate_writing_pipeline',
      description: 'Verify Writing ChartDataSpecJson arithmetic consistency and Band 5/7/8+ monotonicity, and emit writing-service compatible import payload.',
      parameters: {
        type: 'object',
        properties: {
          title: { type: 'string' },
          slug: { type: 'string' },
          taskType: { type: 'string', enum: ['TASK_1', 'TASK_2'] },
          level: { type: 'string' },
          promptMd: { type: 'string' },
          chartDataSpec: { type: 'object', additionalProperties: true },
          modelAnswers: { type: 'array', minItems: 2 },
        },
        required: ['title', 'taskType', 'promptMd', 'modelAnswers'],
        additionalProperties: false,
      } as unknown as TSchema,
      async execute(_id, params) {
        const p = params as {
          title: string;
          slug?: string;
          taskType: 'TASK_1' | 'TASK_2';
          level?: string;
          promptMd: string;
          chartDataSpec?: ChartDataSpec;
          modelAnswers: WritingModelAnswer[];
        };
        const res = buildWritingImportPayload(p);
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(res) }],
          details: res as unknown as Record<string, unknown>,
          structuredContent: res as unknown as JsonValue,
          isError: res.verification.overallStatus !== 'PASS',
        };
      },
    },
    {
      name: 'generate_speaking_pipeline',
      label: 'generate_speaking_pipeline',
      description: 'Validate IELTS Speaking Part 1-3 structure/cue-card timing and emit speaking-service compatible import payload.',
      parameters: {
        type: 'object',
        properties: {
          title: { type: 'string' },
          slug: { type: 'string' },
          level: { type: 'string' },
          theme: { type: 'string' },
          part1Questions: { type: 'array', items: { type: 'string' } },
          part2CueCard: { type: 'object', additionalProperties: true },
          part3Questions: { type: 'array', items: { type: 'string' } },
        },
        required: ['title', 'theme', 'part1Questions', 'part2CueCard', 'part3Questions'],
        additionalProperties: false,
      } as unknown as TSchema,
      async execute(_id, params) {
        const res = buildSpeakingImportPayload(params as SpeakingGenerationInput);
        return {
          content: [{ type: 'text' as const, text: JSON.stringify(res) }],
          details: res as unknown as Record<string, unknown>,
          structuredContent: res as unknown as JsonValue,
          isError: res.verification.overallStatus !== 'PASS',
        };
      },
    },
  ];
}

export default function pipelines(api: ExtensionAPI): void {
  for (const tool of createPipelineTools()) api.registerTool(tool);
}
