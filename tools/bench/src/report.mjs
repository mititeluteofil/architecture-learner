// Aggregates run records into RESULTS.md and a self-contained HTML report.
import fs from 'node:fs';
import path from 'node:path';
import { BENCH, runDir } from './config.mjs';
import { readJson, median, iqr, quantile, sum, usd, fmt } from './util.mjs';

export function loadRuns(base = path.join(BENCH, 'runs')) {
  const out = [];
  const walk = d => {
    if (!fs.existsSync(d)) return;
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const p = path.join(d, e.name);
      if (e.isDirectory()) walk(p);
      else if (e.name.endsWith('.json')) {
        // Run folders also hold index.json (setup cost, no arm/task); only real run records count.
        const rec = readJson(p);
        if (rec?.arm && rec?.task) out.push(rec);
      }
    }
  };
  walk(base);
  return out;
}
export function loadOverhead(base = path.join(BENCH, 'overhead')) {
  const out = [];
  if (!fs.existsSync(base)) return out;
  for (const arm of fs.readdirSync(base)) for (const f of fs.readdirSync(path.join(base, arm))) out.push(readJson(path.join(base, arm, f)));
  return out;
}

const apiCost = r => r.cost?.api_equiv_usd;
const runCost = r => (apiCost(r) == null ? null : apiCost(r) - (r.overhead?.setup_usd ?? 0)); // setup is charged once, separately
const passed = r => r.quality?.acceptance === true && r.quality?.regression !== false;
const blindMean = r => { const b = r.quality?.blind ?? []; return b.length ? sum(b.flatMap(g => [g.correctness, g.fit, g.readability, g.scope])) / (b.length * 4) : null; };
const pct = x => (x == null ? 'n/a' : `${Math.round(x * 100)}%`);
const f1 = x => (x == null ? 'n/a' : x.toFixed(1));
const esc = s => String(s).replace(/[&<>]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' })[c]);

/** Cumulative cost per task sequence for one arm: setup once + refresh at epoch changes + per-task run cost. */
export function cumulative(arm, runs, overhead, tasks) {
  const mine = runs.filter(r => r.arm === arm);
  const setup = median(mine.map(r => r.overhead?.setup_usd).filter(x => x != null)) ?? 0;
  const epochOf = t => mine.find(r => r.task === t)?.env?.subject_epoch;
  const med = [], lo = [], hi = [];
  let m = setup, l = setup, h = setup, assumed = false, prev = null;
  tasks.forEach((t, i) => {
    const ep = epochOf(t);
    if (i > 0 && ep && prev && ep !== prev) {
      const o = overhead.find(x => x.arm === arm && x.from === prev && x.to === ep);
      const refresh = o ? o.refresh.usd : setup; if (!o) assumed = true;
      m += refresh; l += refresh; h += refresh;
    }
    prev = ep ?? prev;
    const costs = mine.filter(r => r.task === t && r.env?.valid !== false).map(runCost).filter(x => x != null);
    m += median(costs) ?? 0; l += quantile(costs, 0.25) ?? 0; h += quantile(costs, 0.75) ?? 0;
    med.push(m); lo.push(l); hi.push(h);
  });
  return { setup, med, lo, hi, assumed };
}

export function breakEven(arm, base) {
  const i = arm.med.findIndex((v, k) => v < base.med[k]);
  return i < 0 ? null : i + 1;
}

export function summarise(runs, overhead = []) {
  const valid = runs.filter(r => r.env?.valid !== false);
  const arms = [...new Set(runs.map(r => r.arm))].sort((a, b) => (a === 'baseline' ? -1 : b === 'baseline' ? 1 : a.localeCompare(b)));
  const tasks = [...new Set(valid.map(r => r.task))].sort();
  const perArm = arms.map(arm => {
    const rs = valid.filter(r => r.arm === arm);
    const costs = rs.map(apiCost).filter(x => x != null);
    const totalCost = sum(costs);
    const ok = rs.filter(passed).length;
    return {
      arm, runs: rs.length, invalid: runs.filter(r => r.arm === arm).length - rs.length,
      cost_med: median(costs), cost_iqr: iqr(costs), cost_total: totalCost,
      cost_per_success: ok ? totalCost / ok : null, pass: rs.length ? ok / rs.length : null,
      tokens_med: median(rs.map(r => sum(Object.values(r.tokens ?? {})))),
      peak_med: median(rs.map(r => r.context?.peak)), turns_med: median(rs.map(r => r.time?.turns)),
      wasted_med: median(rs.map(r => r.tools?.wasted_reads)), compactions: sum(rs.map(r => r.context?.compactions)),
      bytes_med: median(rs.map(r => sum(Object.values(r.tools?.bytes_returned ?? {})))),
      arch: median(rs.map(r => r.quality?.arch_violations)), mutation: median(rs.map(r => r.quality?.mutation)),
      lint: median(rs.map(r => r.quality?.lint)), diff_lines: median(rs.map(r => r.quality?.diff?.lines)),
      oos: median(rs.map(r => r.quality?.diff?.out_of_scope)), blind: median(rs.map(blindMean)),
      human_min: median(rs.map(r => r.time?.human_min)),
      buckets: Object.fromEntries(['index', 'navigation', 'editing', 'verification', 'context_carry', 'other'].map(b => [b, median(rs.map(r => r.cost?.by_bucket?.[b]))])),
      tools: aggregateCalls(rs),
    };
  });
  const cum = Object.fromEntries(arms.map(a => [a, cumulative(a, valid, overhead, tasks)]));
  const be = Object.fromEntries(arms.filter(a => a !== 'baseline' && cum.baseline).map(a => [a, breakEven(cum[a], cum.baseline)]));
  return { arms, tasks, perArm, cum, be, valid };
}
function aggregateCalls(rs) {
  const t = {};
  for (const r of rs) for (const [k, v] of Object.entries(r.tools?.calls ?? {})) t[k] = (t[k] ?? 0) + v;
  return t;
}

export function contextCurve(runs, arm) {
  const rs = runs.filter(r => r.arm === arm && r.context?.per_turn?.length);
  const n = Math.max(0, ...rs.map(r => r.context.per_turn.length));
  return Array.from({ length: n }, (_, i) => median(rs.map(r => r.context.per_turn[i]).filter(x => x != null)));
}

// ---------------------------------------------------------------- markdown
export function renderMarkdown(s, { hourlyRate = 0 } = {}) {
  const L = [];
  L.push('# Benchmark results', '', `Valid runs: ${s.valid.length}. Invalid runs (wrong model, capped) are excluded. Costs are API-equivalent at list prices.`, '');
  L.push('## Per arm (median over valid runs)', '',
    '| Arm | Runs (invalid) | Pass | Cost/run (IQR) | Cost/success | Tokens | Peak ctx | Turns | Wasted reads | Bytes read | Compactions |', '|---|---|---|---|---|---|---|---|---|---|---|');
  for (const a of s.perArm) L.push(`| ${a.arm} | ${a.runs} (${a.invalid}) | ${pct(a.pass)} | ${usd(a.cost_med)} (${usd(a.cost_iqr[0])}–${usd(a.cost_iqr[1])}) | ${usd(a.cost_per_success)} | ${fmt(a.tokens_med)} | ${fmt(a.peak_med)} | ${fmt(a.turns_med)} | ${fmt(a.wasted_med)} | ${fmt(a.bytes_med)} | ${a.compactions} |`);
  L.push('', '## Where the money goes (median $ per run)', '', '| Arm | index | navigation | editing | verification | context carry | other |', '|---|---|---|---|---|---|---|');
  for (const a of s.perArm) L.push(`| ${a.arm} | ${['index', 'navigation', 'editing', 'verification', 'context_carry', 'other'].map(b => usd(a.buckets[b])).join(' | ')} |`);
  L.push('', '## Quality', '', '| Arm | Arch violations | Mutation | Lint | Diff lines | Out of scope | Blind (1–5) |', '|---|---|---|---|---|---|---|');
  for (const a of s.perArm) L.push(`| ${a.arm} | ${fmt(a.arch)} | ${pct(a.mutation)} | ${fmt(a.lint)} | ${fmt(a.diff_lines)} | ${fmt(a.oos)} | ${f1(a.blind)} |`);
  L.push('', '## Cumulative cost over the task sequence', '', `Tasks in order: ${s.tasks.join(', ') || 'none'}. Setup charged once; refresh charged when the epoch changes.`, '',
    `| Arm | Setup | ${s.tasks.map((t, i) => `after ${i + 1}`).join(' | ')} | Break-even N |`, `|---|---|${s.tasks.map(() => '---').join('|')}|---|`);
  for (const a of s.arms) {
    const c = s.cum[a];
    L.push(`| ${a} | ${usd(c.setup)} | ${c.med.map(usd).join(' | ')} | ${a === 'baseline' ? '–' : s.be[a] ?? 'not reached'} |`);
  }
  if (s.arms.some(a => s.cum[a].assumed)) L.push('', '_Refresh cost assumed equal to setup where `bench overhead` was not run._');
  const base = s.perArm.find(a => a.arm === 'baseline');
  if (base) {
    L.push('', '## Profitability vs baseline (median per run)', '', '| Arm | Δ API cost | Δ human min | Net (at hourly rate) |', '|---|---|---|---|');
    for (const a of s.perArm.filter(x => x !== base)) {
      const dc = a.cost_med == null || base.cost_med == null ? null : base.cost_med - a.cost_med;
      const dh = a.human_min == null || base.human_min == null ? null : base.human_min - a.human_min;
      L.push(`| ${a.arm} | ${usd(dc)} saved | ${dh == null ? 'n/a' : f1(dh)} saved | ${dc == null ? 'n/a' : usd(dc + ((dh ?? 0) / 60) * hourlyRate)} |`);
    }
  }
  return L.join('\n') + '\n';
}

// ---------------------------------------------------------------- html
const COLORS = ['#4e79a7', '#e15759', '#59a14f', '#b07aa1', '#f28e2b', '#76b7b2'];

function lineChart(title, series, { xLabel, fmtY }) {
  const W = 560, H = 260, P = { l: 64, r: 12, t: 28, b: 28 };
  const all = series.flatMap(s => s.ys).filter(x => x != null);
  if (!all.length) return `<p><em>${esc(title)}: no data</em></p>`;
  const max = Math.max(...all) || 1, n = Math.max(...series.map(s => s.ys.length), 2);
  const X = i => P.l + ((W - P.l - P.r) * i) / (n - 1), Y = v => H - P.b - ((H - P.t - P.b) * v) / max;
  const lines = series.map((s, k) => {
    const pts = s.ys.map((v, i) => (v == null ? null : `${X(i).toFixed(1)},${Y(v).toFixed(1)}`)).filter(Boolean).join(' ');
    const band = s.lo && s.hi ? `<polygon fill="${COLORS[k % 6]}" opacity=".12" points="${s.hi.map((v, i) => `${X(i)},${Y(v)}`).join(' ')} ${s.lo.map((v, i) => `${X(i)},${Y(v)}`).reverse().join(' ')}"/>` : '';
    return `${band}<polyline fill="none" stroke="${COLORS[k % 6]}" stroke-width="2" points="${pts}"/>`;
  }).join('');
  const legend = series.map((s, k) => `<tspan fill="${COLORS[k % 6]}">■ ${esc(s.name)}  </tspan>`).join('');
  return `<svg viewBox="0 0 ${W} ${H}" width="${W}" role="img" aria-label="${esc(title)}"><text x="${P.l}" y="16" font-size="13" font-weight="600" fill="currentColor">${esc(title)}</text>
<line x1="${P.l}" y1="${H - P.b}" x2="${W - P.r}" y2="${H - P.b}" stroke="#888"/><line x1="${P.l}" y1="${P.t}" x2="${P.l}" y2="${H - P.b}" stroke="#888"/>
<text x="${P.l - 6}" y="${P.t + 4}" font-size="11" text-anchor="end" fill="currentColor">${fmtY(max)}</text><text x="${P.l - 6}" y="${H - P.b}" font-size="11" text-anchor="end" fill="currentColor">0</text>
<text x="${W - P.r}" y="${H - 8}" font-size="11" text-anchor="end" fill="currentColor">${esc(xLabel)}</text>${lines}<text x="${P.l + 6}" y="${P.t + 12}" font-size="12">${legend}</text></svg>`;
}

export function renderHtml(s, runs, { hourlyRate = 0, diffs = true } = {}) {
  const md = renderMarkdown(s, { hourlyRate });
  const sections = md.split('\n## ').slice(1).map(sec => {
    const [head, ...rest] = sec.split('\n\n');
    return `<h2>${esc(head)}</h2>${rest.map(b => (b.startsWith('|') ? tableToHtml(b) : `<p>${esc(b.replace(/[_`]/g, ''))}</p>`)).join('')}`;
  }).join('');
  const cumChart = lineChart('Cumulative API-equivalent cost', s.arms.map(a => ({ name: a, ys: s.cum[a].med, lo: s.cum[a].lo, hi: s.cum[a].hi })), { xLabel: 'tasks done', fmtY: usd });
  const ctxChart = lineChart('Context growth (median prompt size per turn)', s.arms.map(a => ({ name: a, ys: contextCurve(s.valid, a) })), { xLabel: 'turn', fmtY: fmt });
  const mix = s.perArm.map(a => {
    const total = sum(Object.values(a.tools)) || 1;
    return `<h3>${esc(a.arm)}</h3>` + Object.entries(a.tools).sort((x, y) => y[1] - x[1]).map(([t, n]) => `<div class="bar"><span>${esc(t)}</span><i style="width:${(n / total) * 300}px"></i>${n}</div>`).join('');
  }).join('');
  let side = '';
  if (diffs) {
    for (const t of s.tasks) {
      const cols = s.arms.map(arm => {
        const rs = s.valid.filter(r => r.arm === arm && r.task === t).sort((a, b) => (apiCost(a) ?? 0) - (apiCost(b) ?? 0));
        const r = rs[Math.floor((rs.length - 1) / 2)];
        if (!r) return `<div class="col"><h4>${esc(arm)}</h4><em>no run</em></div>`;
        const f = path.join(runDir(r.arm, r.task, r.rep, r.person), 'diff.patch');
        const d = fs.existsSync(f) ? fs.readFileSync(f, 'utf8').slice(0, 20000) : '(no diff)';
        return `<div class="col"><h4>${esc(arm)}</h4><p>${usd(apiCost(r))} · ${fmt(sum(Object.values(r.tokens)))} tok · pass ${r.quality?.acceptance} · arch ${r.quality?.arch_violations ?? 'n/a'} · blind ${f1(blindMean(r))}</p><pre>${esc(d)}</pre></div>`;
      }).join('');
      side += `<h3>${esc(t)}</h3><div class="cols">${cols}</div>`;
    }
  }
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Benchmark results</title>
<style>:root{color-scheme:light dark;font-family:system-ui,sans-serif}body{max-width:1200px;margin:2rem auto;padding:0 16px}table{border-collapse:collapse;margin:.5rem 0}td,th{border:1px solid #8886;padding:4px 8px;text-align:left;font-size:13px}
.cols{display:flex;gap:12px;overflow-x:auto}.col{flex:1;min-width:320px}pre{font-size:11px;max-height:420px;overflow:auto;background:#8881;padding:8px}.bar{display:flex;align-items:center;gap:6px;font-size:12px}.bar span{width:110px}.bar i{height:10px;background:#4e79a7;display:inline-block}svg{max-width:100%;height:auto}</style></head><body>
<h1>Benchmark results</h1>${sections}<h2>Curves</h2>${cumChart}${ctxChart}<h2>Tool-call mix</h2>${mix}<h2>Side by side</h2>${side}</body></html>`;
}

function tableToHtml(block) {
  const rows = block.split('\n').filter(l => l.startsWith('|') && !/^\|[-| ]+\|$/.test(l)).map(l => l.slice(1, -1).split('|').map(c => c.trim()));
  return `<table>${rows.map((r, i) => `<tr>${r.map(c => (i ? `<td>${esc(c)}</td>` : `<th>${esc(c)}</th>`)).join('')}</tr>`).join('')}</table>`;
}

export function writeReport({ hourlyRate = 0 } = {}) {
  const runs = loadRuns();
  const s = summarise(runs, loadOverhead());
  fs.writeFileSync(path.join(BENCH, 'RESULTS.md'), renderMarkdown(s, { hourlyRate }));
  fs.writeFileSync(path.join(BENCH, 'RESULTS.html'), renderHtml(s, runs, { hourlyRate }));
  return s;
}
