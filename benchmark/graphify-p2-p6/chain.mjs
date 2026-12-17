// Chain B2..B6 with the graphify arm. After each passing run, snapshot the workspace as benchmark/subject
// in a local commit (temporary index, branch and working tree untouched) and tag it subject-p<N>.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const REPO = 'D:/ai-tasks/prezentare ai cache improvement/architecture-learner';
const SCRATCH = 'C:/Users/mtoma/AppData/Local/Temp/claude/s/398296824297/scratchpad';
const ARM = 'graphify', REP = 1, PERSON = 'a';
const tasks = (process.argv[2] ?? 'B2,B3,B4,B5,B6').split(',');
const SKIP = new Set(['.git', '.bench', 'graphify-out', 'target', 'spec', 'projects', 'CLAUDE.md', '.mcp.json', 'setup.sh', 'refresh.sh', 'plan.md']);

const run = (cmd, args, opts = {}) => spawnSync(cmd, args, { cwd: REPO, encoding: 'utf8', stdio: opts.inherit ? 'inherit' : 'pipe', ...opts });
const log = m => console.log(`[chain ${new Date().toISOString()}] ${m}`);

function snapshot(n, ws) {
  const snap = path.join(SCRATCH, `snap-p${n}`);
  fs.rmSync(snap, { recursive: true, force: true });
  const dest = path.join(snap, 'benchmark', 'subject');
  fs.mkdirSync(dest, { recursive: true });
  for (const e of fs.readdirSync(ws)) {
    if (SKIP.has(e)) continue;
    fs.cpSync(path.join(ws, e), path.join(dest, e), { recursive: true, filter: s => !/[\\/](target|\.git)([\\/]|$)/.test(s) });
  }
  const idx = path.join(SCRATCH, `idx-p${n}`);
  fs.rmSync(idx, { force: true });
  const env = { ...process.env, GIT_INDEX_FILE: idx };
  const g = (args, o = {}) => { const r = spawnSync('git', args, { cwd: REPO, encoding: 'utf8', env, ...o }); if (r.status) throw new Error(`git ${args.join(' ')}: ${r.stderr}`); return r.stdout.trim(); };
  g(['read-tree', 'HEAD']);
  g(['--work-tree', snap, 'add', '-A', 'benchmark/subject']);
  const tree = g(['write-tree']);
  const commit = g(['commit-tree', tree, '-p', 'HEAD', '-m', `bench: graphify-arm build of P${n} (subject-p${n}), not on any branch\n\nCo-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`]);
  g(['tag', '-f', `subject-p${n}`, commit]);
  const files = g(['ls-tree', '-r', '--name-only', commit, 'benchmark/subject']).split('\n').length;
  log(`tagged subject-p${n} -> ${commit.slice(0, 10)} (${files} files under benchmark/subject)`);
}

for (const t of tasks) {
  const n = Number(t.slice(1));
  log(`=== ${t} (P${n}) start`);
  const r = run('node', ['tools/bench/bench.mjs', 'run', '--arm', ARM, '--task', t, '--rep', String(REP), '--person', PERSON], { inherit: true });
  const recFile = path.join(REPO, 'benchmark', 'runs', ARM, t, `${REP}-${PERSON}.json`);
  if (r.status || !fs.existsSync(recFile)) { log(`${t}: bench run failed (exit ${r.status}); stopping`); process.exit(2); }
  const rec = JSON.parse(fs.readFileSync(recFile, 'utf8'));
  const q = rec.quality ?? {};
  log(`${t}: valid=${rec.env.valid} capped=${rec.env.capped} acceptance=${q.acceptance} regression=${q.regression} cost=$${rec.cost?.api_equiv_usd?.toFixed(2)} turns=${rec.time?.turns} wall=${Math.round(rec.time?.wall_s)}s`);
  // Guard against vacuous passes: an API error (usage limit, outage) or an empty diff means the agent did no work.
  const runDirPath = recFile.replace(/\.json$/, '');
  const apiErrors = ['plan', 'impl', 'fix'].flatMap(ph => {
    const f = path.join(runDirPath, `${ph}.jsonl`);
    if (!fs.existsSync(f)) return [];
    const res = fs.readFileSync(f, 'utf8').split('\n').map(l => { try { return JSON.parse(l); } catch { return null; } }).filter(e => e?.type === 'result').pop();
    return res?.is_error ? [`${ph}: ${String(res.result).slice(0, 120)}`] : [];
  });
  if (apiErrors.length || !(q.diff?.files > 0)) { log(`${t}: INVALID run (api errors: ${JSON.stringify(apiErrors)}; diff files: ${q.diff?.files}); not tagging, stopping`); process.exit(4); }
  if (!(q.acceptance && q.regression)) { log(`${t} did not pass; not tagging subject-p${n}, stopping the chain`); process.exit(3); }
  snapshot(n, rec.workspace);
}
log('chain complete');
