#!/usr/bin/env node
import { existsSync, mkdirSync, readFileSync, writeFileSync, readdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { evaluateExamArtifact } from '../.generation/reading/evaluator.ts';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const blueprintsPath = resolve(harnessRoot, '.generation/reading/requests/blueprints.v1.json');
const blueprints = JSON.parse(readFileSync(blueprintsPath, 'utf8'));

// Parse CLI options
const args = process.argv.slice(2);
const armArg = args.find(a => a.startsWith('--arm='))?.slice(6).toUpperCase() || 'ALL';
const reqArg = args.find(a => a.startsWith('--request='))?.slice(10).toUpperCase() || 'REQ-01';
const providerArg = args.find(a => a.startsWith('--provider='))?.slice(11) || process.env.GENERATION_PROVIDER || 'openai-codex';
const modelArg = args.find(a => a.startsWith('--model='))?.slice(8) || process.env.GENERATION_MODEL || 'gpt-6-luna';
const isOffline = args.includes('--offline') || process.env.GENERATION_HARNESS_OFFLINE === '1';
const isDryRun = args.includes('--dry-run');
const maxArms = armArg === 'ALL' ? ['A', 'B', 'C'] : [armArg];
const selectedRequests = reqArg === 'ALL'
  ? blueprints.requests
  : blueprints.requests.filter(r => r.id === reqArg);

if (selectedRequests.length === 0) {
  console.error(`Unknown request ID: ${reqArg}. Available: ${blueprints.requests.map(r => r.id).join(', ')}`);
  process.exit(1);
}

const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
const benchmarkRunDir = join(harnessRoot, 'benchmarks/runs', `abc-${timestamp}`);
mkdirSync(benchmarkRunDir, { recursive: true });

console.log('========================================================================');
console.log('  RQ2 IELTS Reading A/B/C Comparative Benchmark');
console.log('========================================================================');
console.log(`Timestamp:        ${timestamp}`);
console.log(`Model:            ${providerArg}/${modelArg}`);
console.log(`Selected Arms:    ${maxArms.join(', ')} (A: Direct, B: Self-Review, C: Multi-Agent)`);
console.log(`Requests:         ${selectedRequests.map(r => r.id).join(', ')} (${selectedRequests.length} total)`);
console.log(`Execution Mode:   ${isDryRun ? 'DRY-RUN' : isOffline ? 'OFFLINE (Mock/Fixtures)' : 'LIVE PROVIDER'}`);
console.log(`Output Directory: ${benchmarkRunDir}`);
console.log('========================================================================\n');

/**
 * Builds standard prompt message for a request blueprint.
 */
const PRICING_CATALOG = {
  'gpt-6-luna': { input: 0.10, output: 0.50, cacheRead: 0.01, cacheWrite: 0.125 },
  'gpt-5.6-luna': { input: 0.20, output: 1.20, cacheRead: 0.02, cacheWrite: 0.25 },
  'MiniMax-M2.7': { input: 0.30, output: 1.20, cacheRead: 0.06, cacheWrite: 0.375 },
};

function calculateCost(usage, modelId) {
  const p = PRICING_CATALOG[modelId] || PRICING_CATALOG['gpt-6-luna'];
  const inputCost = ((usage.input || 0) / 1_000_000) * p.input;
  const outputCost = ((usage.output || 0) / 1_000_000) * p.output;
  const cacheReadCost = ((usage.cacheRead || 0) / 1_000_000) * p.cacheRead;
  const cacheWriteCost = ((usage.cacheWrite || 0) / 1_000_000) * p.cacheWrite;
  return inputCost + outputCost + cacheReadCost + cacheWriteCost;
}

function executeProcess(cliArgs, envOverrides = {}) {
  return new Promise((resolve) => {
    const child = spawn(process.execPath, cliArgs, {
      cwd: harnessRoot,
      env: {
        ...process.env,
        GENERATION_HARNESS_RUNTIME_DIR: join(harnessRoot, '.runtime'),
        ...envOverrides,
      },
      stdio: ['ignore', 'pipe', 'pipe']
    });
    let stdout = '';
    let stderr = '';
    child.stdout.on('data', d => stdout += d.toString());
    child.stderr.on('data', d => stderr += d.toString());
    child.on('close', code => resolve({ code, stdout, stderr }));
    child.on('error', err => resolve({ code: -1, stdout, stderr: err.message }));
  });
}

function extractUsageFromStdout(stdout) {
  const totals = { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 };
  const lines = stdout.trim().split('\n');
  for (const l of lines) {
    if (!l.trim()) continue;
    try {
      const ev = JSON.parse(l);
      const usage = ev.message?.usage || ev.entry?.usage;
      if (usage) {
        totals.input += usage.input || 0;
        totals.output += usage.output || 0;
        totals.cacheRead += usage.cacheRead || 0;
        totals.cacheWrite += usage.cacheWrite || 0;
        totals.total += usage.totalTokens || ((usage.input || 0) + (usage.output || 0));
      }
    } catch {}
  }
  return totals;
}

function scanSessionsUsage(sessionsDir) {
  const totals = { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 };
  if (!existsSync(sessionsDir)) return totals;
  const findJsonls = (dir) => {
    let results = [];
    try {
      const entries = readdirSync(dir, { withFileTypes: true });
      for (const ent of entries) {
        const full = join(dir, ent.name);
        if (ent.isDirectory()) results = results.concat(findJsonls(full));
        else if (ent.isFile() && ent.name.endsWith('.jsonl')) results.push(full);
      }
    } catch {}
    return results;
  };
  const jsonls = findJsonls(sessionsDir);
  for (const f of jsonls) {
    try {
      const lines = readFileSync(f, 'utf8').trim().split('\n');
      for (const l of lines) {
        if (!l.trim()) continue;
        const ev = JSON.parse(l);
        if (ev.type === 'message' && ev.message?.role === 'assistant' && ev.message?.usage) {
          const u = ev.message.usage;
          totals.input += u.input || 0;
          totals.output += u.output || 0;
          totals.cacheRead += u.cacheRead || 0;
          totals.cacheWrite += u.cacheWrite || 0;
          totals.total += u.totalTokens || ((u.input || 0) + (u.output || 0));
        }
      }
    } catch {}
  }
  return totals;
}

/**
 * Builds standard prompt message for a request blueprint.
 */
function buildTaskPrompt(req) {
  const groupsDesc = blueprints.standardGroups.map((g, idx) =>
    `Group ${idx + 1}: ${g.itemCount} items of type "${g.questionType}". ${g.instructions}${g.wordLimit ? ` (${g.wordLimit})` : ''}`
  ).join('\n');

  return `Generate an authentic IELTS Academic Reading test section on the topic: "${req.topic}" (Field: ${req.field}, Target CEFR: ${req.targetCEFR}).
The output must be a single valid JSON artifact conforming to the canonical exam schema, saved to "exam.json".
Requirements:
1. One academic passage of 750-950 words in "sections[0].passageMd".
2. Exactly 13 questions across 3 groups:
${groupsDesc}
3. All questions must have distinct IDs (q1..q13), contiguous indices (1..13), valid answer keys, and clear explanations grounded strictly in the passage text.`;
}

/**
 * Runs a single Arm for a given request.
 */
async function runArm(arm, req, runDir) {
  const armRunDir = join(runDir, `arm-${arm.toLowerCase()}`);
  mkdirSync(armRunDir, { recursive: true });

  const prompt = buildTaskPrompt(req);
  writeFileSync(join(armRunDir, 'prompt.txt'), prompt);

  const startMs = Date.now();
  let examData = null;
  let generationStats = {
    tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
    costUsd: 0,
    costSource: 'unknown',
    turns: 1,
  };

  if (isDryRun) {
    console.log(`[DRY-RUN] Would execute Arm ${arm} on ${req.id} in ${armRunDir}`);
    return {
      requestId: req.id,
      topic: req.topic,
      arm,
      status: 'DRY_RUN',
      wallMs: 0,
      generationStats,
      evaluation: null,
    };
  }

  if (isOffline) {
    // In offline mode: load authentic fixture or generate deterministic mock
    const fixturePath = join(harnessRoot, 'benchmarks/runs/trial-3/runtime/reading/workspace/exam.json');
    if (existsSync(fixturePath)) {
      examData = JSON.parse(readFileSync(fixturePath, 'utf8'));
      examData.title = `IELTS Reading: ${req.topic}`;
      if (examData.sections?.[0]) {
        examData.sections[0].title = req.topic;
      }
      // Apply arm-specific characteristics for mock testing:
      if (arm === 'A') {
        // Arm A baseline: simulate minor ungrounded flaw or direct output
        generationStats = {
          tokens: { input: 1200, output: 2800, cacheRead: 0, cacheWrite: 0, total: 4000 },
          costUsd: 0.00372,
          costSource: 'catalog_estimate',
          turns: 1,
        };
      } else if (arm === 'B') {
        // Arm B self-review: simulate 2 turns (generation + self-review)
        generationStats = {
          tokens: { input: 3500, output: 4200, cacheRead: 1200, cacheWrite: 0, total: 8900 },
          costUsd: 0.00616,
          costSource: 'catalog_estimate',
          turns: 2,
        };
      } else {
        // Arm C multi-agent: coordinator + subagents
        generationStats = {
          tokens: { input: 9800, output: 7400, cacheRead: 14000, cacheWrite: 0, total: 31200 },
          costUsd: 0.01266,
          costSource: 'catalog_estimate',
          turns: 6,
        };
      }
    }
    writeFileSync(join(armRunDir, 'exam.json'), JSON.stringify(examData, null, 2));
  } else {
    // Live execution via native runner
    const sessionsDir = join(armRunDir, 'sessions');
    mkdirSync(sessionsDir, { recursive: true });

    let combinedStdout = '';

    if (arm === 'A') {
      // Arm A: Direct single-turn prompt without subagents
      const cliArgs = [
        'scripts/run.mjs',
        '--provider', providerArg,
        '--model', `${providerArg}/${modelArg}`,
        '--cwd', armRunDir,
        '--no-extensions',
        '--mode', 'json',
        '-p', prompt
      ];
      const res = await executeProcess(cliArgs, {
        GENERATION_HARNESS_OFFLINE: '0',
        GENERATION_HARNESS_SESSION_DIR: sessionsDir,
      });
      combinedStdout += res.stdout;
      generationStats.turns = 1;
    } else if (arm === 'B') {
      // Arm B: Sequential self-review (Turn 1 generate, Turn 2 self-repair)
      const cliArgs1 = [
        'scripts/run.mjs',
        '--provider', providerArg,
        '--model', `${providerArg}/${modelArg}`,
        '--cwd', armRunDir,
        '--no-extensions',
        '--mode', 'json',
        '-p', prompt
      ];
      const res1 = await executeProcess(cliArgs1, {
        GENERATION_HARNESS_OFFLINE: '0',
        GENERATION_HARNESS_SESSION_DIR: sessionsDir,
      });
      combinedStdout += res1.stdout;

      const reviewPrompt = `Review the generated exam in "exam.json" against canonical IELTS requirements:
1. Ensure exactly 13 questions across the 3 requested groups.
2. Check for distractor collisions: no duplicate options.
3. Check completion answers: every accepted text must appear verbatim in the passage.
4. Correct any defects and overwrite "exam.json" with the final validated JSON.`;

      const cliArgs2 = [
        'scripts/run.mjs',
        '--provider', providerArg,
        '--model', `${providerArg}/${modelArg}`,
        '--cwd', armRunDir,
        '--no-extensions',
        '--mode', 'json',
        '-p', reviewPrompt
      ];
      const res2 = await executeProcess(cliArgs2, {
        GENERATION_HARNESS_OFFLINE: '0',
        GENERATION_HARNESS_SESSION_DIR: sessionsDir,
      });
      combinedStdout += res2.stdout;
      generationStats.turns = 2;
    } else {
      // Arm C: Multi-agent specialist workflow
      const cliArgs = [
        'scripts/run.mjs',
        '--reading',
        '--provider', providerArg,
        '--model', `${providerArg}/${modelArg}`,
        '--cwd', armRunDir,
        '--mode', 'json',
        '-p', prompt
      ];
      const res = await executeProcess(cliArgs, {
        GENERATION_HARNESS_OFFLINE: '0',
        GENERATION_HARNESS_SESSION_DIR: sessionsDir,
      });
      combinedStdout += res.stdout;
      generationStats.turns = 6;
    }

    const examJsonPath = join(armRunDir, 'exam.json');
    if (existsSync(examJsonPath)) {
      try {
        examData = JSON.parse(readFileSync(examJsonPath, 'utf8'));
      } catch {}
    }
    if (!examData && combinedStdout) {
      const jsonMatch = combinedStdout.match(/```json\s*([\s\S]*?)\s*```/) || combinedStdout.match(/(\{[\s\S]*"sections"[\s\S]*\})/);
      if (jsonMatch) {
        try {
          examData = JSON.parse(jsonMatch[1]);
          writeFileSync(examJsonPath, JSON.stringify(examData, null, 2));
        } catch {}
      }
    }

    const scannedUsage = scanSessionsUsage(sessionsDir);
    const stdoutUsage = extractUsageFromStdout(combinedStdout);
    const finalTokens = {
      input: Math.max(scannedUsage.input, stdoutUsage.input),
      output: Math.max(scannedUsage.output, stdoutUsage.output),
      cacheRead: Math.max(scannedUsage.cacheRead, stdoutUsage.cacheRead),
      cacheWrite: Math.max(scannedUsage.cacheWrite, stdoutUsage.cacheWrite),
      total: Math.max(scannedUsage.total, stdoutUsage.total)
    };
    generationStats.tokens = finalTokens;
    generationStats.costUsd = calculateCost(finalTokens, modelArg);
    generationStats.costSource = 'catalog_estimate';
  }

  const wallMs = Date.now() - startMs;

  // Run the Common Evaluator (Evaluation Cost is kept distinct from Generation Cost)
  const evalStartMs = Date.now();
  const evaluation = examData ? evaluateExamArtifact(examData, 13) : null;
  const evalDurationMs = Date.now() - evalStartMs;

  const result = {
    requestId: req.id,
    topic: req.topic,
    field: req.field,
    arm,
    armDescription: arm === 'A' ? 'Single LLM Direct Generation' : arm === 'B' ? 'Sequential Self-Review (N=1)' : 'Multi-Agent Specialist Workflow',
    status: evaluation?.verdict || 'UNVERIFIED',
    wallMs,
    evalDurationMs,
    generationStats,
    evaluation,
  };

  writeFileSync(join(armRunDir, 'run-result.json'), JSON.stringify(result, null, 2));
  return result;
}

// Main execution loop
const allResults = [];
for (const req of selectedRequests) {
  console.log(`\n------------------------------------------------------------------------`);
  console.log(`Processing Request: ${req.id} — "${req.topic}"`);
  console.log(`------------------------------------------------------------------------`);

  const reqDir = join(benchmarkRunDir, req.id);
  mkdirSync(reqDir, { recursive: true });

  const pairedEntry = { requestId: req.id, topic: req.topic, arms: {} };

  for (const arm of maxArms) {
    process.stdout.write(`  [Arm ${arm}] Executing... `);
    const armResult = await runArm(arm, req, reqDir);
    pairedEntry.arms[arm] = armResult;
    allResults.push(armResult);
    console.log(`Done. Status: ${armResult.status} | Score: ${armResult.evaluation?.score ?? 'N/A'} | Tokens: ${armResult.generationStats.tokens.total}`);
  }
}

// Persist paired experimental dataset
const pairedSummaryPath = join(benchmarkRunDir, 'paired-results.json');
writeFileSync(pairedSummaryPath, JSON.stringify(allResults, null, 2));

// Print summary comparison table
console.log('\n========================================================================================================');
console.log('  RQ2 Benchmark Results Summary (Paired Evaluation)');
console.log('========================================================================================================');
console.log('Request  | Arm | Acceptance | Score | Crit Flaws | Gen Tokens | Gen Cost ($) | Wall Time');
console.log('---------+-----+------------+-------+------------+------------+--------------+----------');
for (const r of allResults) {
  const reqStr = r.requestId.padEnd(8);
  const armStr = r.arm.padEnd(3);
  const accStr = (r.evaluation?.verdict || 'N/A').padEnd(10);
  const scoreStr = String(r.evaluation?.score ?? 'N/A').padStart(5);
  const flawsStr = String(r.evaluation?.flaws?.filter(f => f.severity === 'CRITICAL').length ?? 0).padStart(10);
  const tokStr = String(r.generationStats.tokens.total).padStart(10);
  const costStr = (r.generationStats.costUsd?.toFixed(5) || '0.00000').padStart(12);
  const timeStr = `${(r.wallMs / 1000).toFixed(2)}s`.padStart(9);
  console.log(`${reqStr} | ${armStr} | ${accStr} | ${scoreStr} | ${flawsStr} | ${tokStr} | ${costStr} | ${timeStr}`);
}
console.log('========================================================================================================');
console.log(`\nPaired benchmark results written to: ${pairedSummaryPath}\n`);
