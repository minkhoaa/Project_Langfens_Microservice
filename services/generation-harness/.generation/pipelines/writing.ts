export interface ChartDataSeries {
  name: string;
  unit?: string;
  values: number[];
}

export interface ChartDataSpec {
  chartType: 'bar' | 'line' | 'pie' | 'table';
  title: string;
  xLabels: string[];
  unit: string;
  series: ChartDataSeries[];
  isPercentageShare?: boolean;
}

export interface WritingModelAnswer {
  band: number;
  essayText: string;
}

export function verifyChartDataArithmetic(spec: ChartDataSpec): {
  status: 'PASS' | 'FAIL';
  checks: Array<{ code: string; ok: boolean; detail: string }>;
} {
  const checks: Array<{ code: string; ok: boolean; detail: string }> = [];
  const labelLen = Array.isArray(spec.xLabels) ? spec.xLabels.length : 0;
  checks.push({
    code: 'LABELS_NON_EMPTY',
    ok: labelLen > 0,
    detail: `xLabels count = ${labelLen}`,
  });

  const seriesAligned = Array.isArray(spec.series)
    && spec.series.length > 0
    && spec.series.every((s) => Array.isArray(s.values) && s.values.length === labelLen && s.values.every((v) => typeof v === 'number' && Number.isFinite(v)));
  checks.push({
    code: 'SERIES_ALIGNED_FINITE',
    ok: seriesAligned,
    detail: `series count = ${spec.series?.length ?? 0}`,
  });

  if (spec.isPercentageShare && seriesAligned) {
    if (spec.series.length === 1) {
      const sum = spec.series[0].values.reduce((a, b) => a + b, 0);
      const ok = Math.abs(sum - 100) <= 1.5;
      checks.push({
        code: 'PERCENTAGE_SUM_100',
        ok,
        detail: `Single-series percentage total = ${sum.toFixed(2)}% (expected ~100%)`,
      });
    } else {
      const colSums = spec.xLabels.map((_, col) => spec.series.reduce((s, row) => s + row.values[col], 0));
      const ok = colSums.every((sum) => Math.abs(sum - 100) <= 1.5);
      checks.push({
        code: 'PERCENTAGE_COLUMNS_SUM_100',
        ok,
        detail: `Column sums = [${colSums.map((c) => c.toFixed(1)).join(', ')}]`,
      });
    }
  }

  return {
    status: checks.every((c) => c.ok) ? 'PASS' : 'FAIL',
    checks,
  };
}

function lexicalSophistication(text: string): { words: number; ttr: number; avgWordLen: number; discourseMarkers: number } {
  const words = String(text || '')
    .toLowerCase()
    .replace(/[^a-z0-9'\s-]/g, ' ')
    .split(/\s+/)
    .filter(Boolean);
  const unique = new Set(words);
  const totalLen = words.reduce((s, w) => s + w.length, 0);
  const markers = (String(text || '').match(/\b(?:however|moreover|furthermore|consequently|nevertheless|conversely|in contrast|overall|specifically|notably)\b/gi) ?? []).length;
  return {
    words: words.length,
    ttr: words.length ? unique.size / words.length : 0,
    avgWordLen: words.length ? totalLen / words.length : 0,
    discourseMarkers: markers,
  };
}

export function verifyBandMonotonicity(
  taskType: 'TASK_1' | 'TASK_2',
  anchors: WritingModelAnswer[]
): {
  status: 'PASS' | 'FAIL';
  sortedBands: number[];
  metrics: Array<{ band: number; words: number; complexityIndex: number }>;
  diagnostics: string[];
} {
  const sorted = [...anchors].sort((a, b) => a.band - b.band);
  const minWords = taskType === 'TASK_1' ? 150 : 250;
  const diagnostics: string[] = [];
  const metrics = sorted.map((a) => {
    const lex = lexicalSophistication(a.essayText);
    const complexityIndex = Number((lex.avgWordLen * 10 + lex.ttr * 20 + lex.discourseMarkers * 1.5 + Math.min(lex.words, 320) / 40).toFixed(3));
    if (a.band >= 7 && lex.words < minWords) {
      diagnostics.push(`Band ${a.band} model answer has ${lex.words} words (< ${minWords} minimum for ${taskType}).`);
    }
    return { band: a.band, words: lex.words, complexityIndex };
  });

  if (metrics.length < 2) {
    diagnostics.push('At least 2 band anchor model answers are required to verify monotonicity.');
  }
  for (let i = 1; i < metrics.length; i++) {
    if (metrics[i].complexityIndex <= metrics[i - 1].complexityIndex) {
      diagnostics.push(
        `Non-monotonic complexity between Band ${metrics[i - 1].band} (${metrics[i - 1].complexityIndex}) and Band ${metrics[i].band} (${metrics[i].complexityIndex}).`
      );
    }
  }

  return {
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    sortedBands: metrics.map((m) => m.band),
    metrics,
    diagnostics,
  };
}

export function buildWritingImportPayload(input: {
  title: string;
  slug?: string;
  taskType: 'TASK_1' | 'TASK_2';
  level?: string;
  promptMd: string;
  chartDataSpec?: ChartDataSpec;
  modelAnswers: WritingModelAnswer[];
}) {
  const slug = input.slug || input.title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
  const chartCheck = input.chartDataSpec ? verifyChartDataArithmetic(input.chartDataSpec) : null;
  const bandCheck = verifyBandMonotonicity(input.taskType, input.modelAnswers);
  const overallStatus =
    (chartCheck && chartCheck.status !== 'PASS') || bandCheck.status !== 'PASS' ? 'FAIL' : 'PASS';

  return {
    domain: 'writing',
    importEndpoint: '/api/writing/admin/exams/import',
    payload: {
      title: input.title,
      slug,
      taskType: input.taskType,
      level: input.level || 'B2_C1',
      promptMd: input.promptMd,
      chartDataSpecJson: input.chartDataSpec ? JSON.stringify(input.chartDataSpec) : null,
      modelAnswers: input.modelAnswers,
    },
    verification: {
      overallStatus,
      chartArithmeticCheck: chartCheck,
      bandMonotonicityCheck: bandCheck,
    },
  };
}
