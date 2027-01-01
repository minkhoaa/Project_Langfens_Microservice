#!/usr/bin/env node
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const harnessRoot = resolve(__dirname, '..');
const runsBaseDir = join(harnessRoot, 'benchmarks/runs');

export function createSeededRng(seed = 20261118) {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export function mean(arr) {
  if (arr.length === 0) return 0;
  return arr.reduce((a, b) => a + b, 0) / arr.length;
}

export function stdDev(arr, sampleMean = mean(arr)) {
  if (arr.length <= 1) return 0;
  const variance = arr.reduce((acc, val) => acc + Math.pow(val - sampleMean, 2), 0) / (arr.length - 1);
  return Math.sqrt(variance);
}

// Student-t critical values for 95% two-tailed CI
const T_CRIT_95 = {
  1: 12.706, 2: 4.303, 3: 3.182, 4: 2.776, 5: 2.571,
  6: 2.447, 7: 2.365, 8: 2.306, 9: 2.262, 10: 2.228,
  14: 2.145, 19: 2.093, 24: 2.064, 29: 2.045, 40: 2.021,
  59: 2.000, 100: 1.984, 180: 1.973, 1000: 1.960,
};

export function getTCrit(df) {
  if (df <= 0) return 1.96;
  const keys = Object.keys(T_CRIT_95).map(Number).sort((a, b) => a - b);
  if (df <= keys[0]) return T_CRIT_95[keys[0]];
  if (df >= keys[keys.length - 1]) return T_CRIT_95[keys[keys.length - 1]];
  for (let i = 0; i < keys.length; i++) {
    const k = keys[i];
    if (df === k) return T_CRIT_95[k];
    if (df < k) {
      const k0 = keys[i - 1];
      const t0 = T_CRIT_95[k0];
      const t1 = T_CRIT_95[k];
      const frac = (df - k0) / (k - k0);
      return Number((t0 + frac * (t1 - t0)).toFixed(6));
    }
  }
  return 1.96;
}

// Complementary error function erfc(x) via Abramowitz & Stegun 7.1.26
function erfc(x) {
  const z = Math.abs(x);
  const t = 1 / (1 + 0.3275911 * z);
  const poly = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
  const r = poly * Math.exp(-z * z);
  return x >= 0 ? r : 2 - r;
}

function logFactorial(n) {
  let s = 0;
  for (let i = 2; i <= n; i++) s += Math.log(i);
  return s;
}

function binomialPmf(k, n, p = 0.5) {
  const logC = logFactorial(n) - logFactorial(k) - logFactorial(n - k);
  return Math.exp(logC + k * Math.log(p) + (n - k) * Math.log(1 - p));
}

/**
 * Seeded non-parametric bootstrap 95% CI (10,000 resamples).
 */
export function bootstrapCI(diffs, iterations = 10000, seed = 20261118) {
  if (diffs.length === 0) return [0, 0];
  const rng = createSeededRng(seed);
  const n = diffs.length;
  const means = new Array(iterations);

  for (let i = 0; i < iterations; i++) {
    let sum = 0;
    for (let j = 0; j < n; j++) {
      const idx = Math.floor(rng() * n);
      sum += diffs[idx];
    }
    means[i] = sum / n;
  }

  means.sort((a, b) => a - b);
  const lower = means[Math.floor(iterations * 0.025)];
  const upper = means[Math.floor(iterations * 0.975)];
  return [lower, upper];
}

/**
 * Paired McNemar test for binary outcomes.
 * Uses exact two-sided binomial test when discordant pairs (b + c) < 25,
 * and Edwards continuity-corrected 1-df chi-squared test when (b + c) >= 25.
 */
export function mcnemarTest(successA, successB) {
  let b = 0; // A failed, B passed
  let c = 0; // A passed, B failed
  for (let i = 0; i < successA.length; i++) {
    if (!successA[i] && successB[i]) b++;
    if (successA[i] && !successB[i]) c++;
  }

  const n = b + c;
  if (n === 0) {
    return { b, c, chi2: 0, pValue: 1.0, method: 'exact_binomial', significant: false };
  }

  if (n < 25) {
    const k = Math.min(b, c);
    let tail = 0;
    for (let i = 0; i <= k; i++) {
      tail += binomialPmf(i, n, 0.5);
    }
    const pValue = Math.min(1.0, 2 * tail);
    const chi2 = Math.pow(Math.max(0, Math.abs(b - c) - 1), 2) / n;
    return { b, c, chi2, pValue, method: 'exact_binomial', significant: pValue < 0.05 };
  }

  const chi2 = Math.pow(Math.max(0, Math.abs(b - c) - 1), 2) / n;
  const pValue = Math.min(1.0, Math.max(0.0, erfc(Math.sqrt(chi2 / 2))));
  return { b, c, chi2, pValue, method: 'chi2_edwards', significant: pValue < 0.05 };
}

function formatSigned(val, decimals = 1, suffix = '') {
  const sign = val >= 0 ? '+' : '';
  return `${sign}${val.toFixed(decimals)}${suffix}`;
}

function getEffectLabel(d) {
  const abs = Math.abs(d);
  if (abs >= 1.2) return 'Very Large';
  if (abs >= 0.8) return 'Large';
  if (abs >= 0.5) return 'Medium';
  if (abs >= 0.2) return 'Small';
  return 'Negligible';
}

function getCostPerPass(meanCost, passRatePct) {
  if (passRatePct <= 0) return 'Infinity (0% Pass)';
  return `$${(meanCost / (passRatePct / 100)).toFixed(4)}`;
}

function makeIncompleteArmRecord(requestId, topic, domain, arm) {
  return {
    requestId,
    topic,
    domain,
    arm,
    status: 'INCOMPLETE',
    wallMs: 0,
    evalDurationMs: 0,
    generationStats: {
      tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
      costUsd: 0,
      costSource: 'unknown',
      turns: 0,
      modelCalls: 0,
      retries: 0,
      subagentCalls: 0,
      revisions: 0,
      repairRoundsUsed: 0,
    },
    correctionEffectiveness: {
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
    },
    evaluation: {
      verdict: 'FAIL',
      score: 0,
      flaws: [{ code: 'INCOMPLETE_JOB', severity: 'CRITICAL', message: 'Scheduled job missing or incomplete' }],
      dimensions: { correctness: 0, clarity: 0, answerability: 0, grounding: 0, ambiguity: 0 },
    },
  };
}

/**
 * Normalizes paired-results.json + optional manifest.json into complete request triads,
 * explicitly including failed, timed-out, and incomplete jobs.
 */
export function normalizeRequests(rawPairedData, manifest = null) {
  const byReq = {};

  if (Array.isArray(rawPairedData)) {
    for (const item of rawPairedData) {
      const id = item.requestId || 'UNKNOWN';
      if (!byReq[id]) {
        byReq[id] = { requestId: id, topic: item.topic || '', domain: (item.domain || 'reading').toLowerCase(), arms: {} };
      }
      if (item.arm) byReq[id].arms[item.arm] = item;
    }
  } else if (rawPairedData && typeof rawPairedData === 'object') {
    for (const [id, entry] of Object.entries(rawPairedData)) {
      byReq[id] = {
        requestId: entry.requestId || id,
        topic: entry.topic || '',
        domain: (entry.domain || 'reading').toLowerCase(),
        arms: { ...(entry.arms || {}) },
      };
    }
  }

  // Include any scheduled jobs from manifest.json that are missing from paired-results.json
  const scheduledArms = manifest?.arms || ['A', 'B', 'C'];
  if (manifest?.jobs && Array.isArray(manifest.jobs)) {
    for (const job of manifest.jobs) {
      const id = job.requestId;
      if (!byReq[id]) {
        byReq[id] = { requestId: id, topic: job.topic || '', domain: (job.domain || 'reading').toLowerCase(), arms: {} };
      }
      if (!byReq[id].arms[job.arm]) {
        byReq[id].arms[job.arm] = makeIncompleteArmRecord(id, byReq[id].topic, byReq[id].domain, job.arm);
      }
    }
  }

  // Ensure every request has entries for all scheduled arms (marking missing ones INCOMPLETE)
  for (const req of Object.values(byReq)) {
    for (const arm of scheduledArms) {
      if (!req.arms[arm]) {
        req.arms[arm] = makeIncompleteArmRecord(req.requestId, req.topic, req.domain, arm);
      }
    }
  }

  return Object.values(byReq);
}

function analyzePairedMetric(requests, extractor, hasBPlus = false) {
  const valsA = [];
  const valsB = [];
  const valsBPlus = [];
  const valsC = [];
  const diffsCA = [];
  const diffsCB = [];
  const diffsCBPlus = [];
  const diffsBA = [];
  const diffsBPlusB = [];

  for (const r of requests) {
    const a = extractor(r.arms.A);
    const b = extractor(r.arms.B);
    const bp = hasBPlus && r.arms['B+'] ? extractor(r.arms['B+']) : 0;
    const c = extractor(r.arms.C);
    valsA.push(a);
    valsB.push(b);
    if (hasBPlus) valsBPlus.push(bp);
    valsC.push(c);
    diffsCA.push(c - a);
    diffsCB.push(c - b);
    if (hasBPlus) {
      diffsCBPlus.push(c - bp);
      diffsBPlusB.push(bp - b);
    }
    diffsBA.push(b - a);
  }

  const summarizeDiff = (diffs) => {
    const n = diffs.length;
    const m = mean(diffs);
    const sd = stdDev(diffs, m);
    const se = n > 0 ? sd / Math.sqrt(n) : 0;
    const tCrit = getTCrit(n - 1);
    return {
      meanDiff: m,
      sdDiff: sd,
      ciStudent: [m - tCrit * se, m + tCrit * se],
      ciBoot: bootstrapCI(diffs),
      cohenD: sd > 0 ? m / sd : 0,
    };
  };

  return {
    n: requests.length,
    meanA: mean(valsA),
    meanB: mean(valsB),
    ...(hasBPlus ? { 'meanB+': mean(valsBPlus) } : {}),
    meanC: mean(valsC),
    sdA: stdDev(valsA),
    sdB: stdDev(valsB),
    ...(hasBPlus ? { 'sdB+': stdDev(valsBPlus) } : {}),
    sdC: stdDev(valsC),
    ca: summarizeDiff(diffsCA),
    cb: summarizeDiff(diffsCB),
    ...(hasBPlus ? { cbPlus: summarizeDiff(diffsCBPlus), bPlusB: summarizeDiff(diffsBPlusB) } : {}),
    ba: summarizeDiff(diffsBA),
  };
}

function summarizeArmReliability(requests, arm) {
  const records = requests.map(r => r.arms[arm]);
  const total = records.length;
  const passed = records.filter(x => x.evaluation?.verdict === 'PASS').length;
  const timedOut = records.filter(x => x.status === 'TIMED_OUT').length;
  const crashed = records.filter(x => x.status === 'CRASHED').length;
  const budgetExceeded = records.filter(x => x.status === 'BUDGET_EXCEEDED').length;
  const incomplete = records.filter(x => x.status === 'INCOMPLETE' || x.status === 'MISSING_ARTIFACT' || x.status === 'INVALID_JSON').length;
  const failed = total - passed;
  const repairedToPass = records.filter(x => x.correctionEffectiveness?.repairedToPass).length;
  const initialPassed = records.filter(x => x.correctionEffectiveness?.initialVerdict === 'PASS').length;

  return {
    total,
    passed,
    failed,
    timedOut,
    crashed,
    budgetExceeded,
    incomplete,
    passRatePct: total > 0 ? (passed / total) * 100 : 0,
    initialPassRatePct: total > 0 ? (initialPassed / total) * 100 : 0,
    repairedToPass,
  };
}

export function analyzeStratum(requests, label) {
  const n = requests.length;
  if (n === 0) return null;

  const hasBPlus = requests.some(r => Boolean(r.arms['B+']));
  const passA = requests.map(r => r.arms.A.evaluation?.verdict === 'PASS');
  const passB = requests.map(r => r.arms.B.evaluation?.verdict === 'PASS');
  const passBPlus = hasBPlus ? requests.map(r => r.arms['B+']?.evaluation?.verdict === 'PASS') : [];
  const passC = requests.map(r => r.arms.C.evaluation?.verdict === 'PASS');

  const passRateA = (passA.filter(Boolean).length / n) * 100;
  const passRateB = (passB.filter(Boolean).length / n) * 100;
  const passRateBPlus = hasBPlus ? (passBPlus.filter(Boolean).length / n) * 100 : 0;
  const passRateC = (passC.filter(Boolean).length / n) * 100;

  const mcnemarCA = mcnemarTest(passA, passC);
  const mcnemarCB = mcnemarTest(passB, passC);
  const mcnemarBA = mcnemarTest(passA, passB);
  const mcnemarCBPlus = hasBPlus ? mcnemarTest(passBPlus, passC) : null;

  const scoreStats = analyzePairedMetric(requests, arm => arm.evaluation?.score ?? 0, hasBPlus);
  const initialScoreStats = analyzePairedMetric(requests, arm => arm.correctionEffectiveness?.initialScore ?? arm.evaluation?.score ?? 0, hasBPlus);
  const scoreGainStats = analyzePairedMetric(requests, arm => arm.correctionEffectiveness?.scoreGain ?? 0, hasBPlus);
  const repairRoundsStats = analyzePairedMetric(requests, arm => arm.correctionEffectiveness?.repairRoundsUsed ?? arm.generationStats?.repairRoundsUsed ?? 0, hasBPlus);

  const dimensions = {
    correctness: analyzePairedMetric(requests, arm => arm.evaluation?.dimensions?.correctness ?? (arm.evaluation?.verdict === 'PASS' ? 100 : 0), hasBPlus),
    clarity: analyzePairedMetric(requests, arm => arm.evaluation?.dimensions?.clarity ?? (arm.evaluation?.verdict === 'PASS' ? 100 : 0), hasBPlus),
    answerability: analyzePairedMetric(requests, arm => arm.evaluation?.dimensions?.answerability ?? (arm.evaluation?.verdict === 'PASS' ? 100 : 0), hasBPlus),
    grounding: analyzePairedMetric(requests, arm => arm.evaluation?.dimensions?.grounding ?? (arm.evaluation?.verdict === 'PASS' ? 100 : 0), hasBPlus),
    ambiguity: analyzePairedMetric(requests, arm => arm.evaluation?.dimensions?.ambiguity ?? (arm.evaluation?.verdict === 'PASS' ? 100 : 0), hasBPlus),
  };

  const costStats = analyzePairedMetric(requests, arm => arm.generationStats?.costUsd ?? 0, hasBPlus);
  const tokenStats = analyzePairedMetric(requests, arm => arm.generationStats?.tokens?.total ?? 0, hasBPlus);
  const latencyStats = analyzePairedMetric(requests, arm => (arm.wallMs ?? 0) / 1000, hasBPlus);
  const modelCallsStats = analyzePairedMetric(requests, arm => arm.generationStats?.modelCalls ?? arm.generationStats?.turns ?? 0, hasBPlus);
  const retriesStats = analyzePairedMetric(requests, arm => arm.generationStats?.retries ?? 0, hasBPlus);

  const reliability = {
    A: summarizeArmReliability(requests, 'A'),
    B: summarizeArmReliability(requests, 'B'),
    ...(hasBPlus ? { 'B+': summarizeArmReliability(requests, 'B+') } : {}),
    C: summarizeArmReliability(requests, 'C'),
  };

  return {
    label,
    n,
    hasBPlus,
    passRate: {
      A: passRateA, B: passRateB, ...(hasBPlus ? { 'B+': passRateBPlus, deltaCBPlus: passRateC - passRateBPlus } : {}),
      C: passRateC, deltaCA: passRateC - passRateA, deltaCB: passRateC - passRateB, deltaBA: passRateB - passRateA,
    },
    mcnemar: { CA: mcnemarCA, CB: mcnemarCB, ...(hasBPlus ? { CBPlus: mcnemarCBPlus } : {}), BA: mcnemarBA },
    scoreStats,
    initialScoreStats,
    scoreGainStats,
    repairRoundsStats,
    dimensions,
    costStats,
    tokenStats,
    latencyStats,
    modelCallsStats,
    retriesStats,
    reliability,
  };
}

export function analyzeRunDirectory(runDir, pairedFilePath = null) {
  const filePath = pairedFilePath || join(runDir, 'paired-results.json');
  const manifestPath = join(runDir, 'manifest.json');
  const rawPairedData = JSON.parse(readFileSync(filePath, 'utf8'));
  const manifest = existsSync(manifestPath) ? JSON.parse(readFileSync(manifestPath, 'utf8')) : null;

  const requests = normalizeRequests(rawPairedData, manifest);
  const readingReqs = requests.filter(r => r.domain === 'reading');
  const grammarReqs = requests.filter(r => r.domain === 'grammar');

  const overall = analyzeStratum(requests, 'ALL');
  const byDomain = {
    reading: analyzeStratum(readingReqs, 'READING'),
    grammar: analyzeStratum(grammarReqs, 'GRAMMAR'),
  };

  const summary = {
    sourceFile: filePath,
    generatedAt: new Date().toISOString(),
    totalRequests: requests.length,
    readingRequests: readingReqs.length,
    grammarRequests: grammarReqs.length,
    overall,
    byDomain,
  };

  // Build Markdown report
  const renderStratumSection = (s, heading) => {
    if (!s) return '';
    if (s.hasBPlus) {
      return `
## ${heading} ($N = ${s.n}$ paired requests)

### Primary Outcomes & Paired Comparisons (4-Arm: A, B, B+, C)

| Metric | Arm A (Direct) | Arm B (Self-Review) | Arm B+ (Schema+Validator) | Arm C (Multi-Agent) | $\\Delta(C - B+)$ | Effect / Significance |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Pass Rate (%)** | ${s.passRate.A.toFixed(1)}% | ${s.passRate.B.toFixed(1)}% | **${s.passRate['B+'].toFixed(1)}%** | **${s.passRate.C.toFixed(1)}%** | **${formatSigned(s.passRate.deltaCBPlus, 1, '%')}** | McNemar $C-A$: $p=${s.mcnemar.CA.pValue.toFixed(4)}$; $C-B$: $p=${s.mcnemar.CB.pValue.toFixed(4)}$; $C-B+$: $p=${s.mcnemar.CBPlus.pValue.toFixed(4)}$ |
| **Rubric Score (0-100)** | ${s.scoreStats.meanA.toFixed(1)} | ${s.scoreStats.meanB.toFixed(1)} | **${s.scoreStats['meanB+'].toFixed(1)}** | **${s.scoreStats.meanC.toFixed(1)}** | **${formatSigned(s.scoreStats.cbPlus.meanDiff, 1)}** [${s.scoreStats.cbPlus.ciStudent[0].toFixed(1)}, ${s.scoreStats.cbPlus.ciStudent[1].toFixed(1)}] | $d_z(C-B+)=${s.scoreStats.cbPlus.cohenD.toFixed(2)}$ (${getEffectLabel(s.scoreStats.cbPlus.cohenD)}), $d_z(B+-B)=${s.scoreStats.bPlusB.cohenD.toFixed(2)}$ |

### Quality Dimensions (0-100) & Correction Effectiveness

| Dimension / Repair Metric | Arm A | Arm B | Arm B+ | Arm C |
| :--- | :---: | :---: | :---: | :---: |
| **Correctness** | ${s.dimensions.correctness.meanA.toFixed(1)} | ${s.dimensions.correctness.meanB.toFixed(1)} | ${s.dimensions.correctness['meanB+'].toFixed(1)} | ${s.dimensions.correctness.meanC.toFixed(1)} |
| **Clarity** | ${s.dimensions.clarity.meanA.toFixed(1)} | ${s.dimensions.clarity.meanB.toFixed(1)} | ${s.dimensions.clarity['meanB+'].toFixed(1)} | ${s.dimensions.clarity.meanC.toFixed(1)} |
| **Answerability** | ${s.dimensions.answerability.meanA.toFixed(1)} | ${s.dimensions.answerability.meanB.toFixed(1)} | ${s.dimensions.answerability['meanB+'].toFixed(1)} | ${s.dimensions.answerability.meanC.toFixed(1)} |
| **Grounding** | ${s.dimensions.grounding.meanA.toFixed(1)} | ${s.dimensions.grounding.meanB.toFixed(1)} | ${s.dimensions.grounding['meanB+'].toFixed(1)} | ${s.dimensions.grounding.meanC.toFixed(1)} |
| **Ambiguity (100 = none)** | ${s.dimensions.ambiguity.meanA.toFixed(1)} | ${s.dimensions.ambiguity.meanB.toFixed(1)} | ${s.dimensions.ambiguity['meanB+'].toFixed(1)} | ${s.dimensions.ambiguity.meanC.toFixed(1)} |
| **Initial Pass Rate (rev-0)** | ${s.reliability.A.initialPassRatePct.toFixed(1)}% | ${s.reliability.B.initialPassRatePct.toFixed(1)}% | ${s.reliability['B+'].initialPassRatePct.toFixed(1)}% | ${s.reliability.C.initialPassRatePct.toFixed(1)}% |
| **Mean Score Gain (rev-final - rev-0)** | ${formatSigned(s.scoreGainStats.meanA, 1)} | ${formatSigned(s.scoreGainStats.meanB, 1)} | ${formatSigned(s.scoreGainStats['meanB+'], 1)} | ${formatSigned(s.scoreGainStats.meanC, 1)} |
| **Repaired to PASS (count)** | ${s.reliability.A.repairedToPass} | ${s.reliability.B.repairedToPass} | ${s.reliability['B+'].repairedToPass} | ${s.reliability.C.repairedToPass} |
| **Mean Repair Rounds Used** | ${s.repairRoundsStats.meanA.toFixed(2)} | ${s.repairRoundsStats.meanB.toFixed(2)} | ${s.repairRoundsStats['meanB+'].toFixed(2)} | ${s.repairRoundsStats.meanC.toFixed(2)} |

### Resource, Latency, Reliability & Failure Inclusion

| Metric | Arm A | Arm B | Arm B+ | Arm C |
| :--- | :---: | :---: | :---: | :---: |
| **Passed / Total Scheduled** | ${s.reliability.A.passed} / ${s.reliability.A.total} | ${s.reliability.B.passed} / ${s.reliability.B.total} | **${s.reliability['B+'].passed} / ${s.reliability['B+'].total}** | ${s.reliability.C.passed} / ${s.reliability.C.total} |
| **Failed / Timed-Out / Crashed / Incomplete** | ${s.reliability.A.failed} (${s.reliability.A.timedOut} TO, ${s.reliability.A.crashed} CR, ${s.reliability.A.incomplete} INC) | ${s.reliability.B.failed} (${s.reliability.B.timedOut} TO, ${s.reliability.B.crashed} CR, ${s.reliability.B.incomplete} INC) | ${s.reliability['B+'].failed} (${s.reliability['B+'].timedOut} TO, ${s.reliability['B+'].crashed} CR, ${s.reliability['B+'].incomplete} INC) | ${s.reliability.C.failed} (${s.reliability.C.timedOut} TO, ${s.reliability.C.crashed} CR, ${s.reliability.C.incomplete} INC) |
| **Average Cost / Job** | $${s.costStats.meanA.toFixed(4)} | $${s.costStats.meanB.toFixed(4)} | **$${s.costStats['meanB+'].toFixed(4)}** | $${s.costStats.meanC.toFixed(4)} |
| **Cost per Passing Exam** | ${getCostPerPass(s.costStats.meanA, s.passRate.A)} | ${getCostPerPass(s.costStats.meanB, s.passRate.B)} | **${getCostPerPass(s.costStats['meanB+'], s.passRate['B+'])}** | ${getCostPerPass(s.costStats.meanC, s.passRate.C)} |
| **Average Latency (s)** | ${s.latencyStats.meanA.toFixed(1)}s | ${s.latencyStats.meanB.toFixed(1)}s | ${s.latencyStats['meanB+'].toFixed(1)}s | ${s.latencyStats.meanC.toFixed(1)}s |
| **Total Tokens / Job** | ${Math.round(s.tokenStats.meanA).toLocaleString()} | ${Math.round(s.tokenStats.meanB).toLocaleString()} | ${Math.round(s.tokenStats['meanB+']).toLocaleString()} | ${Math.round(s.tokenStats.meanC).toLocaleString()} |
| **Model Calls / Job** | ${s.modelCallsStats.meanA.toFixed(1)} | ${s.modelCallsStats.meanB.toFixed(1)} | ${s.modelCallsStats['meanB+'].toFixed(1)} | ${s.modelCallsStats.meanC.toFixed(1)} |
| **Retries / Job** | ${s.retriesStats.meanA.toFixed(2)} | ${s.retriesStats.meanB.toFixed(2)} | ${s.retriesStats['meanB+'].toFixed(2)} | ${s.retriesStats.meanC.toFixed(2)} |
`;
    }
    return `
## ${heading} ($N = ${s.n}$ paired triads)

### Primary Outcomes & Paired Comparisons

| Metric | Arm A (Direct) | Arm B (Self-Review) | Arm C (Multi-Agent) | $\\Delta(C - A)$ [95% CI] | $\\Delta(C - B)$ [95% CI] | Effect / Significance |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Pass Rate (%)** | ${s.passRate.A.toFixed(1)}% | ${s.passRate.B.toFixed(1)}% | **${s.passRate.C.toFixed(1)}%** | **${formatSigned(s.passRate.deltaCA, 1, '%')}** | **${formatSigned(s.passRate.deltaCB, 1, '%')}** | McNemar $C-A$: $p=${s.mcnemar.CA.pValue.toFixed(4)}$ (${s.mcnemar.CA.method}); $C-B$: $p=${s.mcnemar.CB.pValue.toFixed(4)}$ |
| **Rubric Score (0-100)** | ${s.scoreStats.meanA.toFixed(1)} | ${s.scoreStats.meanB.toFixed(1)} | **${s.scoreStats.meanC.toFixed(1)}** | **${formatSigned(s.scoreStats.ca.meanDiff, 1)}** [${s.scoreStats.ca.ciStudent[0].toFixed(1)}, ${s.scoreStats.ca.ciStudent[1].toFixed(1)}] | **${formatSigned(s.scoreStats.cb.meanDiff, 1)}** [${s.scoreStats.cb.ciStudent[0].toFixed(1)}, ${s.scoreStats.cb.ciStudent[1].toFixed(1)}] | $d_z(C-A)=${s.scoreStats.ca.cohenD.toFixed(2)}$ (${getEffectLabel(s.scoreStats.ca.cohenD)}), $d_z(C-B)=${s.scoreStats.cb.cohenD.toFixed(2)}$ (${getEffectLabel(s.scoreStats.cb.cohenD)}) |

> **Seeded Bootstrap 95% CI (10,000 resamples, seed=20261118):**  
> - $\\Delta(C - A)$: [${s.scoreStats.ca.ciBoot[0].toFixed(1)}, ${s.scoreStats.ca.ciBoot[1].toFixed(1)}] pts  
> - $\\Delta(C - B)$: [${s.scoreStats.cb.ciBoot[0].toFixed(1)}, ${s.scoreStats.cb.ciBoot[1].toFixed(1)}] pts  

### Quality Dimensions (0-100) & Correction Effectiveness

| Dimension / Repair Metric | Arm A | Arm B | Arm C |
| :--- | :---: | :---: | :---: |
| **Correctness** | ${s.dimensions.correctness.meanA.toFixed(1)} | ${s.dimensions.correctness.meanB.toFixed(1)} | ${s.dimensions.correctness.meanC.toFixed(1)} |
| **Clarity** | ${s.dimensions.clarity.meanA.toFixed(1)} | ${s.dimensions.clarity.meanB.toFixed(1)} | ${s.dimensions.clarity.meanC.toFixed(1)} |
| **Answerability** | ${s.dimensions.answerability.meanA.toFixed(1)} | ${s.dimensions.answerability.meanB.toFixed(1)} | ${s.dimensions.answerability.meanC.toFixed(1)} |
| **Grounding** | ${s.dimensions.grounding.meanA.toFixed(1)} | ${s.dimensions.grounding.meanB.toFixed(1)} | ${s.dimensions.grounding.meanC.toFixed(1)} |
| **Ambiguity (100 = none)** | ${s.dimensions.ambiguity.meanA.toFixed(1)} | ${s.dimensions.ambiguity.meanB.toFixed(1)} | ${s.dimensions.ambiguity.meanC.toFixed(1)} |
| **Initial Pass Rate (rev-0)** | ${s.reliability.A.initialPassRatePct.toFixed(1)}% | ${s.reliability.B.initialPassRatePct.toFixed(1)}% | ${s.reliability.C.initialPassRatePct.toFixed(1)}% |
| **Mean Score Gain (rev-final - rev-0)** | ${formatSigned(s.scoreGainStats.meanA, 1)} | ${formatSigned(s.scoreGainStats.meanB, 1)} | ${formatSigned(s.scoreGainStats.meanC, 1)} |
| **Repaired to PASS (count)** | ${s.reliability.A.repairedToPass} | ${s.reliability.B.repairedToPass} | ${s.reliability.C.repairedToPass} |
| **Mean Repair Rounds Used** | ${s.repairRoundsStats.meanA.toFixed(2)} | ${s.repairRoundsStats.meanB.toFixed(2)} | ${s.repairRoundsStats.meanC.toFixed(2)} |

### Resource, Latency, Reliability & Failure Inclusion

| Metric | Arm A | Arm B | Arm C |
| :--- | :---: | :---: | :---: |
| **Passed / Total Scheduled** | ${s.reliability.A.passed} / ${s.reliability.A.total} | ${s.reliability.B.passed} / ${s.reliability.B.total} | ${s.reliability.C.passed} / ${s.reliability.C.total} |
| **Failed / Timed-Out / Crashed / Incomplete** | ${s.reliability.A.failed} (${s.reliability.A.timedOut} TO, ${s.reliability.A.crashed} CR, ${s.reliability.A.incomplete} INC) | ${s.reliability.B.failed} (${s.reliability.B.timedOut} TO, ${s.reliability.B.crashed} CR, ${s.reliability.B.incomplete} INC) | ${s.reliability.C.failed} (${s.reliability.C.timedOut} TO, ${s.reliability.C.crashed} CR, ${s.reliability.C.incomplete} INC) |
| **Average Cost / Job** | $${s.costStats.meanA.toFixed(4)} | $${s.costStats.meanB.toFixed(4)} | $${s.costStats.meanC.toFixed(4)} |
| **Cost per Passing Exam** | ${getCostPerPass(s.costStats.meanA, s.passRate.A)} | ${getCostPerPass(s.costStats.meanB, s.passRate.B)} | **${getCostPerPass(s.costStats.meanC, s.passRate.C)}** |
| **Average Latency (s)** | ${s.latencyStats.meanA.toFixed(1)}s | ${s.latencyStats.meanB.toFixed(1)}s | ${s.latencyStats.meanC.toFixed(1)}s |
| **Total Tokens / Job** | ${Math.round(s.tokenStats.meanA).toLocaleString()} | ${Math.round(s.tokenStats.meanB).toLocaleString()} | ${Math.round(s.tokenStats.meanC).toLocaleString()} |
| **Model Calls / Job** | ${s.modelCallsStats.meanA.toFixed(1)} | ${s.modelCallsStats.meanB.toFixed(1)} | ${s.modelCallsStats.meanC.toFixed(1)} |
| **Retries / Job** | ${s.retriesStats.meanA.toFixed(2)} | ${s.retriesStats.meanB.toFixed(2)} | ${s.retriesStats.meanC.toFixed(2)} |
`;
  };

  // Data-driven summary observations (never hardcoded claims)
  const observations = [];
  if (overall) {
    observations.push(
      `- **Pass Rate Comparison:** Arm C achieved ${overall.passRate.C.toFixed(1)}% vs Arm A ${overall.passRate.A.toFixed(1)}% (${formatSigned(overall.passRate.deltaCA, 1, '%')}, McNemar $p=${overall.mcnemar.CA.pValue.toFixed(4)}$) and Arm B ${overall.passRate.B.toFixed(1)}% (${formatSigned(overall.passRate.deltaCB, 1, '%')}, McNemar $p=${overall.mcnemar.CB.pValue.toFixed(4)}$).`
    );
    observations.push(
      `- **Rubric Score Comparison:** Arm C scored ${overall.scoreStats.meanC.toFixed(1)} vs Arm A ${overall.scoreStats.meanA.toFixed(1)} (${formatSigned(overall.scoreStats.ca.meanDiff, 1)} pts, $d_z=${overall.scoreStats.ca.cohenD.toFixed(2)}$) and Arm B ${overall.scoreStats.meanB.toFixed(1)} (${formatSigned(overall.scoreStats.cb.meanDiff, 1)} pts, $d_z=${overall.scoreStats.cb.cohenD.toFixed(2)}$).`
    );
    observations.push(
      `- **Self-Review vs Direct (B vs A):** Pass rate delta ${formatSigned(overall.passRate.deltaBA, 1, '%')}, score delta ${formatSigned(overall.scoreStats.ba.meanDiff, 1)} pts (McNemar $p=${overall.mcnemar.BA.pValue.toFixed(4)}$).`
    );
    observations.push(
      `- **Economic Efficiency (Cost per Passing Exam):** Arm A ${getCostPerPass(overall.costStats.meanA, overall.passRate.A)}, Arm B ${getCostPerPass(overall.costStats.meanB, overall.passRate.B)}${overall.hasBPlus ? `, Arm B+ ${getCostPerPass(overall.costStats['meanB+'], overall.passRate['B+'])}` : ''}, Arm C ${getCostPerPass(overall.costStats.meanC, overall.passRate.C)}.`
    );
  }

  const markdown = `# RQ2 Experimental Analysis: Comparative Evaluation (A vs B vs C)

**Dataset / Source File:** \`${filePath}\`  
**Sample Size:** $N = ${requests.length}$ paired triads (Reading: ${readingReqs.length}, Grammar: ${grammarReqs.length}).  
**Inclusion Policy:** All scheduled, failed, timed-out, crashed, budget-exceeded, and incomplete jobs are included in denominators and paired comparisons.
${renderStratumSection(overall, '1. Combined Results (Reading + Grammar)')}
${renderStratumSection(byDomain.reading, '2. Reading Comprehension Stratum')}
${renderStratumSection(byDomain.grammar, '3. Grammar Exercises Stratum')}

## 4. Observed Empirical Summary

${observations.join('\n')}
`;

  // Generate CSV tables
  const armCsvRows = ['stratum,arm,n,passed,failed,timed_out,crashed,incomplete,pass_rate_pct,mean_score,sd_score,mean_cost_usd,cost_per_pass_usd,mean_latency_s,mean_tokens,mean_model_calls,mean_retries,repaired_to_pass'];
  for (const s of [overall, byDomain.reading, byDomain.grammar].filter(Boolean)) {
    const stratumArms = s.hasBPlus ? ['A', 'B', 'B+', 'C'] : ['A', 'B', 'C'];
    for (const arm of stratumArms) {
      const rel = s.reliability[arm];
      const meanScore = s.scoreStats[`mean${arm}`];
      const sdScore = s.scoreStats[`sd${arm}`];
      const meanCost = s.costStats[`mean${arm}`];
      const cpp = rel.passRatePct > 0 ? (meanCost / (rel.passRatePct / 100)).toFixed(6) : 'Infinity';
      armCsvRows.push([
        s.label, arm, rel.total, rel.passed, rel.failed, rel.timedOut, rel.crashed, rel.incomplete,
        rel.passRatePct.toFixed(2), meanScore.toFixed(2), sdScore.toFixed(2),
        meanCost.toFixed(6), cpp, s.latencyStats[`mean${arm}`].toFixed(2),
        Math.round(s.tokenStats[`mean${arm}`]), s.modelCallsStats[`mean${arm}`].toFixed(2),
        s.retriesStats[`mean${arm}`].toFixed(2), rel.repairedToPass,
      ].join(','));
    }
  }

  const triadCsvRows = ['request_id,domain,status_A,verdict_A,score_A,cost_A,status_B,verdict_B,score_B,cost_B,status_C,verdict_C,score_C,cost_C,delta_C_minus_A,delta_C_minus_B'];
  for (const r of requests) {
    const a = r.arms.A, b = r.arms.B, c = r.arms.C;
    const sA = a.evaluation?.score ?? 0, sB = b.evaluation?.score ?? 0, sC = c.evaluation?.score ?? 0;
    triadCsvRows.push([
      r.requestId, r.domain,
      a.status, a.evaluation?.verdict || 'FAIL', sA, (a.generationStats?.costUsd ?? 0).toFixed(6),
      b.status, b.evaluation?.verdict || 'FAIL', sB, (b.generationStats?.costUsd ?? 0).toFixed(6),
      c.status, c.evaluation?.verdict || 'FAIL', sC, (c.generationStats?.costUsd ?? 0).toFixed(6),
      sC - sA, sC - sB,
    ].join(','));
  }

  const reportPath = join(runDir, 'analysis-report.md');
  const summaryJsonPath = join(runDir, 'analysis-summary.json');
  const armCsvPath = join(runDir, 'arm-summary.csv');
  const triadCsvPath = join(runDir, 'paired-triads.csv');

  writeFileSync(reportPath, markdown, 'utf8');
  writeFileSync(summaryJsonPath, JSON.stringify(summary, null, 2), 'utf8');
  writeFileSync(armCsvPath, armCsvRows.join('\n') + '\n', 'utf8');
  writeFileSync(triadCsvPath, triadCsvRows.join('\n') + '\n', 'utf8');

  return { summary, markdown, reportPath, summaryJsonPath, armCsvPath, triadCsvPath };
}

// CLI entrypoint
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  let filePath = args.find(a => a.startsWith('--file='))?.slice(7);
  const runId = args.find(a => a.startsWith('--run='))?.slice(6);

  if (!filePath && runId) {
    filePath = join(runsBaseDir, runId, 'paired-results.json');
  }

  if (!filePath) {
    if (existsSync(runsBaseDir)) {
      const runs = readdirSync(runsBaseDir)
        .filter(r => existsSync(join(runsBaseDir, r, 'paired-results.json')))
        .sort()
        .reverse();
      if (runs.length > 0) {
        filePath = join(runsBaseDir, runs[0], 'paired-results.json');
      }
    }
  }

  if (!filePath || !existsSync(filePath)) {
    console.error('Error: paired-results.json not found. Specify via --file=... or --run=...');
    process.exit(1);
  }

  const runDir = dirname(filePath);
  const out = analyzeRunDirectory(runDir, filePath);
  console.log(out.markdown);
  console.log(`Saved analysis artifacts:\n  - ${out.reportPath}\n  - ${out.summaryJsonPath}\n  - ${out.armCsvPath}\n  - ${out.triadCsvPath}`);
}
