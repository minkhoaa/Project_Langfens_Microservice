#!/usr/bin/env node
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { fileURLToPath } from 'node:url';
import { createSeededRng } from './evaluate-blind.mjs';
import { verifyFrozenDatasets } from './run-rq2-benchmark.mjs';

export const columns = ['blind_item_id', 'rater_answer', 'correctness_1_5', 'clarity_1_5', 'grounding_1_5',
  'answerability_1_5', 'distractor_quality_1_5', 'ambiguity_flag',
  'miskeyed_flag', 'double_keyed_flag', 'passage_independent_flag', 'notes'];
const domains = ['reading', 'grammar'];
const supportedArms = ['A', 'B', 'B+', 'C'];
const seed = 20261118;
const defaultRun = fileURLToPath(new URL('./runs/rq2-all-main-live-lO1pTFax/', import.meta.url));
const defaultOut = fileURLToPath(new URL('../../../research/eval-reports/rq2-blind-pack/', import.meta.url));
const readJson = file => JSON.parse(readFileSync(file, 'utf8'));
const sha256 = bytes => createHash('sha256').update(bytes).digest('hex');
const text = value => typeof value === 'string' && value.trim();
const list = value => Array.isArray(value) ? value : [];

function candidates(domain, exam) {
  if (domain === 'grammar') return list(exam?.items).map(q => ({
    instructions: exam.instructions, prompt: q?.prompt, options: q?.options ?? [],
    choicesRequired: q?.type === 'MULTIPLE_CHOICE', key: q?.key,
    alternatives: q?.acceptableAlternatives, evidence: [q?.rule, q?.explanation].filter(text),
  }));
  return list(exam?.sections).flatMap(section => list(section?.questionGroups).flatMap(group =>
    list(group?.questions).map(q => {
      const options = list(q?.options);
      return {
        passage: section.passageMd, instructions: [section.instructionsMd, group.instructionMd].filter(text).join('\n\n'),
        prompt: q?.promptMd, options: options.map(o => o?.contentMd), wordList: q?.wordList ?? [],
        choicesRequired: /^(?:MULTIPLE_CHOICE|TRUE_FALSE|YES_NO)/.test(q?.type),
        image: q?.imageUrl || options.some(o => o?.imageUrl),
        key: {
          choices: options.flatMap((o, i) => o?.isCorrect === true ? [i + 1] : []),
          blanks: q?.blankAcceptTexts, blankPatterns: q?.blankAcceptRegex,
          shortAnswers: q?.shortAnswerAcceptTexts, shortAnswerPatterns: q?.shortAnswerAcceptRegex,
          matches: q?.matchPairs && Object.fromEntries(Object.entries(q.matchPairs).map(([k, v]) => [k, v?.[0]])),
          order: q?.orderCorrects,
        },
        evidence: { explanation: q?.explanationMd, source: q?.evidence },
      };
    })));
}

const metadata = /\b(?:arm[\s_:-]+(?:a|b\+|b|c)\b|(?:arm|job[ _-]?id|request[ _-]?id)["']?\s*[:=]|(?:read|gram)-(?:main|pilot|robustness)-\d+\b)/i;
const hasMetadata = (value, ids) => metadata.test(value) || ids.some(id => value.toLowerCase().includes(id));
const privateField = /\b(?:isCorrect|blankAcceptTexts|shortAnswerAcceptTexts|answer\s*key|correct\s+answer)\s*["']?\s*[:=]/i;

function publicItem(q, domain, ids) {
  if (!q || !text(q.prompt) || (domain === 'reading' && !text(q.passage)) || q.image
      || !Array.isArray(q.options) || (q.choicesRequired && q.options.length < 2)
      || !q.options.every(text) || (q.wordList && (!Array.isArray(q.wordList) || !q.wordList.every(text)))) return null;
  const parts = [q.passage, q.instructions, q.prompt,
    q.wordList?.length && `Word list: ${q.wordList.join('; ')}`,
    q.options.map((option, i) => `${i + 1}. ${option}`).join('\n')].filter(text);
  // Quote authored content as plain text so markup cannot embed external material or pack metadata.
  const body = parts.join('\n\n');
  if (hasMetadata(body, ids) || privateField.test(body)) return null;
  return body.replaceAll('\r\n', '\n').replaceAll('\r', '\n').split('\n').map(line => `    ${line}`).join('\n');
}

export function exportBlindPack({ runDir = defaultRun, outDir = defaultOut, requestsPerDomain = 6, questionsPerItem = 3 } = {}) {
  for (const n of [requestsPerDomain, questionsPerItem]) assert.ok(Number.isSafeInteger(n) && n > 0, 'Sample sizes must be positive integers.');
  const { checks } = verifyFrozenDatasets();
  const config = readJson(join(runDir, 'experiment-config.json'));
  const manifest = readJson(join(runDir, 'manifest.json'));
  const activeArms = Array.isArray(config.arms) && config.arms.length > 0
    ? config.arms
    : ['A', 'B', 'C'];
  assert.ok(activeArms.every(a => supportedArms.includes(a)), 'Unsupported arm in run config.');
  const frozenHashes = Object.fromEntries(checks.map(({ name, actual }) => [name, actual]));
  assert.equal(checks.length, 5);
  assert.deepEqual(config.frozenHashes, frozenHashes, 'Run does not match all five frozen input digests.');
  assert.equal(manifest.runId, config.runId);
  assert.equal(manifest.jobs.length, manifest.totalScheduledJobs);
  const ids = new Set();
  const requests = new Map(domains.map(domain => [domain, new Map()]));
  for (const job of manifest.jobs) {
    assert.match(job.jobId, /^[a-z0-9_-]+$/i);
    assert.match(job.requestId, /^[a-z0-9_-]+$/i);
    assert.ok(!ids.has(job.jobId) && activeArms.includes(job.arm) && requests.has(job.domain), 'Invalid or duplicate manifest job.');
    ids.add(job.jobId);
    const byRequest = requests.get(job.domain);
    if (!byRequest.has(job.requestId)) byRequest.set(job.requestId, new Map());
    const triad = byRequest.get(job.requestId);
    assert.ok(!triad.has(job.arm), 'Duplicate arm in a request.');
    triad.set(job.arm, job);
  }
  const forbidden = [...ids, ...[...requests.values()].flatMap(byRequest => [...byRequest.keys()])].map(id => id.toLowerCase());
  const rng = createSeededRng(seed);
  const shuffle = values => values.map(value => ({ value, rank: rng() })).sort((a, b) => a.rank - b.rank).map(e => e.value);
  const slots = [];
  for (const [domain, byRequest] of requests) {
    for (const triad of byRequest.values()) assert.equal(triad.size, activeArms.length, 'Each request must contain all scheduled arms.');
    for (const requestId of shuffle([...byRequest.keys()].sort()).slice(0, requestsPerDomain)) {
      for (const arm of activeArms) {
        const job = byRequest.get(requestId).get(arm);
        let exam, artifactSha256, failure;
        if (job.status !== 'SUCCESS') failure = 'job_failed';
        else {
          try {
            const bytes = readFileSync(join(runDir, 'jobs', job.jobId, 'exam.json'));
            artifactSha256 = sha256(bytes);
            exam = JSON.parse(bytes);
          } catch (err) {
            if (err instanceof SyntaxError) failure = 'invalid_json';
            else if (err.code === 'ENOENT') failure = 'missing_artifact';
            else throw err;
          }
        }
        const items = shuffle(candidates(domain, exam).map((q, i) => ({ q, ordinal: i + 1 }))).slice(0, questionsPerItem);
        for (let i = 0; i < questionsPerItem; i++) {
          const { q, ordinal } = items[i] ?? {};
          const body = publicItem(q, domain, forbidden);
          slots.push({ body, q, meta: { domain, arm, requestId, jobId: job.jobId, jobStatus: job.status,
            artifactSha256, ordinal, renderable: Boolean(body), reason: body ? null : failure ?? (q ? 'unsafe_or_incomplete_content' : 'missing_question') } });
        }
      }
    }
  }
  const mapping = {};
  const questions = ['# Blind questions'];
  const keys = ['# Blind answer keys and evidence'];
  const rows = [columns.join(',')];
  for (const [i, { body, q, meta }] of shuffle(slots).entries()) {
    const id = `BLIND-Q-${String(i + 1).padStart(4, '0')}`;
    mapping[id] = meta;
    if (!body) continue;
    questions.push(`## ${id}\n\n${body}`);
    rows.push([id, ...columns.slice(1).map(() => '')].join(','));
    const record = JSON.stringify({ key: q.key ?? null, alternatives: q.alternatives, evidence: q.evidence }, (name, value) => {
      if (/^(?:arm|job[ _-]?id|request[ _-]?id)$/i.test(name) || hasMetadata(name, forbidden)) return undefined;
      return typeof value === 'string' && hasMetadata(value, forbidden) ? '[metadata omitted]' : value;
    }, 2);
    keys.push(`## ${id}\n\n${record.split('\n').map(line => `    ${line}`).join('\n')}`);
  }
  mkdirSync(outDir, { recursive: true, mode: 0o700 });
  const write = (name, content) => writeFileSync(join(outDir, name), `${content}\n`, { mode: 0o600, flag: 'wx' });
  write('blind-questions.md', questions.join('\n\n'));
  write('blind-rubric-sheet.csv', rows.join('\n'));
  write('blind-answer-keys.md', keys.join('\n\n'));
  write('blind-mapping.private.json', JSON.stringify({ version: 1, seed, runId: manifest.runId,
    arms: activeArms, requestsPerDomain, questionsPerItem, frozenHashes, mapping }, null, 2));
  write('README.md', `# RQ2 human blind evaluation\n\nCoordinator: give each rater their own copy of the questions and blank CSV. Release the key/evidence sheet only after independent answers have been recorded. Never share the private mapping or unblinded score reports with raters during rating. Keep this directory local.\n\n1. Answer each question using only the material shown. Use option numbers for choices and label blanks if there are several. Enter your independent answer in \`rater_answer\`. Do not confer.\n2. After receiving the key sheet, compare your answer with the key and evidence. Rate correctness (key accuracy), clarity (wording), grounding (support in the passage or grammar context), answerability (sufficient information and a defensible answer), and distractor quality (plausible but wrong). For each: 1 = unusable, 2 = major issues, 3 = adequate with issues, 4 = good, 5 = excellent. Leave a metric blank only when not assessed or not applicable (e.g. distractors for open responses).\n3. Set \`ambiguity_flag\` to \`yes\` or \`no\` for competing valid interpretations or answers. Set the 3 fatal error flags (\`miskeyed_flag\`, \`double_keyed_flag\`, \`passage_independent_flag\`) to \`yes\` or \`no\` and explain issues in \`notes\`. Don't change IDs or headers. Save UTF-8 CSV and return it independently.\n\nUnrenderable sample slots have no rater rows but remain in the private denominator. The scoring script reports rating coverage and means among rated items, not imputed scores for missing items.`);
  return { sampled: slots.length, renderable: rows.length - 1 };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const { values } = parseArgs({ options: Object.fromEntries(['run-dir', 'out-dir', 'requests-per-domain', 'questions-per-item']
    .map(name => [name, { type: 'string' }])) });
  const result = exportBlindPack({ runDir: values['run-dir'], outDir: values['out-dir'],
    requestsPerDomain: Number(values['requests-per-domain'] ?? 12), questionsPerItem: Number(values['questions-per-item'] ?? 2) });
  console.log(`Exported ${result.renderable}/${result.sampled} renderable slots.`);
}
