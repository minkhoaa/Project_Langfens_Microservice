#!/usr/bin/env node
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { fileURLToPath } from 'node:url';
import { columns } from './export-rq2-blind-pack.mjs';

const scales = columns.slice(2, 7);
const flagColumns = columns.slice(7, 11);
const supportedArms = ['A', 'B', 'B+', 'C'];
const read = file => readFileSync(file, 'utf8');
const mean = values => values.length ? values.reduce((sum, n) => sum + n, 0) / values.length : null;

function parseSheet(csv, mapping) {
  const records = [];
  csv = csv.replace(/^\uFEFF/, '');
  const cell = /(?:"((?:[^"]|"")*)"|([^",\r\n]*))(,|\r\n|\n|\r|$)/y;
  for (let offset = 0; offset < csv.length;) {
    const row = [];
    let match;
    do {
      cell.lastIndex = offset;
      match = cell.exec(csv);
      assert.ok(match, `Invalid CSV at character ${offset + 1}.`);
      row.push(match[1]?.replaceAll('""', '"') ?? match[2]);
      offset = cell.lastIndex;
    } while (match[3] === ',');
    if (row.length > 1 || row[0] !== '') records.push(row);
  }
  const header = records.shift();
  const legacyCols = [...columns.slice(0, 8), columns[11]];
  const isLegacyHeader = Array.isArray(header) && header.length === legacyCols.length
    && legacyCols.every((c, i) => header[i] === c);
  if (!isLegacyHeader) {
    assert.deepEqual(header, columns, 'Expected the blank rubric sheet header.');
  }
  const ratings = new Map();
  for (const rawRow of records) {
    const row = rawRow.length === 9 ? [...rawRow.slice(0, 8), '', '', '', rawRow[8]] : rawRow;
    const id = row[0].trim();
    assert.ok(row.length === columns.length && Object.hasOwn(mapping, id) && mapping[id].renderable && !ratings.has(id),
      `Invalid, unknown, unrenderable or duplicate row: ${id}`);
    const rated = Object.fromEntries(columns.slice(1).map((key, i) => [key, row[i + 1].trim()]));
    for (const metric of scales) {
      assert.match(rated[metric], /^(?:[1-5])?$/, `${id}: ${metric} must be blank or 1–5.`);
      rated[metric] = rated[metric] === '' ? null : Number(rated[metric]);
    }
    for (const flagCol of flagColumns) {
      const flag = rated[flagCol].toLowerCase();
      assert.match(flag, /^(?:yes|no)?$/, `${id}: ${flagCol} must be blank, yes or no.`);
      rated[flagCol] = flag === '' ? null : Number(flag === 'yes');
    }
    ratings.set(id, rated);
  }
  return ratings;
}

function summarize(ids, ratings) {
  const rows = ids.flatMap(id => ratings.has(id) ? [ratings.get(id)] : []);
  const valuesOf = key => rows.map(row => row[key]).filter(n => n !== null);
  const flags = valuesOf('ambiguity_flag');
  const fatalFlags = Object.fromEntries(flagColumns.slice(1).map(col => {
    const vals = valuesOf(col);
    return [col, { n: vals.length, flagged: vals.filter(Boolean).length, rate: mean(vals) }];
  }));
  return {
    answered: rows.filter(row => row.rater_answer !== '').length,
    metrics: Object.fromEntries(scales.map(key => {
      const values = valuesOf(key);
      return [key, { n: values.length, mean: mean(values) }];
    })),
    ambiguity: { n: flags.length, flagged: flags.filter(Boolean).length, rate: mean(flags) },
    fatalFlags,
  };
}

function compare(ids, a, b) {
  return Object.fromEntries([...scales, ...flagColumns, 'rater_answer'].map(key => {
    const paired = ids.map(id => [a.get(id)?.[key], b.get(id)?.[key]])
      .filter(pair => pair.every(value => value != null && value !== ''));
    const normalize = value => typeof value === 'string' ? value.toLowerCase().replace(/\s+/g, ' ') : value;
    const exact = mean(paired.map(([x, y]) => Number(normalize(x) === normalize(y))));
    if (key === 'rater_answer') return [key, { n: paired.length, exact }];
    const distance = (x, y) => (x - y) ** 2;
    const observed = mean(paired.map(([x, y]) => distance(x, y)));
    const expected = mean(paired.map(([x]) => mean(paired.map(([, y]) => distance(x, y)))));
    return [key, { n: paired.length, exact, kappa: expected ? 1 - observed / expected : null }];
  }));
}

export function scoreBlindPack({ sheet, sheet2, mapping: mappingFile, outDir = dirname(mappingFile) }) {
  const { version, runId, seed, mapping, arms: mappingArms } = JSON.parse(read(mappingFile));
  assert.equal(version, 1, 'Unsupported mapping version.');
  const entries = Object.entries(mapping);
  for (const [id, meta] of entries) {
    assert.ok(/^BLIND-Q-\d{4,}$/.test(id) && supportedArms.includes(meta.arm) && ['reading', 'grammar'].includes(meta.domain)
      && typeof meta.renderable === 'boolean', `Invalid mapping entry: ${id}`);
  }
  const presentArms = new Set(entries.map(([, m]) => m.arm));
  const arms = Array.isArray(mappingArms) && mappingArms.length > 0
    ? mappingArms
    : supportedArms.filter(a => presentArms.has(a));
  const first = parseSheet(read(sheet), mapping);
  const second = sheet2 ? parseSheet(read(sheet2), mapping) : null;
  const group = predicate => {
    const subset = entries.filter(([, meta]) => predicate(meta));
    const ids = subset.filter(([, m]) => m.renderable).map(([id]) => id);
    const unrenderable = {};
    for (const [, meta] of subset.filter(([, m]) => !m.renderable)) {
      const reason = meta.reason ?? 'unrenderable';
      unrenderable[reason] = (Object.hasOwn(unrenderable, reason) ? unrenderable[reason] : 0) + 1;
    }
    return { sampled: subset.length, renderable: ids.length, unrenderable,
      rater1: summarize(ids, first), ...(second && { rater2: summarize(ids, second), agreement: compare(ids, first, second) }) };
  };
  const domains = ['reading', 'grammar'];
  const report = { runId, seed, overall: group(() => true),
    byArm: Object.fromEntries(arms.map(arm => [arm, group(m => m.arm === arm)])),
    byDomain: Object.fromEntries(domains.map(domain => [domain, group(m => m.domain === domain)])),
    byDomainArm: Object.fromEntries(domains.map(domain => [domain, Object.fromEntries(arms.map(arm => [arm,
      group(m => m.domain === domain && m.arm === arm)]))])),
  };
  const strata = [['Overall', report.overall], ...Object.entries(report.byArm).map(([key, stats]) => [`Arm ${key}`, stats]),
    ...Object.entries(report.byDomain), ...domains.flatMap(domain => arms.map(arm => [`${domain} / ${arm}`, report.byDomainArm[domain][arm]]))];
  const fmt = x => x == null ? '—' : x.toFixed(3);
  const line = cells => `| ${cells.join(' | ')} |`;
  const headings = ['Stratum', 'Rater', 'Sampled', 'Renderable', 'Unrenderable', 'Answered', ...scales, 'Ambiguity'];
  const md = ['# RQ2 human blind evaluation — private results', '',
    'QGEval ratings are shown as mean (rated n). Ambiguity is flagged / rated. Blank ratings are not imputed; all sampled slots count toward coverage.', '',
    line(headings), line(headings.map(() => '---'))];
  for (const [name, stats] of strata) {
    for (const [i, rater] of [stats.rater1, stats.rater2].entries()) if (rater) {
      md.push(line([name, i + 1, stats.sampled, stats.renderable, stats.sampled - stats.renderable, rater.answered,
        ...scales.map(key => `${fmt(rater.metrics[key].mean)} (${rater.metrics[key].n})`), `${rater.ambiguity.flagged}/${rater.ambiguity.n}`]));
    }
  }
  if (second) {
    md.push('', '## Inter-rater agreement', '',
      'Matched, nonblank ratings only. Ratings use quadratic-weighted Cohen’s κ, flags use binary κ, and answers use case/space-normalized exact agreement (not semantic equivalence). Undefined statistics are shown as —.', '',
      line(['Stratum', 'Measure', 'Pairs', 'Exact agreement', 'κ']), line(Array(5).fill('---')));
    for (const [name, stats] of strata) for (const [key, { n, exact, kappa }] of Object.entries(stats.agreement)) {
      md.push(line([name, key, n, fmt(exact), fmt(kappa)]));
    }
  }
  mkdirSync(outDir, { recursive: true, mode: 0o700 });
  writeFileSync(join(outDir, 'blind-scores.json'), `${JSON.stringify(report, null, 2)}\n`, { mode: 0o600 });
  writeFileSync(join(outDir, 'blind-scores.md'), `${md.join('\n')}\n`, { mode: 0o600 });
  return report;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const { values } = parseArgs({ options: Object.fromEntries(['sheet', 'sheet2', 'mapping', 'out-dir'].map(name => [name, { type: 'string' }])) });
  assert.ok(values.sheet && values.mapping, 'Usage: --sheet=<filled.csv> --mapping=<blind-mapping.private.json> [--sheet2=<rater2.csv>] [--out-dir=<path>]');
  scoreBlindPack({ ...values, outDir: values['out-dir'] });
}
