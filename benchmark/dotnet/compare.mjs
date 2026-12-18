// Per-project table: each counted .NET port (benchmark/dotnet/runs/graphify/P<n>N) next to the Java graphify run
// for the same project (benchmark/runs/graphify/B<n>). Prints markdown. Run from the repo root:
//   node benchmark/dotnet/compare.mjs
// Java test counts come from the surefire reports in the Java run's workspace, when it still exists.
import fs from 'node:fs';
import path from 'node:path';

const PROJECTS = [2, 3, 4, 5, 6];
const BUCKETS = ['navigation', 'editing', 'verification', 'context_carry', 'other'];
const read = f => (fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : null);
const usd = x => (x == null ? 'n/a' : `$${x.toFixed(2)}`);
const int = x => (x == null ? 'n/a' : Math.round(x).toLocaleString('en-US'));
const min = s => (s == null ? 'n/a' : `${Math.round(s / 60)}`);

function* walk(d) {
  for (const e of fs.existsSync(d) ? fs.readdirSync(d, { withFileTypes: true }) : []) {
    const p = path.join(d, e.name);
    if (e.isDirectory()) { if (e.name !== '.git' && e.name !== 'spec') yield* walk(p); } else yield p;
  }
}
function javaTests(ws) {
  if (!ws || !fs.existsSync(ws)) return null;
  const s = { total: 0, failed: 0, skipped: 0 };
  for (const f of walk(ws)) {
    if (!/[\\/](surefire|failsafe)-reports[\\/]TEST-.*\.xml$/.test(f)) continue;
    const tag = fs.readFileSync(f, 'utf8').match(/<testsuite\b[^>]*>/)?.[0] ?? '';
    const n = k => Number(tag.match(new RegExp(`\\b${k}="(\\d+)"`))?.[1] ?? 0);
    s.total += n('tests'); s.failed += n('failures') + n('errors'); s.skipped += n('skipped');
  }
  return s.total ? s : null;
}

const rows = PROJECTS.map(n => {
  const net = read(`benchmark/dotnet/runs/graphify/P${n}N/1-a.json`);
  const java = read(`benchmark/runs/graphify/B${n}/1-a.json`);
  return { n, net, java, javaTests: javaTests(java?.workspace) };
});

const L = [];
L.push('| Project | CLI cost .NET / Java | Harness cost .NET / Java | Minutes .NET / Java | Turns .NET / Java | Files / lines .NET | Files / lines Java | Tests .NET / Java | Peak context .NET / Java |',
  '|---|---|---|---|---|---|---|---|---|');
for (const { n, net, java, javaTests: jt } of rows) {
  const t = net?.quality?.tests;
  L.push(`| P${n} | ${usd(net?.cost?.cli_usd)} / ${usd(java?.cost?.cli_usd)} | ${usd(net?.cost?.api_equiv_usd)} / ${usd(java?.cost?.api_equiv_usd)} | ${min(net?.time?.wall_s)} / ${min(java?.time?.wall_s)} | ${int(net?.time?.turns)} / ${int(java?.time?.turns)} | ${int(net?.quality?.diff?.files)} / ${int(net?.quality?.diff?.lines)} | ${int(java?.quality?.diff?.files)} / ${int(java?.quality?.diff?.lines)} | ${t ? int(t.total) : 'n/a'} / ${jt ? int(jt.total) : 'n/a'} | ${int(net?.context?.peak)} / ${int(java?.context?.peak)} |`);
}
// Totals only over projects that have both runs, so a missing .NET run never looks like a saving.
const both = rows.filter(r => r.net && r.java);
const tot = (side, f) => both.reduce((a, r) => a + (f(r[side]) ?? 0), 0);
L.push(`| **Total (${both.map(r => `P${r.n}`).join(', ') || 'none'})** | ${usd(tot('net', r => r?.cost?.cli_usd))} / ${usd(tot('java', r => r?.cost?.cli_usd))} | ${usd(tot('net', r => r?.cost?.api_equiv_usd))} / ${usd(tot('java', r => r?.cost?.api_equiv_usd))} | ${min(tot('net', r => r?.time?.wall_s))} / ${min(tot('java', r => r?.time?.wall_s))} | ${int(tot('net', r => r?.time?.turns))} / ${int(tot('java', r => r?.time?.turns))} | | | | |`);

L.push('', '**Where the harness-priced money goes** ($ per run, .NET / Java):', '',
  `| Project | ${BUCKETS.map(b => b.replace('_', ' ')).join(' | ')} | plan phase | implement + fix |`,
  `|---|${BUCKETS.map(() => '---').join('|')}|---|---|`);
for (const { n, net, java } of rows) {
  const b = (r, k) => r?.cost?.by_bucket?.[k];
  const ph = r => (r ? (r.cost.by_phase.impl ?? 0) + (r.cost.by_phase.fix ?? 0) : null);
  L.push(`| P${n} | ${BUCKETS.map(k => `${usd(b(net, k))} / ${usd(b(java, k))}`).join(' | ')} | ${usd(net?.cost?.by_phase?.plan)} / ${usd(java?.cost?.by_phase?.plan)} | ${usd(ph(net))} / ${usd(ph(java))} |`);
}
L.push('', '**Run details (.NET):**', '', '| Project | Fix pass | Plan source | Architecture tests | Skipped | Context window (plan / impl) |', '|---|---|---|---|---|---|');
for (const { n, net } of rows) {
  if (!net) { L.push(`| P${n} | not run | | | | |`); continue; }
  const t = net.quality?.tests ?? {};
  const fix = fs.existsSync(`benchmark/dotnet/runs/graphify/P${n}N/1-a/fix.jsonl`);
  L.push(`| P${n} | ${fix ? 'yes' : 'no'} | ${net.env.plan_source} | ${t.arch_total - t.arch_failed}/${t.arch_total} pass | ${t.skipped} | ${int(net.env.phases?.plan?.context_window)} / ${int(net.env.phases?.impl?.context_window)} |`);
}
console.log(L.join('\n'));
