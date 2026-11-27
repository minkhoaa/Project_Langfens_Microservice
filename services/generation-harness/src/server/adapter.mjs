import { spawn } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve, basename } from "node:path";
import { fileURLToPath } from "node:url";
import readline from "node:readline";
import { runtimeLaunch, harnessRoot } from "../../scripts/runtime.mjs";
import { evaluateRuntimeCompletion } from "../../.generation/reading/provenance.ts";

const __dirname = dirname(fileURLToPath(import.meta.url));
const RUNS_BASE = resolve(harnessRoot, ".runtime/reading/runs");
const ARTIFACT_SAMPLE = resolve(harnessRoot, ".generation/artifacts/reading-section-1/exam.json");

/**
 * Initial empty milestones for IELTS Reading generation.
 */
export function createDefaultMilestones() {
  return [
    { id: "INITIALIZATION", name: "Agent & Reading tools initialization", status: "pending" },
    { id: "PASSAGE_AUTHORING", name: "Academic passage generation", status: "pending" },
    { id: "QUESTION_AUTHORING", name: "Authoring 13 canonical questions", status: "pending" },
    { id: "STRUCTURAL_VALIDATION", name: "Contract & schema validation", status: "pending" },
    { id: "SEMANTIC_REVIEW", name: "Specialist semantic review", status: "pending" },
    { id: "EXAMINER_REVIEW", name: "IELTS examiner evaluation", status: "pending" },
    { id: "COMPLETION_GATE", name: "6-axis completion gate verification", status: "pending" },
  ];
}

/**
 * Strips private keys and explanations to create a student-safe delivery exam projection.
 */
export function projectToStudentExam(exam) {
  if (!exam || typeof exam !== "object") return null;

  const sections = (exam.sections || []).map((sec, secIdx) => {
    const questionGroups = (sec.questionGroups || []).map((grp, grpIdx) => {
      const questions = (grp.questions || []).map((q) => {
        const studentQ = {
          id: q.id,
          idx: q.idx,
          groupId: q.groupId,
          sectionId: q.sectionId,
          type: q.type,
          skill: q.skill || "READING",
          difficulty: q.difficulty,
          promptMd: q.promptMd,
          imageUrl: q.imageUrl || null,
          options: (q.options || []).map((o) => ({
            id: o.id,
            idx: o.idx,
            contentMd: o.contentMd,
            imageUrl: o.imageUrl || null,
            altText: o.altText || null,
            // isCorrect is explicitly OMITTED
          })),
        };
        if (q.flowChartNodes) {
          studentQ.flowChartNodes = q.flowChartNodes;
        }
        return studentQ;
      });

      return {
        id: grp.id || `group-${grpIdx + 1}`,
        idx: grp.idx || grpIdx + 1,
        sectionId: grp.sectionId || sec.id,
        startIdx: grp.startIdx,
        endIdx: grp.endIdx,
        instructionMd: grp.instructionMd,
        questions,
      };
    });

    return {
      id: sec.id || `section-${secIdx + 1}`,
      idx: sec.idx || secIdx + 1,
      title: sec.title || `Section ${secIdx + 1}`,
      instructionsMd: sec.instructionsMd || null,
      passageMd: sec.passageMd || "",
      questionGroups,
    };
  });

  return {
    id: exam.id || "generated-exam",
    title: exam.title || "IELTS Academic Reading Test",
    slug: exam.slug || "ielts-academic-reading-test",
    category: "IELTS",
    level: exam.level || "B2_C1",
    durationMin: 60,
    sections,
  };
}

/**
 * Builds the admin-only inspection projection containing full answer keys and evidence.
 */
export function extractAdminInspection(exam) {
  if (!exam || typeof exam !== "object") return { title: "", passageMd: "", questions: [] };

  const firstSec = (exam.sections || [])[0] || {};
  const questions = [];

  for (const sec of exam.sections || []) {
    for (const grp of sec.questionGroups || []) {
      for (const q of grp.questions || []) {
        questions.push({
          id: q.id,
          idx: q.idx,
          type: q.type,
          promptMd: q.promptMd,
          explanationMd: q.explanationMd || "",
          options: (q.options || []).map((o) => ({
            id: o.id,
            idx: o.idx,
            contentMd: o.contentMd,
            isCorrect: Boolean(o.isCorrect),
          })),
          blankAcceptTexts: q.blankAcceptTexts || null,
          matchPairs: q.matchPairs || null,
          orderCorrects: q.orderCorrects || null,
          shortAnswerAcceptTexts: q.shortAnswerAcceptTexts || null,
          evidence: q.evidence || null,
        });
      }
    }
  }

  questions.sort((a, b) => a.idx - b.idx);

  return {
    title: exam.title || firstSec.title || "IELTS Academic Reading Section",
    passageMd: firstSec.passageMd || "",
    questions,
  };
}

/**
 * Generation Harness Adapter managing native subprocess runs and event translations.
 */
export class GenerationAdapter {
  constructor(options = {}) {
    this.runsDir = options.runsDir || RUNS_BASE;
    this.mockMode = Boolean(options.mockMode || process.env.MOCK_HARNESS === "1");
    this.activeRuns = new Map();
    mkdirSync(this.runsDir, { recursive: true, mode: 0o700 });
  }

  /**
   * Starts a new generation job.
   */
  async startRun(req) {
    const runId = `gen-${Date.now()}-${Math.random().toString(36).substring(2, 9)}`;
    const workspaceDir = join(this.runsDir, runId);
    mkdirSync(workspaceDir, { recursive: true, mode: 0o700 });

    const runMeta = {
      id: runId,
      domain: req.domain || "reading",
      status: "running",
      createdAt: new Date().toISOString(),
      startedAt: new Date().toISOString(),
      configuration: {
        domain: req.domain || "reading",
        topic: req.topic,
        questionCount: req.questionCount || 13,
        provider: req.provider || "default",
        model: req.model || "default",
      },
      stats: {
        durationMs: 0,
        tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
        cost: { amount: null, currency: "USD", source: "unknown" },
        costUsd: 0,
      },
    };

    const runState = {
      meta: runMeta,
      workspaceDir,
      phase: "initializing",
      message: "Starting native IELTS generation harness...",
      milestones: createDefaultMilestones(),
      childProcess: null,
      listeners: new Set(),
      tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
      cost: { amount: null, currency: "USD", source: "unknown" },
      modelCalls: new Map(),
      sessionId: null,
      startTime: Date.now(),
      settleGate: null,
      logs: [],
    };

    runMeta.logs = runState.logs;

    this.activeRuns.set(runId, runState);
    this.persistMeta(runId);

    if (this.mockMode) {
      this.executeMockRun(runId, req);
    } else {
      this.executeNativeRun(runId, req);
    }

    return runMeta;
  }

  /**
   * Retrieve active or persisted run metadata.
   */
  getRun(runId) {
    const active = this.activeRuns.get(runId);
    if (active) return active.meta;

    const metaFile = join(this.runsDir, runId, "run-meta.json");
    if (existsSync(metaFile)) {
      try {
        return JSON.parse(readFileSync(metaFile, "utf8"));
      } catch {
        return null;
      }
    }
    return null;
  }

  /**
   * List recent runs.
   */
  listRuns() {
    const results = [];
    for (const [, state] of this.activeRuns) {
      results.push(state.meta);
    }

    if (existsSync(this.runsDir)) {
      try {
        const dirs = readdirSync(this.runsDir);
        for (const dir of dirs) {
          if (this.activeRuns.has(dir)) continue;
          const metaPath = join(this.runsDir, dir, "run-meta.json");
          if (existsSync(metaPath)) {
            try {
              results.push(JSON.parse(readFileSync(metaPath, "utf8")));
            } catch {}
          }
        }
      } catch {}
    }

    results.sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime());
    return results;
  }

  /**
   * Subscribe to progress updates for a run.
   */
  subscribe(runId, listener) {
    const run = this.activeRuns.get(runId);
    if (!run) return null;

    run.listeners.add(listener);
    // Send immediate snapshot
    listener(this.currentProgress(run));

    return () => {
      run.listeners.delete(listener);
    };
  }

  addLog(run, level, message, source = "system") {
    const entry = {
      timestamp: new Date().toISOString(),
      level, // 'info' | 'agent' | 'tool' | 'gate' | 'warn' | 'error'
      source,
      message,
    };
    run.logs.push(entry);
    if (run.logs.length > 500) run.logs.shift();
    run.meta.logs = run.logs;
    return entry;
  }

  currentProgress(run) {
    return {
      runId: run.meta.id,
      status: run.meta.status,
      phase: run.phase,
      message: run.message,
      elapsedMs: Date.now() - run.startTime,
      milestones: run.milestones,
      currentStep: run.phase,
      tokens: run.tokens,
      cost: run.cost,
      costUsd: run.meta.stats.costUsd || 0,
      logs: run.logs,
      timestamp: new Date().toISOString(),
    };
  }

  broadcast(run) {
    const progress = this.currentProgress(run);
    for (const listener of run.listeners) {
      try {
        listener(progress);
      } catch {}
    }
  }

  setMilestone(run, milestoneId, status, message) {
    const m = run.milestones.find((x) => x.id === milestoneId);
    if (m) {
      m.status = status;
      if (message) m.message = message;
      if (status === "completed" || status === "running" || status === "failed") {
        m.timestamp = new Date().toISOString();
      }
    }
  }

  /**
   * Cancels a running job.
   */
  async cancelRun(runId) {
    const run = this.activeRuns.get(runId);
    if (!run || run.meta.status !== "running") return false;

    run.meta.status = "cancelled";
    run.meta.completedAt = new Date().toISOString();
    run.phase = "failed";
    run.message = "Generation cancelled by administrator.";

    if (run.childProcess) {
      try {
        run.childProcess.stdin?.write(JSON.stringify({ type: "abort" }) + "\n");
      } catch {}
      setTimeout(() => {
        try {
          run.childProcess?.kill("SIGTERM");
        } catch {}
      }, 1000);
    }

    this.broadcast(run);
    this.persistMeta(runId);
    return true;
  }

  /**
   * Retrieves the GenerationResult for a run.
   */
  getResult(runId) {
    const run = this.activeRuns.get(runId);
    const workspaceDir = run ? run.workspaceDir : join(this.runsDir, runId);
    const examPath = join(workspaceDir, "exam.json");

    if (!existsSync(examPath)) {
      return null;
    }

    let examData;
    try {
      examData = JSON.parse(readFileSync(examPath, "utf8"));
    } catch {
      return null;
    }

    // Authoritative completion gate evaluation
    let gate;
    try {
      gate = evaluateRuntimeCompletion(workspaceDir);
    } catch {
      gate = {
        overallStatus: "UNVERIFIED",
        publicationReady: false,
        publicationIntegration: "NOT_IMPLEMENTED",
        axes: {
          structure: "UNVERIFIED",
          semantic: "UNVERIFIED",
          ieltsExamination: "UNVERIFIED",
          backendFixtureParity: "UNVERIFIED",
          backendRuntimeEvidence: "UNVERIFIED",
          reviewProvenance: "UNVERIFIED",
        },
        checks: [],
        diagnostics: [],
      };
    }

    const studentPreview = projectToStudentExam(examData);
    const adminInspection = extractAdminInspection(examData);

    const questionCount = adminInspection.questions.length;
    let answerSlotCount = 0;
    for (const q of adminInspection.questions) {
      if (q.blankAcceptTexts) {
        answerSlotCount += Object.keys(q.blankAcceptTexts).length || 1;
      } else if (q.matchPairs) {
        answerSlotCount += Object.keys(q.matchPairs).length || 1;
      } else if (q.orderCorrects) {
        answerSlotCount += q.orderCorrects.length || 1;
      } else {
        answerSlotCount += 1;
      }
    }

    return {
      runId,
      artifactRef: `/api-generation/jobs/${runId}/artifact`,
      overallStatus: gate.overallStatus,
      researchAcceptance: gate.researchAcceptance || (gate.overallStatus === "FAIL" ? "FAIL" : (gate.axes?.structure === "PASS" ? "PASS" : "UNVERIFIED")),
      publicationReady: gate.publicationReady ?? false,
      publicationIntegration: "NOT_IMPLEMENTED",
      publicationNotes: "Automated generation output requires verified reviewer evidence and staged backend acceptance before publication.",
      questionCount,
      answerSlotCount,
      axes: gate.axes,
      checks: gate.checks || [],
      diagnostics: gate.diagnostics || [],
      studentPreview,
      adminInspection,
    };
  }

  /**
   * Persists run metadata to disk.
   */
  persistMeta(runId) {
    const run = this.activeRuns.get(runId);
    if (!run) return;
    try {
      const file = join(run.workspaceDir, "run-meta.json");
      writeFileSync(file, JSON.stringify(run.meta, null, 2) + "\n", { mode: 0o600 });
    } catch {}
  }

  /**
   * Native execution via runtimeLaunch and RPC JSON protocol.
   */
  executeNativeRun(runId, req) {
    const run = this.activeRuns.get(runId);
    if (!run) return;

    this.setMilestone(run, "INITIALIZATION", "running");
    this.addLog(run, "info", `Initializing Reading harness in workspace: ${runId}`, "runtime");
    this.broadcast(run);

    const launchArgs = ["--reading", "--mode", "rpc", "--cwd", run.workspaceDir];
    if (req.provider && req.provider !== "default") {
      launchArgs.push("--provider", req.provider);
    }
    if (req.model && req.model !== "default") {
      launchArgs.push("--model", req.model);
    }
    if (process.env.GENERATION_HARNESS_OFFLINE === "1") {
      launchArgs.push("--offline");
    }

    let launch;
    try {
      launch = runtimeLaunch(launchArgs);
    } catch (err) {
      run.meta.status = "failed";
      run.meta.error = `Launcher error: ${err.message}`;
      run.phase = "failed";
      this.broadcast(run);
      this.persistMeta(runId);
      return;
    }

    const child = spawn(launch.command, launch.args, {
      cwd: launch.cwd,
      env: launch.env,
      stdio: ["pipe", "pipe", "pipe"],
    });

    run.childProcess = child;

    const rl = readline.createInterface({ input: child.stdout });

    rl.on("line", (line) => {
      let event;
      try {
        event = JSON.parse(line);
      } catch {
        return;
      }

      this.handleNativeEvent(run, event);
    });

    child.stderr.on("data", (data) => {
      // Internal warnings/errors tracked
      const text = data.toString();
      if (text.includes("Error:") || text.includes("Exception:")) {
        run.meta.error = text.trim().slice(0, 500);
      }
    });

    child.on("error", (err) => {
      run.meta.status = "failed";
      run.meta.error = err.message;
      run.phase = "failed";
      this.addLog(run, "error", `Harness process error: ${err.message}`, "runtime");
      this.broadcast(run);
      this.persistMeta(runId);
    });

    child.on("exit", (code, signal) => {
      this.reconcileSessionTelemetry(run);
      if (run.meta.status === "running") {
        if (code === 0) {
          run.meta.status = "completed";
          run.phase = "completed";
          run.message = "Generation completed successfully.";
          this.addLog(run, "info", "Native harness process exited with code 0", "runtime");
          if (run.settleGate) {
            this.setMilestone(run, "COMPLETION_GATE", "completed", run.settleGate.overallStatus || "Ready");
          } else {
            this.setMilestone(run, "COMPLETION_GATE", "failed", "NOT_EVALUATED");
          }
        } else {
          run.meta.status = "failed";
          run.meta.error = run.meta.error || `Process exited with code ${code ?? signal}`;
          run.phase = "failed";
          this.addLog(run, "error", run.meta.error, "runtime");
        }
        run.meta.completedAt = new Date().toISOString();
        run.meta.stats.durationMs = Date.now() - run.startTime;
        this.broadcast(run);
        this.persistMeta(runId);
      }
    });

    // Send the prompt once process is listening
    const sanitizedTopic = String(req.topic || "Academic Topic").replace(/["\r\n\\]/g, " ").trim();
    const qCount = Number(req.questionCount) || 13;
    const promptMessage = `Generate a new IELTS Academic Reading section about "${sanitizedTopic}" with one academic passage and exactly ${qCount} questions worth ${qCount} marks. Use your existing specialist agents, skills, tools, and verification workflow to create, review, validate, and improve the exam. Ensure answers are unambiguous, passage-grounded, and factually accurate. Deliver the completed exam and verification results.`;

    // Wait briefly for init then send prompt
    setTimeout(() => {
      if (child.stdin?.writable) {
        this.setMilestone(run, "INITIALIZATION", "completed");
        this.setMilestone(run, "PASSAGE_AUTHORING", "running");
        run.phase = "authoring_passage";
        run.message = `Authoring academic passage on topic "${sanitizedTopic}"...`;
        this.addLog(run, "agent", `Exam Designer activated: starting generation for "${sanitizedTopic}" (13 questions)`, "exam-designer");
        this.broadcast(run);

        child.stdin.write(JSON.stringify({ id: "prompt-1", type: "prompt", message: promptMessage }) + "\n");
      }
    }, 400);
  }

  /**
   * Records or updates usage for a single model call without cumulative streaming duplication.
   */
  recordModelUsage(run, callKey, usage, costSource = "unknown") {
    if (!usage || typeof usage !== "object") return;
    const input = Number(usage.input ?? usage.inputTokens ?? 0) || 0;
    const output = Number(usage.output ?? usage.outputTokens ?? 0) || 0;
    const cacheRead = Number(usage.cacheRead ?? usage.cacheReadTokens ?? 0) || 0;
    const cacheWrite = Number(usage.cacheWrite ?? usage.cacheWriteTokens ?? 0) || 0;
    const total = Number(usage.totalTokens ?? (input + output + cacheRead + cacheWrite)) || 0;

    let callCost = null;
    let effectiveCostSource = costSource;
    if (usage.cost && typeof usage.cost === "object" && typeof usage.cost.total === "number") {
      callCost = usage.cost.total;
      effectiveCostSource = "provider_reported";
    } else if (typeof usage.cost === "number") {
      callCost = usage.cost;
      effectiveCostSource = "provider_reported";
    }

    run.modelCalls.set(callKey, {
      input,
      output,
      cacheRead,
      cacheWrite,
      total,
      cost: callCost,
      costSource: effectiveCostSource,
    });

    this.recomputeUsage(run);
  }

  recomputeUsage(run) {
    let totalIn = 0, totalOut = 0, totalCacheRead = 0, totalCacheWrite = 0, totalTok = 0;
    let totalCost = 0;
    let hasCost = false;
    let hasProviderCost = false;
    let hasCatalogCost = false;

    for (const call of run.modelCalls.values()) {
      totalIn += call.input;
      totalOut += call.output;
      totalCacheRead += call.cacheRead;
      totalCacheWrite += call.cacheWrite;
      totalTok += call.total;
      if (typeof call.cost === "number" && !isNaN(call.cost)) {
        totalCost += call.cost;
        hasCost = true;
        if (call.costSource === "provider_reported") hasProviderCost = true;
        else if (call.costSource === "catalog_estimate") hasCatalogCost = true;
      }
    }

    run.tokens.input = totalIn;
    run.tokens.output = totalOut;
    run.tokens.cacheRead = totalCacheRead;
    run.tokens.cacheWrite = totalCacheWrite;
    run.tokens.total = totalTok;

    run.meta.stats.tokens = { ...run.tokens };

    if (hasCost) {
      const src = hasProviderCost && !hasCatalogCost ? "provider_reported" : (hasCatalogCost && !hasProviderCost ? "catalog_estimate" : "mixed");
      run.cost = { amount: totalCost, currency: "USD", source: src };
      run.meta.stats.cost = { ...run.cost };
      run.meta.stats.costUsd = totalCost;
    } else {
      run.cost = { amount: null, currency: "USD", source: "unknown" };
      run.meta.stats.cost = { ...run.cost };
      run.meta.stats.costUsd = 0;
    }
  }

  /**
   * Reconciles usage directly from authoritative session.jsonl on disk for parent and children.
   */
  reconcileSessionTelemetry(run) {
    if (!run.sessionId) return;
    try {
      const runtimeDir = resolve(process.env.GENERATION_HARNESS_RUNTIME_DIR || join(harnessRoot, ".runtime"));
      const sessionDirs = [
        join(runtimeDir, "reading/sessions"),
        join(runtimeDir, "sessions"),
      ];
      let sessionFile = null;
      for (const sDir of sessionDirs) {
        if (!existsSync(sDir)) continue;
        const matches = readdirSync(sDir).filter(f => f.endsWith(`${run.sessionId}.jsonl`));
        if (matches.length > 0) {
          sessionFile = join(sDir, matches[0]);
          break;
        }
      }
      if (!sessionFile || !existsSync(sessionFile)) return;

      // Drop inflight keys before authoritative disk reconciliation
      run.modelCalls.delete(`${run.sessionId}:inflight`);
      run.modelCalls.delete("parent:inflight");

      // Read parent messages
      const parentLines = readFileSync(sessionFile, "utf8").trim().split("\n");
      for (const line of parentLines) {
        if (!line.trim()) continue;
        try {
          const row = JSON.parse(line);
          if (row.type === "message" && row.message?.role === "assistant" && row.message?.usage) {
            const key = `${run.sessionId}:${row.message.id || row.id || row.timestamp}`;
            this.recordModelUsage(run, key, row.message.usage);
          }
        } catch {}
      }

      // Check child session directories (matching parent session base)
      const childRoot = join(dirname(sessionFile), basename(sessionFile, ".jsonl"));
      if (existsSync(childRoot)) {
        const childIds = readdirSync(childRoot);
        for (const childId of childIds) {
          const childDir = join(childRoot, childId);
          try {
            const runs = readdirSync(childDir);
            for (const r of runs) {
              const childSessionFile = join(childDir, r, "session.jsonl");
              if (existsSync(childSessionFile)) {
                const childLines = readFileSync(childSessionFile, "utf8").trim().split("\n");
                for (const line of childLines) {
                  if (!line.trim()) continue;
                  try {
                    const row = JSON.parse(line);
                    if (row.type === "message" && row.message?.role === "assistant" && row.message?.usage) {
                      const key = `${childId}:${row.message.id || row.id || row.timestamp}`;
                      this.recordModelUsage(run, key, row.message.usage);
                    }
                  } catch {}
                }
              }
            }
          } catch {}
        }
      }
    } catch {}
  }

  /**
   * Translates native RPC JSON events into domain progress.
   */
  handleNativeEvent(run, event) {
    if (!event || typeof event !== "object") return;

    // Track session identity
    if (event.type === "session" && event.id) {
      run.sessionId = event.id;
    }

    // Track usage without streaming delta duplication
    if (event.type === "message_end" && event.message?.role === "assistant" && event.message.usage) {
      const inflightKey = `${run.sessionId || "parent"}:inflight`;
      run.modelCalls.delete(inflightKey);
      const callKey = `${run.sessionId || "parent"}:${event.message.id || Date.now()}`;
      this.recordModelUsage(run, callKey, event.message.usage);
    } else if (event.type === "message_update" && event.usage) {
      // In-flight streaming update: update single inflight slot to avoid duplicate summing
      const inflightKey = `${run.sessionId || "parent"}:inflight`;
      this.recordModelUsage(run, inflightKey, event.usage);
    }

    // Custom Reading gate emitted before settlement
    // Supports both direct custom_message and entry_appended wire event
    const customEntry = (event.type === "custom_message")
      ? event
      : (event.type === "entry_appended" && event.entry?.type === "custom_message")
        ? event.entry
        : null;

    if (customEntry && customEntry.customType === "reading-completion") {
      run.settleGate = customEntry.details;
      this.setMilestone(run, "COMPLETION_GATE", "completed", customEntry.content);
      run.message = "Completion gate evaluated: " + (customEntry.content || "Ready");
      this.addLog(run, "gate", `Authoritative completion gate: ${customEntry.content || "Ready"}`, "completion-gate");
      this.broadcast(run);
      return;
    }

    // Tool activity
    const toolEvent = event.assistantMessageEvent;
    const toolName = event.toolName || toolEvent?.toolName;

    if (toolName) {
      if (toolName === "subagent") {
        // Child agent delegation
        run.message = "Coordinating specialist subagent...";
        this.addLog(run, "agent", "Subagent workflow dispatched", "exam-designer");
      } else if (toolName.startsWith("create_")) {
        this.setMilestone(run, "PASSAGE_AUTHORING", "completed");
        this.setMilestone(run, "QUESTION_AUTHORING", "running");
        run.phase = "authoring_questions";
        const typeName = toolName.replace("create_", "").replace(/_/g, " ").toUpperCase();
        run.message = `Authoring questions with canonical builder (${typeName})...`;
        this.addLog(run, "tool", `Question builder invoked: ${toolName}`, "question-author");
      } else if (toolName === "validate_exam" || toolName === "validate_question" || toolName === "validate_group") {
        this.setMilestone(run, "QUESTION_AUTHORING", "completed");
        this.setMilestone(run, "STRUCTURAL_VALIDATION", "running");
        run.phase = "validating";
        run.message = "Running structural validation on exam artifacts...";
        this.addLog(run, "tool", `Contract validation invoked: ${toolName}`, "validation");
      } else if (toolName === "verify_evidence" || toolName === "check_grading_parity") {
        this.setMilestone(run, "STRUCTURAL_VALIDATION", "completed");
        this.setMilestone(run, "SEMANTIC_REVIEW", "running");
        run.phase = "reviewing_semantic";
        run.message = "Verifying factual entailment and evidence offsets...";
        this.addLog(run, "agent", "Semantic specialist verifying factual grounding and evidence spans", "semantic-checker");
      } else if (toolName === "inspect_delivery_projection") {
        this.setMilestone(run, "SEMANTIC_REVIEW", "completed");
        this.setMilestone(run, "EXAMINER_REVIEW", "running");
        run.phase = "reviewing_examiner";
        run.message = "Evaluating examiner checks and public delivery projection...";
        this.addLog(run, "agent", "IELTS examiner validating difficulty progression and candidate delivery", "ielts-examiner");
      }
      this.broadcast(run);
    }

    // Settled event
    if (event.type === "agent_settled") {
      this.reconcileSessionTelemetry(run);
      if (event.aborted) {
        run.meta.status = "cancelled";
        run.phase = "failed";
        run.message = "Session was aborted.";
      } else {
        run.meta.status = "completed";
        run.phase = "completed";
        run.message = "Generation run settled successfully.";
        if (run.settleGate) {
          this.setMilestone(run, "COMPLETION_GATE", "completed", run.settleGate.overallStatus || "Ready");
        } else {
          this.setMilestone(run, "COMPLETION_GATE", "failed", "NOT_EVALUATED");
        }
      }
      run.meta.completedAt = new Date().toISOString();
      run.meta.stats.durationMs = Date.now() - run.startTime;
      this.broadcast(run);
      this.persistMeta(run.meta.id);
    }
  }

  /**
   * Deterministic mock execution for offline testing and browser verification.
   */
  executeMockRun(runId, req) {
    const run = this.activeRuns.get(runId);
    if (!run) return;

    const topic = req.topic || "The Urban Heat Island";

    const steps = [
      { delay: 100, phase: "initializing", message: "Loading Reading domain extension and specialist agents...", milestone: "INITIALIZATION", log: { level: "info", source: "runtime", msg: "Initialized native Reading profile in workspace" } },
      { delay: 300, phase: "authoring_passage", message: `Authoring authentic passage: "${topic}"...`, milestone: "PASSAGE_AUTHORING", log: { level: "agent", source: "passage-author", msg: `Generating academic passage for topic: "${topic}"` } },
      { delay: 600, phase: "authoring_questions", message: "Loading the mock Reading questions across multiple types...", milestone: "QUESTION_AUTHORING", log: { level: "tool", source: "question-author", msg: "create_completion & create_single_choice canonical builders invoked" } },
      { delay: 900, phase: "validating", message: "Validating canonical question types and exam structure...", milestone: "STRUCTURAL_VALIDATION", log: { level: "tool", source: "validation", msg: "validate_exam: checking hierarchy, word limits and 13-mark pilot gate" } },
      { delay: 1200, phase: "reviewing_semantic", message: "Semantic specialist verifying factual grounding and answerability...", milestone: "SEMANTIC_REVIEW", log: { level: "agent", source: "semantic-checker", msg: "verify_evidence: UTF-16 code unit offset verification & entailment audit" } },
      { delay: 1500, phase: "reviewing_examiner", message: "IELTS examiner validating difficulty progression and distractor parity...", milestone: "EXAMINER_REVIEW", log: { level: "agent", source: "ielts-examiner", msg: "inspect_delivery_projection: checking candidate view, parity and progression" } },
      { delay: 1800, phase: "settling", message: "Verifying 6-axis completion gate and saving exam artifacts...", milestone: "COMPLETION_GATE", log: { level: "gate", source: "completion-gate", msg: "evaluateRuntimeCompletion: axes verified, publicationReady=false" } },
    ];

    let current = 0;
    const timer = setInterval(() => {
      if (run.meta.status === "cancelled") {
        clearInterval(timer);
        return;
      }

      if (current < steps.length) {
        const step = steps[current];
        run.phase = step.phase;
        run.message = step.message;
        if (current > 0) {
          this.setMilestone(run, steps[current - 1].milestone, "completed");
        }
        this.setMilestone(run, step.milestone, "running");
        this.addLog(run, step.log.level, step.log.msg, step.log.source);
        run.tokens.input += 1250;
        run.tokens.output += 420;
        run.tokens.total = run.tokens.input + run.tokens.output;
        run.meta.stats.tokens = run.tokens;
        this.broadcast(run);
        current++;
      } else {
        clearInterval(timer);
        this.setMilestone(run, "COMPLETION_GATE", "completed");
        this.addLog(run, "info", "Run complete: exam.json and delivery projections ready for inspection", "runtime");

        // Copy sample exam artifact to workspace
        if (existsSync(ARTIFACT_SAMPLE)) {
          const sample = JSON.parse(readFileSync(ARTIFACT_SAMPLE, "utf8"));
          sample.title = `IELTS Academic Reading: ${topic}`;
          writeFileSync(join(run.workspaceDir, "exam.json"), JSON.stringify(sample, null, 2) + "\n");
        }

        run.meta.status = "completed";
        run.phase = "completed";
        run.message = "Generation finished. Exam ready for preview and inspection.";
        run.meta.completedAt = new Date().toISOString();
        run.meta.stats.durationMs = Date.now() - run.startTime;
        this.broadcast(run);
        this.persistMeta(runId);
      }
    }, 250);
  }
}
