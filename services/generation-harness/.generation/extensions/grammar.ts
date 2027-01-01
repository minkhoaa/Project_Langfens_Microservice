import type { ExtensionAPI, ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Compile } from 'typebox/compile';
import type { TSchema } from 'typebox';
import { evaluateGrammarArtifact } from '../grammar/evaluator.ts';
import { createBlindSolverTools } from '../verifier/blind-solver.ts';
import { createRfc6902PatchTool } from '../verifier/repair-budget.ts';
import { createPsychometricTools } from '../verifier/psychometric-gates.ts';
import { createComplexityRouterTool } from '../verifier/complexity-router.ts';

type RecordObj = Record<string, unknown>;

const schemaPath = fileURLToPath(new URL('../grammar/contracts/grammar-types.v1.schema.json', import.meta.url));
let compiledSchema: ReturnType<typeof Compile> | null = null;
function getCompiledSchema() {
  if (!compiledSchema) {
    const rawSchema = JSON.parse(readFileSync(schemaPath, 'utf8'));
    compiledSchema = Compile(rawSchema as TSchema);
  }
  return compiledSchema;
}

const text = { type: 'string', minLength: 1, pattern: '\\S' };
const parallel = {
  if: { properties: { workflow: { const: 'parallel' } }, required: ['workflow'] },
  then: {
    properties: {
      args: {
        type: 'object',
        properties: {
          tasks: {
            type: 'array',
            minItems: 1,
            maxItems: 64,
            description: 'parallel: [{agent,task},...], never {item:[...]}. Controls belong in top-level options.',
            items: {
              type: 'object',
              properties: { agent: text, task: text, cwd: text, model: text },
              required: ['agent', 'task'],
              additionalProperties: false,
            },
          },
        },
        required: ['tasks'],
      },
    },
    required: ['args'],
  },
};

function parallelShape(schema: RecordObj): RecordObj {
  const props = schema.properties as RecordObj | undefined;
  if (!props?.workflow || !props?.args) return schema;
  const allOf = (schema.allOf as unknown[] | undefined) ?? [];
  return allOf.some((s) => JSON.stringify(s) === JSON.stringify(parallel))
    ? schema
    : { ...schema, allOf: [...allOf, parallel] };
}

function validateGrammarInput(cwd: string, artifactArg: unknown) {
  let target: unknown = artifactArg;
  if (artifactArg && typeof artifactArg === 'object' && !Array.isArray(artifactArg) && typeof (artifactArg as RecordObj).file === 'string') {
    const filePath = resolve(cwd, String((artifactArg as RecordObj).file));
    if (!existsSync(filePath)) {
      return {
        status: 'FAIL' as const,
        contractVersion: 'grammar-types.v1',
        checks: [{ id: 'FILE_EXISTS', status: 'FAIL', message: `File not found: ${filePath}` }],
        diagnostics: [{ code: 'FILE_NOT_FOUND', severity: 'CRITICAL', message: `Artifact file not found: ${filePath}` }],
        data: null,
      };
    }
    try {
      target = JSON.parse(readFileSync(filePath, 'utf8'));
    } catch (err) {
      return {
        status: 'FAIL' as const,
        contractVersion: 'grammar-types.v1',
        checks: [{ id: 'JSON_PARSE', status: 'FAIL', message: (err as Error).message }],
        diagnostics: [{ code: 'INVALID_JSON', severity: 'CRITICAL', message: (err as Error).message }],
        data: null,
      };
    }
  }

  const schemaErrors = [...getCompiledSchema().Errors(target)].map((err) => ({
    code: 'SCHEMA_VIOLATION',
    severity: 'CRITICAL' as const,
    path: err.instancePath || '/',
    message: err.message,
  }));

  const evaluation = evaluateGrammarArtifact(target as RecordObj, 10, { strictImport: true });
  const diagnostics = [...schemaErrors, ...evaluation.flaws];
  const status = schemaErrors.length === 0 && evaluation.verdict === 'PASS' ? ('PASS' as const) : ('FAIL' as const);

  return {
    status,
    contractVersion: 'grammar-types.v1',
    checks: [
      { id: 'GRAMMAR_SCHEMA', status: schemaErrors.length === 0 ? 'PASS' : 'FAIL', message: `${schemaErrors.length} schema error(s)` },
      { id: 'GRAMMAR_RUBRIC', status: evaluation.verdict, message: `Score ${evaluation.score}/100, ${evaluation.flaws.length} flaw(s)` },
    ],
    diagnostics,
    data: evaluation,
  };
}

const validateGrammarTool: ToolDefinition<TSchema, RecordObj> = {
  name: 'validate_grammar',
  label: 'validate_grammar',
  description: 'Validate a Grammar exercise artifact against grammar-types.v1.schema.json and the objective Grammar rubric. Pass {artifact: {file: "exam.json"}} or an inline object.',
  parameters: {
    type: 'object',
    properties: {
      artifact: {
        anyOf: [
          {
            type: 'object',
            properties: { file: { type: 'string', minLength: 1 } },
            required: ['file'],
            additionalProperties: false,
          },
          { type: 'object', additionalProperties: true },
        ],
        description: 'Saved file reference {file: "exam.json"} or inline Grammar artifact object.',
      },
    },
    required: ['artifact'],
    additionalProperties: false,
  } as unknown as TSchema,
  async execute(_toolCallId, params, _signal, _onUpdate, ctx) {
    const result = validateGrammarInput(ctx.cwd, (params as RecordObj).artifact);
    return {
      content: [{ type: 'text' as const, text: JSON.stringify(result) }],
      details: result,
      structuredContent: result as unknown as JsonValue,
      isError: result.status !== 'PASS',
    };
  },
};

export default function grammar(api: ExtensionAPI): void {
  api.registerTool(validateGrammarTool);
  for (const tool of [
    ...createBlindSolverTools('grammar'),
    createRfc6902PatchTool(),
    ...createPsychometricTools(),
    createComplexityRouterTool(),
  ]) api.registerTool(tool);

  api.on?.('agent_before_settle', (_event, ctx) => {
    const examPath = resolve(ctx.cwd, 'exam.json');
    if (!existsSync(examPath)) {
      return {
        entries: [{
          type: 'custom_message' as const,
          customType: 'grammar-completion',
          content: 'Grammar completion: FAIL (exam.json missing).',
          display: true,
          details: { status: 'FAIL', reason: 'MISSING_ARTIFACT' },
        }],
      };
    }
    const result = validateGrammarInput(ctx.cwd, { file: 'exam.json' });
    return {
      entries: [{
        type: 'custom_message' as const,
        customType: 'grammar-completion',
        content: `Grammar completion: ${result.status}. score=${result.data?.score ?? 0}. diagnostics=${result.diagnostics.length}.`,
        display: true,
        details: result,
      }],
    };
  });

  api.on?.('context_with_system', (event) => ({
    messages: event.messages.map((message) => {
      if (message.role !== 'system' || !message.toolsAdded) return message;
      return {
        ...message,
        toolsAdded: message.toolsAdded.map((tool) =>
          tool.name === 'subagent'
            ? { ...tool, parameters: parallelShape(tool.parameters as RecordObj) }
            : tool
        ),
      };
    }),
  }));

  api.on?.('before_provider_request', (event) => {
    const payload = event.payload as RecordObj | null;
    if (!Array.isArray(payload?.tools)) return;
    return {
      ...payload,
      tools: payload.tools.map((tool: RecordObj) =>
        tool.name === 'subagent' && tool.input_schema
          ? { ...tool, input_schema: parallelShape(tool.input_schema as RecordObj) }
          : tool
      ),
    };
  });
}
