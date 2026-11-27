import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync, copyFileSync, statSync } from 'node:fs';
import { dirname, join, resolve, relative, basename } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';

// MiniMax-M2.7 pricing per 1M tokens
const PRICING = {
  inputPerMillion: 0.30,
  outputPerMillion: 1.20,
  cacheReadPerMillion: 0.06,
  cacheWritePerMillion: 0.375,
};

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const benchmarksDir = resolve(harnessRoot, 'benchmarks');
const runsDir = join(benchmarksDir, 'runs');
const metricsDir = join(benchmarksDir, 'metrics');

mkdirSync(runsDir, { recursive: true });
mkdirSync(metricsDir, { recursive: true });

// Source auth path
const sourceAuthPath = join(harnessRoot, '.runtime/reading/agent/auth.json');
if (!existsSync(sourceAuthPath)) {
  console.error(`ERROR: auth.json not found at ${sourceAuthPath}`);
  process.exit(1);
}
const sourceAuth = JSON.parse(readFileSync(sourceAuthPath, 'utf8'));

// Canonical context and provenance
let canonicalContext, validateExam, createReport, evaluateRuntimeCompletion;
try {
  const helpers = await import('../.generation/reading/test/helpers.mjs');
  canonicalContext = await helpers.initialize();
  const hierarchy = await import('../.generation/reading/hierarchy.ts');
  validateExam = hierarchy.validateExam;
  const support = await import('../.generation/reading/support.ts');
  createReport = support.createReport;
  const prov = await import('../.generation/reading/provenance.ts');
  evaluateRuntimeCompletion = prov.evaluateRuntimeCompletion;
} catch (err) {
  console.warn('Warning: Failed to load canonical modules:', err.message);
}

const sha256 = (content) => createHash('sha256').update(content).digest('hex');
const fileSha256 = (p) => existsSync(p) ? sha256(readFileSync(p)) : null;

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

const PROMPT = `You are an IELTS Academic Reading author and Exam Designer in Langfens Harness. Execute one complete, fresh IELTS Academic Reading 40-question examination generation and validation run.

### Target Examination Specifications:
- Structure: Exactly 3 Sections, exactly 3 Passages (700-900 words each), exactly 40 Questions distributed 13 / 13 / 14 across the 3 sections.
- Scoring Parity: 1 Question = 1 Slot = 1 Scoring Unit = 1 IELTS Mark (exactly 40 total marks).
- Originality: Do not reuse previous examination passages, questions, or topics. Use original academic topics:
  * Passage 1 (700-900 words): Ancient Engineering & Soil Management: Andean Agricultural Terracing and Waru Waru Raised Fields.
  * Passage 2 (700-900 words): Marine Biology & Ecology: Chemosynthesis and Extremophile Ecosystems at Deep-Sea Hydrothermal Vents.
  * Passage 3 (700-900 words): Cognitive & Developmental Science: Epigenetic Plasticity and Environmental Adaptation in Animal Cognition.

### Question Distribution:
- Section 1 (Passage 1, Q1–Q13):
  * Group 1 (Q1–Q6): TRUE_FALSE_NOT_GIVEN (6 questions)
  * Group 2 (Q7–Q10): TABLE_COMPLETION (4 questions, single table context with slots [1]..[4], max 2 words)
  * Group 3 (Q11–Q13): SHORT_ANSWER (3 questions, max 2 words)
- Section 2 (Passage 2, Q14–Q26):
  * Group 1 (Q14–Q18): MATCHING_INFORMATION / MULTIPLE_CHOICE_SINGLE (5 questions matching statements to paragraphs A–F)
  * Group 2 (Q19–Q22): SENTENCE_COMPLETION (4 questions with slot [1], max 2 words, clean grammar without duplicated prompt text)
  * Group 3 (Q23–Q26): SUMMARY_COMPLETION (4 questions in one coherent summary with slots [1]..[4], max 2 words)
- Section 3 (Passage 3, Q27–Q40):
  * Group 1 (Q27–Q31): MULTIPLE_CHOICE_SINGLE (5 questions with 4 options A–D; do not embed option text into prompt stem)
  * Group 2 (Q32–Q36): YES_NO_NOT_GIVEN (5 questions)
  * Group 3 (Q37–Q40): MATCHING_FEATURES / MULTIPLE_CHOICE_SINGLE (4 questions matching researcher names to claims)

### Execution Protocol:
1. Passage Authoring: Generate the 3 original passages (save to passage1.md, passage2.md, passage3.md). Ensure 700-900 words per passage.
2. Question Authoring: Create the 40 passage-grounded questions with unambiguous answers, distractors, and explanations. You may use native bash scripts or domain tools for deterministic JSON assembly and UTF-16 offset indexing against the saved passages.
3. Exam Artifacts:
   - Save the complete canonical exam to exam.json with complete: true and expectedQuestionCount: 40.
   - Project delivery JSON to exam.delivery.json using inspect_delivery_projection.
   - Save evidence spans to evidence.json with exact UTF-16 start/end offsets and quotes.
   - Run validate_exam({exam: {file: "exam.json"}}) (do not pass pilot: true for 40Q).
4. Specialist Reviews:
   - Run concurrent independent reviews via native Subagents: delegate to semantic-checker, ielts-examiner, and fact-checker.
   - Give each reviewer its task in the subagent task brief, with public-first derivations persisted via audited printf command before private exam inspection.
   - Collect reviewer reports into semantic-checker/report.json, ielts-examiner/report.json, fact-checker/report.json.
5. Completion Manifest:
   - Write reading.completion.json binding artifact paths, hashes, and review receipts.
   - Run validate_exam or evaluateRuntimeCompletion to evaluate the completion gate.
   - Preserve all partial artifacts and report findings honestly without weakening validators.

Execute all stages autonomously now.`;

async function runBenchmark() {
  const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
  const runId = `live-40q-benchmark-${timestamp}`;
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

  console.log('='.repeat(75));
  console.log(`LANGFENS — Full 40Q IELTS Reading Live Benchmark`);
  console.log(`Run ID:      ${runId}`);
  console.log(`Model:       minimax/MiniMax-M2.7:minimal`);
  console.log(`Start Time:  ${new Date().toISOString()}`);
  console.log(`Workspace:   ${workspaceDir}`);
  console.log('='.repeat(75));

  const startTime = Date.now();
  const stages = {
    startup: { start: startTime, end: null, durationMs: null },
    passages: { start: null, end: null, durationMs: null },
    questions: { start: null, end: null, durationMs: null },
    firstArtifact: { timestamp: null, elapsedMs: null, path: null },
    validation: { start: null, end: null, durationMs: null },
    reviews: { start: null, end: null, durationMs: null },
    finalEvaluation: { start: null, end: null, durationMs: null },
  };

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

  let turnCount = 0;
  let toolCallCount = 0;
  let lastHeartbeat = Date.now();
  let stdoutBuffer = '';

  const checkWorkspaceArtifacts = () => {
    const now = Date.now();

    // Check passages
    const p1 = join(workspaceDir, 'passage1.md');
    const p2 = join(workspaceDir, 'passage2.md');
    const p3 = join(workspaceDir, 'passage3.md');
    if (!stages.passages.end && existsSync(p1) && existsSync(p2) && existsSync(p3)) {
      try {
        const s1 = statSync(p1).size;
        const s2 = statSync(p2).size;
        const s3 = statSync(p3).size;
        if (s1 > 1000 && s2 > 1000 && s3 > 1000) {
          stages.passages.end = now;
          stages.passages.durationMs = now - (stages.passages.start || startTime);
          console.log(`\n[Stage Milestone] Passages authored (P1: ${s1}B, P2: ${s2}B, P3: ${s3}B) at +${((now - startTime)/1000).toFixed(1)}s`);
        }
      } catch {}
    }

    // Check exam.json
    const examPath = join(workspaceDir, 'exam.json');
    if (!stages.firstArtifact.timestamp && existsSync(examPath)) {
      try {
        const exam = JSON.parse(readFileSync(examPath, 'utf8'));
        const qCount = (exam.sections || []).flatMap(s => s.questionGroups || []).flatMap(g => g.questions || []).length;
        if (qCount >= 40) {
          stages.firstArtifact.timestamp = now;
          stages.firstArtifact.elapsedMs = now - startTime;
          stages.firstArtifact.path = examPath;
          stages.questions.end = now;
          stages.questions.durationMs = now - (stages.questions.start || startTime);
          console.log(`\n[Stage Milestone] First valid 40Q artifact created: ${qCount} questions at +${((now - startTime)/1000).toFixed(1)}s`);
        }
      } catch {}
    }

    // Check reviews
    const semRep = join(workspaceDir, 'semantic-checker/report.json');
    const exRep = join(workspaceDir, 'ielts-examiner/report.json');
    const factRep = join(workspaceDir, 'fact-checker/report.json');
    if (!stages.reviews.end && existsSync(semRep) && existsSync(exRep) && existsSync(factRep)) {
      stages.reviews.end = now;
      stages.reviews.durationMs = now - (stages.reviews.start || startTime);
      console.log(`\n[Stage Milestone] Specialist reviews completed at +${((now - startTime)/1000).toFixed(1)}s`);
    }

    // Check completion manifest
    const manifestPath = join(workspaceDir, 'reading.completion.json');
    if (!stages.finalEvaluation.end && existsSync(manifestPath)) {
      stages.finalEvaluation.end = now;
      stages.finalEvaluation.durationMs = now - (stages.finalEvaluation.start || startTime);
      console.log(`\n[Stage Milestone] Completion manifest produced at +${((now - startTime)/1000).toFixed(1)}s`);
    }
  };

  child.stdout.on('data', chunk => {
    stdoutBuffer += chunk.toString('utf8');
    const lines = stdoutBuffer.split('\n');
    stdoutBuffer = lines.pop(); // keep last incomplete line

    for (const line of lines) {
      if (!line.trim()) continue;
      try {
        const ev = JSON.parse(line);
        const elapsed = ((Date.now() - startTime) / 1000).toFixed(1);
        if (ev.type === 'turn_start') {
          turnCount++;
          if (turnCount === 1) {
            stages.startup.end = Date.now();
            stages.startup.durationMs = stages.startup.end - startTime;
            stages.passages.start = stages.startup.end;
            console.log(`[+${elapsed}s] [Stage Milestone] Startup initialized (${stages.startup.durationMs}ms)`);
          }
          console.log(`[+${elapsed}s] Turn ${turnCount} start`);
        } else if (ev.type === 'tool_execution_start') {
          toolCallCount++;
          const name = ev.toolName;
          let argSummary = '';
          if (ev.args) {
            if (ev.args.command) argSummary = ` "${ev.args.command.slice(0, 80).replace(/\n/g, ' ')}"`;
            else if (ev.args.path) argSummary = ` ${ev.args.path}`;
            else if (ev.args.agent) argSummary = ` [agent: ${ev.args.agent}]`;
            else if (ev.args.workflow) argSummary = ` [workflow: ${typeof ev.args.workflow === 'string' ? ev.args.workflow : 'custom'}]`;
          }
          console.log(`[+${elapsed}s] Tool call #${toolCallCount}: ${name}${argSummary}`);
          if (name === 'subagent' && !stages.reviews.start && turnCount > 5) {
            stages.reviews.start = Date.now();
          } else if (name === 'validate_exam' && !stages.validation.start) {
            stages.validation.start = Date.now();
          }
        } else if (ev.type === 'tool_execution_end') {
          const elapsed = ((Date.now() - startTime) / 1000).toFixed(1);
          console.log(`[+${elapsed}s] Tool result: ${ev.toolName} ${ev.isError ? 'FAILED' : 'OK'} (${ev.durationMs}ms)`);
          if (ev.toolName === 'validate_exam' && stages.validation.start && !stages.validation.end) {
            stages.validation.end = Date.now();
            stages.validation.durationMs = stages.validation.end - stages.validation.start;
          }
        }
      } catch {}
    }

    checkWorkspaceArtifacts();

    const now = Date.now();
    if (now - lastHeartbeat >= 15000) {
      lastHeartbeat = now;
      const elapsed = ((now - startTime) / 1000).toFixed(0);
      let filesInWs = [];
      try {
        filesInWs = readdirSync(workspaceDir);
      } catch {}
      console.log(`[+${elapsed}s] [HEARTBEAT] Elapsed: ${elapsed}s | Turns: ${turnCount} | Tools: ${toolCallCount} | Workspace files: ${filesInWs.join(', ') || 'none'}`);
    }
  });

  const TIMEOUT_MS = 3600000; // 60 minutes
  let timedOut = false;
  const { code: rawCode, signal: rawSignal } = await new Promise(res => {
    const timer = setTimeout(() => {
      timedOut = true;
      console.log(`\n[Timeout] 60 minutes reached. Terminating process...`);
      child.kill('SIGTERM');
      setTimeout(() => child.kill('SIGKILL'), 10000);
      res({ code: -1, signal: 'SIGTERM' });
    }, TIMEOUT_MS);

    child.on('close', (code, signal) => {
      clearTimeout(timer);
      stdoutStream.end(() => {
        stderrStream.end(() => {
          res({ code, signal });
        });
      });
    });
  });

  const wallClockMs = Date.now() - startTime;
  const actualExitCode = rawCode !== null ? rawCode : (rawSignal ? -1 : 0);
  console.log(`\n\n[Finished] Exit code: ${actualExitCode} (signal: ${rawSignal}) in ${(wallClockMs / 1000).toFixed(1)}s (${(wallClockMs / 60000).toFixed(2)} min)`);

  // Final check of artifacts
  checkWorkspaceArtifacts();

  // Scan all JSONL traces in the run directory
  const allJsonlFiles = findJsonlFiles(runDir);
  console.log(`Found ${allJsonlFiles.length} JSONL session transcript files.`);

  // Parse sessions and collect metrics
  const agentMetrics = {};
  let totalInputTokens = 0, totalOutputTokens = 0, totalReasoningTokens = 0;
  let totalCacheReadTokens = 0, totalCacheWriteTokens = 0, totalTokens = 0;
  let totalModelLatencyMs = 0;
  let totalTurns = 0;
  const toolStats = { total: 0, byName: {}, failures: 0, rejections: 0 };
  const toolFailuresList = [];

  for (const jsonlFile of allJsonlFiles) {
    const events = parseSessionJsonl(jsonlFile);
    if (!events.length) continue;

    let agentName = 'parent (exam designer)';
    let sessionId = null;
    let modelName = 'MiniMax-M2.7';
    let thinkingLevel = 'minimal';

    const firstEv = events[0];
    if (firstEv) {
      if (firstEv.id) sessionId = firstEv.id;
    }

    const subMatch = jsonlFile.match(/([a-f0-9-]+)_([a-zA-Z0-9-]+)_\d+_transcript\.jsonl/);
    if (subMatch) {
      agentName = subMatch[2];
    } else if (jsonlFile.includes('semantic-checker')) {
      agentName = 'semantic-checker';
    } else if (jsonlFile.includes('ielts-examiner')) {
      agentName = 'ielts-examiner';
    } else if (jsonlFile.includes('fact-checker')) {
      agentName = 'fact-checker';
    } else if (jsonlFile.includes('passage-author')) {
      agentName = 'passage-author';
    } else if (jsonlFile.includes('question-author')) {
      agentName = 'question-author';
    }

    if (!agentMetrics[agentName]) {
      agentMetrics[agentName] = {
        agent: agentName,
        sessionId,
        turns: 0,
        modelLatencyMs: 0,
        inputTokens: 0,
        outputTokens: 0,
        reasoningTokens: 0,
        cacheReadTokens: 0,
        cacheWriteTokens: 0,
        totalTokens: 0,
        costUsd: 0,
        toolsUsed: {},
      };
    }

    const m = agentMetrics[agentName];

    for (const ev of events) {
      if (ev.type === 'model_change' && ev.modelId) modelName = ev.modelId;
      if (ev.type === 'thinking_level_change' && ev.thinkingLevel) thinkingLevel = ev.thinkingLevel;

      if (ev.type === 'message' && ev.message) {
        const msg = ev.message;
        if (msg.role === 'assistant') {
          m.turns++;
          totalTurns++;
          if (msg.usage) {
            const inp = msg.usage.input || 0;
            const out = msg.usage.output || 0;
            const rz = msg.usage.reasoning || 0;
            const cr = msg.usage.cacheRead || 0;
            const cw = msg.usage.cacheWrite || 0;
            const tot = msg.usage.totalTokens || (inp + out + cr + cw);

            m.inputTokens += inp;
            m.outputTokens += out;
            m.reasoningTokens += rz;
            m.cacheReadTokens += cr;
            m.cacheWriteTokens += cw;
            m.totalTokens += tot;

            totalInputTokens += inp;
            totalOutputTokens += out;
            totalReasoningTokens += rz;
            totalCacheReadTokens += cr;
            totalCacheWriteTokens += cw;
            totalTokens += tot;
          }
          if (msg.durationMs) {
            m.modelLatencyMs += msg.durationMs;
            totalModelLatencyMs += msg.durationMs;
          }
          if (Array.isArray(msg.content)) {
            for (const part of msg.content) {
              if (part.type === 'toolCall') {
                toolStats.total++;
                toolStats.byName[part.name] = (toolStats.byName[part.name] || 0) + 1;
                m.toolsUsed[part.name] = (m.toolsUsed[part.name] || 0) + 1;
              }
            }
          }
        } else if (msg.role === 'toolResult') {
          if (msg.isError) {
            toolStats.failures++;
            toolFailuresList.push({
              toolName: msg.toolName,
              toolCallId: msg.toolCallId,
              text: JSON.stringify(msg.content).slice(0, 200),
            });
          }
        }
      }
    }
    m.costUsd = calculateCost({
      input: m.inputTokens,
      output: m.outputTokens,
      cacheRead: m.cacheReadTokens,
      cacheWrite: m.cacheWriteTokens,
    });
  }

  const totalCostUsd = calculateCost({
    input: totalInputTokens,
    output: totalOutputTokens,
    cacheRead: totalCacheReadTokens,
    cacheWrite: totalCacheWriteTokens,
  });

  // Collect artifact details and hashes
  const artifactPaths = {
    examJson: join(workspaceDir, 'exam.json'),
    deliveryJson: join(workspaceDir, 'exam.delivery.json'),
    evidenceJson: join(workspaceDir, 'evidence.json'),
    passage1: join(workspaceDir, 'passage1.md'),
    passage2: join(workspaceDir, 'passage2.md'),
    passage3: join(workspaceDir, 'passage3.md'),
    semanticReport: join(workspaceDir, 'semantic-checker/report.json'),
    semanticDerivations: join(workspaceDir, 'semantic-checker/derivations.json'),
    examinerReport: join(workspaceDir, 'ielts-examiner/report.json'),
    examinerDerivations: join(workspaceDir, 'ielts-examiner/derivations.json'),
    factualReport: join(workspaceDir, 'fact-checker/report.json'),
    completionManifest: join(workspaceDir, 'reading.completion.json'),
    completionEvaluation: join(workspaceDir, 'reading.completion.evaluation.json'),
  };

  const artifactHashes = {};
  for (const [key, p] of Object.entries(artifactPaths)) {
    artifactHashes[key] = {
      path: p,
      exists: existsSync(p),
      sizeBytes: existsSync(p) ? statSync(p).size : 0,
      sha256: fileSha256(p),
    };
  }

  // Canonical structural validation of exam.json
  let canonicalValidation = { status: 'NOT_RUN', diagnostics: [], checks: [], data: null };
  if (existsSync(artifactPaths.examJson) && canonicalContext && validateExam && createReport) {
    try {
      const examData = JSON.parse(readFileSync(artifactPaths.examJson, 'utf8'));
      const rep = createReport(canonicalContext);
      validateExam(canonicalContext, rep, examData, '/exam', false);
      const res = rep.finish();
      canonicalValidation = {
        status: res.status,
        checks: res.checks || [],
        diagnostics: (res.diagnostics || []).map(d => ({ code: d.code, status: d.status, message: d.message })),
        data: res.data || null,
      };
    } catch (e) {
      canonicalValidation = { status: 'ERROR', error: e.message };
    }
  }

  // Authoritative Completion Gate Evaluation
  let gateEvaluation = { overallStatus: 'NOT_RUN', axes: {}, checks: [], diagnostics: [] };
  if (existsSync(artifactPaths.completionManifest) && evaluateRuntimeCompletion) {
    try {
      const g = evaluateRuntimeCompletion(workspaceDir);
      gateEvaluation = {
        overallStatus: g.overallStatus,
        publicationReady: g.publicationReady,
        axes: g.axes,
        checks: g.checks,
        diagnostics: g.diagnostics,
      };
    } catch (e) {
      gateEvaluation = { overallStatus: 'ERROR', error: e.message };
    }
  }

  // Compile full benchmark report data
  const benchmarkReport = {
    runId,
    timestamp: new Date().toISOString(),
    startIso: new Date(startTime).toISOString(),
    endIso: new Date().toISOString(),
    wallClockMs,
    wallClockFormatted: `${Math.floor(wallClockMs / 60000)}m ${((wallClockMs % 60000) / 1000).toFixed(1)}s`,
    exitCode: actualExitCode,
    timedOut,
    stages: {
      startupMs: stages.startup.durationMs,
      passagesMs: stages.passages.durationMs,
      questionsMs: stages.questions.durationMs,
      firstArtifactMs: stages.firstArtifact.elapsedMs,
      validationMs: stages.validation.durationMs,
      reviewsMs: stages.reviews.durationMs,
      finalEvaluationMs: stages.finalEvaluation.durationMs,
    },
    tokensAndCost: {
      totalTokens,
      inputTokens: totalInputTokens,
      outputTokens: totalOutputTokens,
      reasoningTokens: totalReasoningTokens,
      cacheReadTokens: totalCacheReadTokens,
      cacheWriteTokens: totalCacheWriteTokens,
      totalCostUsd: Number(totalCostUsd.toFixed(6)),
    },
    agentMetrics,
    toolStats,
    toolFailuresList,
    artifacts: artifactHashes,
    canonicalValidation,
    gateEvaluation,
  };

  const metricsFile = join(metricsDir, `${runId}.json`);
  writeFileSync(metricsFile, JSON.stringify(benchmarkReport, null, 2));
  console.log(`\nMetrics saved to: ${metricsFile}`);

  // Print Formatted Report
  console.log('\n' + '='.repeat(75));
  console.log('LANGFENS — LIVE 40Q BENCHMARK REPORT');
  console.log('='.repeat(75));
  console.log(`Total Wall-Clock Duration:    ${benchmarkReport.wallClockFormatted} (${(wallClockMs / 1000).toFixed(1)}s)`);
  console.log(`Time to First 40Q Artifact:   ${stages.firstArtifact.elapsedMs ? `${(stages.firstArtifact.elapsedMs / 1000).toFixed(1)}s` : 'N/A'}`);
  console.log(`Total Model Latency:          ${(totalModelLatencyMs / 1000).toFixed(1)}s (${((totalModelLatencyMs / wallClockMs) * 100).toFixed(1)}% of wall-clock)`);
  console.log(`Total LLM Turns:              ${totalTurns}`);
  console.log(`Total Tool Calls:             ${toolStats.total} (${toolStats.failures} failures)`);
  console.log(`Total Tokens:                 ${totalTokens.toLocaleString()} (Reasoning: ${totalReasoningTokens.toLocaleString()})`);
  console.log(`Total Paid Cost:              $${totalCostUsd.toFixed(4)} USD`);
  console.log(`Structural Validation Status: ${canonicalValidation.status}`);
  console.log(`Completion Gate Status:       ${gateEvaluation.overallStatus || 'N/A'}`);
  console.log('-'.repeat(75));
  console.log('Artifact SHA-256 Hashes:');
  for (const [name, info] of Object.entries(artifactHashes)) {
    if (info.exists) {
      console.log(`  ${name.padEnd(22)}: ${info.sha256} (${info.sizeBytes} B)`);
    } else {
      console.log(`  ${name.padEnd(22)}: MISSING`);
    }
  }
  console.log('='.repeat(75));

  return benchmarkReport;
}

runBenchmark().catch(err => {
  console.error('Benchmark fatal error:', err);
  process.exit(1);
});
