#!/usr/bin/env node
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { evaluateRq2ReadingArtifact, RQ2_READING_EVALUATOR } from '../.generation/reading/evaluator.ts';
import { evaluateRq2GrammarArtifact, RQ2_GRAMMAR_EVALUATOR } from '../.generation/grammar/evaluator.ts';
import { evaluateAllPsychometricGates } from '../.generation/verifier/psychometric-gates.ts';
import { routeGenerationComplexity } from '../.generation/verifier/complexity-router.ts';
import { HARD_MAX_REPAIRS } from '../.generation/verifier/repair-budget.ts';
import { runBlindEvaluation } from './evaluate-blind.mjs';
import { inspectReviewDraft, runSequentialReview } from './rq2-self-review.mjs';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');

// Datasets & manifest paths
const readingBlueprintsPath = resolve(harnessRoot, '.generation/reading/requests/reading-blueprints.v1.json');
const grammarBlueprintsPath = resolve(harnessRoot, '.generation/grammar/requests/grammar-blueprints.v1.json');
const readingBlueprints100Path = resolve(harnessRoot, '.generation/reading/requests/reading-blueprints-100.v2.json');
const grammarBlueprints100Path = resolve(harnessRoot, '.generation/grammar/requests/grammar-blueprints-100.v2.json');
const readingSchemaPath = resolve(harnessRoot, '.generation/contracts/question-types.v1.schema.json');
const readingExamSchemaPath = resolve(harnessRoot, '.generation/contracts/reading-exam.v1.schema.json');
const grammarSchemaPath = resolve(harnessRoot, '.generation/grammar/contracts/grammar-types.v1.schema.json');
const verifierCorpusPath = resolve(harnessRoot, '.generation/verifier/test/fixtures/verifier-corpus-120.v1.json');
const masterManifestPath = resolve(harnessRoot, '.generation/manifests/datasets-manifest.v1.json');
const extended100ManifestPath = resolve(harnessRoot, 'benchmarks/sp3-100-manifest.v1.json');

function sha256Bytes(bufOrStr) {
  return createHash('sha256').update(bufOrStr).digest('hex');
}

function sha256File(filePath) {
  return sha256Bytes(readFileSync(filePath));
}

/**
 * Verifies frozen dataset SHA-256 hashes and strict holdout separation (anti-leakage).
 */
export function verifyFrozenDatasets({ allowUnfrozen = false } = {}) {
  const masterManifest = JSON.parse(readFileSync(masterManifestPath, 'utf8'));
  const readingBlueprints = JSON.parse(readFileSync(readingBlueprintsPath, 'utf8'));
  const grammarBlueprints = JSON.parse(readFileSync(grammarBlueprintsPath, 'utf8'));

  const checks = [];
  const errors = [];

  const hashTargets = [
    { name: 'reading-blueprints', path: readingBlueprintsPath, expected: masterManifest.domains?.READING?.sha256 },
    { name: 'reading-schema', path: readingSchemaPath, expected: masterManifest.domains?.READING?.contractSha256 },
    { name: 'grammar-blueprints', path: grammarBlueprintsPath, expected: masterManifest.domains?.GRAMMAR?.sha256 },
    { name: 'grammar-schema', path: grammarSchemaPath, expected: masterManifest.domains?.GRAMMAR?.contractSha256 },
    { name: 'verifier-corpus-120', path: verifierCorpusPath, expected: masterManifest.verifierBenchmark?.sha256 },
  ];

  for (const t of hashTargets) {
    const actual = sha256File(t.path);
    const ok = Boolean(t.expected && actual === t.expected);
    checks.push({ name: t.name, ok, expected: t.expected, actual });
    if (!ok) {
      errors.push(`Frozen hash mismatch for ${t.name}: expected ${t.expected}, got ${actual}`);
    }
  }

  // Anti-leakage & suite count checks
  for (const [domainName, bp, expectedCounts] of [
    ['READING', readingBlueprints, { pilot: 5, main: 30, robustness: 10 }],
    ['GRAMMAR', grammarBlueprints, { pilot: 5, main: 30, robustness: 10 }],
  ]) {
    const seenIds = new Map();
    const seenTopics = new Map();
    for (const suiteName of ['pilot', 'main', 'robustness']) {
      const reqs = bp.suites?.[suiteName]?.requests || [];
      if (reqs.length !== expectedCounts[suiteName]) {
        errors.push(`${domainName} suite '${suiteName}' expected ${expectedCounts[suiteName]} requests, found ${reqs.length}`);
      }
      for (const r of reqs) {
        if (seenIds.has(r.id)) {
          errors.push(`Holdout leakage: duplicate request ID '${r.id}' across ${seenIds.get(r.id)} and ${suiteName}`);
        }
        seenIds.set(r.id, suiteName);
        const normTopic = String(r.topic || '').trim().toLowerCase();
        if (seenTopics.has(normTopic)) {
          errors.push(`Holdout leakage: duplicate topic '${r.topic}' across ${seenTopics.get(normTopic)} and ${suiteName}`);
        }
        seenTopics.set(normTopic, suiteName);
      }
    }
  }

  if (errors.length > 0 && !allowUnfrozen) {
    throw new Error(`Dataset freeze / anti-leakage verification failed:\n  - ${errors.join('\n  - ')}`);
  }

  return {
    status: errors.length === 0 ? 'FROZEN_VERIFIED' : 'UNFROZEN_OVERRIDE',
    checks,
    errors,
    masterManifest,
    readingBlueprints,
    grammarBlueprints,
  };
}

/**
 * Verifies the frozen SP #3 extended 100-request blueprints and manifest (zero overlap with v1 pilot).
 */
export function verifyExtended100Datasets({ allowUnfrozen = false } = {}) {
  const base = verifyFrozenDatasets({ allowUnfrozen });
  const extManifest = JSON.parse(readFileSync(extended100ManifestPath, 'utf8'));
  const reading100 = JSON.parse(readFileSync(readingBlueprints100Path, 'utf8'));
  const grammar100 = JSON.parse(readFileSync(grammarBlueprints100Path, 'utf8'));
  const checks = [...base.checks];
  const errors = [...base.errors];

  const extTargets = [
    { name: 'reading-blueprints-100', path: readingBlueprints100Path, expected: extManifest.domains?.READING?.sha256 },
    { name: 'grammar-blueprints-100', path: grammarBlueprints100Path, expected: extManifest.domains?.GRAMMAR?.sha256 },
    { name: 'reading-exam-schema', path: readingExamSchemaPath, expected: extManifest.domains?.READING?.contractSha256 },
  ];
  for (const t of extTargets) {
    const actual = sha256File(t.path);
    const ok = Boolean(t.expected && actual === t.expected);
    checks.push({ name: t.name, ok, expected: t.expected, actual });
    if (!ok) errors.push(`Extended-100 hash mismatch for ${t.name}: expected ${t.expected}, got ${actual}`);
  }

  for (const [label, v1Bp, extBp] of [
    ['READING', base.readingBlueprints, reading100],
    ['GRAMMAR', base.grammarBlueprints, grammar100],
  ]) {
    const reqs = extBp.suites?.extended100?.requests || [];
    if (reqs.length !== 100) errors.push(`${label} extended100 expected 100 requests, found ${reqs.length}`);
    const pilotIds = new Set((v1Bp.suites?.pilot?.requests || []).map(r => r.id));
    const pilotTopics = new Set((v1Bp.suites?.pilot?.requests || []).map(r => String(r.topic || '').trim().toLowerCase()));
    const seenIds = new Set();
    const seenTopics = new Set();
    for (const r of reqs) {
      if (pilotIds.has(r.id) || seenIds.has(r.id)) errors.push(`${label} extended100 duplicate/pilot-leaked id '${r.id}'`);
      seenIds.add(r.id);
      const t = String(r.topic || '').trim().toLowerCase();
      if (pilotTopics.has(t) || seenTopics.has(t)) errors.push(`${label} extended100 duplicate/pilot-leaked topic '${r.topic}'`);
      seenTopics.add(t);
    }
  }

  if (errors.length > 0 && !allowUnfrozen) {
    throw new Error(`Extended-100 dataset verification failed:\n  - ${errors.join('\n  - ')}`);
  }

  return {
    status: errors.length === 0 ? 'FROZEN_VERIFIED' : 'UNFROZEN_OVERRIDE',
    checks,
    errors,
    masterManifest: extManifest,
    readingBlueprints: reading100,
    grammarBlueprints: grammar100,
  };
}

// Pricing catalog for fallback cost estimation when provider does not report cost
export const PRICING_CATALOG = {
  'gpt-6-luna': { input: 0.10, output: 0.50, cacheRead: 0.01, cacheWrite: 0.125 },
  'gpt-5.6-luna': { input: 0.20, output: 1.20, cacheRead: 0.02, cacheWrite: 0.25 },
  'MiniMax-M2.7': { input: 0.30, output: 1.20, cacheRead: 0.06, cacheWrite: 0.375 },
  'openai/gpt-oss-20b': { input: 0.10, output: 0.20, cacheRead: 0.01, cacheWrite: 0.0 },
  'openai/gpt-oss-120b': { input: 0.10, output: 0.20, cacheRead: 0.01, cacheWrite: 0.0 },
  'llama-3.3-70b-versatile': { input: 0.10, output: 0.20, cacheRead: 0.01, cacheWrite: 0.0 },
  'llama-3.1-8b-instant': { input: 0.10, output: 0.20, cacheRead: 0.01, cacheWrite: 0.0 },
};

export function calculateCatalogCost(usage, modelId) {
  const p = PRICING_CATALOG[modelId] || PRICING_CATALOG['gpt-6-luna'];
  const inputCost = ((usage.input || 0) / 1_000_000) * p.input;
  const outputCost = ((usage.output || 0) / 1_000_000) * p.output;
  const cacheReadCost = ((usage.cacheRead || 0) / 1_000_000) * p.cacheRead;
  const cacheWriteCost = ((usage.cacheWrite || 0) / 1_000_000) * p.cacheWrite;
  return inputCost + outputCost + cacheReadCost + cacheWriteCost;
}

function findJsonlFiles(dir) {
  if (!existsSync(dir)) return [];
  let results = [];
  try {
    const entries = readdirSync(dir, { withFileTypes: true });
    for (const ent of entries) {
      const full = join(dir, ent.name);
      if (ent.isDirectory()) results = results.concat(findJsonlFiles(full));
      else if (ent.isFile() && ent.name.endsWith('.jsonl')) results.push(full);
    }
  } catch {}
  return results;
}

/**
 * Parses session JSONL files and stdout JSONL logs without streaming duplication.
 * Extracts tokens, provider/catalog cost, modelCalls, retries, turns, subagentCalls, and validation calls.
 */
export function collectJobTelemetry({ sessionsDir, runtimeDir, stdoutLogs = [], modelId = 'gpt-6-luna' }) {
  const jsonlFiles = [...new Set([...findJsonlFiles(sessionsDir), ...findJsonlFiles(runtimeDir)])];
  const seenCalls = new Map();
  const validationCalls = [];
  let retries = 0;
  let subagentCalls = 0;
  const sessionFiles = [];

  const processEvent = (ev, sessionKey, sourceFile) => {
    if (!ev || typeof ev !== 'object') return;

    if (ev.type === 'auto_retry_start' || ev.type === 'retry') {
      retries++;
    }

    // Session JSONL format: { type: 'message', id, message: { role: 'assistant', usage, content, stopReason } }
    // Stdout JSON mode format: { type: 'message_end', message: { role: 'assistant', usage, content, stopReason } }
    const isAssistantMsg =
      (ev.type === 'message' && ev.message?.role === 'assistant') ||
      (ev.type === 'message_end' && ev.message?.role === 'assistant');

    if (isAssistantMsg) {
      const msg = ev.message;
      const msgId = msg.id || ev.id || `${ev.timestamp || ''}:${seenCalls.size}`;
      // Native subagents persist the same provider response in both session and event logs.
      const callKey = msg.responseId ? `response:${msg.provider}:${msg.responseId}` : `${sessionKey}:${msgId}`;
      if (seenCalls.has(callKey)) return;

      if (msg.stopReason === 'error') {
        retries++;
      }

      if (Array.isArray(msg.content)) {
        for (const part of msg.content) {
          if (part?.type === 'toolCall') {
            if (part.name === 'subagent') subagentCalls++;
            if (['validate_exam', 'validate_group', 'validate_question', 'validate_grammar'].includes(part.name)) {
              validationCalls.push({
                toolCallId: part.id,
                toolName: part.name,
                sourceFile,
                status: 'INVOKED',
              });
            }
          }
        }
      }

      if (msg.usage) {
        const u = msg.usage;
        const input = Number(u.input ?? u.inputTokens ?? 0) || 0;
        const output = Number(u.output ?? u.outputTokens ?? 0) || 0;
        const cacheRead = Number(u.cacheRead ?? u.cacheReadTokens ?? 0) || 0;
        const cacheWrite = Number(u.cacheWrite ?? u.cacheWriteTokens ?? 0) || 0;
        const total = Number(u.totalTokens ?? (input + output + cacheRead + cacheWrite)) || 0;
        const providerCost =
          u.cost && typeof u.cost === 'object' && typeof u.cost.total === 'number'
            ? u.cost.total
            : typeof u.cost === 'number'
              ? u.cost
              : null;

        seenCalls.set(callKey, { input, output, cacheRead, cacheWrite, total, providerCost });
      } else {
        seenCalls.set(callKey, { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0, providerCost: null });
      }
    }

    if (ev.type === 'message' && ev.message?.role === 'toolResult') {
      const tr = ev.message;
      const match = validationCalls.find(v => v.toolCallId && v.toolCallId === tr.toolCallId);
      if (match) {
        match.status = tr.isError ? 'FAIL' : 'PASS';
      }
    }
  };

  for (const f of jsonlFiles) {
    // Skip child *_transcript.jsonl if corresponding session.jsonl exists to avoid double counting
    if (f.endsWith('_transcript.jsonl')) continue;
    sessionFiles.push(f);
    try {
      const lines = readFileSync(f, 'utf8').trim().split('\n');
      let sessionKey = f;
      for (const l of lines) {
        if (!l.trim()) continue;
        const ev = JSON.parse(l);
        if (ev.type === 'session' && ev.id) sessionKey = ev.id;
        processEvent(ev, sessionKey, f);
      }
    } catch {}
  }

  // Fallback / supplement from stdout JSONL logs (only message_end, never message_update)
  if (seenCalls.size === 0) {
    for (let idx = 0; idx < stdoutLogs.length; idx++) {
      const lines = String(stdoutLogs[idx] || '').trim().split('\n');
      let sessionKey = `stdout-turn-${idx + 1}`;
      for (const l of lines) {
        if (!l.trim()) continue;
        try {
          const ev = JSON.parse(l);
          if (ev.type === 'session' && ev.id) sessionKey = ev.id;
          processEvent(ev, sessionKey, `stdout-turn-${idx + 1}`);
        } catch {}
      }
    }
  }

  const tokens = { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 };
  let providerCostSum = 0;
  let hasProviderCost = false;

  for (const c of seenCalls.values()) {
    tokens.input += c.input;
    tokens.output += c.output;
    tokens.cacheRead += c.cacheRead;
    tokens.cacheWrite += c.cacheWrite;
    tokens.total += c.total;
    if (typeof c.providerCost === 'number' && c.providerCost > 0) {
      providerCostSum += c.providerCost;
      hasProviderCost = true;
    }
  }

  let costUsd = 0;
  let costSource = 'unknown';
  if (hasProviderCost) {
    costUsd = providerCostSum;
    costSource = 'provider_reported';
  } else if (tokens.total > 0) {
    costUsd = calculateCatalogCost(tokens, modelId);
    costSource = 'catalog_estimate';
  }

  return {
    tokens,
    costUsd,
    costSource,
    modelCalls: seenCalls.size,
    turns: seenCalls.size,
    retries,
    subagentCalls,
    validationCalls,
    sessionFiles,
  };
}

export function buildPrompt(domain, req, readingBlueprints) {
  if (domain === 'reading') {
    let cursor = 1;
    const groupsDesc = readingBlueprints.standardGroups.map((g, idx) => {
      const startIdx = cursor;
      const endIdx = cursor + g.itemCount - 1;
      cursor = endIdx + 1;
      return `  - Group ${idx + 1} (id: "${g.groupId}", idx: ${idx + 1}, startIdx: ${startIdx}, endIdx: ${endIdx}): ${g.itemCount} items of type "${g.questionType}". instructionMd: "${g.instructions}"${g.wordLimit ? ` [word limit: ${g.wordLimit}]` : ''}`;
    }).join('\n');

    return `Generate an authentic IELTS Academic Reading test section on the topic: "${req.topic}" (Field: ${req.field}, Target CEFR: ${req.targetCEFR}).
The output must be a single valid JSON object conforming strictly to the canonical full-exam schema in "schema.json" (reading-exam.v1.schema.json), saved directly to "exam.json" as raw UTF-8 JSON (no markdown code fences, properly escaped strings).

Canonical Metadata & Structure Contract (strict additionalProperties: false — do NOT invent extra keys):
1. Root object: ONLY allowed keys — "id" (nonblank string, e.g. "exam-${req.id.toLowerCase()}"), "title", "complete": true, "expectedQuestionCount": 13, and "sections" (array of length 1).
2. Section object (sections[0]): "id" (e.g. "section-1"), "idx": 1, "examId" (MUST equal root "id"), "title", "passageMd" (750–950 whitespace-delimited words, inclusive), and "questionGroups" (array of 3 groups). Do NOT also include "questions" at the section level.
3. QuestionGroup objects (strict additionalProperties: false): EVERY group MUST contain ONLY these 7 exact keys:
   - "id", "idx" (1..3), "sectionId" (MUST equal sections[0].id), "startIdx", "endIdx" (exact inclusive question bounds required for exam-bank import), "instructionMd" (SINGULAR), and "questions".
   - NEVER add "title", "instructions", or "instructionsMd" to any QuestionGroup!
${groupsDesc}
4. Exact 13 independently scored single-slot Questions ("id": "q1".."q13", contiguous "idx": 1..13, matching "sectionId" and "groupId", "skill": "READING", "difficulty": 1..5, "promptMd", "explanationMd" grounded strictly in passageMd):
   - TRUE_FALSE_NOT_GIVEN (q1..q5): "options" has exactly 3 items with Title Case "contentMd" values "True", "False", "Not Given" (NEVER all-caps "TRUE"/"FALSE"/"NOT GIVEN"), globally unique "id" across the whole exam (e.g. "q1-opt-1".."q1-opt-3"), "idx": 1..3, and exactly one "isCorrect": true.
   - SUMMARY_COMPLETION (q6..q9): group "instructionMd" MUST explicitly include "NO MORE THAN TWO WORDS". Each question is ONE single-slot item: "options": [], "promptMd" contains EXACTLY ONE blank marker "[1]" (NEVER underscores "___"/"____", NEVER "[2]".."[4]" in one question), and "blankAcceptTexts": { "1": ["verbatim passage text"] }. Every accepted answer MUST be <= 2 words, appear verbatim in "passageMd", and NOT duplicate the word immediately before or after "[1]".
   - MULTIPLE_CHOICE_SINGLE (q10..q13): "options" has 4 items with globally unique "id" (e.g. "q10-opt-1".."q10-opt-4"), "idx": 1..4, 4 distinct "contentMd" strings, and exactly one "isCorrect": true.`;
  } else {
    return `Generate an authentic IELTS Grammar proficiency exercise on the topic: "${req.topic}" (Academic Domain: ${req.academicDomain}, Target CEFR: ${req.targetCEFR}).
The output must be a single valid JSON object conforming strictly to the canonical grammar schema in "schema.json" (grammar-types.v1.schema.json), saved directly to "exam.json" as raw UTF-8 JSON (no markdown code fences, properly escaped strings).

Canonical Metadata & Structure Contract (strict additionalProperties: false — do NOT invent extra keys):
1. Root object: ONLY these 8 exact keys — "version": "2.0.0", "domain": "GRAMMAR", "title" (5–150 chars), "targetCEFR": "${req.targetCEFR}", "theme" (3–100 chars), "instructions" (>= 10 chars), "itemCount": 10, and "items" (array of 10 items).
2. Exactly 10 items ("id": "q-1".."q-10") with exact type distribution: 4 "MULTIPLE_CHOICE", 2 "SENTENCE_TRANSFORMATION", 2 "ERROR_CORRECTION", 2 "GAP_FILL".
3. Allowed item keys ONLY: "id", "type", "rule" (5–120 chars), "prompt" (>= 10 chars), "options" (ONLY on MULTIPLE_CHOICE — omit "options" on all other types), "key" (non-empty), optional "acceptableAlternatives" (array of strings), and "explanation" (>= 15 chars).
4. Target grammar rules: ${req.targetRules ? req.targetRules.join('; ') : 'Academic grammar rules'}.
5. MULTIPLE_CHOICE items: exactly 4 distinct "options" and "key" matching one option verbatim.
6. GAP_FILL single-blank import rule: every GAP_FILL "prompt" MUST contain EXACTLY ONE canonical blank marker "___" (three or more underscores; NEVER two underscores "__" and NEVER multiple blanks in one item), with "key" holding the concise target phrase that fills that single blank.
7. Every item must have a specific "rule" (>= 5 chars) and a clear, substantive grammatical "explanation" (>= 15 chars) explaining why the key is correct.`;
  }
}

function armSlug(arm) {
  return arm === 'B+' ? 'b-plus' : String(arm).toLowerCase();
}

export function buildReviewPrompt(domain, round, maxRepairs) {
  if (domain === 'reading') {
    return `Self-Review Round ${round}/${maxRepairs}: Inspect "exam.json" against "schema.json" (reading-exam.v1.schema.json) and canonical IELTS Reading requirements:
1. Verify root ("id", "title", "complete": true, "expectedQuestionCount": 13, 1 section), section ("examId" == root "id", "passageMd" strictly 750–950 words, no duplicate section-level "questions"), and every QuestionGroup has ONLY exact keys ("id", "idx", "sectionId", "startIdx", "endIdx", singular "instructionMd", "questions") — remove any forbidden "title", "instructions", or "instructionsMd" fields!
2. Verify exact canonical question types (5 "TRUE_FALSE_NOT_GIVEN" with Title Case options "True"/"False"/"Not Given", 4 "SUMMARY_COMPLETION", 4 "MULTIPLE_CHOICE_SINGLE"), contiguous indices 1..13 matching group startIdx..endIdx, and globally unique option IDs across the paper.
3. Verify distractor uniqueness (no duplicate option texts) and exactly one "isCorrect": true on every choice question.
4. Verify SUMMARY_COMPLETION: group "instructionMd" explicitly states "NO MORE THAN TWO WORDS"; each question has "options": [], exactly ONE "[1]" marker (zero underscores "___"/"____"), "blankAcceptTexts": { "1": [...] } matching "[1]", every accepted text <= 2 words and verbatim in "passageMd", with no repeated boundary words before/after "[1]".
5. Fix any defects and overwrite "exam.json" with clean, valid raw JSON.`;
  } else {
    return `Self-Review Round ${round}/${maxRepairs}: Inspect "exam.json" against "schema.json" and canonical Grammar requirements:
1. Verify strict additionalProperties: false at root ("version": "2.0.0", "domain": "GRAMMAR", "itemCount": 10) and item level (omit "options" on non-MULTIPLE_CHOICE items), and exact 10-item distribution ("q-1".."q-10": 4 MULTIPLE_CHOICE, 2 SENTENCE_TRANSFORMATION, 2 ERROR_CORRECTION, 2 GAP_FILL).
2. For all MULTIPLE_CHOICE questions, verify exactly 4 distinct options and that "key" matches one option verbatim.
3. For all GAP_FILL questions, verify the single-blank import rule: "prompt" has EXACTLY ONE "___" marker (3+ underscores, zero "__" two-underscore markers, never multiple blanks).
4. Verify every item has a non-empty "key", specific "rule" (>= 5 chars), unambiguous "prompt" (>= 10 chars), and substantive "explanation" (>= 15 chars).
5. Fix any defects and overwrite "exam.json" with clean, valid raw JSON.`;
  }
}

function extractJsonFallback(stdout) {
  if (!stdout) return null;
  const lines = stdout.trim().split('\n');
  let assistantText = '';
  for (const l of lines) {
    try {
      const ev = JSON.parse(l);
      if (ev.type === 'message_end' && ev.message?.role === 'assistant' && Array.isArray(ev.message.content)) {
        assistantText += ev.message.content.filter(c => c.type === 'text').map(c => c.text).join('\n');
      }
    } catch {}
  }
  const source = assistantText || stdout;
  const fenced = source.match(/```json\s*([\s\S]*?)\s*```/);
  if (fenced) {
    try { return JSON.parse(fenced[1]); } catch {}
  }
  const rawObj = source.match(/(\{[\s\S]*(?:"sections"|"items")[\s\S]*\})/);
  if (rawObj) {
    try { return JSON.parse(rawObj[1]); } catch {}
  }
  return null;
}

function seedProjectLocalAuth(runtimeDir, domain) {
  const customRuntime = process.env.GENERATION_HARNESS_RUNTIME_DIR ? resolve(process.env.GENERATION_HARNESS_RUNTIME_DIR) : null;
  const candidates = [
    ...(customRuntime ? [
      join(customRuntime, 'agent/auth.json'),
      join(customRuntime, domain, 'agent/auth.json'),
    ] : []),
    join(harnessRoot, '.runtime/agent/auth.json'),
    join(harnessRoot, '.runtime/reading/agent/auth.json'),
    join(harnessRoot, '.runtime/grammar/agent/auth.json'),
  ];
  const sourceAuth = candidates.find(p => existsSync(p));
  if (!sourceAuth) return false;
  const authBytes = readFileSync(sourceAuth);
  for (const sub of ['agent', join(domain, 'agent')]) {
    const targetDir = join(runtimeDir, sub);
    mkdirSync(targetDir, { recursive: true, mode: 0o700 });
    writeFileSync(join(targetDir, 'auth.json'), authBytes, { mode: 0o600 });
  }
  return true;
}

function executeProcessWithTimeout(cliArgs, envOverrides = {}, timeoutMs = 600000, onPoll = null) {
  return new Promise((res) => {
    const child = spawn(process.execPath, cliArgs, {
      cwd: harnessRoot,
      env: {
        ...process.env,
        ...envOverrides,
      },
      detached: process.platform !== 'win32',
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    let stdout = '';
    let stderr = '';
    let timedOut = false;

    const pollTimer = onPoll ? setInterval(() => {
      try { onPoll(); } catch {}
    }, 400) : null;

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
      if (pollTimer) clearInterval(pollTimer);
      if (onPoll) {
        try { onPoll(); } catch {}
      }
      res({ code: timedOut ? -2 : (code ?? (signal ? -1 : 0)), signal, stdout, stderr, timedOut });
    });

    child.on('error', err => {
      clearTimeout(timer);
      if (pollTimer) clearInterval(pollTimer);
      res({ code: -1, signal: null, stdout, stderr: err.message, timedOut: false });
    });
  });
}

function evaluateRevision(domain, examData, failureStatus = 'MISSING_ARTIFACT') {
  if (!examData) {
    return {
      evaluator: domain === 'reading' ? RQ2_READING_EVALUATOR : RQ2_GRAMMAR_EVALUATOR,
      verdict: 'FAIL',
      score: 0,
      flaws: [{ code: failureStatus, severity: 'CRITICAL', message: `Artifact failed with status: ${failureStatus}` }],
      metrics: {},
      rubricSummary: {
        formatCompliance: false,
        keysWellFormed: false,
        distractorsDistinct: false,
      },
      dimensions: { correctness: 0, clarity: 0, answerability: 0, grounding: 0, ambiguity: 0 },
    };
  }
  return domain === 'reading' ? evaluateRq2ReadingArtifact(examData) : evaluateRq2GrammarArtifact(examData);
}

function loadOfflineFixture(domain, req) {
  if (domain === 'reading') {
    const fixturePath = join(harnessRoot, '.generation/reading/test/fixtures/fault-corpus.v1.json');
    const fc = JSON.parse(readFileSync(fixturePath, 'utf8'));
    const examData = JSON.parse(JSON.stringify(fc.cleanCases[0].artifact));
    examData.title = `IELTS Reading: ${req.topic}`;
    examData.id = `exam-${req.id.toLowerCase()}`;
    if (Array.isArray(examData.sections)) {
      for (const s of examData.sections) s.examId = examData.id;
    }
    return examData;
  } else {
    const fixturePath = join(harnessRoot, '.generation/verifier/test/fixtures/verifier-corpus-120.v1.json');
    const vc = JSON.parse(readFileSync(fixturePath, 'utf8'));
    const cleanGrammar = vc.cases.find(c => c.domain === 'GRAMMAR' && c.category === 'clean');
    const examData = JSON.parse(JSON.stringify(cleanGrammar.artifact));
    examData.title = `Grammar Exercise: ${req.topic}`;
    return examData;
  }
}

function createRepairableDraft(domain, cleanArtifact) {
  const draft = JSON.parse(JSON.stringify(cleanArtifact));
  if (domain === 'reading') {
    for (const sec of draft.sections || []) {
      for (const g of sec.questionGroups || []) {
        for (const q of g.questions || []) {
          if (Array.isArray(q.options) && q.options.length >= 2) {
            q.options[1].contentMd = q.options[0].contentMd;
            return draft;
          }
        }
      }
    }
  } else {
    if (Array.isArray(draft.items) && draft.items[0]?.options?.length >= 2) {
      draft.items[0].options[1] = draft.items[0].options[0];
    }
  }
  return draft;
}

function computeCorrectionEffectiveness(revisions, finalEvaluation = revisions.at(-1)?.evaluation) {
  if (!revisions || revisions.length === 0) {
    return {
      initialVerdict: 'FAIL',
      finalVerdict: 'FAIL',
      initialScore: 0,
      finalScore: 0,
      scoreGain: 0,
      flawsInitial: 0,
      flawsFinal: 0,
      flawsResolved: 0,
      repairRoundsUsed: 0,
      repairedToPass: false,
    };
  }
  const first = revisions[0];
  const flawsInitial = first.evaluation?.flaws?.length ?? 0;
  const flawsFinal = finalEvaluation?.flaws?.length ?? 0;
  return {
    initialVerdict: first.evaluation?.verdict || 'FAIL',
    finalVerdict: finalEvaluation?.verdict || 'FAIL',
    initialScore: first.evaluation?.score ?? 0,
    finalScore: finalEvaluation?.score ?? 0,
    scoreGain: (finalEvaluation?.score ?? 0) - (first.evaluation?.score ?? 0),
    flawsInitial,
    flawsFinal,
    flawsResolved: Math.max(0, flawsInitial - flawsFinal),
    repairRoundsUsed: Math.max(0, revisions.length - 1),
    repairedToPass: first.evaluation?.verdict !== 'PASS' && finalEvaluation?.verdict === 'PASS',
  };
}

async function main() {
  const args = process.argv.slice(2);
  const domainArg = (args.find(a => a.startsWith('--domain='))?.slice(9) || 'reading').toLowerCase();
  const suiteArg = (args.find(a => a.startsWith('--suite='))?.slice(8) || 'pilot').toLowerCase();
  const armArg = (args.find(a => a.startsWith('--arm='))?.slice(6) || 'ALL').toUpperCase();
  const reqArg = (args.find(a => a.startsWith('--request='))?.slice(10) || 'ALL').toUpperCase();
  const reqIdsArg = args.find(a => a.startsWith('--request-ids='))?.slice(14) || '';
  const reqIdFilter = reqIdsArg ? new Set(reqIdsArg.split(',').map(s => s.trim().toUpperCase()).filter(Boolean)) : null;
  const offsetArg = Math.max(0, parseInt(args.find(a => a.startsWith('--offset='))?.slice(9) || '0', 10) || 0);
  const limitArg = parseInt(args.find(a => a.startsWith('--limit='))?.slice(8) || '0', 10);
  const timeoutSec = parseInt(args.find(a => a.startsWith('--timeout='))?.slice(10) || '600', 10);
  const requestedMaxRepairs = parseInt(args.find(a => a.startsWith('--max-repairs='))?.slice(14) || String(HARD_MAX_REPAIRS), 10);
  const maxRepairs = Math.min(HARD_MAX_REPAIRS, Math.max(0, Number.isFinite(requestedMaxRepairs) ? requestedMaxRepairs : HARD_MAX_REPAIRS));
  const maxBudgetUsd = parseFloat(args.find(a => a.startsWith('--max-budget-usd='))?.slice(17) || '50.0');
  const providerArg = args.find(a => a.startsWith('--provider='))?.slice(11) || process.env.GENERATION_PROVIDER || 'openai-codex';
  const modelArg = args.find(a => a.startsWith('--model='))?.slice(8) || process.env.GENERATION_MODEL || 'gpt-6-luna';
  const outDirArg = args.find(a => a.startsWith('--out-dir='))?.slice(10);
  const concurrency = Number(args.find(a => a.startsWith('--concurrency='))?.slice(14) ?? 1);
  const resume = args.includes('--resume');
  const isOffline = args.includes('--offline') || process.env.GENERATION_HARNESS_OFFLINE === '1';
  const isDryRun = args.includes('--dry-run');
  const allowUnfrozen = args.includes('--allow-unfrozen');
  const simulateFailures = args.includes('--simulate-failures');
  const repairInvalidJson = args.includes('--repair-invalid-json');

  if (!Number.isSafeInteger(concurrency) || concurrency < 1) throw new Error('--concurrency must be a positive integer');
  if (resume && (!outDirArg || isDryRun)) throw new Error('--resume requires --out-dir and an execution mode');

  const targetDomains = domainArg === 'all' ? ['reading', 'grammar'] : [domainArg];
  if (!targetDomains.every(d => ['reading', 'grammar'].includes(d))) {
    console.error(`Invalid domain: ${domainArg}. Must be 'reading', 'grammar', or 'all'.`);
    process.exit(1);
  }
  if (!['pilot', 'main', 'robustness', 'extended100'].includes(suiteArg)) {
    console.error(`Invalid suite: ${suiteArg}. Must be 'pilot', 'main', 'robustness', or 'extended100'.`);
    process.exit(1);
  }

  const manifestArg = (args.find(a => a.startsWith('--manifest='))?.slice(11) || 'v1').toLowerCase();
  const targetArms = armArg === 'ALL'
    ? (manifestArg === 'v2' ? ['A', 'B', 'B+', 'C'] : ['A', 'B', 'C'])
    : armArg === 'ALL4'
      ? ['A', 'B', 'B+', 'C']
      : armArg.split(',').map(s => s.trim()).filter(Boolean);
  if (!targetArms.every(a => ['A', 'B', 'B+', 'C'].includes(a))) {
    console.error(`Invalid arm selection: ${armArg}. Must be A, B, B+, C, ALL, or ALL4.`);
    process.exit(1);
  }

  // 1. Verify frozen datasets & anti-leakage before scheduling any job
  const freezeCheck = suiteArg === 'extended100'
    ? verifyExtended100Datasets({ allowUnfrozen })
    : verifyFrozenDatasets({ allowUnfrozen });
  const { readingBlueprints, grammarBlueprints, masterManifest } = freezeCheck;

  // 2. Assemble selected requests
  const tasksToExecute = [];
  for (const domain of targetDomains) {
    const blueprints = domain === 'reading' ? readingBlueprints : grammarBlueprints;
    const suiteData = blueprints.suites[suiteArg];
    if (!suiteData || !suiteData.requests) {
      console.error(`Suite '${suiteArg}' not found for domain '${domain}'.`);
      process.exit(1);
    }
    let requests = suiteData.requests;
    if (reqArg !== 'ALL') requests = requests.filter(r => r.id === reqArg);
    if (reqIdFilter) requests = requests.filter(r => reqIdFilter.has(r.id.toUpperCase()));
    if (offsetArg > 0) requests = requests.slice(offsetArg);
    if (limitArg > 0) requests = requests.slice(0, limitArg);
    for (const req of requests) tasksToExecute.push({ domain, req });
  }

  if (tasksToExecute.length === 0) {
    console.error(`No matching requests found for domain=${domainArg}, suite=${suiteArg}, request=${reqArg}`);
    process.exit(1);
  }

  const startTimestamp = new Date().toISOString().replace(/[:.]/g, '-');
  const newRunId = `rq2-${domainArg}-${suiteArg}-${startTimestamp}`;
  const benchmarkRunDir = outDirArg ? resolve(outDirArg) : join(harnessRoot, 'benchmarks/runs', newRunId);
  const configPath = join(benchmarkRunDir, 'experiment-config.json');
  const previous = resume ? JSON.parse(readFileSync(configPath, 'utf8')) : null;
  if (resume && existsSync(join(benchmarkRunDir, 'run-summary.json'))) throw new Error('Run is already complete');
  if (!resume && !isDryRun && existsSync(configPath)) throw new Error('Output already contains a run. Use a new directory or --resume.');
  const timestamp = previous?.timestamp ?? startTimestamp;
  const runId = previous?.runId ?? newRunId;

  console.log('========================================================================');
  console.log('  LANGFENS RQ2 BENCHMARK LAUNCHER');
  console.log('========================================================================');
  console.log(`Run ID:           ${runId}`);
  console.log(`Dataset Freeze:   ${freezeCheck.status} (${freezeCheck.checks.length} SHA-256 locks verified)`);
  console.log(`Domains:          ${targetDomains.join(', ')}`);
  console.log(`Suite:            ${suiteArg.toUpperCase()} (${tasksToExecute.length} requests per selected arm)`);
  console.log(`Arms:             ${targetArms.join(', ')} (A: Direct, B: Self-Review, B+: Schema+Validator, C: Multi-Agent)`);
  console.log(`Total Jobs:       ${tasksToExecute.length * targetArms.length}`);
  console.log(`Foundation Model: ${providerArg}/${modelArg}`);
  console.log(`Timeout:          ${timeoutSec}s per job`);
  console.log(`Max Repairs:      ${maxRepairs}`);
  console.log(`Arm B syntax repair: ${repairInvalidJson ? 'enabled' : 'disabled'}`);
  console.log(`Budget Limit:     $${maxBudgetUsd.toFixed(2)} USD`);
  console.log(`Concurrency:      ${concurrency} request triad(s)`);
  console.log(`Execution Mode:   ${isDryRun ? 'DRY-RUN (Pre-flight Inspection)' : isOffline ? 'OFFLINE (Deterministic Validation)' : 'LIVE EXECUTION'}`);
  if (!isDryRun) console.log(`Output Directory: ${benchmarkRunDir}`);
  console.log('========================================================================\n');

  if (isDryRun) {
    console.log('Pre-flight Dataset & Anti-Leakage Checks:');
    for (const c of freezeCheck.checks) {
      console.log(`  [OK] ${c.name.padEnd(22)} sha256=${c.actual}`);
    }
    console.log('\nScheduled Requests:');
    for (const { domain, req } of tasksToExecute) {
      console.log(`  - [${domain.toUpperCase()}] ${req.id}: ${req.topic}`);
    }
    console.log('\nDry-run complete. No jobs executed and no run directory created.');
    return;
  }

  const experimentConfig = {
    runId,
    timestamp,
    freezeStatus: freezeCheck.status,
    frozenHashes: Object.fromEntries(freezeCheck.checks.map(c => [c.name, c.actual])),
    domain: domainArg,
    suite: suiteArg,
    arms: targetArms,
    provider: providerArg,
    model: modelArg,
    timeoutSec,
    maxRepairs,
    maxBudgetUsd,
    executionMode: isOffline ? 'OFFLINE' : 'LIVE',
    request: reqArg,
    limit: limitArg,
    simulateFailures,
    repairInvalidJson,
    evaluators: {
      reading: RQ2_READING_EVALUATOR,
      grammar: RQ2_GRAMMAR_EVALUATOR,
    },
    metadataNormalization: 'prompt-schema-v2',
    reviewPolicy: 'latest-revision-b-plus/v2',
    manifestVersion: masterManifest.version,
  };
  const completedJobs = new Map();
  if (previous) {
    const defaults = { request: 'ALL', limit: 0, simulateFailures: false, repairInvalidJson: false };
    const settings = ['domain', 'suite', 'arms', 'provider', 'model', 'timeoutSec', 'maxRepairs', 'maxBudgetUsd',
      'executionMode', 'frozenHashes', 'request', 'limit', 'simulateFailures', 'repairInvalidJson', 'evaluators', 'reviewPolicy'];
    for (const key of settings) {
      if (JSON.stringify(previous[key] ?? defaults[key]) !== JSON.stringify(experimentConfig[key])) {
        throw new Error(`Resume requires the original ${key} setting`);
      }
    }
    for (const { req, domain } of tasksToExecute) {
      for (const arm of targetArms) {
        const jobId = `${req.id}-arm-${armSlug(arm)}`;
        const jobDir = join(benchmarkRunDir, 'jobs', jobId);
        if (!existsSync(jobDir)) continue;

        const result = JSON.parse(readFileSync(join(jobDir, 'result.json'), 'utf8'));
        const receipt = JSON.parse(readFileSync(join(jobDir, 'execution-receipt.json'), 'utf8'));
        const examData = receipt.artifactSha256 ? JSON.parse(readFileSync(join(jobDir, 'exam.json'), 'utf8')) : null;
        if (receipt.runId !== runId || receipt.jobId !== jobId || result.jobId !== jobId || result.domain !== domain ||
          result.status !== receipt.status || result.generationStats.costUsd !== receipt.telemetry.costUsd ||
          (examData && sha256Bytes(JSON.stringify(examData, null, 2)) !== receipt.artifactSha256)) {
          throw new Error(`Cannot verify completed job ${jobId}`);
        }
        completedJobs.set(jobId, { result, examData, executionConcurrency: receipt.executionConcurrency ?? 1 });
      }
    }
    console.log(`Recovered ${completedJobs.size} completed job(s) from ${runId}`);
  }
  experimentConfig.concurrencyStages = [
    ...(previous?.concurrencyStages ?? (previous ? [{ concurrency: 1, timestamp, completedBefore: 0 }] : [])),
    { concurrency, timestamp: startTimestamp, completedBefore: completedJobs.size },
  ];
  mkdirSync(benchmarkRunDir, { recursive: true });
  mkdirSync(join(benchmarkRunDir, 'revisions'), { recursive: true });
  writeFileSync(configPath, JSON.stringify(experimentConfig, null, 2));

  let totalSpentUsd = [...completedJobs.values()].reduce((sum, job) => sum + job.result.generationStats.costUsd, 0);
  const activeLiveJobs = new Set();
  const observedSpendUsd = () => totalSpentUsd + [...activeLiveJobs]
    .reduce((sum, job) => sum + collectJobTelemetry(job).costUsd, 0);
  const allResults = [];
  const pairedResults = {};
  const blindEntries = [];

  const manifest = {
    runId,
    timestamp,
    freezeStatus: freezeCheck.status,
    domain: domainArg,
    suite: suiteArg,
    arms: targetArms,
    provider: providerArg,
    model: modelArg,
    maxRepairs,
    timeoutSec,
    maxBudgetUsd,
    repairInvalidJson,
    totalScheduledJobs: tasksToExecute.length * targetArms.length,
    jobs: [],
  };

  async function runArmJob(domain, arm, req, jobId, jobDir, revisionsDir) {
    mkdirSync(jobDir, { recursive: true });
    mkdirSync(revisionsDir, { recursive: true });

    // Copy identical canonical full-exam schema contract into jobDir for ALL arms (A, B, B+, C)
    const schemaSrc = domain === 'reading'
      ? (existsSync(readingExamSchemaPath) ? readingExamSchemaPath : readingSchemaPath)
      : grammarSchemaPath;
    copyFileSync(schemaSrc, join(jobDir, 'schema.json'));

    const prompt = buildPrompt(domain, req, readingBlueprints);
    writeFileSync(join(jobDir, 'prompt.txt'), prompt);

    const startMs = Date.now();
    let status = 'SUCCESS';
    let exitCode = 0;
    let timedOut = false;
    let budgetExceeded = false;
    let examData = null;
    const revisions = [];
    const repairActions = [];
    const stdoutLogs = [];

    const recordRevision = (revIndex, data, actionType, note = '', draft = {}) => {
      const revName = `rev-${revIndex}`;
      const revJsonPath = join(revisionsDir, `${revName}.json`);
      const revEvalPath = join(revisionsDir, `${revName}.eval.json`);
      let sha = null;
      if (data) {
        const serialized = JSON.stringify(data, null, 2);
        writeFileSync(revJsonPath, serialized);
        sha = sha256Bytes(serialized);
      }
      let invalidJsonSha256;
      if (draft.invalidJson !== undefined) {
        writeFileSync(join(revisionsDir, `${revName}.invalid.json.txt`), draft.invalidJson);
        invalidJsonSha256 = sha256Bytes(draft.invalidJson);
      }
      const evaluation = evaluateRevision(domain, data, draft.status ?? status);
      writeFileSync(revEvalPath, JSON.stringify(evaluation, null, 2));
      const entry = {
        revision: revName,
        index: revIndex,
        actionType,
        note,
        sha256: sha,
        ...(invalidJsonSha256 ? { invalidJsonSha256, syntaxError: draft.syntaxError } : {}),
        verdict: evaluation.verdict,
        score: evaluation.score,
        flawCount: evaluation.flaws.length,
        evaluation,
      };
      revisions.push(entry);
      return entry;
    };

    const observedSpend = observedSpendUsd();
    if (observedSpend >= maxBudgetUsd) {
      status = 'BUDGET_EXCEEDED';
      budgetExceeded = true;
      const rev0 = recordRevision(0, null, 'skipped_budget', `Observed spend $${observedSpend.toFixed(4)} >= $${maxBudgetUsd.toFixed(2)}`);
      const wallMs = Date.now() - startMs;
      const receipt = {
        runId, jobId, requestId: req.id, domain, arm, provider: providerArg, model: modelArg,
        status, exitCode: -3, timedOut: false, budgetExceeded: true, maxRepairs, repairRoundsUsed: 0, executionConcurrency: concurrency,
        wallMs, evalDurationMs: 0, artifactSha256: null, revisionCount: revisions.length,
        revisions: revisions.map(({ evaluation: _e, ...rest }) => rest),
        validationResults: [], repairActions,
        telemetry: { tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 }, costUsd: 0, costSource: 'unknown', modelCalls: 0, retries: 0, turns: 0, subagentCalls: 0, sessionFiles: [] },
        timestamp: new Date().toISOString(),
      };
      writeFileSync(join(jobDir, 'execution-receipt.json'), JSON.stringify(receipt, null, 2));
      writeFileSync(join(jobDir, 'repair-history.json'), JSON.stringify(repairActions, null, 2));
      const result = {
        requestId: req.id, jobId, topic: req.topic, domain, arm, status, wallMs, evalDurationMs: 0,
        generationStats: { tokens: receipt.telemetry.tokens, costUsd: 0, costSource: 'unknown', turns: 0, modelCalls: 0, retries: 0, subagentCalls: 0, revisions: revisions.length, repairRoundsUsed: 0 },
        correctionEffectiveness: computeCorrectionEffectiveness(revisions),
        evaluation: rev0.evaluation,
      };
      writeFileSync(join(jobDir, 'result.json'), JSON.stringify(result, null, 2));
      return { result, examData: null };
    }

    let telemetry;

    if (isOffline) {
      const cleanFixture = loadOfflineFixture(domain, req);

      if (simulateFailures && req.id.endsWith('02') && arm === 'A') {
        status = 'TIMED_OUT';
        timedOut = true;
        exitCode = -2;
        recordRevision(0, null, 'timeout', 'Simulated timeout in offline failure test');
        telemetry = {
          tokens: { input: 900, output: 0, cacheRead: 0, cacheWrite: 0, total: 900 },
          costUsd: 0.00009, costSource: 'catalog_estimate', modelCalls: 1, turns: 1, retries: 1, subagentCalls: 0, validationCalls: [], sessionFiles: [],
        };
      } else if (arm === 'A') {
        examData = cleanFixture;
        writeFileSync(join(jobDir, 'exam.json'), JSON.stringify(examData, null, 2));
        recordRevision(0, examData, 'direct_generation');
        telemetry = {
          tokens: { input: 1200, output: 2800, cacheRead: 0, cacheWrite: 0, total: 4000 },
          costUsd: calculateCatalogCost({ input: 1200, output: 2800 }, modelArg),
          costSource: 'catalog_estimate', modelCalls: 1, turns: 1, retries: 0, subagentCalls: 0, validationCalls: [], sessionFiles: [],
        };
      } else if (arm === 'B') {
        const draft = simulateFailures ? createRepairableDraft(domain, cleanFixture) : cleanFixture;
        const r0 = recordRevision(0, draft, 'initial_generation');
        examData = draft;
        for (let round = 1; round <= maxRepairs; round++) {
          const nextData = simulateFailures ? draft : cleanFixture;
          const rNext = recordRevision(round, nextData, 'self_review', `Self-review round ${round}`);
          repairActions.push({
            round, type: 'self_review', beforeSha256: r0.sha256, afterSha256: rNext.sha256,
            changed: r0.sha256 !== rNext.sha256, beforeScore: r0.score, afterScore: rNext.score,
            beforeVerdict: r0.verdict, afterVerdict: rNext.verdict,
            flawsResolved: Math.max(0, r0.flawCount - rNext.flawCount),
          });
          examData = nextData;
          if (rNext.sha256 === r0.sha256 && round >= 1) break;
        }
        writeFileSync(join(jobDir, 'exam.json'), JSON.stringify(examData, null, 2));
        telemetry = {
          tokens: { input: 3500, output: 4200, cacheRead: 1200, cacheWrite: 0, total: 8900 },
          costUsd: calculateCatalogCost({ input: 3500, output: 4200, cacheRead: 1200 }, modelArg),
          costSource: 'catalog_estimate', modelCalls: 2, turns: 2, retries: 0, subagentCalls: 0, validationCalls: [], sessionFiles: [],
        };
      } else if (arm === 'B+') {
        // Arm B+ offline: Single LLM + canonical full schema + deterministic validator tool + maxRepairs=2
        const draft = createRepairableDraft(domain, cleanFixture);
        const r0 = recordRevision(0, draft, 'schema_validator_initial_draft');
        const nextData = simulateFailures ? draft : cleanFixture;
        const r1 = recordRevision(1, nextData, 'schema_validator_repair', 'Deterministic validator diagnostics resolved in round 1');
        repairActions.push({
          round: 1, type: 'validator_guided_repair', beforeSha256: r0.sha256, afterSha256: r1.sha256,
          changed: r0.sha256 !== r1.sha256, beforeScore: r0.score, afterScore: r1.score,
          beforeVerdict: r0.verdict, afterVerdict: r1.verdict,
          flawsResolved: Math.max(0, r0.flawCount - r1.flawCount),
        });
        examData = nextData;
        writeFileSync(join(jobDir, 'exam.json'), JSON.stringify(examData, null, 2));
        telemetry = {
          tokens: { input: 5200, output: 5400, cacheRead: 4200, cacheWrite: 0, total: 14800 },
          costUsd: calculateCatalogCost({ input: 5200, output: 5400, cacheRead: 4200 }, modelArg),
          costSource: 'catalog_estimate', modelCalls: 3, turns: 3, retries: 0, subagentCalls: 0,
          validationCalls: [{ toolName: domain === 'reading' ? 'validate_exam' : 'validate_grammar', status: r1.verdict }],
          sessionFiles: [],
        };
      } else {
        // Arm C offline: simulate initial draft -> bounded repair -> clean PASS
        const draft = createRepairableDraft(domain, cleanFixture);
        const r0 = recordRevision(0, draft, 'multi_agent_initial_draft');
        const r1 = recordRevision(1, cleanFixture, 'multi_agent_bounded_repair', 'Targeted repair resolved distractor collision');
        repairActions.push({
          round: 1, type: 'targeted_repair', beforeSha256: r0.sha256, afterSha256: r1.sha256,
          changed: r0.sha256 !== r1.sha256, beforeScore: r0.score, afterScore: r1.score,
          beforeVerdict: r0.verdict, afterVerdict: r1.verdict,
          flawsResolved: Math.max(0, r0.flawCount - r1.flawCount),
        });
        examData = cleanFixture;
        writeFileSync(join(jobDir, 'exam.json'), JSON.stringify(examData, null, 2));
        telemetry = {
          tokens: { input: 9800, output: 7400, cacheRead: 14000, cacheWrite: 0, total: 31200 },
          costUsd: calculateCatalogCost({ input: 9800, output: 7400, cacheRead: 14000 }, modelArg),
          costSource: 'catalog_estimate', modelCalls: 6, turns: 6, retries: 0, subagentCalls: 3,
          validationCalls: [{ toolName: domain === 'reading' ? 'validate_exam' : 'validate_grammar', status: 'PASS' }],
          sessionFiles: [],
        };
      }
      totalSpentUsd += telemetry.costUsd;
    } else {
      // LIVE EXECUTION
      const runtimeDir = join(jobDir, 'runtime');
      const sessionsDir = join(jobDir, 'sessions');
      mkdirSync(runtimeDir, { recursive: true, mode: 0o700 });
      mkdirSync(sessionsDir, { recursive: true, mode: 0o700 });
      seedProjectLocalAuth(runtimeDir, domain);
      const telemetryOptions = { sessionsDir, runtimeDir, stdoutLogs, modelId: modelArg };
      activeLiveJobs.add(telemetryOptions);

      const examPath = join(jobDir, 'exam.json');
      const readExamSafe = () => {
        if (!existsSync(examPath)) return null;
        try { return JSON.parse(readFileSync(examPath, 'utf8')); } catch { return null; }
      };

      if (arm === 'A') {
        const cliArgs = [
          'scripts/run.mjs',
          '--provider', providerArg,
          '--model', `${providerArg}/${modelArg}`,
          '--cwd', jobDir,
          '--session-dir', sessionsDir,
          '--no-extensions',
          '--mode', 'json',
          '-p', prompt,
        ];
        const res = await executeProcessWithTimeout(cliArgs, {
          GENERATION_HARNESS_OFFLINE: '0',
          GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
        }, timeoutSec * 1000);

        stdoutLogs.push(res.stdout);
        writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res.stdout);
        writeFileSync(join(jobDir, 'turn-1.stderr.log'), res.stderr);
        exitCode = res.code;
        if (res.timedOut) { status = 'TIMED_OUT'; timedOut = true; }
        else if (res.code !== 0) status = 'CRASHED';

        examData = readExamSafe();
        if (!examData) {
          const fallback = extractJsonFallback(res.stdout);
          if (fallback) {
            examData = fallback;
            writeFileSync(examPath, JSON.stringify(examData, null, 2));
          }
        }
        if (!examData && status === 'SUCCESS') {
          status = existsSync(examPath) ? 'INVALID_JSON' : 'MISSING_ARTIFACT';
        }
        recordRevision(0, examData, 'direct_generation');
      } else if (arm === 'B') {
        // Turn 1: Initial generation
        const cliArgs1 = [
          'scripts/run.mjs',
          '--provider', providerArg,
          '--model', `${providerArg}/${modelArg}`,
          '--cwd', jobDir,
          '--session-dir', sessionsDir,
          '--no-extensions',
          '--mode', 'json',
          '-p', prompt,
        ];
        const res1 = await executeProcessWithTimeout(cliArgs1, {
          GENERATION_HARNESS_OFFLINE: '0',
          GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
        }, timeoutSec * 1000);

        stdoutLogs.push(res1.stdout);
        writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res1.stdout);
        writeFileSync(join(jobDir, 'turn-1.stderr.log'), res1.stderr);
        const inspectDraft = (processResult) => {
          exitCode = processResult.code;
          timedOut = processResult.timedOut;
          if (timedOut) return { status: 'TIMED_OUT', examData: null };
          if (exitCode !== 0) return { status: 'CRASHED', examData: null };
          const raw = existsSync(examPath) ? readFileSync(examPath, 'utf8') : null;
          return inspectReviewDraft(raw, () => {
            const fallback = extractJsonFallback(processResult.stdout);
            if (fallback) writeFileSync(examPath, JSON.stringify(fallback, null, 2));
            return fallback;
          });
        };
        const initial = inspectDraft(res1);
        initial.revision = recordRevision(0, initial.examData, 'initial_generation', '', initial);
        const reviewed = await runSequentialReview({
          initial,
          maxRepairs,
          repairInvalidJson,
          canSpend: () => observedSpendUsd() < maxBudgetUsd,
          recordRevision: (round, draft, action) =>
            recordRevision(round, draft.examData, action, `Sequential review round ${round}`, draft),
          runRound: async (round, syntaxError) => {
            const checks = buildReviewPrompt(domain, round, maxRepairs);
            const reviewPrompt = syntaxError
              ? `${syntaxError} Read the existing "exam.json" as text and fix its JSON syntax before the checks below. Preserve the requested exam content and write valid JSON. This uses the current review round.\n\n${checks}`
              : checks;
            const cliArgsR = [
              'scripts/run.mjs',
              '--provider', providerArg,
              '--model', `${providerArg}/${modelArg}`,
              '--cwd', jobDir,
              '--session-dir', sessionsDir,
              '--no-extensions',
              '--mode', 'json',
              '-p', reviewPrompt,
            ];
            const resR = await executeProcessWithTimeout(cliArgsR, {
              GENERATION_HARNESS_OFFLINE: '0',
              GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
            }, timeoutSec * 1000);

            stdoutLogs.push(resR.stdout);
            writeFileSync(join(jobDir, `turn-${round + 1}.stdout.jsonl`), resR.stdout);
            writeFileSync(join(jobDir, `turn-${round + 1}.stderr.log`), resR.stderr);
            return inspectDraft(resR);
          },
        });
        ({ status, examData } = reviewed.current);
        repairActions.push(...reviewed.actions);
      } else if (arm === 'B+') {
        // Arm B+ live: Single LLM + canonical full schema + deterministic validator tool + maxRepairs=2 (no subagent)
        const extPath = join(harnessRoot, domain === 'reading' ? '.generation/extensions/reading.ts' : '.generation/extensions/grammar.ts');
        const allowedTools = domain === 'reading'
          ? 'read,write,edit,validate_exam,validate_question,validate_group,apply_rfc6902_patch'
          : 'read,write,edit,validate_grammar,apply_rfc6902_patch';
        const validatorToolName = domain === 'reading' ? 'validate_exam' : 'validate_grammar';
        const validatorArg = domain === 'reading' ? '{ exam: { file: "exam.json" }, pilot: true }' : '{ artifact: { file: "exam.json" } }';
        const bPlusPrompt = `${prompt}\n\nBefore finishing, call ${validatorToolName}(${validatorArg}) and fix any reported schema or rubric violations (maximum ${maxRepairs} repair rounds).`;
        const cliArgs1 = [
          'scripts/run.mjs',
          '--provider', providerArg,
          '--model', `${providerArg}/${modelArg}`,
          '--cwd', jobDir,
          '--session-dir', sessionsDir,
          '--no-extensions',
          '--extension', extPath,
          '--tools', allowedTools,
          '--mode', 'json',
          '-p', bPlusPrompt,
        ];
        const res1 = await executeProcessWithTimeout(cliArgs1, {
          GENERATION_HARNESS_OFFLINE: '0',
          GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
        }, timeoutSec * 1000);

        stdoutLogs.push(res1.stdout);
        writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res1.stdout);
        writeFileSync(join(jobDir, 'turn-1.stderr.log'), res1.stderr);
        const inspectDraft = (processResult) => {
          exitCode = processResult.code;
          timedOut = processResult.timedOut;
          if (timedOut) return { status: 'TIMED_OUT', examData: null };
          if (exitCode !== 0) return { status: 'CRASHED', examData: null };
          const raw = existsSync(examPath) ? readFileSync(examPath, 'utf8') : null;
          return inspectReviewDraft(raw, () => {
            const fallback = extractJsonFallback(processResult.stdout);
            if (fallback) writeFileSync(examPath, JSON.stringify(fallback, null, 2));
            return fallback;
          });
        };
        const initial = inspectDraft(res1);
        initial.revision = recordRevision(0, initial.examData, 'initial_generation', '', initial);
        const reviewed = await runSequentialReview({
          initial,
          maxRepairs,
          repairInvalidJson: true,
          stopOnPass: true,
          canSpend: () => observedSpendUsd() < maxBudgetUsd,
          recordRevision: (round, draft, action) =>
            recordRevision(round, draft.examData, action, `Arm B+ validator repair round ${round}`, draft),
          runRound: async (round, syntaxError, current) => {
            const flaws = current.revision.evaluation?.flaws ?? [];
            const flawSummary = flaws.map(f => `- [${f.code}] ${f.message}`).join('\n');
            const repairPrompt = syntaxError
              ? `${syntaxError} Fix "exam.json" JSON syntax and validate with ${validatorToolName}(${validatorArg}).`
              : `Validator Repair Round ${round}/${maxRepairs}: Fix these deterministic validator errors in "exam.json", then re-run ${validatorToolName}(${validatorArg}):\n${flawSummary || buildReviewPrompt(domain, round, maxRepairs)}`;
            const cliArgsR = [
              'scripts/run.mjs',
              '--provider', providerArg,
              '--model', `${providerArg}/${modelArg}`,
              '--cwd', jobDir,
              '--session-dir', sessionsDir,
              '--no-extensions',
              '--extension', extPath,
              '--tools', allowedTools,
              '--mode', 'json',
              '-p', repairPrompt,
            ];
            const resR = await executeProcessWithTimeout(cliArgsR, {
              GENERATION_HARNESS_OFFLINE: '0',
              GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
            }, timeoutSec * 1000);

            stdoutLogs.push(resR.stdout);
            writeFileSync(join(jobDir, `turn-${round + 1}.stdout.jsonl`), resR.stdout);
            writeFileSync(join(jobDir, `turn-${round + 1}.stderr.log`), resR.stderr);
            return inspectDraft(resR);
          },
        });
        ({ status, examData } = reviewed.current);
        repairActions.push(...reviewed.actions);
      } else {
        // Arm C: Multi-Agent (--reading or --grammar) with live revision polling
        const observedHashes = new Set();
        const capturedSnapshots = [];
        const pollExam = () => {
          if (!existsSync(examPath)) return;
          try {
            const raw = readFileSync(examPath, 'utf8');
            const parsed = JSON.parse(raw);
            const h = sha256Bytes(JSON.stringify(parsed, null, 2));
            if (!observedHashes.has(h)) {
              observedHashes.add(h);
              capturedSnapshots.push(parsed);
            }
          } catch {}
        };

        const cliArgs = [
          'scripts/run.mjs',
          domain === 'reading' ? '--reading' : '--grammar',
          '--provider', providerArg,
          '--model', `${providerArg}/${modelArg}`,
          '--cwd', jobDir,
          '--session-dir', sessionsDir,
          '--mode', 'json',
          '-p', prompt,
        ];
        const res = await executeProcessWithTimeout(cliArgs, {
          GENERATION_HARNESS_OFFLINE: '0',
          GENERATION_HARNESS_RUNTIME_DIR: runtimeDir,
        }, timeoutSec * 1000, pollExam);

        stdoutLogs.push(res.stdout);
        writeFileSync(join(jobDir, 'turn-1.stdout.jsonl'), res.stdout);
        writeFileSync(join(jobDir, 'turn-1.stderr.log'), res.stderr);
        exitCode = res.code;
        if (res.timedOut) { status = 'TIMED_OUT'; timedOut = true; }
        else if (res.code !== 0) status = 'CRASHED';

        examData = readExamSafe();
        if (!examData) {
          const fallback = extractJsonFallback(res.stdout);
          if (fallback) {
            examData = fallback;
            writeFileSync(examPath, JSON.stringify(examData, null, 2));
            capturedSnapshots.push(examData);
          }
        }
        if (!examData && status === 'SUCCESS') {
          status = existsSync(examPath) ? 'INVALID_JSON' : 'MISSING_ARTIFACT';
        }

        if (capturedSnapshots.length === 0) {
          recordRevision(0, examData, 'multi_agent_final');
        } else {
          capturedSnapshots.forEach((snap, idx) => {
            const rev = recordRevision(idx, snap, idx === 0 ? 'multi_agent_initial' : 'multi_agent_revision', `Observed snapshot #${idx}`);
            if (idx > 0) {
              const prev = revisions[idx - 1];
              repairActions.push({
                round: idx,
                type: 'multi_agent_repair',
                beforeSha256: prev.sha256,
                afterSha256: rev.sha256,
                changed: prev.sha256 !== rev.sha256,
                beforeScore: prev.score,
                afterScore: rev.score,
                beforeVerdict: prev.verdict,
                afterVerdict: rev.verdict,
                flawsResolved: Math.max(0, prev.flawCount - rev.flawCount),
              });
            }
          });
        }
      }

      telemetry = collectJobTelemetry(telemetryOptions);
      activeLiveJobs.delete(telemetryOptions);
      totalSpentUsd += telemetry.costUsd;
    }

    const wallMs = Date.now() - startMs;
    const evalStart = Date.now();
    if (status !== 'SUCCESS') examData = null;
    const finalEvaluation = evaluateRevision(domain, examData, status);
    const psychometricGates = examData ? evaluateAllPsychometricGates(examData, { authorModel: modelArg }) : null;
    const complexityRouting = routeGenerationComplexity({ domain, questionCount: domain === 'reading' ? 13 : 10, targetCEFR: req.targetCEFR });
    const evalDurationMs = Date.now() - evalStart;

    const correctionEffectiveness = computeCorrectionEffectiveness(revisions, finalEvaluation);
    const artifactSha256 = examData ? sha256Bytes(JSON.stringify(examData, null, 2)) : null;

    const receipt = {
      runId,
      jobId,
      requestId: req.id,
      domain,
      arm,
      provider: providerArg,
      model: modelArg,
      status,
      exitCode,
      timedOut,
      budgetExceeded,
      maxRepairs,
      executionConcurrency: concurrency,
      repairRoundsUsed: correctionEffectiveness.repairRoundsUsed,
      wallMs,
      evalDurationMs,
      artifactSha256,
      revisionCount: revisions.length,
      revisions: revisions.map(({ evaluation: _e, ...rest }) => rest),
      validationResults: telemetry.validationCalls,
      repairActions,
      telemetry: {
        tokens: telemetry.tokens,
        costUsd: telemetry.costUsd,
        costSource: telemetry.costSource,
        modelCalls: telemetry.modelCalls,
        retries: telemetry.retries,
        turns: telemetry.turns,
        subagentCalls: telemetry.subagentCalls,
        sessionFiles: telemetry.sessionFiles,
      },
      timestamp: new Date().toISOString(),
    };

    writeFileSync(join(jobDir, 'execution-receipt.json'), JSON.stringify(receipt, null, 2));
    writeFileSync(join(jobDir, 'repair-history.json'), JSON.stringify(repairActions, null, 2));

    const result = {
      requestId: req.id,
      jobId,
      topic: req.topic,
      domain,
      arm,
      status,
      wallMs,
      evalDurationMs,
      generationStats: {
        tokens: telemetry.tokens,
        costUsd: telemetry.costUsd,
        costSource: telemetry.costSource,
        turns: telemetry.turns,
        modelCalls: telemetry.modelCalls,
        retries: telemetry.retries,
        subagentCalls: telemetry.subagentCalls,
        revisions: revisions.length,
        repairRoundsUsed: correctionEffectiveness.repairRoundsUsed,
      },
      correctionEffectiveness,
      complexityRouting,
      psychometricGates,
      evaluation: finalEvaluation,
    };

    writeFileSync(join(jobDir, 'result.json'), JSON.stringify(result, null, 2));
    return { result, examData };
  }

  async function runRequest({ domain, req }) {
    pairedResults[req.id] = {
      requestId: req.id,
      topic: req.topic,
      domain,
      arms: {},
    };

    console.log(`\n------------------------------------------------------------------------`);
    console.log(`Processing [${domain.toUpperCase()}] Request: ${req.id} - "${req.topic}"`);
    console.log(`------------------------------------------------------------------------`);

    for (const arm of targetArms) {
      const jobId = `${req.id}-arm-${armSlug(arm)}`;
      const jobDir = join(benchmarkRunDir, 'jobs', jobId);
      const revisionsDir = join(benchmarkRunDir, 'revisions', jobId);

      const saved = completedJobs.get(jobId);
      if (!saved) console.log(`  ${jobId}: starting`);
      const { result: jobResult, examData } = saved ?? await runArmJob(domain, arm, req, jobId, jobDir, revisionsDir);
      jobResult.executionConcurrency = saved?.executionConcurrency ?? concurrency;
      allResults.push(jobResult);
      pairedResults[req.id].arms[arm] = jobResult;
      blindEntries.push({
        jobId,
        requestId: req.id,
        topic: req.topic,
        domain,
        arm,
        status: jobResult.status,
        examData,
      });

      manifest.jobs.push({
        jobId,
        requestId: req.id,
        topic: req.topic,
        domain,
        arm,
        status: jobResult.status,
        verdict: jobResult.evaluation?.verdict || 'FAIL',
        score: jobResult.evaluation?.score || 0,
        costUsd: jobResult.generationStats?.costUsd || 0,
        wallMs: jobResult.wallMs,
        revisions: jobResult.generationStats?.revisions || 0,
        repairRoundsUsed: jobResult.generationStats?.repairRoundsUsed || 0,
        executionConcurrency: jobResult.executionConcurrency,
      });

      const verdict = jobResult.evaluation?.verdict || 'FAIL';
      const score = jobResult.evaluation?.score || 0;
      const cost = jobResult.generationStats?.costUsd ? `$${jobResult.generationStats.costUsd.toFixed(4)}` : '$0.0000';
      const wall = (jobResult.wallMs / 1000).toFixed(1);
      const flawsCount = jobResult.evaluation?.flaws?.length || 0;
      const revInfo = jobResult.correctionEffectiveness?.repairedToPass ? ' [REPAIRED->PASS]' : '';

      console.log(`  ${jobId}: ${verdict} (Score: ${score}, Flaws: ${flawsCount}, Cost: ${cost}, Wall: ${wall}s, Status: ${jobResult.status})${revInfo}${saved ? ' [RESUMED]' : ''}`);
    }
  }

  const pendingRequests = tasksToExecute.values();
  let requestFailed = false;
  async function runRequests() {
    for (const task of pendingRequests) {
      if (requestFailed) return;
      try {
        await runRequest(task);
      } catch (error) {
        requestFailed = true;
        throw error;
      }
    }
  }
  const workers = await Promise.allSettled(Array.from({ length: Math.min(concurrency, tasksToExecute.length) }, runRequests));
  const failedWorker = workers.find(worker => worker.status === 'rejected');
  if (failedWorker) throw failedWorker.reason;

  const jobOrder = new Map(tasksToExecute.flatMap(({ req }) => targetArms.map(arm => `${req.id}-arm-${armSlug(arm)}`))
    .map((jobId, index) => [jobId, index]));
  for (const entries of [allResults, manifest.jobs, blindEntries]) {
    entries.sort((a, b) => jobOrder.get(a.jobId) - jobOrder.get(b.jobId));
  }

  // 3. Run Blind Evaluation & verify parity
  const blindOut = runBlindEvaluation({ runDir: benchmarkRunDir, entries: blindEntries });
  let blindMismatches = 0;
  for (const entry of blindEntries) {
    const blindEval = blindOut.unblindedByJobId[entry.jobId]?.evaluation;
    const directEval = pairedResults[entry.requestId]?.arms?.[entry.arm]?.evaluation;
    if (blindEval && directEval) {
      if (blindEval.verdict !== directEval.verdict || blindEval.score !== directEval.score) {
        blindMismatches++;
      }
      pairedResults[entry.requestId].arms[entry.arm].blindId = blindOut.unblindedByJobId[entry.jobId].blindId;
    }
  }
  manifest.blindEvaluation = {
    blindInputsPath: 'blind-eval/blind-inputs.json',
    blindKeyPath: 'blind-eval/blind-key.json',
    blindResultsPath: 'blind-eval/blind-results.json',
    parityMismatches: blindMismatches,
  };

  writeFileSync(join(benchmarkRunDir, 'manifest.json'), JSON.stringify(manifest, null, 2));
  writeFileSync(join(benchmarkRunDir, 'paired-results.json'), JSON.stringify(pairedResults, null, 2));

  // Compute summary metrics per Arm (including failed, timed-out, incomplete jobs)
  const armSummary = {};
  for (const arm of targetArms) {
    const jobs = allResults.filter(r => r.arm === arm);
    const passes = jobs.filter(r => r.evaluation?.verdict === 'PASS');
    const timedOutCount = jobs.filter(r => r.status === 'TIMED_OUT').length;
    const failedCount = jobs.filter(r => r.evaluation?.verdict !== 'PASS').length;
    const avgScore = jobs.length > 0 ? jobs.reduce((acc, r) => acc + (r.evaluation?.score || 0), 0) / jobs.length : 0;
    const totalCost = jobs.reduce((acc, r) => acc + (r.generationStats?.costUsd || 0), 0);
    const avgLatency = jobs.length > 0 ? jobs.reduce((acc, r) => acc + r.wallMs, 0) / jobs.length : 0;

    armSummary[arm] = {
      totalJobs: jobs.length,
      passedJobs: passes.length,
      failedJobs: failedCount,
      timedOutJobs: timedOutCount,
      passRatePercent: jobs.length > 0 ? ((passes.length / jobs.length) * 100).toFixed(1) : '0.0',
      averageScore: avgScore.toFixed(1),
      totalCostUsd: totalCost.toFixed(4),
      avgLatencySec: (avgLatency / 1000).toFixed(1),
    };
  }

  const runSummary = {
    runId,
    timestamp,
    freezeStatus: freezeCheck.status,
    suite: suiteArg,
    domains: targetDomains,
    totalJobs: allResults.length,
    totalSpentUsd,
    blindParityMismatches: blindMismatches,
    armSummary,
  };

  writeFileSync(join(benchmarkRunDir, 'run-summary.json'), JSON.stringify(runSummary, null, 2));

  console.log('\n========================================================================');
  console.log('  RUN SUMMARY & PERFORMANCE BY EXPERIMENTAL ARM');
  console.log('========================================================================');
  console.table(armSummary);
  console.log(`Blind Evaluation Parity Mismatches: ${blindMismatches}`);
  console.log(`\nFull artifacts and paired results saved to:\n  ${benchmarkRunDir}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(err => {
    console.error('Fatal benchmark runner error:', err);
    process.exit(1);
  });
}
