// Grades a finished run: hidden tests, regression, ArchUnit, PIT, lint, diff stats. Needs the run's workspace.
import fs from 'node:fs';
import path from 'node:path';
import { BENCH, loadTask } from './config.mjs';
import { readJson, writeJson, sh, git, matchesAny } from './util.mjs';

export function* walk(dir) {
  if (!fs.existsSync(dir)) return;
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) yield* walk(p); else yield p;
  }
}

/** Surefire XML → failures+errors in suites whose name contains "Arch" (ArchUnit rule classes). */
export function archViolations(ws) {
  let n = 0;
  for (const f of walk(ws)) {
    if (!/TEST-.*Arch.*\.xml$/.test(f) || !f.includes('surefire-reports')) continue;
    const m = fs.readFileSync(f, 'utf8').match(/<testsuite\b[^>]*>/);
    if (!m) continue;
    n += Number(m[0].match(/\bfailures="(\d+)"/)?.[1] ?? 0) + Number(m[0].match(/\berrors="(\d+)"/)?.[1] ?? 0);
  }
  return n;
}

/**
 * VSTest .trx files written since `since` → test counts, plus the same for architecture test classes.
 * Returns null when the stack writes no .trx (Java), so an absent report is never read as "0 violations".
 */
export function trxSummary(ws, since = 0) {
  const files = [...walk(ws)].filter(f => f.endsWith('.trx') && fs.statSync(f).mtimeMs >= since);
  if (!files.length) return null;
  const s = { total: 0, passed: 0, failed: 0, skipped: 0, arch_total: 0, arch_failed: 0 };
  for (const f of files) {
    for (const [tag] of fs.readFileSync(f, 'utf8').matchAll(/<UnitTestResult\b[^>]*>/g)) {
      const outcome = tag.match(/\boutcome="([^"]+)"/)?.[1] ?? 'Failed';
      const arch = /Arch/.test(tag.match(/\btestName="([^"]*)"/)?.[1] ?? '');
      const k = outcome === 'Passed' ? 'passed' : outcome === 'NotExecuted' ? 'skipped' : 'failed';
      s.total++; s[k]++;
      if (arch) { s.arch_total++; if (k !== 'passed') s.arch_failed++; }
    }
  }
  return s;
}

/** A build run that changed nothing did no work, however green its tests are. Safe to call again after a re-grade. */
export function applyDiffValidity(rec, dir) {
  const MSG = 'empty diff: the implement phase changed no files';
  const problems = (rec.env?.problems ?? []).filter(p => p !== MSG);
  const ranImpl = fs.existsSync(path.join(dir, 'impl.jsonl'));
  if (ranImpl && rec.quality?.diff?.files === 0) { problems.push(MSG); rec.env.valid = false; }
  rec.env = { ...rec.env, problems };
}

/** PIT mutations.xml → killed / total, restricted to classes of the changed files. */
export function mutationScore(ws, changedFiles) {
  const classes = new Set(changedFiles.filter(f => f.endsWith('.java')).map(f => path.basename(f, '.java')));
  let killed = 0, total = 0;
  for (const f of walk(ws)) {
    if (path.basename(f) !== 'mutations.xml') continue;
    for (const m of fs.readFileSync(f, 'utf8').matchAll(/<mutation\b[^>]*status='(\w+)'[^>]*>[\s\S]*?<mutatedClass>([^<]+)<\/mutatedClass>/g)) {
      const simple = m[2].split('.').pop().split('$')[0];
      if (!classes.has(simple)) continue;
      total++; if (m[1] === 'KILLED') killed++;
    }
  }
  return total ? killed / total : null;
}

export function diffStats(ws, meta) {
  git('add -A', ws);
  const raw = git('diff --cached --numstat -M ' + meta.base, ws).out.trim().split('\n').filter(Boolean);
  const files = [];
  let lines = 0;
  for (const l of raw) {
    const [a, d, ...rest] = l.split('\t');
    const file = rest.join('\t').replace(/.*=> /, '').replace(/[{}]/g, '');
    if (matchesAny(file, meta.ignore ?? [])) continue;
    files.push(file); lines += (Number(a) || 0) + (Number(d) || 0);
  }
  return { files, lines };
}

export async function gradeRun(recFile, { log = console.log } = {}) {
  const rec = readJson(recFile);
  const dir = recFile.replace(/\.json$/, '');
  const task = loadTask(rec.task);
  const ws = rec.workspace;
  if (!ws || !fs.existsSync(ws)) throw new Error(`workspace gone for ${recFile}; grade needs it (re-run, or grade before cleaning)`);
  const meta = readJson(path.join(ws, '.bench', 'meta.json'));
  const g = task.meta.grade ?? {};
  const q = { acceptance: null, regression: null, arch_violations: null, mutation: null, lint: null, diff: null, blind: rec.quality?.blind ?? [] };

  // Diff first: hidden tests must not show up in it.
  const stats = diffStats(ws, meta);
  const scope = task.meta.scope ?? [];
  q.diff = { files: stats.files.length, lines: stats.lines, out_of_scope: scope.length ? stats.files.filter(f => !matchesAny(f, scope)).length : 0 };
  fs.writeFileSync(path.join(dir, 'diff.patch'), git(`diff --cached -M ${meta.base} -- . ${meta.ignore.map(i => `":(exclude,glob)${i}"`).join(' ')}`, ws).out);

  // Answer-only tasks (locate/explain): acceptance = required facts present in the plan-phase answer.
  const must = task.meta.answer_must_contain;
  if (must?.length) {
    const ans = ['plan.md', 'plan-reply.md'].map(f => path.join(dir, f)).filter(f => fs.existsSync(f)).map(f => fs.readFileSync(f, 'utf8')).join('\n').toLowerCase();
    q.acceptance = must.every(s => ans.includes(String(s).toLowerCase()));
  }
  const hidden = path.join(task.dir, 'hidden');
  if (fs.existsSync(hidden) && !must?.length) fs.cpSync(hidden, ws, { recursive: true });
  if (g.acceptance && !must?.length) { const r = sh(g.acceptance, { cwd: ws }); q.acceptance = r.code === 0; fs.writeFileSync(path.join(dir, 'grade-acceptance.log'), r.out); }
  if (g.regression) {
    const since = Date.now();
    const r = sh(g.regression, { cwd: ws }); q.regression = r.code === 0; fs.writeFileSync(path.join(dir, 'grade-regression.log'), r.out);
    const trx = trxSummary(ws, since);
    if (trx) { q.tests = trx; q.arch_violations = trx.arch_total ? trx.arch_failed : null; }
    else q.arch_violations = archViolations(ws);
  }
  if (g.mutation) { sh(g.mutation, { cwd: ws }); q.mutation = mutationScore(ws, stats.files); }
  if (g.lint) { const r = sh(g.lint, { cwd: ws }); q.lint = (r.out.match(/\[WARNING\].*\.java/g) ?? []).length; fs.writeFileSync(path.join(dir, 'grade-lint.log'), r.out); }

  rec.quality = q;
  applyDiffValidity(rec, dir);
  writeJson(recFile, rec);
  log(`graded ${path.relative(BENCH, recFile)}: acceptance=${q.acceptance} regression=${q.regression} arch=${q.arch_violations} diff=${q.diff.files}f/${q.diff.lines}l`);
  return q;
}
