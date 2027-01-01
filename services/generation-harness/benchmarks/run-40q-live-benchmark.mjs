#!/usr/bin/env node
/**
 * Langfens Full 40-Question IELTS Academic Reading Live Benchmark Runner
 * Supports Arms A (Direct), B (Sequential Self-Review), and C (Multi-Agent)
 * across 100 distinct 3-section, 40-question (13/13/14) full IELTS Reading exams.
 */
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { Compile } from 'typebox/compile';
import { evaluateExamArtifact, getCanonicalContext } from '../.generation/reading/evaluator.ts';
import { validateExam } from '../.generation/reading/hierarchy.ts';
import { createReport } from '../.generation/reading/support.ts';
import { collectJobTelemetry } from './run-rq2-benchmark.mjs';
import { inspectReviewDraft, runSequentialReview } from './rq2-self-review.mjs';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const readingExamSchemaPath = resolve(harnessRoot, '.generation/contracts/reading-exam.v1.schema.json');
const full40qBlueprintsPath = resolve(harnessRoot, '.generation/reading/requests/full40q-blueprints-100.v1.json');

export const FULL_40Q_EXAMS = JSON.parse(readFileSync(full40qBlueprintsPath, 'utf8')).exams;

let compiledSchema = null;
function getSchemaValidator() {
  if (!compiledSchema) {
    compiledSchema = Compile(JSON.parse(readFileSync(readingExamSchemaPath, 'utf8')));
  }
  return compiledSchema;
}

function sha256(str) {
  return createHash('sha256').update(str).digest('hex');
}

export function build40QPrompt(examSpec) {
  const p = examSpec.passages;
  return `Generate one complete, original 40-question IELTS Academic Reading examination ("${examSpec.title}") saved directly as raw valid UTF-8 JSON to "exam.json", conforming strictly to "schema.json" (reading-exam.v1.schema.json).

Canonical Full-Exam Metadata & Structure Contract (strict additionalProperties: false — NEVER invent extra keys):
1. Root object: ONLY allowed keys — "id": "${examSpec.id.toLowerCase()}", "title": "${examSpec.title}", "complete": true, "expectedQuestionCount": 40, "durationMin": 60, and "sections" (array of EXACTLY 3 sections).
2. Exactly 3 Sections (13 + 13 + 14 = 40 independently scored single-slot questions, 40 marks total):
   - Section 1 ("id": "section-1", "idx": 1, "examId": "${examSpec.id.toLowerCase()}", "title", "passageMd" 700–950 words, "questionGroups"): Topic "${p[0].topic}" (${p[0].field}). Questions q1..q13 (idx 1..13):
     * Group 1 ("id": "s1-group-1", "idx": 1, "sectionId": "section-1", "startIdx": 1, "endIdx": 5): 5 TRUE_FALSE_NOT_GIVEN.
     * Group 2 ("id": "s1-group-2", "idx": 2, "sectionId": "section-1", "startIdx": 6, "endIdx": 9): 4 SUMMARY_COMPLETION (instructionMd MUST include "NO MORE THAN TWO WORDS").
     * Group 3 ("id": "s1-group-3", "idx": 3, "sectionId": "section-1", "startIdx": 10, "endIdx": 13): 4 SHORT_ANSWER (instructionMd MUST include "NO MORE THAN TWO WORDS", "options": [], "shortAnswerAcceptTexts": ["verbatim answer <= 2 words"]).
   - Section 2 ("id": "section-2", "idx": 2, "examId": "${examSpec.id.toLowerCase()}", "title", "passageMd" 700–950 words, "questionGroups"): Topic "${p[1].topic}" (${p[1].field}). Questions q14..q26 (idx 14..26):
     * Group 1 ("id": "s2-group-1", "idx": 1, "sectionId": "section-2", "startIdx": 14, "endIdx": 18): 5 MULTIPLE_CHOICE_SINGLE (4 distinct options each).
     * Group 2 ("id": "s2-group-2", "idx": 2, "sectionId": "section-2", "startIdx": 19, "endIdx": 22): 4 SENTENCE_COMPLETION (instructionMd MUST include "NO MORE THAN TWO WORDS", single "[1]" marker per question, no underscores).
     * Group 3 ("id": "s2-group-3", "idx": 3, "sectionId": "section-2", "startIdx": 23, "endIdx": 26): 4 SUMMARY_COMPLETION (instructionMd MUST include "NO MORE THAN TWO WORDS", single "[1]" marker per question, no underscores).
   - Section 3 ("id": "section-3", "idx": 3, "examId": "${examSpec.id.toLowerCase()}", "title", "passageMd" 700–950 words, "questionGroups"): Topic "${p[2].topic}" (${p[2].field}). Questions q27..q40 (idx 27..40):
     * Group 1 ("id": "s3-group-1", "idx": 1, "sectionId": "section-3", "startIdx": 27, "endIdx": 31): 5 MULTIPLE_CHOICE_SINGLE (4 distinct options each).
     * Group 2 ("id": "s3-group-2", "idx": 2, "sectionId": "section-3", "startIdx": 32, "endIdx": 36): 5 YES_NO_NOT_GIVEN (exact Title Case options "Yes", "No", "Not Given").
     * Group 3 ("id": "s3-group-3", "idx": 3, "sectionId": "section-3", "startIdx": 37, "endIdx": 40): 4 SUMMARY_COMPLETION (instructionMd MUST include "NO MORE THAN TWO WORDS", single "[1]" marker per question, no underscores).
3. QuestionGroup strict keys ONLY: "id", "idx" (1..3 within each section), "sectionId", "startIdx", "endIdx", singular "instructionMd", and "questions". NEVER add "title", "instructions", or "instructionsMd". Never put a section-level "questions" array alongside "questionGroups".
4. Question rules across ALL 40 items (q1..q40, contiguous paper-wide idx 1..40, "skill": "READING", "difficulty": 1..5, passage-grounded "explanationMd"):
   - Globally unique option IDs across the ENTIRE 40-question paper (e.g., "q1-opt-1".."q1-opt-3", ..., "q36-opt-3").
   - TRUE_FALSE_NOT_GIVEN options MUST be Title Case "True", "False", "Not Given"; YES_NO_NOT_GIVEN options MUST be Title Case "Yes", "No", "Not Given".
   - Completion questions (SUMMARY_COMPLETION, SENTENCE_COMPLETION): "options": [], exactly ONE "[1]" blank marker in "promptMd" (NEVER underscores ___/____), "blankAcceptTexts": { "1": ["verbatim passage text <= 2 words"] }, and NO repeated boundary word immediately before/after "[1]".
   - SHORT_ANSWER: "options": [], "shortAnswerAcceptTexts": ["verbatim text <= 2 words"].
5. Before finishing, verify via bash that "exam.json" parses as valid JSON, has 3 sections (each passageMd 700–950 words), 9 groups with exact startIdx/endIdx and singular instructionMd, 40 questions (idx 1..40), globally unique option IDs, and all completion/short answers <= 2 words appearing verbatim in their section's passageMd.`;
}

export function build40QReviewPrompt(round, maxRepairs) {
  return `Self-Review Round ${round}/${maxRepairs}: Inspect "exam.json" against "schema.json" (reading-exam.v1.schema.json) and fix any defects:
1. Confirm root complete=true, expectedQuestionCount=40, 3 sections (examId matches root id; each passageMd 700–950 words; no section-level questions array).
2. Confirm all 9 QuestionGroups contain ONLY exact keys (id, idx 1..3 per section, sectionId, startIdx, endIdx, singular instructionMd, questions) with zero forbidden title/instructions/instructionsMd fields.
3. Confirm 40 questions (q1..q40, contiguous idx 1..40, 40 single answer slots), every question's sectionId matches its parent section's id, exact Title Case options ("True"/"False"/"Not Given" for TRUE_FALSE_NOT_GIVEN and "Yes"/"No"/"Not Given" for YES_NO_NOT_GIVEN — NEVER alter these standard labels to make them unique across questions!), globally unique option IDs across the paper, and distinct option texts WITHIN each individual MULTIPLE_CHOICE_SINGLE question.
4. Confirm completion vs short-answer rules strictly:
   - SUMMARY_COMPLETION and SENTENCE_COMPLETION: options=[], promptMd has exactly one [1] marker (zero underscores), blankAcceptTexts["1"] <= 2 words appearing verbatim in its section passageMd without repeated adjacent words.
   - SHORT_ANSWER: options=[], NO [1] marker, uses "shortAnswerAcceptTexts" (NEVER "blankAcceptTexts"!) <= 2 words appearing verbatim in its section passageMd.
   - Every completion and short-answer group instructionMd states "NO MORE THAN TWO WORDS".
5. Only overwrite "exam.json" if a genuine schema or rule defect is found; if all checks pass, leave "exam.json" untouched.`;
}

export function evaluateFull40QExam(examData) {
  if (!examData || typeof examData !== 'object') {
    return {
      evaluator: 'langfens-full40q-evaluator/v1',
      verdict: 'FAIL',
      score: 0,
      schemaValid: false,
      importReady: false,
      flaws: [{ code: 'MISSING_OR_INVALID_JSON', severity: 'CRITICAL', message: 'Artifact unavailable or invalid JSON.' }],
      metrics: { sectionCount: 0, groupCount: 0, questionCount: 0, answerSlots: 0, scoringUnits: 0, passageWordCounts: [] },
    };
  }

  const baseEval = evaluateExamArtifact(examData, 40, { rq2Pilot: false });
  const schemaErrors = [...getSchemaValidator().Errors(examData)];
  const context = getCanonicalContext();
  const report = createReport(context);
  const shape = validateExam(context, report, examData, '/exam', false);
  const hierarchyFailDiags = report.finish().diagnostics.filter(d => d.status === 'FAIL' || d.status === 'ERROR');

  const extraFlaws = [];
  for (const d of hierarchyFailDiags) {
    extraFlaws.push({
      code: d.code || 'HIERARCHY_FAIL',
      severity: 'CRITICAL',
      message: d.message || 'Hierarchy validation failure.',
      ...(d.path ? { path: d.path } : {}),
    });
  }
  if (schemaErrors.length > 0) {
    extraFlaws.push({
      code: 'FULL40_SCHEMA_ERROR',
      severity: 'CRITICAL',
      message: `${schemaErrors.length} schema violation(s): ${schemaErrors.slice(0, 3).map(e => `${e.instancePath || '/'} ${e.message}`).join('; ')}`,
    });
  }

  const sections = Array.isArray(examData.sections) ? examData.sections : [];
  if (sections.length !== 3) {
    extraFlaws.push({ code: 'FULL40_SECTION_COUNT', severity: 'CRITICAL', message: `Expected 3 sections, found ${sections.length}.` });
  }

  const passageWordCounts = sections.map(s => (typeof s?.passageMd === 'string' ? s.passageMd.trim().split(/\s+/).filter(Boolean).length : 0));
  passageWordCounts.forEach((wc, idx) => {
    if (wc < 700) extraFlaws.push({ code: 'FULL40_PASSAGE_TOO_SHORT', severity: 'MAJOR', message: `Section ${idx + 1} passage has ${wc} words (min 700).` });
    if (wc > 950) extraFlaws.push({ code: 'FULL40_PASSAGE_TOO_LONG', severity: 'MAJOR', message: `Section ${idx + 1} passage has ${wc} words (max 950).` });
  });

  if (shape.answerSlots !== 40 || shape.scoringUnits !== 40) {
    extraFlaws.push({
      code: 'FULL40_MARK_PARITY',
      severity: 'CRITICAL',
      message: `Expected 40 answerSlots and 40 scoringUnits, got slots=${shape.answerSlots}, units=${shape.scoringUnits}.`,
    });
  }

  const allGroups = sections.flatMap(s => Array.isArray(s?.questionGroups) ? s.questionGroups : []);
  const allGroupsBounded = allGroups.length > 0 && allGroups.every(g =>
    Number.isInteger(g?.startIdx) && Number.isInteger(g?.endIdx) && typeof g?.instructionMd === 'string' && g.instructionMd.trim().length > 0
  );
  if (!allGroupsBounded) {
    extraFlaws.push({ code: 'FULL40_GROUP_BOUNDS_MISSING', severity: 'CRITICAL', message: 'One or more QuestionGroups missing startIdx, endIdx, or instructionMd.' });
  }

  const flaws = [...baseEval.flaws, ...extraFlaws];
  const criticalCount = flaws.filter(f => f.severity === 'CRITICAL').length;
  const majorCount = flaws.filter(f => f.severity === 'MAJOR').length;
  const score = Math.max(0, 100 - criticalCount * 30 - majorCount * 10);
  const verdict = criticalCount === 0 && majorCount === 0 && baseEval.verdict === 'PASS' ? 'PASS' : 'FAIL';

  return {
    evaluator: 'langfens-full40q-evaluator/v1',
    verdict,
    score,
    schemaValid: schemaErrors.length === 0,
    importReady: verdict === 'PASS' && schemaErrors.length === 0 && allGroupsBounded && shape.answerSlots === 40 && shape.scoringUnits === 40,
    flaws,
    metrics: {
      sectionCount: sections.length,
      groupCount: allGroups.length,
      questionCount: baseEval.metrics.questionCount,
      answerSlots: shape.answerSlots,
      scoringUnits: shape.scoringUnits,
      passageWordCounts,
      totalPassageWords: passageWordCounts.reduce((a, b) => a + b, 0),
    },
  };
}

function seedAuth(runtimeDir) {
  const customRuntime = process.env.GENERATION_HARNESS_RUNTIME_DIR ? resolve(process.env.GENERATION_HARNESS_RUNTIME_DIR) : null;
  const candidates = [
    ...(customRuntime ? [join(customRuntime, 'agent/auth.json'), join(customRuntime, 'reading/agent/auth.json')] : []),
    join(harnessRoot, '.runtime/agent/auth.json'),
    join(harnessRoot, '.runtime/reading/agent/auth.json'),
  ];
  const src = candidates.find(p => existsSync(p));
  if (!src) throw new Error('No local auth.json found in GENERATION_HARNESS_RUNTIME_DIR or .runtime/');
  const bytes = readFileSync(src);
  for (const sub of ['agent', 'reading/agent']) {
    const dir = join(runtimeDir, sub);
    mkdirSync(dir, { recursive: true, mode: 0o700 });
    writeFileSync(join(dir, 'auth.json'), bytes, { mode: 0o600 });
  }
}

function stripAuth(runtimeDir) {
  for (const rel of ['agent/auth.json', 'reading/agent/auth.json']) {
    const p = join(runtimeDir, rel);
    if (existsSync(p)) {
      try { rmSync(p, { force: true }); } catch {}
    }
  }
}

function runCli(cliArgs, envOverrides, timeoutMs) {
  return new Promise((res) => {
    const child = spawn(process.execPath, cliArgs, {
      cwd: harnessRoot,
      env: { ...process.env, ...envOverrides },
      detached: process.platform !== 'win32',
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    let stdout = '';
    let stderr = '';
    let timedOut = false;
    const timer = setTimeout(() => {
      timedOut = true;
      try {
        if (process.platform !== 'win32' && child.pid) process.kill(-child.pid, 'SIGTERM');
        else child.kill('SIGTERM');
      } catch {}
      setTimeout(() => {
        try {
          if (process.platform !== 'win32' && child.pid) process.kill(-child.pid, 'SIGKILL');
          else child.kill('SIGKILL');
        } catch {}
      }, 3000);
    }, timeoutMs);
    child.stdout.on('data', d => { stdout += d.toString(); });
    child.stderr.on('data', d => { stderr += d.toString(); });
    child.on('close', (code, signal) => {
      clearTimeout(timer);
      res({ code: timedOut ? -2 : (code ?? (signal ? -1 : 0)), stdout, stderr, timedOut });
    });
    child.on('error', err => {
      clearTimeout(timer);
      res({ code: -1, stdout, stderr: err.message, timedOut: false });
    });
  });
}

async function main() {
  const args = process.argv.slice(2);
  const arm = (args.find(a => a.startsWith('--arm='))?.slice(6) || 'A').toUpperCase();
  const examIdx = Number(args.find(a => a.startsWith('--exam-index='))?.slice(13) || '1');
  const provider = args.find(a => a.startsWith('--provider='))?.slice(11) || 'openai-codex';
  const model = args.find(a => a.startsWith('--model='))?.slice(8) || 'gpt-6-luna';
  const timeoutSec = Number(args.find(a => a.startsWith('--timeout='))?.slice(10) || '600');
  const maxRepairs = Math.min(2, Math.max(0, Number(args.find(a => a.startsWith('--max-repairs='))?.slice(14) || '2')));
  const isDryRun = args.includes('--dry-run');
  const outDirArg = args.find(a => a.startsWith('--out-dir='))?.slice(10);

  if (!['A', 'B', 'C'].includes(arm)) throw new Error(`Invalid --arm=${arm}; expected A, B, or C.`);
  const examSpec = FULL_40Q_EXAMS[examIdx - 1];
  if (!examSpec) throw new Error(`Invalid --exam-index=${examIdx}; expected 1..${FULL_40Q_EXAMS.length}.`);

  const jobId = `${examSpec.id}-arm-${arm.toLowerCase()}`;
  const jobDir = outDirArg
    ? resolve(outDirArg)
    : join(harnessRoot, 'benchmarks/runs', `full40q-${jobId}-${new Date().toISOString().replace(/[:.]/g, '-')}`);

  if (isDryRun) {
    console.log(`Dry-run OK: ${jobId} | ${provider}/${model} | 3 sections, 40 questions | schema=${readingExamSchemaPath}`);
    return;
  }

  const runtimeDir = join(jobDir, 'runtime');
  const sessionsDir = join(jobDir, 'sessions');
  mkdirSync(runtimeDir, { recursive: true, mode: 0o700 });
  mkdirSync(sessionsDir, { recursive: true, mode: 0o700 });
  copyFileSync(readingExamSchemaPath, join(jobDir, 'schema.json'));
  const prompt = build40QPrompt(examSpec);
  writeFileSync(join(jobDir, 'prompt.txt'), prompt);
  seedAuth(runtimeDir);

  const startMs = Date.now();
  const stdoutLogs = [];
  const examPath = join(jobDir, 'exam.json');
  let status = 'SUCCESS';
  let examData = null;
  let repairActions = [];
  const revisions = [];

  const recordRev = (idx, data, actionType, draft = {}) => {
    const evaluation = evaluateFull40QExam(data);
    const revSha = data ? sha256(JSON.stringify(data, null, 2)) : null;
    const entry = {
      revision: `rev-${idx}`,
      index: idx,
      actionType,
      sha256: revSha,
      ...(draft.invalidJson ? { invalidJsonSha256: sha256(draft.invalidJson), syntaxError: draft.syntaxError } : {}),
      verdict: evaluation.verdict,
      score: evaluation.score,
      flawCount: evaluation.flaws.length,
      evaluation,
    };
    revisions.push(entry);
    return entry;
  };

  try {
    const inspectDraft = (res) => {
      if (res.timedOut) return { status: 'TIMED_OUT', examData: null };
      if (res.code !== 0) return { status: 'CRASHED', examData: null };
      const raw = existsSync(examPath) ? readFileSync(examPath, 'utf8') : null;
      return inspectReviewDraft(raw, () => null);
    };

    if (arm === 'A') {
      const cliArgs = ['scripts/run.mjs', '--provider', provider, '--model', `${provider}/${model}`, '--cwd', jobDir, '--session-dir', sessionsDir, '--no-extensions', '--mode', 'json', '-p', prompt];
      const res = await runCli(cliArgs, { GENERATION_HARNESS_OFFLINE: '0', GENERATION_HARNESS_RUNTIME_DIR: runtimeDir }, timeoutSec * 1000);
      stdoutLogs.push(res.stdout);
      writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res.stdout);
      writeFileSync(join(jobDir, 'turn-1.stderr.log'), res.stderr);
      const d = inspectDraft(res);
      ({ status, examData } = d);
      recordRev(0, examData, 'direct_generation', d);
    } else if (arm === 'B') {
      const cliArgs1 = ['scripts/run.mjs', '--provider', provider, '--model', `${provider}/${model}`, '--cwd', jobDir, '--session-dir', sessionsDir, '--no-extensions', '--mode', 'json', '-p', prompt];
      const res1 = await runCli(cliArgs1, { GENERATION_HARNESS_OFFLINE: '0', GENERATION_HARNESS_RUNTIME_DIR: runtimeDir }, timeoutSec * 1000);
      stdoutLogs.push(res1.stdout);
      writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res1.stdout);
      writeFileSync(join(jobDir, 'turn-1.stderr.log'), res1.stderr);
      const initial = inspectDraft(res1);
      initial.revision = recordRev(0, initial.examData, 'initial_generation', initial);
      const reviewed = await runSequentialReview({
        initial,
        maxRepairs,
        repairInvalidJson: true,
        canSpend: () => true,
        recordRevision: (round, draft, action) => recordRev(round, draft.examData, action, draft),
        runRound: async (round, syntaxError) => {
          const checks = build40QReviewPrompt(round, maxRepairs);
          const rp = syntaxError ? `${syntaxError} Fix "exam.json" JSON syntax first.\n\n${checks}` : checks;
          const cliArgsR = ['scripts/run.mjs', '--provider', provider, '--model', `${provider}/${model}`, '--cwd', jobDir, '--session-dir', sessionsDir, '--no-extensions', '--mode', 'json', '-p', rp];
          const resR = await runCli(cliArgsR, { GENERATION_HARNESS_OFFLINE: '0', GENERATION_HARNESS_RUNTIME_DIR: runtimeDir }, timeoutSec * 1000);
          stdoutLogs.push(resR.stdout);
          writeFileSync(join(jobDir, `turn-${round + 1}.stdout.jsonl`), resR.stdout);
          writeFileSync(join(jobDir, `turn-${round + 1}.stderr.log`), resR.stderr);
          return inspectDraft(resR);
        },
      });
      ({ status, examData } = reviewed.current);
      repairActions = reviewed.actions;
    } else {
      const multiPrompt = `${prompt}\n\nNote: This is a full 3-section, 40-question IELTS Reading exam (NOT a 13-mark single-section pilot). Use validate_exam({ exam: { file: "exam.json" } }) without pilot:true.`;
      const cliArgs = ['scripts/run.mjs', '--reading', '--provider', provider, '--model', `${provider}/${model}`, '--cwd', jobDir, '--session-dir', sessionsDir, '--mode', 'json', '-p', multiPrompt];
      const res = await runCli(cliArgs, { GENERATION_HARNESS_OFFLINE: '0', GENERATION_HARNESS_RUNTIME_DIR: runtimeDir }, timeoutSec * 1000);
      stdoutLogs.push(res.stdout);
      writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res.stdout);
      writeFileSync(join(jobDir, 'turn-1.stderr.log'), res.stderr);
      const d = inspectDraft(res);
      ({ status, examData } = d);
      recordRev(0, examData, 'multi_agent_final', d);
    }
  } finally {
    stripAuth(runtimeDir);
  }

  const wallMs = Date.now() - startMs;
  const telemetry = collectJobTelemetry({ sessionsDir, runtimeDir, stdoutLogs, modelId: model });
  const evaluation = evaluateFull40QExam(status === 'SUCCESS' ? examData : null);
  const result = {
    jobId,
    examId: examSpec.id,
    title: examSpec.title,
    arm,
    provider,
    model,
    status,
    wallMs,
    artifactSha256: examData ? sha256(JSON.stringify(examData, null, 2)) : null,
    telemetry: {
      tokens: telemetry.tokens,
      costUsd: telemetry.costUsd,
      costSource: telemetry.costSource,
      modelCalls: telemetry.modelCalls,
      retries: telemetry.retries,
      subagentCalls: telemetry.subagentCalls,
    },
    revisions: revisions.map(({ evaluation: _e, ...rest }) => rest),
    repairActions,
    evaluation,
    timestamp: new Date().toISOString(),
  };

  writeFileSync(join(jobDir, 'result.json'), JSON.stringify(result, null, 2));
  console.log(`${jobId}: ${evaluation.verdict} (score=${evaluation.score}, importReady=${evaluation.importReady}, q=${evaluation.metrics.questionCount}, slots=${evaluation.metrics.answerSlots}, words=${JSON.stringify(evaluation.metrics.passageWordCounts)}, tok=${telemetry.tokens.total}, usd=$${telemetry.costUsd.toFixed(5)}, wall=${(wallMs / 1000).toFixed(1)}s, status=${status})`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(err => {
    console.error('40Q benchmark fatal error:', err);
    process.exit(1);
  });
}
