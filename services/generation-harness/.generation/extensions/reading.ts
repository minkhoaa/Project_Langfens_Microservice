import type { ExtensionAPI } from 'generation-harness-core';
import type { CanonicalRecord } from '../reading/types.ts';
import { createReadingTools } from '../reading/tools.ts';
import { createCreationTools } from '../reading/creation.ts';
import { evaluateRuntimeCompletion } from '../reading/provenance.ts';

const text = { type: 'string', minLength: 1, pattern: '\\S' };
const parallel = {
  if: { properties: { workflow: { const: 'parallel' } }, required: ['workflow'] },
  then: { properties: { args: { type: 'object', properties: {
    tasks: { type: 'array', minItems: 1, maxItems: 64,
      description: 'parallel: [{agent,task},...], never {item:[...]}. Controls belong in top-level options.',
      items: { type: 'object', properties: { agent: text, task: text, cwd: text, model: text },
        required: ['agent', 'task'], additionalProperties: false } },
  }, required: ['tasks'] } }, required: ['args'] },
};
function parallelShape(schema: CanonicalRecord): CanonicalRecord {
  if (!schema.properties?.workflow || !schema.properties?.args) return schema;
  const allOf = schema.allOf ?? [];
  return allOf.some((s: unknown) => JSON.stringify(s) === JSON.stringify(parallel)) ? schema : { ...schema, allOf: [...allOf, parallel] };
}

export default function reading(api: ExtensionAPI): void {
  for (const tool of [...createReadingTools(), ...createCreationTools()]) api.registerTool(tool);
  // Settlement is a native actionable boundary: persist a visible authoritative verdict,
  // even if the model skips validate_exam or claims PASS. Never trigger another inference.
  api.on?.('agent_before_settle', (_event, ctx) => {
    const gate = evaluateRuntimeCompletion(ctx.cwd);
    return { entries: [{ type: 'custom_message' as const, customType: 'reading-completion',
      content: `Reading completion: ${gate.overallStatus === 'FAIL' ? 'BLOCKED (FAIL)' : gate.overallStatus}. publicationReady=false. ${JSON.stringify(gate.axes)}`,
      display: true, details: gate }] };
  });
  // Public declaration projection only. Preserve native schemas/execution and arbitrary raw-script
  // or other named-resource args; constrain tasks only when workflow is exactly "parallel".
  api.on?.('context_with_system', event => ({ messages: event.messages.map(message => {
    if (message.role !== 'system' || !message.toolsAdded) return message;
    return { ...message, toolsAdded: message.toolsAdded.map(tool => tool.name === 'subagent'
      ? { ...tool, parameters: parallelShape(tool.parameters as CanonicalRecord) } : tool) };
  }) }));
  // The non-strict Anthropic adapter transmits only root properties/required. Restore this
  // conditional at the supported payload boundary, not by changing Core/AI or repairing inputs.
  api.on?.('before_provider_request', event => {
    const payload = event.payload as CanonicalRecord | null;
    if (!Array.isArray(payload?.tools)) return;
    return { ...payload, tools: payload.tools.map((tool: CanonicalRecord) =>
      tool.name === 'subagent' && tool.input_schema
        ? { ...tool, input_schema: parallelShape(tool.input_schema) } : tool) };
  });
}
