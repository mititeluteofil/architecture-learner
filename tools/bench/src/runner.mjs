// Workspaces, headless `claude -p` runs, ingest of hand-made sessions, and index-overhead measurement.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { ROOT, BENCH, WORK, loadTask, loadArm, loadModels, loadPricing, runDir, runFile } from './config.mjs';
import { phaseMetrics, combine, assistantMessages } from './metrics.mjs';
import { diffStats, applyDiffValidity } from './grade.mjs';
import { readJsonl, readJson, writeJson, sh, git } from './util.mjs';

const BASH = process.env.BENCH_BASH ?? 'bash';
const PHASES = ['plan', 'impl', 'fix'];
const ARM_OWN_FILES = new Set(['arm.yaml', 'CLAUDE.append.md', 'README.md']);
export const DEFAULT_IGNORE = ['.bench/**', '.claude/settings*.json', 'CLAUDE.md', '.mcp.json', 'target/**', '**/target/**', 'plan.md'];

const q = p => `"${p}"`;

// ---------------------------------------------------------------- workspace
export function prepareWorkspace({ arm, taskId, rep = 1, person = 'a', dir }) {
  const task = loadTask(taskId);
  const armDef = loadArm(arm);
  const ws = dir ?? path.join(WORK, `${arm}__${taskId}__${rep}-${person}`);
  fs.rmSync(ws, { recursive: true, force: true });
  fs.mkdirSync(path.join(ws, '.bench'), { recursive: true });

  const epoch = task.meta.epoch ?? 'empty';
  if (epoch !== 'empty') {
    // The archive lives inside the workspace and is extracted with relative paths from there: GNU tar
    // (Git for Windows) reads an absolute "C:\..." argument as a remote host ("C:" = host).
    const tarName = '.bench/epoch.tar';
    const subj = task.meta.subject_path ?? 'benchmark/subject';
    const r = git(`archive --format=tar -o ${q(path.join(ws, tarName))} ${epoch}:${subj}`, ROOT);
    if (r.code) throw new Error(`cannot extract epoch "${epoch}" (${subj}): ${r.out.trim()}\nHas the subject been built and tagged? See benchmark/GUIDE.md.`);
    const x = spawnSync('tar', ['-xf', tarName], { cwd: ws, encoding: 'utf8' });
    fs.rmSync(path.join(ws, tarName), { force: true });
    if (x.status) throw new Error(`tar failed: ${x.stderr}`);
  }
  for (const spec of task.meta.include ?? []) { // "repo/path:dest/in/workspace"
    const [src, dest = path.basename(spec)] = spec.split(':');
    fs.cpSync(path.join(ROOT, src), path.join(ws, dest), { recursive: true });
  }
  // Shared CLAUDE.md for every arm, plus the arm's own "your tool exists" lines.
  const shared = path.join(BENCH, 'shared', 'CLAUDE.md');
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
const PLANS_DIR = '.bench/plans';
export const lastResult = file => [...readJsonl(fs.readFileSync(file, 'utf8'))].reverse().find(e => e.type === 'result');

/**
 * Saves the plan-mode plan as plan.md and the closing chat reply as plan-reply.md, and returns the plan.
 * In plan mode Claude Code writes the full plan to a file and only summarises it in the reply.
 */
export function savePlan(ws, dir, reply) {
  const src = path.join(ws, PLANS_DIR);
  const files = (fs.existsSync(src) ? fs.readdirSync(src) : [])
    .filter(f => f.endsWith('.md') && !/-agent-/.test(f)) // subagents get their own "-agent-<id>" plan files
    .map(f => path.join(src, f)).sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs);
  const fromFile = files.length ? fs.readFileSync(files[0], 'utf8') : '';
  const plan = fromFile.trim() ? fromFile : reply;
  fs.writeFileSync(path.join(dir, 'plan.md'), plan);
  fs.writeFileSync(path.join(dir, 'plan-reply.md'), reply);
  return { plan, source: fromFile.trim() ? 'plan-file' : 'reply' };
}

/**
 * The message id that counts toward a phase's turn cap, or null. Only the main agent's own turns count: a subagent's
 * messages (parent_tool_use_id set) are its tool call's work, as a Read's output is. Metrics still include them.
 */
export const mainTurnId = e => (e?.type === 'assistant' && e.message?.id && !e.parent_tool_use_id ? e.message.id : null);

function killTree(child) {
  if (process.platform === 'win32') spawnSync('taskkill', ['/pid', String(child.pid), '/T', '/F']);
  else child.kill('SIGKILL');
}

const CLAUDE = process.env.BENCH_CLAUDE ?? 'claude';
const MAX_SEGMENTS = Number(process.env.BENCH_MAX_SEGMENTS ?? 8);
const sleep = ms => new Promise(r => setTimeout(r, ms));

/**
 * {resetsAt: epoch ms | null} when a phase's final result is a usage-limit error, else null. The reset time is in the
 * error message event (rate_limit_info.resetsAt, epoch seconds); without it the caller waits a default while.
 */
export function usageLimit(events) {
  const result = [...events].reverse().find(e => e.type === 'result');
  if (!result?.is_error || result.api_error !== 'usage_limit_reached') return null;
  const info = events.map(e => e.api_error_params?.rate_limit_info).filter(Boolean).at(-1);
  return { resetsAt: info?.resetsAt ? info.resetsAt * 1000 : null };
}

/** One claude process. Resolves with what the harness needs to decide on: the session, the final result, any cap hit. */
function runSegment({ ws, args, prompt, out, seen, maxTurns, timeLeftMs }) {
  return new Promise(resolve => {
    const child = spawn(CLAUDE, args, { cwd: ws, shell: true, env: { ...process.env, CLAUDE_CODE_SUBAGENT_MODEL: args[args.indexOf('--model') + 1] } });
    const events = [];
    let buf = '', capped = false, sessionId = null;
    const stop = why => { if (!capped) { capped = why; killTree(child); } };
    const timer = timeLeftMs ? setTimeout(() => stop('time'), timeLeftMs) : null;
    const handle = l => {
      try {
        const e = JSON.parse(l);
        if (e.type === 'system' && e.subtype === 'init') sessionId = e.session_id;
        if (e.type === 'result' || e.api_error_params) events.push({ type: e.type, is_error: e.is_error, api_error: e.api_error, api_error_params: e.api_error_params });
        const id = mainTurnId(e);
        if (id) seen.add(id);
        if (maxTurns && seen.size > maxTurns) stop('turns');
      } catch { /* partial or non-JSON line */ }
    };
    child.stdout.on('data', d => {
      out.write(d);
      buf += d;
      const lines = buf.split('\n'); buf = lines.pop();
      lines.forEach(handle);
    });
    child.stderr.on('data', d => process.stderr.write(d));
    child.on('close', code => { clearTimeout(timer); if (buf.trim()) handle(buf); resolve({ code, capped, sessionId, events }); });
    child.stdin.end(prompt);
  });
}

/**
 * Runs one phase. When it ends on a usage limit (the 5-hour window), waits for the reset and resumes the same session
 * with "continue", up to MAX_SEGMENTS times. Every segment goes to the same transcript, with a bench_segment marker
 * between them (see metrics.mjs). `append` keeps an existing transcript instead of replacing it.
 */
export async function runClaude({ ws, prompt, model, effort, mode, maxTurns, timeCapMin, outFile, append = false, log = console.log }) {
  const settings = path.join(ws, '.bench', 'settings.json');
  // Plan files go into this workspace instead of ~/.claude/plans, where the next run could read them.
  fs.mkdirSync(path.join(ws, PLANS_DIR), { recursive: true });
  writeJson(settings, { model, plansDirectory: PLANS_DIR, permissions: { deny: ['Read(~/.claude/plans/**)', 'Edit(~/.claude/plans/**)'] } });
  // Sessions are persisted so that a usage-limited phase can be resumed.
  const base = ['-p', '--output-format', 'stream-json', '--verbose', '--model', model, '--permission-mode', mode,
    '--setting-sources', 'project,local', '--settings', q(settings), '--strict-mcp-config'];
  if (effort) base.push('--effort', effort);
  if (fs.existsSync(path.join(ws, '.mcp.json'))) base.push('--mcp-config', q(path.join(ws, '.mcp.json')));
  const out = fs.createWriteStream(outFile, { flags: append ? 'a' : 'w' });
  const seen = new Set();
  let activeMs = 0, resumeId = null, last;
  for (let segment = 1; ; segment++) {
    const t0 = Date.now();
    const timeLeftMs = timeCapMin ? Math.max(1000, timeCapMin * 60_000 - activeMs) : 0;
    last = await runSegment({ ws, out, seen, maxTurns, timeLeftMs, args: resumeId ? [...base, '--resume', resumeId] : base,
      prompt: resumeId ? 'You were paused by a usage limit that has now reset. Continue exactly where you left off.' : prompt });
    activeMs += Date.now() - t0;
    const limit = last.capped ? null : usageLimit(last.events);
    if (!limit || !last.sessionId || segment >= MAX_SEGMENTS) break;
    const waitMs = Math.max(0, (limit.resetsAt ?? Date.now() + 20 * 60_000) - Date.now()) + Number(process.env.BENCH_RESET_GRACE_S ?? 90) * 1000;
    log(`usage limit hit; waiting ${Math.round(waitMs / 60_000)} min for the reset, then resuming session ${last.sessionId} (segment ${segment + 1})`);
    await sleep(waitMs);
    out.write(JSON.stringify({ type: 'bench_segment', segment: segment + 1, session_id: last.sessionId, waited_s: Math.round(waitMs / 1000), at: new Date().toISOString() }) + '\n');
    resumeId = last.sessionId;
  }
  await new Promise(r => out.end(r));
  return { code: last.code, capped: last.capped };
}

// ---------------------------------------------------------------- metrics for a run directory
export function computeMetrics(dir, rec, { models, pricing }) {
  const phases = [];
  for (const ph of PHASES) {
    const f = path.join(dir, `${ph}.jsonl`);
    if (!fs.existsSync(f)) continue;
    const exp = models[ph === 'fix' ? 'impl' : ph]?.model;
    const pm = phaseMetrics(fs.readFileSync(f, 'utf8'), { phase: ph, expectedModel: rec.human ? null : exp, pricing, requireResult: !rec.manual && !rec.env?.capped });
    phases.push(pm);
    const key = ph === 'fix' ? 'impl' : ph;
    const was = rec.env?.phases?.[ph] ?? rec.env?.phases?.[key] ?? {};
    rec.env = { ...rec.env, phases: { ...rec.env?.phases, [ph]: { model: was.model ?? exp, effort: was.effort ?? models[key]?.effort ?? null, context_window: pm.context.window } } };
  }
  const idxFile = path.join(dir, 'index.json');
  const index = fs.existsSync(idxFile) ? readJson(idxFile) : null;
  const c = combine(phases, index, pricing);
  rec.env = { ...rec.env, valid: c.valid && !(rec.env?.capped), problems: c.problems };
  rec.tokens = c.tokens; rec.context = c.context; rec.tools = c.tools; rec.cost = c.cost;
  rec.time = { ...rec.time, wall_s: c.time.wall_s, turns: c.time.turns };
  rec.overhead = { setup_usd: c.cost.by_phase.index, setup_s: index?.wall_s ?? 0 };
  applyDiffValidity(rec, dir);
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

  let plan = '', failed = false;
  if (phasesWanted.includes('plan')) {
    log('phase plan…');
    const out = path.join(dir, 'plan.jsonl');
    const r = await runClaude({ ws, outFile: out, model: models.plan.model, effort: models.plan.effort, mode: 'plan', maxTurns: caps.plan, timeCapMin: task.meta.time_cap_min,
      prompt: `${task.prompt}\n\nYou are in the PLAN phase. Do not edit files. Investigate the code, then reply with the complete answer or implementation plan (files to change, steps, tests to run).` });
    if (r.capped) rec.env.capped = `plan:${r.capped}`;
    const result = lastResult(out);
    const saved = savePlan(ws, dir, result?.result ?? '');
    plan = saved.plan; rec.env.plan_source = saved.source;
    failed = !r.capped && (!result || result.is_error === true);
    if (failed) log(`phase plan failed: ${result?.result ?? 'no result event'}; skipping impl`);
  }
  const verify = task.meta.verify_cmd;
  if (phasesWanted.includes('impl') && !rec.env.capped && !failed) {
    log('phase impl…');
    const r = await runClaude({ ws, outFile: path.join(dir, 'impl.jsonl'), model: models.impl.model, effort: models.impl.effort, mode: models.impl.permission_mode ?? 'bypassPermissions',
      maxTurns: caps.impl, timeCapMin: task.meta.time_cap_min,
      prompt: `${task.prompt}\n\nApply this plan:\n\n${plan}\n\n${verify ? `When done, run: ${verify}` : ''}` });
    if (r.capped) rec.env.capped = `impl:${r.capped}`;
    const implResult = lastResult(path.join(dir, 'impl.jsonl'));
    failed = !r.capped && (!implResult || implResult.is_error === true);
    if (failed) log(`phase impl failed: ${implResult?.result ?? 'no result event'}; skipping verify and fix`);
    if (verify && !rec.env.capped && !failed) {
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
  if (!grade) { const d = diffStats(ws, meta); rec.quality = { diff: { files: d.files.length, lines: d.lines } }; }
  computeMetrics(dir, rec, { models, pricing });
  writeJson(runFile(arm, taskId, rep, person), rec);
  if (grade) { const { gradeRun } = await import('./grade.mjs'); await gradeRun(runFile(arm, taskId, rep, person), { log }); }
  log(`done: ${runFile(arm, taskId, rep, person)}`);
}

// ---------------------------------------------------------------- bench continue
/**
 * Finishes a run whose implement phase was cut off by a usage limit, in the same workspace: a new implement session gets
 * the same task and the saved plan, and is told that an earlier session already changed files. Its transcript is appended
 * to impl.jsonl behind a bench_segment marker, so cost, turns and time of both sessions are counted.
 */
export async function continueRun({ arm, taskId, rep = 1, person = 'a', log = console.log }) {
  const models = loadModels(), pricing = loadPricing();
  const task = loadTask(taskId);
  const dir = runDir(arm, taskId, rep, person);
  const rec = readJson(runFile(arm, taskId, rep, person));
  const ws = rec.workspace;
  if (!ws || !fs.existsSync(ws)) throw new Error(`workspace gone: ${ws}`);
  const plan = fs.readFileSync(path.join(dir, 'plan.md'), 'utf8');
  const verify = task.meta.verify_cmd;
  const implFile = path.join(dir, 'impl.jsonl');
  fs.appendFileSync(implFile, JSON.stringify({ type: 'bench_segment', segment: 2, session_id: null, waited_s: 0, note: 'new session in the same workspace after a usage limit', at: new Date().toISOString() }) + '\n');
  rec.env.continued = { reason: 'implement phase cut off by a usage limit; new session in the same workspace', at: new Date().toISOString() };
  const mode = models.impl.permission_mode ?? 'bypassPermissions';
  log('phase impl (continued)…');
  const r = await runClaude({ ws, outFile: implFile, append: true, model: models.impl.model, effort: models.impl.effort, mode, maxTurns: task.meta.max_turns_impl ?? models.impl.max_turns, timeCapMin: task.meta.time_cap_min,
    prompt: `${task.prompt}\n\nApply this plan:\n\n${plan}\n\nAn earlier session working from this plan was stopped by a usage limit after it had changed some files. Those edits are in the workspace now, and the solution may not build. Check the current state (git status, git diff against HEAD) and continue from there; do not start over.\n\n${verify ? `When done, run: ${verify}` : ''}` });
  rec.env.capped = r.capped ? `impl:${r.capped}` : null;
  const result = lastResult(implFile);
  const failed = !r.capped && (!result || result.is_error === true);
  if (verify && !rec.env.capped && !failed) {
    const v = sh(verify, { cwd: ws });
    if (v.code) {
      log('visible tests failed → one fix pass…');
      const f = await runClaude({ ws, outFile: path.join(dir, 'fix.jsonl'), model: models.impl.model, effort: models.impl.effort, mode, maxTurns: task.meta.max_turns_impl ?? models.impl.max_turns, timeCapMin: task.meta.time_cap_min,
        prompt: `The visible tests fail after your change. Fix them in one pass. Command: ${verify}\n\nOutput (tail):\n${v.out.slice(-6000)}` });
      if (f.capped) rec.env.capped = `fix:${f.capped}`;
    }
  }
  computeMetrics(dir, rec, { models, pricing });
  writeJson(runFile(arm, taskId, rep, person), rec);
  const { gradeRun } = await import('./grade.mjs');
  await gradeRun(runFile(arm, taskId, rep, person), { log });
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
    spawnSync('tar', ['-xf', tar, '-C', ws]); fs.rmSync(tar, { force: true });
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
