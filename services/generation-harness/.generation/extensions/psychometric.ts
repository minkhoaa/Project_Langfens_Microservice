import type { ExtensionAPI } from 'generation-harness-core';
import { createBlindSolverTools } from '../verifier/blind-solver.ts';
import { createRfc6902PatchTool } from '../verifier/repair-budget.ts';
import { createPsychometricTools } from '../verifier/psychometric-gates.ts';
import { createComplexityRouterTool } from '../verifier/complexity-router.ts';

export default function psychometric(api: ExtensionAPI): void {
  for (const tool of [
    ...createBlindSolverTools('reading'),
    createRfc6902PatchTool(),
    ...createPsychometricTools(),
    createComplexityRouterTool(),
  ]) {
    api.registerTool(tool);
  }
}
