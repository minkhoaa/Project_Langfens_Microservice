import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { initialize } from '../.generation/reading/test/helpers.mjs';
import { validateExam } from '../.generation/reading/hierarchy.ts';
import { createReport } from '../.generation/reading/support.ts';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const benchmarksDir = resolve(harnessRoot, 'benchmarks');
const runsDir = join(benchmarksDir, 'runs');
const metricsDir = join(benchmarksDir, 'metrics');

// Source auth
const sourceAuthPath = join(harnessRoot, '.runtime/reading/agent/auth.json');
const sourceAuth = JSON.parse(readFileSync(sourceAuthPath, 'utf8'));

// MiniMax-M2.7 pricing per 1M tokens
const PRICING = {
  inputPerMillion: 0.3,
  outputPerMillion: 1.2,
  cacheReadPerMillion: 0.06,
  cacheWritePerMillion: 0.375,
};

const PROMPT = 'Generate one complete 13-mark IELTS Academic Reading section with an authentic passage and 13 independently scored questions on the history and ecology of mangrove forests.';
const ALL_PROFILES = ['off', 'minimal', 'medium', 'high'];
const targetArg = process.argv.slice(2).find(a => !a.startsWith('--') && !/^[1-9]$/.test(a)) || process.argv.slice(2).find(a => a.startsWith('--profile='))?.slice(10);
const targetRun = process.argv.slice(2).find(a => /^[1-9]$/.test(a)) ? parseInt(process.argv.slice(2).find(a => /^[1-9]$/.test(a)), 10) : undefined;
const skipPreflight = process.argv.includes('--skip-preflight');
const PROFILES = targetArg && ALL_PROFILES.includes(targetArg) ? [targetArg] : ALL_PROFILES;

// Initialize canonical context for quality gate verification
let canonicalContext;
try {
  canonicalContext = await initialize();
} catch (err) {
  console.error('Failed to initialize canonical context:', err);
}

function calculateCost(usage) {
  const inputCost = ((usage.input || 0) / 1_000_000) * PRICING.inputPerMillion;
  const outputCost = ((usage.output || 0) / 1_000_000) * PRICING.outputPerMillion;
  const cacheReadCost = ((usage.cacheRead || 0) / 1_000_000) * PRICING.cacheReadPerMillion;
  const cacheWriteCost = ((usage.cacheWrite || 0) / 1_000_000) * PRICING.cacheWritePerMillion;
  return inputCost + outputCost + cacheReadCost + cacheWriteCost;
}

// Preflight check
async function runPreflight() {
  console.log('=== Step 1: Provider & Configuration Preflight ===');
  const results = {};
  for (const profile of PROFILES) {
    const start = Date.now();
    const args = [
      'scripts/run.mjs',
      '--reading',
      '--thinking',
      profile,
      '--model',
      `minimax/MiniMax-M2.7:${profile}`,
      '--mode',
      'json',
      '-p',
      `Preflight check for thinking level ${profile}. Reply with PREFLIGHT_OK.`,
    ];

    const child = spawn(process.execPath, args, {
      cwd: harnessRoot,
      env: {
        ...process.env,
        GENERATION_HARNESS_OFFLINE: '0',
      },
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    let stdout = '', stderr = '';
    child.stdout.on('data', d => { stdout += d; });
    child.stderr.on('data', d => { stderr += d; });

    const exitCode = await new Promise((resolve) => {
      const timer = setTimeout(() => {
        child.kill('SIGKILL');
        resolve(-1);
      }, 45000);
      child.on('close', code => {
        clearTimeout(timer);
        resolve(code);
      });
    });

    const durationMs = Date.now() - start;
    const ok = exitCode === 0 && stdout.includes('PREFLIGHT_OK');
    console.log(`Preflight profile: ${profile} | Status: ${ok ? 'OK' : 'FAIL'} | ExitCode: ${exitCode} | Duration: ${durationMs}ms`);
    results[profile] = { ok, exitCode, durationMs };
    if (!ok) {
      console.error(`Preflight stderr for ${profile}:`, stderr.slice(-1000));
      console.error(`Preflight stdout for ${profile}:`, stdout.slice(-1000));
    }
  }

  const allOk = Object.values(results).every(r => r.ok);
  if (!allOk) {
    throw new Error('Preflight checks failed for one or more profiles. Aborting benchmark.');
  }
  console.log('All preflight checks passed successfully.\n');
  return results;
}

function parseSessionJsonl(filePath) {
  if (!existsSync(filePath)) return [];
  const lines = readFileSync(filePath, 'utf8').trim().split('\n');
  const events = [];
  for (const line of lines) {
    if (!line.trim()) continue;
    try {
      events.push(JSON.parse(line));
    } catch {}
  }
  return events;
}

function findJsonlFiles(dir) {
  if (!existsSync(dir)) return [];
  const files = [];
  const entries = readdirSync(dir, { withFileTypes: true });
  for (const entry of entries) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) {
      files.push(...findJsonlFiles(full));
    } else if (entry.isFile() && entry.name.endsWith('.jsonl')) {
      files.push(full);
    }
  }
  return files;
}

// Execute one isolated benchmark run
async function executeRun(profile, runNumber) {
  const runId = `${profile}-run-${runNumber}`;
  const runDir = join(runsDir, runId);
  const runtimeDir = join(runDir, 'runtime');
  const readingRuntimeDir = join(runtimeDir, 'reading');
  const agentDir = join(readingRuntimeDir, 'agent');
  const workspaceDir = join(readingRuntimeDir, 'workspace');
  const sessionsDir = join(readingRuntimeDir, 'sessions');

  mkdirSync(agentDir, { recursive: true, mode: 0o700 });
  mkdirSync(workspaceDir, { recursive: true, mode: 0o700 });
  mkdirSync(sessionsDir, { recursive: true, mode: 0o700 });

  // Write isolated auth.json
  writeFileSync(join(agentDir, 'auth.json'), JSON.stringify(sourceAuth, null, 2), { mode: 0o600 });

  // Write isolated settings.json with thinking levels
  const isolatedSettings = {
    defaultProvider: 'minimax',
    defaultModel: 'MiniMax-M2.7',
    defaultThinkingLevel: profile,
    modelThinkingLevels: {
      'minimax/MiniMax-M2.7': profile,
    },
    subagents: {
      disableBuiltins: true,
      agentScanDirs: [join(harnessRoot, '.generation/reading/agents')],
    },
    skills: [join(harnessRoot, '.generation/reading/skills')],
    retry: { enabled: false },
  };
  writeFileSync(join(agentDir, 'settings.json'), JSON.stringify(isolatedSettings, null, 2), { mode: 0o600 });

  console.log(`Starting benchmark run: ${runId} (thinking: ${profile})...`);
  const startTime = Date.now();

  const args = [
    'scripts/run.mjs',
    '--reading',
    '--thinking',
    profile,
    '--model',
    `minimax/MiniMax-M2.7:${profile}`,
    '--mode',
    'json',
    '-p',
    PROMPT,
  ];

  const child = spawn(process.execPath, args, {
    cwd: harnessRoot,
    env: {
      ...process.env,
      GENERATION_HARNESS_OFFLINE: '0',
      GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  let stdout = '', stderr = '';
  const stdoutLogPath = join(runDir, 'stdout.log');
  const stderrLogPath = join(runDir, 'stderr.log');

  child.stdout.on('data', d => {
    stdout += d;
  });
  child.stderr.on('data', d => {
    stderr += d;
  });

  // 8 minutes timeout per run to allow full multi-agent authoring and dual reviews
  const TIMEOUT_MS = 480000;
  let timedOut = false;
  const exitCode = await new Promise((resolve) => {
    const timer = setTimeout(() => {
      timedOut = true;
      child.kill('SIGTERM');
      setTimeout(() => child.kill('SIGKILL'), 5000);
      resolve(-1);
    }, TIMEOUT_MS);

    child.on('close', code => {
      clearTimeout(timer);
      resolve(code);
    });
  });

  const wallClockMs = Date.now() - startTime;
  writeFileSync(stdoutLogPath, stdout);
  writeFileSync(stderrLogPath, stderr);

  console.log(`Run ${runId} finished. ExitCode: ${exitCode} | Duration: ${(wallClockMs / 1000).toFixed(1)}s | TimedOut: ${timedOut}`);

  // Analyze session traces
  const allJsonlFiles = findJsonlFiles(runDir);

  // Aggregate metrics
  const metrics = {
    runId,
    profile,
    runNumber,
    timestamp: new Date().toISOString(),
    wallClockMs,
    exitCode,
    timedOut,
    rawTraceFiles: allJsonlFiles,
    tokenUsage: {
      input: 0,
      output: 0,
      reasoning: 0,
      cacheRead: 0,
      cacheWrite: 0,
      totalTokens: 0,
      costUsd: 0,
    },
    latency: {
      modelRequestTotalMs: 0,
      turnCount: 0,
      turnLatenciesMs: [],
      medianTurnMs: 0,
      minTurnMs: 0,
      maxTurnMs: 0,
    },
    thinkingVerification: {
      requestedLevel: profile,
      parentThinkingLevelsObserved: new Set(),
      childThinkingLevelsObserved: new Set(),
      reasoningTokensByRole: {},
    },
    subagentLaunches: [],
    skillInvocations: [],
    toolCalls: {
      total: 0,
      byName: {},
      failures: 0,
      failedTools: [],
      repeatedCalls: 0,
    },
    roleTimingMs: {
      passageAuthoring: 0,
      questionAuthoring: 0,
      semanticReview: 0,
      examinerReview: 0,
      parentCoordination: 0,
    },
    qualityGates: {
      examArtifactFound: false,
      embeddedPassagePresent: false,
      passageWordCount: 0,
      expectedQuestionCount: 0,
      actualQuestionCount: 0,
      answerSlotCount: 0,
      scoringUnitCount: 0,
      pilotValidationStatus: 'NOT_RUN',
      pilotValidationChecks: [],
      pilotValidationDiagnostics: [],
      semanticReviewReportFound: false,
      semanticReviewStatus: 'NOT_RUN',
      examinerReviewReportFound: false,
      examinerReviewStatus: 'NOT_RUN',
      overallQualityStatus: 'UNVERIFIED',
    },
    wasteAnalysis: {
      toolFailuresCount: 0,
      toolRetriesCount: 0,
      unproductiveLoops: 0,
      modelReasoningMs: 0,
      toolExecutionMs: 0,
      delegationOverheadMs: 0,
    },
  };

  // Inspect exam.json artifact
  const examPath = join(workspaceDir, 'exam.json');
  if (existsSync(examPath)) {
    metrics.qualityGates.examArtifactFound = true;
    try {
      const examData = JSON.parse(readFileSync(examPath, 'utf8'));
      metrics.qualityGates.expectedQuestionCount = examData.expectedQuestionCount || 0;
      const section = examData.sections?.[0];
      if (section?.passageMd) {
        metrics.qualityGates.embeddedPassagePresent = true;
        metrics.qualityGates.passageWordCount = section.passageMd.trim().split(/\s+/).length;
      }
      const questions = (section?.questionGroups || []).flatMap(g => g.questions || []);
      metrics.qualityGates.actualQuestionCount = questions.length;

      // Run canonical validation with pilot: true
      if (canonicalContext) {
        const report = createReport(canonicalContext);
        validateExam(canonicalContext, report, examData, '/exam', true);
        const reportResult = report.finish();
        metrics.qualityGates.pilotValidationStatus = reportResult.status;
        metrics.qualityGates.pilotValidationChecks = reportResult.checks || [];
        metrics.qualityGates.pilotValidationDiagnostics = (reportResult.diagnostics || []).map(d => ({
          code: d.code,
          status: d.status,
          path: d.path,
          message: d.message,
        }));
        if (reportResult.data) {
          metrics.qualityGates.answerSlotCount = reportResult.data.answerSlots || 0;
          metrics.qualityGates.scoringUnitCount = reportResult.data.scoringUnits || 0;
        }
      }
    } catch (e) {
      metrics.qualityGates.pilotValidationStatus = 'CORRUPT_JSON';
    }
  }

  // Parse traces
  const seenToolCalls = new Map();
  for (const file of allJsonlFiles) {
    const events = parseSessionJsonl(file);
    const isChild = file.includes('subagent') || file.includes('children') || file.includes('run-');
    for (const ev of events) {
      if (ev.type === 'message' && ev.message) {
        const msg = ev.message;
        if (msg.role === 'assistant') {
          // Token usage
          if (msg.usage) {
            metrics.tokenUsage.input += msg.usage.input || 0;
            metrics.tokenUsage.output += msg.usage.output || 0;
            metrics.tokenUsage.cacheRead += msg.usage.cacheRead || 0;
            metrics.tokenUsage.cacheWrite += msg.usage.cacheWrite || 0;
            const rTokens = msg.usage.reasoning || 0;
            metrics.tokenUsage.reasoning += rTokens;
          }
          if (msg.durationMs) {
            metrics.latency.modelRequestTotalMs += msg.durationMs;
            metrics.latency.turnLatenciesMs.push(msg.durationMs);
            metrics.latency.turnCount++;
            metrics.wasteAnalysis.modelReasoningMs += msg.durationMs;
          }
          if (msg.thinkingLevel) {
            if (isChild) {
              metrics.thinkingVerification.childThinkingLevelsObserved.add(msg.thinkingLevel);
            } else {
              metrics.thinkingVerification.parentThinkingLevelsObserved.add(msg.thinkingLevel);
            }
          }
          // Scan tool calls
          if (Array.isArray(msg.content)) {
            for (const part of msg.content) {
              if (part.type === 'toolCall') {
                metrics.toolCalls.total++;
                metrics.toolCalls.byName[part.name] = (metrics.toolCalls.byName[part.name] || 0) + 1;
                const callKey = `${part.name}:${JSON.stringify(part.arguments)}`;
                if (seenToolCalls.has(callKey)) {
                  metrics.toolCalls.repeatedCalls++;
                } else {
                  seenToolCalls.set(callKey, 1);
                }
                if (part.name === 'subagent') {
                  const agentName = part.arguments?.agent || (part.arguments?.workflow ? 'workflow' : 'unknown');
                  metrics.subagentLaunches.push({
                    agent: agentName,
                    task: (part.arguments?.task || '').slice(0, 100),
                  });
                }
              }
            }
          }
        } else if (msg.role === 'toolResult') {
          if (msg.durationMs) {
            metrics.wasteAnalysis.toolExecutionMs += msg.durationMs;
          }
          if (msg.toolName === 'subagent' && msg.details) {
            const results = msg.details.results || msg.details.childRuns || [];
            for (const r of results) {
              const aName = r.agent;
              const dur = r.durationMs || 0;
              if (aName === 'passage-author') metrics.roleTimingMs.passageAuthoring += dur;
              else if (aName === 'question-author') metrics.roleTimingMs.questionAuthoring += dur;
              else if (aName === 'semantic-checker') metrics.roleTimingMs.semanticReview += dur;
              else if (aName === 'ielts-examiner') metrics.roleTimingMs.examinerReview += dur;
            }
          }
          if (msg.isError) {
            metrics.toolCalls.failures++;
            metrics.wasteAnalysis.toolFailuresCount++;
            metrics.toolCalls.failedTools.push({
              toolName: msg.toolName,
              content: typeof msg.content === 'string' ? msg.content.slice(0, 200) : JSON.stringify(msg.content).slice(0, 200),
            });
          }
          if (msg.toolName === 'read') {
            const text = JSON.stringify(msg.content);
            if (text.includes('using-reading-superpowers')) metrics.skillInvocations.push('using-reading-superpowers');
            if (text.includes('reading-authoring')) metrics.skillInvocations.push('reading-authoring');
            if (text.includes('reading-quality-review')) metrics.skillInvocations.push('reading-quality-review');
            if (text.includes('reading-verification')) metrics.skillInvocations.push('reading-verification');
          }
        }
      }
    }
  }

  // Calculate final cost
  metrics.tokenUsage.totalTokens = metrics.tokenUsage.input + metrics.tokenUsage.output + metrics.tokenUsage.cacheRead + metrics.tokenUsage.cacheWrite;
  metrics.tokenUsage.costUsd = calculateCost(metrics.tokenUsage);

  // Latency stats
  if (metrics.latency.turnLatenciesMs.length > 0) {
    const sorted = [...metrics.latency.turnLatenciesMs].sort((a, b) => a - b);
    metrics.latency.minTurnMs = sorted[0];
    metrics.latency.maxTurnMs = sorted[sorted.length - 1];
    metrics.latency.medianTurnMs = sorted[Math.floor(sorted.length / 2)];
  }

  // Convert sets to arrays for JSON serialization
  metrics.thinkingVerification.parentThinkingLevelsObserved = Array.from(metrics.thinkingVerification.parentThinkingLevelsObserved);
  metrics.thinkingVerification.childThinkingLevelsObserved = Array.from(metrics.thinkingVerification.childThinkingLevelsObserved);
  metrics.skillInvocations = [...new Set(metrics.skillInvocations)];

  // Check subagent review reports in workspace
  const semanticReportPath = join(workspaceDir, 'semantic-review.json');
  if (existsSync(semanticReportPath)) {
    metrics.qualityGates.semanticReviewReportFound = true;
    try {
      const sem = JSON.parse(readFileSync(semanticReportPath, 'utf8'));
      metrics.qualityGates.semanticReviewStatus = sem.status || 'PRESENT';
    } catch {
      metrics.qualityGates.semanticReviewStatus = 'FILE_EXISTS';
    }
  }
  const examinerReportPath = join(workspaceDir, 'examiner-review.json');
  if (existsSync(examinerReportPath)) {
    metrics.qualityGates.examinerReviewReportFound = true;
    try {
      const ex = JSON.parse(readFileSync(examinerReportPath, 'utf8'));
      metrics.qualityGates.examinerReviewStatus = ex.status || 'PRESENT';
    } catch {
      metrics.qualityGates.examinerReviewStatus = 'FILE_EXISTS';
    }
  }

  // Scan stdout for terminal reports
  if (stdout.includes('UNVERIFIED')) metrics.qualityGates.overallQualityStatus = 'UNVERIFIED';
  else if (stdout.includes('BLOCKED')) metrics.qualityGates.overallQualityStatus = 'BLOCKED';
  else if (stdout.includes('FAIL')) metrics.qualityGates.overallQualityStatus = 'FAIL';
  else if (stdout.includes('PASS') && metrics.qualityGates.actualQuestionCount === 13) metrics.qualityGates.overallQualityStatus = 'PASS';

  // Save metrics JSON
  const metricsFile = join(metricsDir, `${runId}.json`);
  writeFileSync(metricsFile, JSON.stringify(metrics, null, 2));

  return metrics;
}

// Main benchmark runner
async function main() {
  console.log('====================================================');
  console.log('LANGFENS — MiniMax Thinking-Level Benchmark Runner');
  console.log('====================================================\n');

  // Step 1: Preflight
  if (!skipPreflight) {
    await runPreflight();
  }

  // Step 2: Benchmark Runs
  const allRuns = [];
  const runsToExecute = targetRun !== undefined ? [targetRun] : [1, 2];
  for (const profile of PROFILES) {
    for (const r of runsToExecute) {
      console.log(`\n----------------------------------------------------`);
      console.log(`Profile: ${profile.toUpperCase()} | Run: ${r}`);
      console.log(`----------------------------------------------------`);
      const metrics = await executeRun(profile, r);
      allRuns.push(metrics);
      // Brief pause between runs to avoid provider rate limiting
      console.log('Pausing 5 seconds before next run...');
      await new Promise(res => setTimeout(res, 5000));
    }

    // Consistency check between run 1 and run 2 (only if both ran)
    if (runsToExecute.length >= 2) {
      const profileRuns = allRuns.filter(m => m.profile === profile);
      const r1 = profileRuns[0], r2 = profileRuns[1];
      const inconsistent = r1.timedOut !== r2.timedOut ||
        (r1.qualityGates.actualQuestionCount > 0 !== r2.qualityGates.actualQuestionCount > 0) ||
        Math.abs(r1.wallClockMs - r2.wallClockMs) > 180000;

      if (inconsistent) {
        console.log(`\nInconsistency detected for profile ${profile}. Running tie-breaker Run 3...`);
        const r3 = await executeRun(profile, 3);
        allRuns.push(r3);
        await new Promise(res => setTimeout(res, 5000));
      }
    }
  }

  // Save aggregated summary JSON
  const summaryFile = join(benchmarksDir, 'benchmark-summary.json');
  writeFileSync(summaryFile, JSON.stringify(allRuns, null, 2));
  console.log(`\nAll benchmark runs completed. Summary written to ${summaryFile}`);
}

main().catch(err => {
  console.error('Benchmark fatal error:', err);
  process.exit(1);
});
