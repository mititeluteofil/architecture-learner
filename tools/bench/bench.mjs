#!/usr/bin/env node
// bench: run and score the AI benchmark. See benchmark/GUIDE.md.
import fs from 'node:fs';
import path from 'node:path';
import { BENCH, loadModels, loadPricing, loadTask, runDir } from './src/config.mjs';
import { prepareWorkspace, runIndexScript, runOne, continueRun, ingest, measureOverhead, computeMetrics } from './src/runner.mjs';
import { gradeRun } from './src/grade.mjs';
import { buildBundles, recordGrade, applyGrades } from './src/review.mjs';
import { writeReport } from './src/report.mjs';
import { readJson, writeJson } from './src/util.mjs';

const USAGE = `bench <command>

  check                                   validate pricing.yaml, models.yaml, arms and tasks
  run     --arm A --task T [--rep 1] [--person a] [--no-grade]     headless counted run
  continue --arm A --task T [--rep 1] [--person a]                 finish a run whose implement phase hit a usage limit
  prepare --arm A --task T [--rep 1] [--person a]                  fresh workspace for a hand-made session (PROTOCOL.md)
  ingest  --arm A --task T [--rep 1] [--person a] [--plan f] [--impl f] [--fix f] [--workspace dir] [--human-min N]
                                          import a hand-made run; no transcript = written by hand
  grade   <run.json>                      hidden tests, regression, ArchUnit, PIT, lint, diff
  metrics [<run.json>]                    recompute numbers from stored transcripts (all runs if omitted)
  overhead --arm A --from TAG --to TAG    measure setup + refresh cost of an arm's code map
  review  --build | --grade ID --by P --scores 4,3,5,4 | --apply
  report  [--rate USD_PER_HOUR]           write benchmark/RESULTS.md and RESULTS.html
`;

function parse(argv) {
  const o = { _: [] };
  for (let i = 0; i < argv.length; i++) {
    if (argv[i].startsWith('--')) {
      const k = argv[i].slice(2).replace(/-([a-z])/g, (_, c) => c.toUpperCase());
      o[k] = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : true;
    } else o._.push(argv[i]);
  }
  return o;
}

function check() {
  const problems = [];
  const pricing = loadPricing(), models = loadModels();
  for (const ph of ['plan', 'impl']) {
    const m = models[ph];
    if (!m?.model) problems.push(`models.yaml: phase "${ph}" has no model`);
    else if (!pricing.models[m.model]) problems.push(`pricing.yaml: no entry for ${m.model}`);
  }
  for (const [id, r] of Object.entries(pricing.models)) {
    if (Object.values(r).some(v => v == null)) problems.push(`pricing.yaml: ${id} has empty rates (fill from the official pricing page)`);
  }
  const tdir = path.join(BENCH, 'tasks');
  const tasks = fs.existsSync(tdir) ? fs.readdirSync(tdir).filter(d => !d.startsWith('_')) : [];
  if (!tasks.length) problems.push('no tasks in benchmark/tasks/');
  for (const id of tasks) {
    try { const t = loadTask(id); if (!t.meta.epoch) problems.push(`task ${id}: no epoch`); } catch (e) { problems.push(`task ${id}: ${e.message}`); }
  }
  console.log(`models: plan=${models.plan?.model} impl=${models.impl?.model}; tasks: ${tasks.length}`);
  for (const p of problems) console.log(`  ✗ ${p}`);
  if (!problems.length) console.log('  ✓ ok');
  return problems.length ? 1 : 0;
}

async function main() {
  const [cmd, ...rest] = process.argv.slice(2);
  const a = parse(rest);
  const need = (...ks) => { for (const k of ks) if (!a[k]) { console.error(`missing --${k}\n\n${USAGE}`); process.exit(2); } };
  const id = { arm: a.arm, taskId: a.task, rep: Number(a.rep ?? 1), person: a.person ?? 'a' };
  switch (cmd) {
    case 'check': process.exit(check()); break;
    case 'run': need('arm', 'task'); await runOne({ ...id, grade: !a.noGrade }); break;
    case 'continue': need('arm', 'task'); await continueRun(id); break;
    case 'prepare': {
      need('arm', 'task');
      const { ws, meta } = prepareWorkspace(id);
      const idx = runIndexScript(ws, 'setup.sh', { models: loadModels() });
      const dir = runDir(id.arm, id.taskId, id.rep, id.person);
      if (idx) { fs.mkdirSync(dir, { recursive: true }); writeJson(path.join(dir, 'index.json'), idx); }
      console.log(`workspace ready: ${ws}\nstart commit ${meta.base}; now follow benchmark/PROTOCOL.md`);
      break;
    }
    case 'ingest': need('arm', 'task');
      await ingest({ ...id, plan: a.plan, impl: a.impl, fix: a.fix, workspace: a.workspace, humanMin: a.humanMin ? Number(a.humanMin) : undefined }); break;
    case 'grade': await gradeRun(path.resolve(a._[0])); break;
    case 'metrics': {
      const files = a._.length ? a._.map(f => path.resolve(f)) : [];
      if (!files.length) (function w(d) { for (const e of fs.existsSync(d) ? fs.readdirSync(d, { withFileTypes: true }) : []) { const p = path.join(d, e.name); if (e.isDirectory()) w(p); else if (p.endsWith('.json')) files.push(p); } })(path.join(BENCH, 'runs'));
      for (const f of files) {
        const rec = readJson(f);
        computeMetrics(f.replace(/\.json$/, ''), rec, { models: loadModels(), pricing: loadPricing() });
        writeJson(f, rec);
        console.log(`${path.relative(BENCH, f)}: ${rec.cost.api_equiv_usd == null ? 'unpriced' : '$' + rec.cost.api_equiv_usd.toFixed(3)}${rec.env.valid ? '' : '  INVALID ' + rec.env.problems.join('; ')}`);
      }
      break;
    }
    case 'overhead': need('arm', 'from', 'to'); measureOverhead({ arm: a.arm, from: a.from, to: a.to }); break;
    case 'review':
      if (a.build) console.log(`${buildBundles()} bundles in benchmark/review/bundles/ (blind ids; do not open review/.key.json)`);
      else if (a.grade) { need('by', 'scores'); recordGrade({ id: a.grade, by: a.by, scores: a.scores }); console.log('recorded'); }
      else if (a.apply) console.log(`merged grades into ${applyGrades()} runs`);
      else console.log(USAGE);
      break;
    case 'report': { const s = writeReport({ hourlyRate: Number(a.rate ?? 0) }); console.log(`${s.valid.length} valid runs → benchmark/RESULTS.md, RESULTS.html`); break; }
    default: console.log(USAGE); process.exit(cmd ? 2 : 0);
  }
}
main().catch(e => { console.error(e.message); process.exit(1); });
