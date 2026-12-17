// Checks one counted .NET run the way the Java runs were checked, then promotes it:
//   node benchmark/dotnet/promote.mjs P2N            check only, prints every finding
//   node benchmark/dotnet/promote.mjs P2N --promote  check, copy the workspace to benchmark/subject-dotnet, commit, tag dotnet-p2
// A run that fails any check is never promoted. This script never deletes: if the port removed files that still
// exist in benchmark/subject-dotnet, it lists them and stops before committing. Run from the repo root.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const [task, flag] = process.argv.slice(2);
const n = Number(/^P(\d)N$/.exec(task ?? '')?.[1]);
if (!n) { console.error('usage: promote.mjs P<n>N [--promote]'); process.exit(2); }
const base = `benchmark/dotnet/runs/graphify/${task}/1-a`;
const rec = JSON.parse(fs.readFileSync(`${base}.json`, 'utf8'));
const ws = rec.workspace, q = rec.quality ?? {};
const git = (args, cwd = '.') => {
  const r = spawnSync('git', args, { cwd, encoding: 'utf8', maxBuffer: 1 << 28 });
  if (r.status) throw new Error(`git ${args.join(' ')}: ${r.stderr}`);
  return r.stdout;
};

// Not part of the port: harness files, the arm's map, the spec and build output.
const SKIP_TOP = new Set(['.git', '.bench', '.claude', '.graphify', 'graphify-out', 'spec', 'CLAUDE.md', '.mcp.json', 'setup.sh', 'refresh.sh', 'plan.md']);
const BUILD_DIRS = new Set(['bin', 'obj', 'TestResults']);
/** Relative paths of the port's own files under `root`. */
function portFiles(root, rel = '', out = []) {
  for (const e of fs.readdirSync(path.join(root, rel), { withFileTypes: true })) {
    if ((!rel && SKIP_TOP.has(e.name)) || (e.isDirectory() && BUILD_DIRS.has(e.name))) continue;
    const p = rel ? `${rel}/${e.name}` : e.name;
    if (e.isDirectory()) portFiles(root, p, out); else out.push(p);
  }
  return out;
}

const meta = JSON.parse(fs.readFileSync(path.join(ws, '.bench/meta.json'), 'utf8'));
git(['add', '-A'], ws);
const changed = git(['diff', '--cached', '--name-only', '--no-renames', meta.base], ws).split('\n').filter(Boolean);
const files = portFiles(ws);
const shortcuts = files.filter(f => f.endsWith('.cs') && /\bSkip\s*=|SkippableFact|Assert\.Skip|NotImplementedException|LEARNER/.test(fs.readFileSync(path.join(ws, f), 'utf8')));
const specChanges = changed.filter(f => f.startsWith('spec/'));
const t = q.tests ?? {};

const checks = [
  ['run record valid (models, API errors, diff, plan leak)', rec.env.valid, rec.env.problems.join('; ')],
  ['not capped', !rec.env.capped, rec.env.capped],
  ['full plan captured', rec.env.plan_source === 'plan-file', rec.env.plan_source],
  ['acceptance and regression pass', q.acceptance === true && q.regression === true, `${q.acceptance}/${q.regression}`],
  ['tests ran, none failed or skipped', t.total > 0 && t.failed === 0 && t.skipped === 0, JSON.stringify(t)],
  ['architecture tests ran and are clean', t.arch_total > 0 && t.arch_failed === 0, `${t.arch_failed}/${t.arch_total} failed`],
  ['no skips, stubs or markers in the source', shortcuts.length === 0, shortcuts.join(', ')],
  ['non-empty diff', q.diff?.files > 0, `${q.diff?.files} files`],
  ['no change under spec/', specChanges.length === 0, specChanges.join(', ')],
  ['nothing outside the task scope', q.diff?.out_of_scope === 0, `${q.diff?.out_of_scope} files`],
];
let ok = true;
for (const [name, pass, info] of checks) { ok &&= pass; console.log(`${pass ? 'ok  ' : 'FAIL'} ${name}${info ? `  [${info}]` : ''}`); }
console.log(`cost api $${rec.cost.api_equiv_usd?.toFixed(2)} cli $${rec.cost.cli_usd?.toFixed(2)}; wall ${Math.round(rec.time.wall_s)}s; turns ${rec.time.turns}; peak ctx ${rec.context.peak}; diff ${q.diff?.files}f/${q.diff?.lines}l`);
if (!ok) process.exit(1);
if (flag !== '--promote') process.exit(0);

const dest = 'benchmark/subject-dotnet';
const stale = fs.existsSync(dest) ? portFiles(dest).filter(f => !files.includes(f)) : [];
if (stale.length) {
  console.log(`STOP: ${stale.length} files in ${dest} no longer exist in the port; decide on them first:\n  ${stale.join('\n  ')}`);
  process.exit(3);
}
for (const f of files) {
  const to = path.join(dest, f);
  fs.mkdirSync(path.dirname(to), { recursive: true });
  fs.copyFileSync(path.join(ws, f), to);
}
// -f: the repo .gitignore has out/ and build/, which would drop port folders on a case-insensitive disk.
git(['add', '-f', '--', dest]);
git(['add', '--', `benchmark/dotnet/runs/graphify/${task}`]);
git(['commit', '-q', '-m', `bench(dotnet): graphify-arm port of P${n} (dotnet-p${n})\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`]);
git(['tag', `dotnet-p${n}`]);
console.log(`promoted: dotnet-p${n} -> ${git(['rev-parse', '--short', 'HEAD']).trim()}, ${files.length} files`);
