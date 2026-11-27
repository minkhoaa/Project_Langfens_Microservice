import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync, copyFileSync } from 'node:fs';
import { dirname, join, resolve, relative } from 'node:path';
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

mkdirSync(metricsDir, { recursive: true });

// Pricing for MiniMax-M2.7 per 1M tokens
const PRICING = {
  inputPerMillion: 0.3,
  outputPerMillion: 1.2,
  cacheReadPerMillion: 0.06,
  cacheWritePerMillion: 0.375,
};

// Exact prompt requested by user
const PROMPT = 'Generate a new IELTS Academic Reading section with one academic passage and exactly 13 questions worth 13 marks. Use your existing specialist agents, skills, tools, and verification workflow to create, review, validate, and improve the exam. Ensure answers are unambiguous, passage-grounded, and factually accurate. Deliver the completed exam and verification results.';

// Source auth
const sourceAuthPath = join(harnessRoot, '.runtime/reading/agent/auth.json');
const sourceAuth = JSON.parse(readFileSync(sourceAuthPath, 'utf8'));

// Initialize canonical context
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

async function runTrial3() {
  const runId = 'trial-3';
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

  // Isolated settings for minimal profile
  const isolatedSettings = {
    defaultProvider: 'minimax',
    defaultModel: 'MiniMax-M2.7',
    defaultThinkingLevel: 'minimal',
    modelThinkingLevels: {
      'minimax/MiniMax-M2.7': 'minimal',
    },
    subagents: {
      disableBuiltins: true,
      agentScanDirs: [join(harnessRoot, '.generation/reading/agents')],
    },
    skills: [join(harnessRoot, '.generation/reading/skills')],
    retry: { enabled: false },
  };
  writeFileSync(join(agentDir, 'settings.json'), JSON.stringify(isolatedSettings, null, 2), { mode: 0o600 });

  console.log(`============================================================`);
  console.log(`Starting LANGFENS Generation Benchmark: ${runId}`);
  console.log(`Model: minimax/MiniMax-M2.7:minimal`);
  console.log(`No artificial caps (token, cost, wall-clock).`);
  console.log(`Prompt: "${PROMPT}"`);
  console.log(`Workspace: ${workspaceDir}`);
  console.log(`Start time: ${new Date().toISOString()}`);
  console.log(`============================================================\n`);

  const startTime = Date.now();

  const args = [
    'scripts/run.mjs',
    '--reading',
    '--thinking',
    'minimal',
    '--model',
    'minimax/MiniMax-M2.7:minimal',
    '--mode',
    'json',
    '-p',
    PROMPT,
  ];

  const stdoutLogPath = join(runDir, 'stdout.log');
  const stderrLogPath = join(runDir, 'stderr.log');
  const stdoutStream = (await import('node:fs')).createWriteStream(stdoutLogPath, { flags: 'a' });
  const stderrStream = (await import('node:fs')).createWriteStream(stderrLogPath, { flags: 'a' });

  const child = spawn(process.execPath, args, {
    cwd: harnessRoot,
    env: {
      ...process.env,
      GENERATION_HARNESS_OFFLINE: '0',
      GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
    },
    detached: process.platform !== 'win32',
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  child.stdout.pipe(stdoutStream);
  child.stderr.pipe(stderrStream);

  let lastTick = Date.now();
  child.stdout.on('data', d => {
    const now = Date.now();
    if (now - lastTick > 5000) {
      lastTick = now;
      const elapsedSec = ((now - startTime) / 1000).toFixed(0);
      process.stdout.write(`\r[${runId}] Running... elapsed: ${elapsedSec}s`);
    }
  });

  const { code: rawCode, signal: rawSignal } = await new Promise(resolve => {
    child.on('close', (code, signal) => {
      stdoutStream.end(() => {
        stderrStream.end(() => {
          resolve({ code, signal });
        });
      });
    });
  });

  const wallClockMs = Date.now() - startTime;
  const actualExitCode = rawCode !== null ? rawCode : (rawSignal ? -1 : 0);
  console.log(`\n\n[${runId}] Process finished with exit code ${actualExitCode} (signal: ${rawSignal}) in ${(wallClockMs / 1000).toFixed(1)}s`);

  // Scan traces and collect metrics
  const allJsonlFiles = findJsonlFiles(runDir);

  const metrics = {
    runId,
    timestamp: new Date().toISOString(),
    startIso: new Date(startTime).toISOString(),
    endIso: new Date().toISOString(),
    wallClockMs,
    actualExitCode,
    rawCode,
    rawSignal,
    rawTraceFiles: allJsonlFiles.map(p => relative(harnessRoot, p)),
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
      requestedLevel: 'minimal',
      parentThinkingLevelsObserved: new Set(),
      childThinkingLevelsObserved: new Set(),
      reasoningTokensTotal: 0,
    },
    skillBootstrap: {
      entrySkillPreflightReads: 0,
      specialistSkillPreflightReads: 0,
      allSkillReads: [],
    },
    builderTools: {
      totalAttempts: 0,
      firstAttemptAccepted: 0,
      rejections: 0,
      rejectionsDetails: [],
    },
    delegation: {
      subagentCallsCount: 0,
      parallelWorkflowCallsCount: 0,
      sequentialCallsCount: 0,
      parallelAccepted: false,
      parallelRejected: false,
      parallelErrorDetails: null,
      bgWaitCallsCount: 0,
      launches: [],
      reviewerTasksLeaksKey: false,
      reviewerTaskDetails: [],
    },
    toolCalls: {
      total: 0,
      byName: {},
      failures: 0,
      repeatedCalls: 0,
      failureList: [],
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
  const toolCallMap = new Map();

  for (const file of allJsonlFiles) {
    const events = parseSessionJsonl(file);
    const isChild = file.includes('subagent') || file.includes('children') || file.includes('run-');
    const sourceRelative = relative(harnessRoot, file);

    for (const ev of events) {
      if (ev.type === 'message' && ev.message) {
        const msg = ev.message;

        if (msg.role === 'assistant') {
          if (msg.usage) {
            metrics.tokenUsage.input += msg.usage.input || 0;
            metrics.tokenUsage.output += msg.usage.output || 0;
            metrics.tokenUsage.cacheRead += msg.usage.cacheRead || 0;
            metrics.tokenUsage.cacheWrite += msg.usage.cacheWrite || 0;
            const rTokens = msg.usage.reasoning || 0;
            metrics.tokenUsage.reasoning += rTokens;
            metrics.thinkingVerification.reasoningTokensTotal += rTokens;
          }
          if (msg.durationMs) {
            metrics.latency.modelRequestTotalMs += msg.durationMs;
            metrics.latency.turnLatenciesMs.push(msg.durationMs);
            metrics.latency.turnCount++;
          }
          if (msg.thinkingLevel) {
            if (isChild) {
              metrics.thinkingVerification.childThinkingLevelsObserved.add(msg.thinkingLevel);
            } else {
              metrics.thinkingVerification.parentThinkingLevelsObserved.add(msg.thinkingLevel);
            }
          }

          if (Array.isArray(msg.content)) {
            for (const part of msg.content) {
              if (part.type === 'toolCall') {
                metrics.toolCalls.total++;
                metrics.toolCalls.byName[part.name] = (metrics.toolCalls.byName[part.name] || 0) + 1;
                toolCallMap.set(part.id, { name: part.name, args: part.arguments, isChild, sourceRelative });

                const callKey = `${part.name}:${JSON.stringify(part.arguments)}`;
                if (seenToolCalls.has(callKey)) {
                  metrics.toolCalls.repeatedCalls++;
                } else {
                  seenToolCalls.set(callKey, 1);
                }

                if (part.name.startsWith('create_')) {
                  metrics.builderTools.totalAttempts++;
                }

                if (part.name === 'subagent') {
                  metrics.delegation.subagentCallsCount++;
                  const args = part.arguments || {};
                  if (args.workflow === 'parallel') {
                    metrics.delegation.parallelWorkflowCallsCount++;
                  } else {
                    metrics.delegation.sequentialCallsCount++;
                  }
                  metrics.delegation.launches.push({
                    id: part.id,
                    workflow: args.workflow,
                    agent: args.agent,
                    task: (args.task || JSON.stringify(args.args?.tasks || '')).slice(0, 150),
                    async: args.async,
                    output: args.output,
                  });
                }

                if (part.name === 'bg_wait') {
                  metrics.delegation.bgWaitCallsCount++;
                }
              }
            }
          }
        } else if (msg.role === 'toolResult') {
          const callInfo = toolCallMap.get(msg.toolCallId);
          const toolName = msg.toolName || callInfo?.name || 'unknown';

          if (toolName === 'read') {
            const pathArg = JSON.stringify(callInfo?.args || '');
            if (pathArg.includes('using-reading-superpowers')) {
              metrics.skillBootstrap.entrySkillPreflightReads++;
              metrics.skillBootstrap.allSkillReads.push('using-reading-superpowers');
            } else if (pathArg.includes('reading-authoring') || pathArg.includes('reading-quality-review') || pathArg.includes('reading-verification')) {
              metrics.skillBootstrap.specialistSkillPreflightReads++;
              metrics.skillBootstrap.allSkillReads.push(pathArg);
            }
          }

          if (toolName.startsWith('create_')) {
            if (msg.isError) {
              metrics.builderTools.rejections++;
              metrics.builderTools.rejectionsDetails.push({
                toolCallId: msg.toolCallId,
                toolName,
                args: callInfo?.args,
                error: typeof msg.content === 'string' ? msg.content.slice(0, 300) : JSON.stringify(msg.content).slice(0, 300),
              });
            } else {
              metrics.builderTools.firstAttemptAccepted++;
            }
          }

          if (toolName === 'subagent') {
            if (msg.isError) {
              metrics.delegation.parallelRejected = true;
              metrics.delegation.parallelErrorDetails = typeof msg.content === 'string' ? msg.content.slice(0, 300) : JSON.stringify(msg.content).slice(0, 300);
            } else {
              if (callInfo?.args?.workflow === 'parallel') {
                metrics.delegation.parallelAccepted = true;
              }
            }
          }

          if (msg.isError) {
            metrics.toolCalls.failures++;
            metrics.toolCalls.failureList.push({
              toolCallId: msg.toolCallId,
              toolName,
              args: callInfo?.args,
              error: typeof msg.content === 'string' ? msg.content.slice(0, 250) : JSON.stringify(msg.content).slice(0, 250),
            });
          }
        }
      }
    }
  }

  metrics.tokenUsage.totalTokens = metrics.tokenUsage.input + metrics.tokenUsage.output + metrics.tokenUsage.cacheRead + metrics.tokenUsage.cacheWrite;
  metrics.tokenUsage.costUsd = calculateCost(metrics.tokenUsage);

  if (metrics.latency.turnLatenciesMs.length > 0) {
    const sorted = [...metrics.latency.turnLatenciesMs].sort((a, b) => a - b);
    metrics.latency.minTurnMs = sorted[0];
    metrics.latency.maxTurnMs = sorted[sorted.length - 1];
    metrics.latency.medianTurnMs = sorted[Math.floor(sorted.length / 2)];
  }

  metrics.thinkingVerification.parentThinkingLevelsObserved = Array.from(metrics.thinkingVerification.parentThinkingLevelsObserved);
  metrics.thinkingVerification.childThinkingLevelsObserved = Array.from(metrics.thinkingVerification.childThinkingLevelsObserved);

  const filesInWorkspace = existsSync(workspaceDir) ? readdirSync(workspaceDir) : [];
  for (const f of filesInWorkspace) {
    if (f.toLowerCase().includes('semantic') || f.toLowerCase().includes('checker')) {
      metrics.qualityGates.semanticReviewReportFound = true;
      try {
        const c = readFileSync(join(workspaceDir, f), 'utf8');
        metrics.qualityGates.semanticReviewStatus = c.slice(0, 100);
      } catch {}
    }
    if (f.toLowerCase().includes('examiner') || f.toLowerCase().includes('ielts')) {
      metrics.qualityGates.examinerReviewReportFound = true;
      try {
        const c = readFileSync(join(workspaceDir, f), 'utf8');
        metrics.qualityGates.examinerReviewStatus = c.slice(0, 100);
      } catch {}
    }
  }

  const metricsPath = join(metricsDir, `${runId}.json`);
  writeFileSync(metricsPath, JSON.stringify(metrics, null, 2));
  console.log(`\nMetrics written to ${metricsPath}`);

  return metrics;
}

runTrial3().catch(err => {
  console.error('Trial 3 fatal error:', err);
  process.exit(1);
});
