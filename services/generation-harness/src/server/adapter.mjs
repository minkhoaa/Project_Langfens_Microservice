import { spawn } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, realpathSync, statSync, writeFileSync } from "node:fs";
import { dirname, join, resolve, basename } from "node:path";
import { fileURLToPath } from "node:url";
import readline from "node:readline";
import { Compile } from "typebox/compile";
import { runtimeLaunch, harnessRoot } from "../../scripts/runtime.mjs";
import { evaluateRuntimeCompletion } from "../../.generation/reading/provenance.ts";
import { evaluateArtifactGates } from "../../benchmarks/evaluate-rq2-gates.mjs";
import { getCanonicalContext } from "../../.generation/reading/evaluator.ts";
import { validateExam } from "../../.generation/reading/hierarchy.ts";
import { createReport } from "../../.generation/reading/support.ts";
import { createValidGrammarExam } from "../../.generation/grammar/test/fixture.mjs";
import { artifactDigest } from "../../benchmarks/midterm-evidence.mjs";

export const domainProfiles = {
  reading: { questionCount: 13, label: "Reading" },
  grammar: { questionCount: 10, label: "Grammar" },
};

export const extendedDomainProfiles = {
  listening: { questionCount: 10, label: "Listening" },
  writing: { questionCount: 1, label: "Writing" },
  speaking: { questionCount: 3, label: "Speaking" },
};

const __dirname = dirname(fileURLToPath(import.meta.url));
const RUNS_BASE = resolve(harnessRoot, ".runtime/reading/runs");
const ARTIFACT_SAMPLE = resolve(harnessRoot, ".generation/reading/test/fixtures/evaluator-13q.v1.json");
const READING_EXAM_SCHEMA_PATH = resolve(harnessRoot, ".generation/contracts/reading-exam.v1.schema.json");
const GRAMMAR_SCHEMA_PATH = resolve(harnessRoot, ".generation/grammar/contracts/grammar-types.v1.schema.json");

let compiledReadingExamSchema = null;
function getReadingExamValidator() {
  if (!compiledReadingExamSchema) {
    compiledReadingExamSchema = Compile(JSON.parse(readFileSync(READING_EXAM_SCHEMA_PATH, "utf8")));
  }
  return compiledReadingExamSchema;
}

function nativeArtifact(text, domain) {
  const exam = JSON.parse(text);
  if (domain === "grammar") {
    if (evaluateArtifactGates(domain, "SUCCESS", text, { profile: "rq2-v2" }).rules.status !== "PASS"
      || new Set(exam.items.map(item => item.type)).size !== 4) {
      throw Error("Invalid 10-item Grammar artifact");
    }
    return exam;
  }
  if (domain === "listening" || domain === "writing" || domain === "speaking") {
    if (!exam || typeof exam !== "object") throw Error(`Invalid ${domain} artifact`);
    return exam;
  }
  const validator = getReadingExamValidator();
  if (!validator.Check(exam)) {
    throw Error("Invalid Reading exam artifact against reading-exam.v1.schema.json");
  }
  const context = getCanonicalContext();
  const shape = validateExam(context, createReport(context), exam, "/exam", true);
  if (shape.pilot?.status !== "PASS" || shape.sectionCount !== 1 || shape.groupCount === 0) {
    throw Error("Invalid 13-mark Reading artifact");
  }
  return exam;
}

function terminate(child) {
  if (!child) return;
  const pid = child.pid;
  const killGroup = (signal) => {
    if (process.platform !== "win32" && pid) {
      try {
        process.kill(-pid, signal);
        return;
      } catch {}
    }
    try { child.kill(signal); } catch {}
  };
  killGroup("SIGTERM");
  const force = setTimeout(() => killGroup("SIGKILL"), 2000).unref();
  child.once("exit", () => clearTimeout(force));
}

/**
 * Initial empty milestones for IELTS Reading generation.
 */
export function createDefaultMilestones(domain = "reading") {
  const profile = domainProfiles[domain];
  return [
    { id: "INITIALIZATION", name: `Agent & ${profile.label} tools initialization`, status: "pending" },
    { id: "PASSAGE_AUTHORING", name: domain === "reading" ? "Academic passage generation" : "Grammar exercise setup", status: "pending" },
    { id: "QUESTION_AUTHORING", name: `Authoring ${profile.questionCount} canonical questions`, status: "pending" },
    { id: "STRUCTURAL_VALIDATION", name: "Contract & schema validation", status: "pending" },
    { id: "SEMANTIC_REVIEW", name: "Specialist semantic review", status: "pending" },
    { id: "EXAMINER_REVIEW", name: "IELTS examiner evaluation", status: "pending" },
    { id: "COMPLETION_GATE", name: domain === "reading" ? "6-axis completion gate verification" : "Grammar rules evaluation", status: "pending" },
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
    category: exam.category || "IELTS",
    level: exam.level || "B2_C1",
    durationMin: exam.durationMin ?? 60,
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

function grammarInspection(artifact) {
  const questions = artifact.items.map((item, i) => {
    const options = (item.options ?? []).map(option => option.trim());
    const match = options.findIndex(option => option.toUpperCase() === item.key.toUpperCase());
    const choice = match >= 0 || item.key.length !== 1 ? match : "ABCD".indexOf(item.key.toUpperCase());
    return {
      id: item.id,
      idx: i + 1,
      type: item.type === "MULTIPLE_CHOICE" ? "MULTIPLE_CHOICE_SINGLE"
        : item.type === "GAP_FILL" ? "SENTENCE_COMPLETION" : "SHORT_ANSWER",
      promptMd: item.type === "GAP_FILL" ? item.prompt.replace(/_{3,}|\[blank\]/gi, "[1]") : item.prompt,
      explanationMd: `**Rule**\n\n${item.rule}\n\n${item.explanation}`,
      options: options.map((option, j) => ({
        id: `${item.id}-option-${j + 1}`, idx: j + 1, contentMd: option, isCorrect: j === choice,
      })),
      ...(item.type === "GAP_FILL"
        ? { blankAcceptTexts: { 1: [item.key, ...(item.acceptableAlternatives ?? [])] } }
        : item.type !== "MULTIPLE_CHOICE" ? { shortAnswerAcceptTexts: [item.key, ...(item.acceptableAlternatives ?? [])] } : {}),
    };
  });
  return {
    title: artifact.title, category: "GRAMMAR", level: artifact.targetCEFR.split("-")[0], durationMin: 15,
    sections: [{
      title: artifact.title, instructionsMd: artifact.instructions,
      questionGroups: [{ startIdx: 1, endIdx: questions.length, questions }],
    }],
  };
}

/**
 * Generation Harness Adapter managing native subprocess runs and event translations.
 */
export class GenerationAdapter {
  constructor(options = {}) {
    this.runsDir = options.runsDir || RUNS_BASE;
    this.mockMode = options.mockMode === true;
    this.launchNative = options.launchNative ?? runtimeLaunch;
    this.maxConcurrent = Math.max(
      1,
      Number(options.maxConcurrent ?? process.env.GENERATION_MAX_CONCURRENT ?? 2) || 2
    );
    this.maxQueue = Math.max(
      1,
      Number(options.maxQueue ?? process.env.GENERATION_MAX_QUEUE ?? 16) || 16
    );
    this.activeRuns = new Map();
    this.pendingQueue = [];
    mkdirSync(this.runsDir, { recursive: true, mode: 0o700 });
  }

  get runningCount() {
    let count = 0;
    for (const run of this.activeRuns.values()) {
      if (run.meta.status === "running") count++;
    }
    return count;
  }

  get queuedCount() {
    return this.pendingQueue.length;
  }

  finalizeRun(runId) {
    const run = this.activeRuns.get(runId);
    if (!run) return;
    run.listeners.clear();
    if (["completed", "failed", "cancelled"].includes(run.meta.status)) {
      this.activeRuns.delete(runId);
    }
    this.drainQueue();
  }

  drainQueue() {
    while (this.pendingQueue.length > 0 && this.runningCount < this.maxConcurrent) {
      const next = this.pendingQueue.shift();
      if (!next) break;
      const run = this.activeRuns.get(next.runId);
      if (!run || run.meta.status !== "queued") continue;
      run.meta.status = "running";
      run.meta.startedAt = new Date().toISOString();
      run.startTime = Date.now();
      run.phase = "initializing";
      run.message = "Starting queued IELTS generation harness...";
      this.persistMeta(next.runId);
      this.broadcast(run);
      if (this.mockMode) {
        this.executeMockRun(next.runId, next.req);
      } else {
        this.executeNativeRun(next.runId, next.req);
      }
    }
  }

  /**
   * Starts or queues a new generation job.
   */
  async startRun(req) {
    const domain = req.domain ?? "reading";
    const profile = (Object.hasOwn(domainProfiles, domain) && domainProfiles[domain])
      || (req.allowExtendedDomain && Object.hasOwn(extendedDomainProfiles, domain) && extendedDomainProfiles[domain]);
    if (!profile || (req.questionCount != null && req.questionCount !== profile.questionCount)) {
      throw Error("Unsupported generation profile");
    }
    const shouldQueue = !this.mockMode && this.runningCount >= this.maxConcurrent;
    if (shouldQueue && this.pendingQueue.length >= this.maxQueue) {
      const err = new Error("Generation queue is full.");
      err.code = "QUEUE_FULL";
      throw err;
    }

    const runId = `gen-${Date.now()}-${Math.random().toString(36).substring(2, 9)}`;
    const workspaceDir = join(this.runsDir, runId);
    mkdirSync(workspaceDir, { recursive: true, mode: 0o700 });

    const runMeta = {
      id: runId,
      domain,
      status: shouldQueue ? "queued" : "running",
      createdAt: new Date().toISOString(),
      startedAt: shouldQueue ? null : new Date().toISOString(),
      requestedBy: req.requestedBy || null,
      configuration: {
        domain,
        topic: req.topic,
        questionCount: profile.questionCount,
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
      phase: shouldQueue ? "queued" : "initializing",
      message: shouldQueue ? "Queued behind active generation jobs..." : "Starting native IELTS generation harness...",
      milestones: createDefaultMilestones(domain),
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

    if (shouldQueue) {
      this.pendingQueue.push({ runId, req });
      return runMeta;
    }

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
        const meta = JSON.parse(readFileSync(metaFile, "utf8"));
        return meta.status === "running" ? { ...meta, status: "interrupted" } : meta;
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
          const meta = this.getRun(dir);
          if (meta) results.push(meta);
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
    if (!run) {
      const persisted = this.getRun(runId);
      if (!persisted) return null;
      listener({
        runId: persisted.id,
        status: persisted.status,
        phase: persisted.status === "completed" ? "completed" : "failed",
        message: persisted.error || "Run completed.",
        elapsedMs: persisted.stats?.durationMs ?? 0,
        milestones: createDefaultMilestones(persisted.domain ?? "reading"),
        currentStep: persisted.status,
        tokens: persisted.stats?.tokens ?? { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
        cost: persisted.stats?.cost ?? { amount: null, currency: "USD", source: "unknown" },
        costUsd: persisted.stats?.costUsd ?? 0,
        logs: persisted.logs ?? [],
        timestamp: persisted.completedAt ?? new Date().toISOString(),
      });
      return () => {};
    }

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
   * Cancels a running or queued job.
   */
  async cancelRun(runId) {
    const run = this.activeRuns.get(runId);
    if (!run || !["running", "queued"].includes(run.meta.status)) return false;

    const wasQueued = run.meta.status === "queued";
    run.meta.status = "cancelled";
    run.meta.completedAt = new Date().toISOString();
    run.phase = "failed";
    run.message = "Generation cancelled by administrator.";
    if (wasQueued) {
      const idx = this.pendingQueue.findIndex(item => item.runId === runId);
      if (idx >= 0) this.pendingQueue.splice(idx, 1);
    }

    if (run.childProcess) {
      const child = run.childProcess;
      try {
        child.stdin?.write(JSON.stringify({ type: "abort" }) + "\n");
      } catch {}
      setTimeout(() => {
        if (run.childProcess === child) terminate(child);
      }, 1500).unref();
    }

    this.broadcast(run);
    this.persistMeta(runId);
    if (!run.childProcess) {
      this.finalizeRun(runId);
    }
    return true;
  }

  readArtifact(runId) {
    const path = join(this.runsDir, runId, "exam.json");
    if (realpathSync(path) !== join(realpathSync(this.runsDir), runId, "exam.json")) throw Error("Unexpected artifact path");
    const stat = statSync(path);
    if (!stat.isFile() || stat.size > 2_000_000) throw Error("Invalid artifact size or type");
    return readFileSync(path, "utf8");
  }

  /**
   * Retrieves the GenerationResult for a run.
   */
  getResult(runId) {
    const run = this.getRun(runId);
    if (run?.status !== "completed") return null;
    const domain = run.domain ?? "reading";
    const workspaceDir = join(this.runsDir, runId);
    let examData, text, ruleGates;
    try {
      text = this.readArtifact(runId);
      examData = nativeArtifact(text, domain);
      if (!this.mockMode || domain === "grammar") ruleGates = evaluateArtifactGates(domain, "SUCCESS", text, { profile: "legacy-v1" });
    } catch {
      return null;
    }

    // Authoritative completion gate evaluation
    let gate;
    try {
      gate = domain === "reading" ? evaluateRuntimeCompletion(workspaceDir) : {
        overallStatus: ruleGates.rules.status === "SKIPPED" ? "FAIL" : ruleGates.rules.status,
        publicationReady: false,
        axes: {
          structure: ruleGates.contract.status, semantic: "UNVERIFIED", ieltsExamination: "UNVERIFIED",
          backendFixtureParity: "UNVERIFIED", backendRuntimeEvidence: "UNVERIFIED", reviewProvenance: "UNVERIFIED",
        },
        diagnostics: (ruleGates.rules.codes ?? []).map(code => ({ code, status: "FAIL", message: code })),
      };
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

    const inspectionData = domain === "grammar" ? grammarInspection(examData) : examData;
    const studentPreview = projectToStudentExam(inspectionData);
    const adminInspection = extractAdminInspection(inspectionData);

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
      artifactSha256: artifactDigest(examData),
      ...(ruleGates ? { ruleGates } : {}),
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
    const { domain } = run.meta;
    const profile = domainProfiles[domain];
    this.addLog(run, "info", `Initializing ${profile.label} harness in workspace: ${runId}`, "runtime");
    this.broadcast(run);

    try {
      if (domain === "reading" && existsSync(READING_EXAM_SCHEMA_PATH)) {
        copyFileSync(READING_EXAM_SCHEMA_PATH, join(run.workspaceDir, "schema.json"));
      } else if (domain === "grammar" && existsSync(GRAMMAR_SCHEMA_PATH)) {
        copyFileSync(GRAMMAR_SCHEMA_PATH, join(run.workspaceDir, "schema.json"));
      }
    } catch {}

    const launchArgs = [`--${domain}`, "--mode", "rpc", "--cwd", run.workspaceDir];
    if (req.provider && req.provider !== "default") {
      launchArgs.push("--provider", req.provider);
    }
    if (req.model && req.model !== "default") {
      launchArgs.push("--model", `${req.provider}/${req.model}`);
    }
    if (process.env.GENERATION_HARNESS_OFFLINE === "1") {
      launchArgs.push("--offline");
    }

    let launch;
    try {
      const env = { ...process.env };
      delete env.JwtSettings__SignKey;
      delete env.JWT_SIGN_KEY;
      if (!env.GENERATION_HARNESS_RUNTIME_DIR && (env.GENERATION_HARNESS_OFFLINE === "1" || this.runsDir !== RUNS_BASE)) {
        env.GENERATION_HARNESS_RUNTIME_DIR = join(dirname(run.workspaceDir), "runtime");
      }
      launch = this.launchNative(launchArgs, env);
    } catch {
      run.meta.status = "failed";
      run.meta.error = "Native launcher failed. Check the server profile.";
      run.phase = "failed";
      run.meta.completedAt = new Date().toISOString();
      this.broadcast(run);
      this.persistMeta(runId);
      this.finalizeRun(runId);
      return;
    }

    const child = spawn(launch.command, launch.args, {
      cwd: launch.cwd,
      env: launch.env,
      detached: process.platform !== "win32",
      stdio: ["pipe", "pipe", "pipe"],
    });

    run.childProcess = child;
    const fail = (message) => {
      if (run.meta.status !== "running") return;
      run.meta.status = "failed";
      run.meta.error = run.message = message;
      run.phase = "failed";
      run.meta.completedAt = new Date().toISOString();
      run.meta.stats.durationMs = Date.now() - run.startTime;
      this.addLog(run, "error", message, "runtime");
      this.broadcast(run);
      this.persistMeta(runId);
      if (!run.childProcess) this.finalizeRun(runId);
    };
    const deadline = setTimeout(() => {
      fail("Generation exceeded its 10-minute limit.");
      terminate(child);
    }, 600_000).unref();
    let settlement;
    child.stderr.resume(); // Do not relay provider stderr to the browser.
    child.stdin.on("error", () => fail("Native generation connection closed unexpectedly."));
    child.on("error", () => {
      run.childProcess = null;
      fail("Could not launch the native generation process.");
    });
    child.on("close", (code) => {
      clearTimeout(deadline);
      run.childProcess = null;
      if (run.meta.status !== "running") {
        this.finalizeRun(runId);
        return;
      }
      if (!settlement || code !== 0) return fail("Native generation exited before completing the job.");
      if (!settlement.aborted) {
        try { nativeArtifact(this.readArtifact(runId), domain); }
        catch { return fail(`Native generation did not produce a valid ${profile.questionCount}-question ${profile.label} artifact.`); }
      }
      this.handleNativeEvent(run, settlement);
    });

    readline.createInterface({ input: child.stdout }).on("line", (line) => {
      let event;
      try { event = JSON.parse(line); } catch { return; }
      if (event?.type === "response" && event.id === "prompt-1" && (!event.success || event.data?.disposition === "handled")) {
        fail("Native generation refused the prompt. Check the approved model/profile.");
        child.stdin.end();
        return;
      }
      if (event?.type === "agent_settled") {
        settlement = event;
        child.stdin.end();
        return;
      }
      if (run.meta.status === "running") this.handleNativeEvent(run, event);
    });

    const prompt = domain === "grammar"
      ? `Generate an IELTS Academic Grammar exercise on ${JSON.stringify(req.topic)} conforming strictly to schema.json (additionalProperties: false). Use the Grammar workflow with grammar-author and grammar-verifier. Save exactly 10 items (4 MULTIPLE_CHOICE, 2 SENTENCE_TRANSFORMATION, 2 ERROR_CORRECTION, 2 GAP_FILL; omit options on non-MULTIPLE_CHOICE items; every GAP_FILL prompt must contain exactly one ___ blank marker with 3+ underscores) in exam.json and the verification in grammar-review.json. Do not publish.`
      : `Generate an IELTS Academic Reading section on the academic topic ${JSON.stringify(req.topic)} conforming strictly to schema.json (reading-exam.v1.schema.json, additionalProperties: false). Save one passage (750–950 words) and exactly 13 independently scored single-slot questions (13 marks) in exam.json, with every QuestionGroup containing only id, idx, sectionId, startIdx, endIdx, singular instructionMd (explicit word limit for completion groups; never title/instructions/instructionsMd), and questions; Title Case True/False/Not Given options; and single [1] blank markers without underscores on completion items. Use the existing specialists and validation workflow. Report remaining review issues; do not publish.`;
    this.setMilestone(run, "INITIALIZATION", "completed");
    this.setMilestone(run, "PASSAGE_AUTHORING", "running");
    run.phase = "authoring_passage";
    child.stdin.write(JSON.stringify({ id: "prompt-1", type: "prompt", message: prompt }) + "\n");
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
        join(runtimeDir, `${run.meta.domain ?? "reading"}/sessions`),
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

    if (customEntry && (customEntry.customType === "reading-completion" || customEntry.customType === "grammar-completion")) {
      run.settleGate = customEntry.details;
      const isGrammarGate = customEntry.customType === "grammar-completion";
      const gateStatus = isGrammarGate
        ? (customEntry.details?.status === "PASS" ? "completed" : "failed")
        : "completed";
      this.setMilestone(run, "COMPLETION_GATE", gateStatus, customEntry.content);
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
      } else if (toolName === "validate_exam" || toolName === "validate_question" || toolName === "validate_group" || toolName === "validate_grammar") {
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
        run.message = "Draft saved for review. This does not approve publication.";
        if (run.meta.domain === "grammar") {
          const result = evaluateArtifactGates("grammar", "SUCCESS", this.readArtifact(run.meta.id)).rules.status;
          this.setMilestone(run, "COMPLETION_GATE", result === "PASS" ? "completed" : "failed", result);
        } else if (run.settleGate) {
          this.setMilestone(run, "COMPLETION_GATE", "completed", run.settleGate.overallStatus || "Ready");
        } else {
          this.setMilestone(run, "COMPLETION_GATE", "failed", "NOT_EVALUATED");
        }
      }
      run.meta.completedAt = new Date().toISOString();
      run.meta.stats.durationMs = Date.now() - run.startTime;
      this.broadcast(run);
      this.persistMeta(run.meta.id);
      this.finalizeRun(run.meta.id);
    }
  }

  /**
   * Deterministic mock execution for offline testing and browser verification.
   */
  executeMockRun(runId, req) {
    const run = this.activeRuns.get(runId);
    if (!run) return;

    const topic = req.topic || "The Urban Heat Island";
    const grammar = run.meta.domain === "grammar";
    const steps = grammar ? [
      { phase: "initializing", message: "Loading the Grammar fixture.", milestone: "INITIALIZATION", log: { level: "info", source: "runtime", msg: "Loaded the offline Grammar profile" } },
      { phase: "authoring_questions", message: "Preparing 10 Grammar items.", milestone: "QUESTION_AUTHORING", log: { level: "info", source: "fixture", msg: "Prepared all four Grammar question types" } },
      { phase: "validating", message: "Validating the Grammar artifact.", milestone: "STRUCTURAL_VALIDATION", log: { level: "tool", source: "validation", msg: "Validating the Grammar contract and rules" } },
    ] : [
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
        const sample = grammar ? createValidGrammarExam() : JSON.parse(readFileSync(ARTIFACT_SAMPLE, "utf8"));
        if (!grammar) sample.title = `IELTS Academic Reading: ${topic}`;
        writeFileSync(join(run.workspaceDir, "exam.json"), JSON.stringify(sample, null, 2) + "\n");

        run.meta.status = "completed";
        run.phase = "completed";
        run.message = "Generation finished. Exam ready for preview and inspection.";
        run.meta.completedAt = new Date().toISOString();
        run.meta.stats.durationMs = Date.now() - run.startTime;
        this.broadcast(run);
        this.persistMeta(runId);
        this.finalizeRun(runId);
      }
    }, 250);
  }
}
