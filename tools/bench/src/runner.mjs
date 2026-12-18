// Workspaces, headless `claude -p` runs, ingest of hand-made sessions, and index-overhead measurement.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { ROOT, BENCH, WORK, loadTask, loadArm, loadModels, loadPricing, runDir, runFile } from './config.mjs';
import { phaseMetrics, combine, assistantMessages } from './metrics.mjs';
import { readJsonl, readJson, writeJson, sh, git } from './util.mjs';

const BASH = process.env.BENCH_BASH ?? 'bash';
const PHASES = ['plan', 'impl', 'fix'];
const ARM_OWN_FILES = new Set(['arm.yaml', 'CLAUDE.append.md', 'README.md']);
export const DEFAULT_IGNORE = ['.bench/**', '.claude/settings*.json', 'CLAUDE.md', '.mcp.json', 'target/**', '**/target/**', 'plan.md',
  '**/bin/**', '**/obj/**', '**/TestResults/**', '.vs/**'];
// Plan mode writes its plan file here (inside the workspace, wiped with it) instead of ~/.claude/plans, which outlives runs.
export const PLANS_DIR = '.bench/plans';

const q = p => `"${p}"`;
// Via stdin: GNU tar (Git Bash) reads "C:\..." as a remote host name.
const untar = (file, dir) => spawnSync('tar', ['-xf', '-'], { cwd: dir, input: fs.readFileSync(file), encoding: 'utf8' });

// ---------------------------------------------------------------- workspace
export function prepareWorkspace({ arm, taskId, rep = 1, person = 'a', dir }) {
  const task = loadTask(taskId);
  const armDef = loadArm(arm);
  const ws = dir ?? path.join(WORK, `${arm}__${taskId}__${rep}-${person}`);
  fs.rmSync(ws, { recursive: true, force: true });
  fs.mkdirSync(path.join(ws, '.bench'), { recursive: true });

  const epoch = task.meta.epoch ?? 'empty';
  if (epoch !== 'empty') {
    const tar = path.join(os.tmpdir(), `bench-${process.pid}-${Date.now()}.tar`);
    const subj = task.meta.subject_path ?? 'benchmark/subject';
    const r = git(`archive --format=tar -o ${q(tar)} ${epoch}:${subj}`, ROOT);
    if (r.code) throw new Error(`cannot extract epoch "${epoch}" (${subj}): ${r.out.trim()}\nHas the subject been built and tagged? See benchmark/GUIDE.md.`);
    const x = untar(tar, ws);
    fs.rmSync(tar, { force: true });
    if (x.status) throw new Error(`tar failed: ${x.stderr}`);
  }
  for (const spec of task.meta.include ?? []) { // "repo/path:dest/in/workspace", or "<git ref>@repo/path:dest" for a tagged tree
    const [src, dest = path.basename(spec)] = spec.split(':');
    const at = src.indexOf('@');
    if (at > 0) {
      const [ref, sub] = [src.slice(0, at), src.slice(at + 1)];
      const tar = path.join(os.tmpdir(), `bench-inc-${process.pid}-${Date.now()}.tar`);
      const r = git(`archive --format=tar -o ${q(tar)} ${ref}:${sub}`, ROOT);
      if (r.code) throw new Error(`cannot extract include "${spec}": ${r.out.trim()}`);
      fs.mkdirSync(path.join(ws, dest), { recursive: true });
      const x = untar(tar, path.join(ws, dest));
      fs.rmSync(tar, { force: true });
      if (x.status) throw new Error(`tar failed: ${x.stderr}`);
    } else fs.cpSync(path.join(ROOT, src), path.join(ws, dest), { recursive: true });
  }
  for (const p of task.meta.drop ?? []) fs.rmSync(path.join(ws, p), { recursive: true, force: true }); // e.g. a tagged tree's .trail/
  // Shared CLAUDE.md for every arm, plus the arm's own "your tool exists" lines.
  const shared = path.join(BENCH, task.meta.claude_md ?? 'shared/CLAUDE.md'); // per-stack override, relative to benchmark/
  let claudeMd = fs.existsSync(shared) ? fs.readFileSync(shared, 'utf8') : '';
  const append = path.join(armDef.dir, 'CLAUDE.append.md');
  if (fs.existsSync(append)) claudeMd += '\n' + fs.readFileSync(append, 'utf8');
  if (claudeMd) fs.writeFileSync(path.join(ws, 'CLAUDE.md'), claudeMd);
  if (armDef.exists) {
    for (const f of fs.readdirSync(armDef.dir)) {
      if (!ARM_OWN_FILES.has(f)) fs.cpSync(path.join(armDef.dir, f), path.join(ws, f), { recursive: true });
    }
  }
  git('init -q', ws);
  fs.appendFileSync(path.join(ws, '.git', 'info', 'exclude'), '.bench/\n');
  git('config user.email bench@local', ws); git('config user.name bench', ws); git('config core.autocrlf false', ws);
  git('add -A', ws);
  git('commit -q --allow-empty -m baseline', ws);
  const base = git('rev-parse HEAD', ws).out.trim();
  const meta = { arm, task: taskId, rep, person, base, epoch, ignore: [...DEFAULT_IGNORE, ...(armDef.meta.ignore ?? [])] };
  writeJson(path.join(ws, '.bench', 'meta.json'), meta);
  return { ws, meta, task, armDef };
}

/** Runs the arm's setup.sh / refresh.sh. Index tools that call an LLM write .bench/index-usage.json (see GUIDE). */
export function runIndexScript(ws, script, { models }) {
  const f = path.join(ws, script);
  if (!fs.existsSync(f)) return null;
  const usageFile = path.join(ws, '.bench', 'index-usage.json');
  fs.rmSync(usageFile, { force: true });
  const idx = models.index ?? {};
  const r = sh(`${BASH} ${script}`, { cwd: ws, env: { BENCH_INDEX_MODEL: idx.model ?? '', BENCH_INDEX_EFFORT: idx.effort ?? '', BENCH_WORKSPACE: ws } });
  if (r.code) throw new Error(`${script} failed (exit ${r.code}):\n${r.out.slice(-2000)}`);
  return { wall_s: r.ms / 1000, usage: fs.existsSync(usageFile) ? readJson(usageFile) : null };
}

// ---------------------------------------------------------------- one claude phase
/** A turn of the session itself. Subagent messages (parent_tool_use_id set) are priced, but do not use up the turn cap. */
export const isMainTurn = e => e.type === 'assistant' && !!e.message?.id && !e.parent_tool_use_id;

function killTree(child) {
  if (process.platform === 'win32') spawnSync('taskkill', ['/pid', String(child.pid), '/T', '/F']);
  else child.kill('SIGKILL');
}

export function runClaude({ ws, prompt, model, effort, mode, maxTurns, timeCapMin, outFile }) {
  const settings = path.join(ws, '.bench', 'settings.json');
  fs.mkdirSync(path.join(ws, PLANS_DIR), { recursive: true });
  // ~/.claude/plans holds plans of earlier runs (and of the person's own sessions): keep it out of reach.
  writeJson(settings, { model, plansDirectory: PLANS_DIR, permissions: { deny: ['Read(~/.claude/plans/**)', 'Edit(~/.claude/plans/**)'] } });
  const args = ['-p', '--output-format', 'stream-json', '--verbose', '--model', model, '--permission-mode', mode,
    '--setting-sources', 'project,local', '--settings', q(settings), '--strict-mcp-config', '--no-session-persistence'];
  if (effort) args.push('--effort', effort);
  if (fs.existsSync(path.join(ws, '.mcp.json'))) args.push('--mcp-config', q(path.join(ws, '.mcp.json')));
  return new Promise(resolve => {
    const out = fs.createWriteStream(outFile);
    const child = spawn('claude', args, { cwd: ws, shell: true, env: { ...process.env, CLAUDE_CODE_SUBAGENT_MODEL: model } });
    const seen = new Set();
    let buf = '', capped = false;
    const stop = why => { if (!capped) { capped = why; killTree(child); } };
    const timer = timeCapMin ? setTimeout(() => stop('time'), timeCapMin * 60_000) : null;
    child.stdout.on('data', d => {
      out.write(d);
      buf += d;
      const lines = buf.split('\n'); buf = lines.pop();
      for (const l of lines) {
        try {
          const e = JSON.parse(l);
          if (isMainTurn(e)) seen.add(e.message.id);
          if (maxTurns && seen.size > maxTurns) stop('turns');
        } catch { /* partial or non-JSON line */ }
      }
    });
    child.stderr.on('data', d => process.stderr.write(d));
    // A session that ends in an API error (usage limit, overload) did not do its work: stop the run there.
    child.on('close', code => { clearTimeout(timer); out.end(() => {
      if (!capped) {
        const res = [...readJsonl(fs.readFileSync(outFile, 'utf8'))].reverse().find(e => e.type === 'result');
        if (!res || res.is_error) capped = `error:${res?.api_error ?? res?.terminal_reason ?? 'no result'}`;
      }
      resolve({ code, capped });
    }); });
    child.stdin.end(prompt);
  });
}

// ---------------------------------------------------------------- metrics for a run directory
export function computeMetrics(dir, rec, { models, pricing }) {
  const phases = [];
  for (const ph of PHASES) {
    const f = path.join(dir, `${ph}.jsonl`);
    if (!fs.existsSync(f)) continue;
    const exp = models[ph === 'fix' ? 'impl' : ph]?.model;
    phases.push(phaseMetrics(fs.readFileSync(f, 'utf8'), { phase: ph, expectedModel: rec.human ? null : exp, pricing }));
  }
  const idxFile = path.join(dir, 'index.json');
  const index = fs.existsSync(idxFile) ? readJson(idxFile) : null;
  const c = combine(phases, index, pricing);
  // An empty diff means the agent produced nothing to grade (known once the run has been graded).
  const empty = rec.quality?.diff?.files === 0;
  rec.env = { ...rec.env, valid: c.valid && !(rec.env?.capped) && !empty, problems: [...c.problems, ...(empty ? ['empty diff: the run changed no files'] : [])] };
  // Per phase: the model, effort, context window and peak context actually used.
  const ph = { ...(rec.env?.phases ?? {}) };
  for (const p of phases) {
    const pinned = models[p.phase === 'fix' ? 'impl' : p.phase] ?? {};
    const main = p.models[0];
    ph[p.phase] = { model: ph[p.phase]?.model ?? pinned.model, effort: ph[p.phase]?.effort ?? pinned.effort,
      context_window: p.context_window[main] ?? (Math.max(0, ...Object.values(p.context_window)) || null), peak_context: p.context.peak };
  }
  rec.env.phases = ph;
  rec.tokens = c.tokens; rec.context = c.context; rec.tools = c.tools; rec.cost = c.cost;
  rec.time = { ...rec.time, wall_s: c.time.wall_s, turns: c.time.turns };
  rec.overhead = { setup_usd: c.cost.by_phase.index, setup_s: index?.wall_s ?? 0 };
  return rec;
}

const cliVersion = () => spawnSync('claude', ['--version'], { shell: true, encoding: 'utf8' }).stdout.trim();

// ---------------------------------------------------------------- bench run
export async function runOne({ arm, taskId, rep = 1, person = 'a', grade = true, log = console.log }) {
  const models = loadModels(), pricing = loadPricing();
  const { ws, meta, task } = prepareWorkspace({ arm, taskId, rep, person });
  const dir = runDir(arm, taskId, rep, person);
  fs.rmSync(dir, { recursive: true, force: true });
  fs.mkdirSync(dir, { recursive: true });
  log(`workspace: ${ws}`);

  const index = runIndexScript(ws, 'setup.sh', { models });
  if (index) { writeJson(path.join(dir, 'index.json'), index); git('add -A', ws); git('commit -q -m index --allow-empty', ws); }
  const phasesWanted = String(task.meta.phases ?? 'plan,impl').split(',').map(s => s.trim());
  const caps = { plan: task.meta.max_turns_plan ?? models.plan.max_turns, impl: task.meta.max_turns_impl ?? models.impl.max_turns };
  const rec = { arm, task: taskId, rep, person, workspace: ws, env: { cli: cliVersion(), subject_epoch: meta.epoch, valid: true, capped: null,
    phases: { plan: { model: models.plan.model, effort: models.plan.effort }, impl: { model: models.impl.model, effort: models.impl.effort } } },
    time: { human_min: null } };

  let plan = '';
  if (phasesWanted.includes('plan')) {
    log('phase plan…');
    const out = path.join(dir, 'plan.jsonl');
    const r = await runClaude({ ws, outFile: out, model: models.plan.model, effort: models.plan.effort, mode: 'plan', maxTurns: caps.plan, timeCapMin: task.meta.time_cap_min,
      prompt: `${task.prompt}\n\nYou are in the PLAN phase. Do not edit files. Investigate the code, then reply with the complete answer or implementation plan (files to change, steps, tests to run).` });
    if (r.capped) rec.env.capped = `plan:${r.capped}`;
    const result = [...readJsonl(fs.readFileSync(out, 'utf8'))].reverse().find(e => e.type === 'result');
    const answer = result?.result ?? '';
    // The plan file is the complete plan; the final answer is often only a summary of it. Save both, hand the
    // implementer the file, then delete it so the impl session cannot go looking for it.
    const pd = path.join(ws, PLANS_DIR);
    const files = fs.existsSync(pd) ? fs.readdirSync(pd).filter(f => f.endsWith('.md')).map(f => path.join(pd, f)) : [];
    const newest = files.sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0];
    plan = newest ? fs.readFileSync(newest, 'utf8') : answer;
    rec.env.plan_source = newest ? 'plan-file' : 'final-answer';
    fs.writeFileSync(path.join(dir, 'plan.md'), plan);
    fs.writeFileSync(path.join(dir, 'plan-answer.md'), answer);
    fs.rmSync(pd, { recursive: true, force: true });
  }
  const verify = task.meta.verify_cmd;
  if (phasesWanted.includes('impl') && !rec.env.capped) {
    log('phase impl…');
    const r = await runClaude({ ws, outFile: path.join(dir, 'impl.jsonl'), model: models.impl.model, effort: models.impl.effort, mode: models.impl.permission_mode ?? 'bypassPermissions',
      maxTurns: caps.impl, timeCapMin: task.meta.time_cap_min,
      prompt: `${task.prompt}\n\nApply this plan:\n\n${plan}\n\n${verify ? `When done, run: ${verify}` : ''}` });
    if (r.capped) rec.env.capped = `impl:${r.capped}`;
    if (verify && !rec.env.capped) {
      const v = sh(verify, { cwd: ws });
      if (v.code) {
        log('visible tests failed → one fix pass…');
        const f = await runClaude({ ws, outFile: path.join(dir, 'fix.jsonl'), model: models.impl.model, effort: models.impl.effort, mode: models.impl.permission_mode ?? 'bypassPermissions',
          maxTurns: caps.impl, timeCapMin: task.meta.time_cap_min,
          prompt: `The visible tests fail after your change. Fix them in one pass. Command: ${verify}\n\nOutput (tail):\n${v.out.slice(-6000)}` });
        if (f.capped) rec.env.capped = `fix:${f.capped}`;
      }
    }
  }
  computeMetrics(dir, rec, { models, pricing });
  writeJson(runFile(arm, taskId, rep, person), rec);
  // A capped run did not finish its work: grading the half-done (or untouched) workspace would report a meaningless pass.
  if (grade && !rec.env.capped) { const { gradeRun } = await import('./grade.mjs'); await gradeRun(runFile(arm, taskId, rep, person), { log }); }
  else if (rec.env.capped) log(`not graded: run capped (${rec.env.capped})`);
  log(`done: ${runFile(arm, taskId, rep, person)}`);
}

// ---------------------------------------------------------------- bench ingest (hand-made runs)
export async function ingest({ arm, taskId, rep = 1, person = 'a', plan, impl, fix, workspace, humanMin, grade = true, log = console.log }) {
  const models = loadModels(), pricing = loadPricing();
  const dir = runDir(arm, taskId, rep, person);
  fs.rmSync(dir, { recursive: true, force: true });
  fs.mkdirSync(dir, { recursive: true });
  for (const [name, f] of Object.entries({ plan, impl, fix })) if (f) fs.copyFileSync(f, path.join(dir, `${name}.jsonl`));
  const human = !plan && !impl && !fix; // no transcript at all: a person wrote it by hand
  const rec = { arm, task: taskId, rep, person, workspace: workspace ?? null, human, manual: true, env: { cli: cliVersion(), valid: true, subject_epoch: null,
    phases: { plan: { model: models.plan.model, effort: models.plan.effort }, impl: { model: models.impl.model, effort: models.impl.effort } } },
    time: { human_min: humanMin ?? null } };
  if (workspace) {
    const m = path.join(workspace, '.bench', 'meta.json');
    if (fs.existsSync(m)) rec.env.subject_epoch = readJson(m).epoch;
  }
  computeMetrics(dir, rec, { models, pricing });
  writeJson(runFile(arm, taskId, rep, person), rec);
  if (grade && workspace) { const { gradeRun } = await import('./grade.mjs'); await gradeRun(runFile(arm, taskId, rep, person), { log }); }
  log(`ingested: ${runFile(arm, taskId, rep, person)}${rec.env.valid ? '' : '  (INVALID: ' + rec.env.problems.join('; ') + ')'}`);
}

// ---------------------------------------------------------------- bench overhead
/** Measures setup (at `from` epoch) and refresh (after moving the code to `to` epoch) for one arm. */
export function measureOverhead({ arm, from, to, log = console.log }) {
  const models = loadModels(), pricing = loadPricing();
  const probe = fs.readdirSync(path.join(BENCH, 'tasks')).filter(d => !d.startsWith('_')).map(id => loadTask(id));
  const t0 = probe.find(t => t.meta.epoch === from) ?? probe[0];
  if (!t0) throw new Error('no tasks defined yet');
  const { ws, task } = prepareWorkspace({ arm, taskId: t0.id, rep: 0, person: 'overhead' });
  // Re-point the workspace at `from` and then `to`.
  const sub = task.meta.subject_path ?? 'benchmark/subject';
  const checkout = ref => {
    const tar = path.join(os.tmpdir(), `bench-oh-${Date.now()}.tar`);
    const r = git(`archive --format=tar -o ${q(tar)} ${ref}:${sub}`, ROOT);
    if (r.code) throw new Error(`cannot extract ${ref}: ${r.out}`);
    const x = untar(tar, ws); fs.rmSync(tar, { force: true });
    if (x.status) throw new Error(`tar failed: ${x.stderr}`);
    git('add -A', ws); git(`commit -q --allow-empty -m ${ref}`, ws);
  };
  checkout(from);
  const setup = runIndexScript(ws, 'setup.sh', { models });
  checkout(to);
  const refresh = runIndexScript(ws, 'refresh.sh', { models });
  const price = r => {
    if (!r?.usage) return 0;
    return combine([], r, pricing).cost.by_phase.index;
  };
  const rec = { arm, from, to, setup: { usd: price(setup), wall_s: setup?.wall_s ?? 0 }, refresh: { usd: price(refresh), wall_s: refresh?.wall_s ?? 0 } };
  writeJson(path.join(BENCH, 'overhead', arm, `${from}__${to}.json`), rec);
  log(JSON.stringify(rec));
  return rec;
}

export { assistantMessages };
