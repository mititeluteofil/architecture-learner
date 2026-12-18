import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseYaml } from '../../masterplan-lint/lint.mjs';

export const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
export const BENCH = path.resolve(ROOT, process.env.BENCH_DIR ?? 'benchmark'); // a relative BENCH_DIR is taken from the repo root
// The workspace lives OUTSIDE the repo so the agent cannot pick up this repo's CLAUDE.md.
export const WORK = process.env.BENCH_WORK ?? path.join(os.tmpdir(), 'bench-work');

export const loadYaml = f => parseYaml(fs.readFileSync(f, 'utf8'));
const num = x => (x == null || x === '' ? null : Number(x));

export function loadPricing(file = path.join(BENCH, 'pricing.yaml')) {
  const raw = loadYaml(file);
  const models = {};
  for (const [id, r] of Object.entries(raw.models ?? {})) {
    models[id] = { input: num(r.input), output: num(r.output), cache_write: num(r.cache_write), cache_read: num(r.cache_read),
      ...(r.cache_write_1h != null ? { cache_write_1h: num(r.cache_write_1h) } : {}) };
  }
  return { as_of: raw.as_of, models };
}
export const loadModels = (file = path.join(BENCH, 'models.yaml')) => loadYaml(file);

// Exact id first, then longest prefix (transcripts carry dated suffixes such as -20260101).
export function priceFor(pricing, model) {
  if (!model) return null;
  const keys = Object.keys(pricing.models).filter(k => model === k || model.startsWith(k + '-') || model.startsWith(k + '['));
  if (!keys.length) return null;
  const r = pricing.models[keys.sort((a, b) => b.length - a.length)[0]];
  return Object.values(r).some(v => v == null) ? null : r;
}
export const modelMatches = (actual, expected) => actual === expected || actual.startsWith(expected + '-') || actual.startsWith(expected + '[');

export function loadTask(id) {
  const dir = path.join(BENCH, 'tasks', id);
  const meta = loadYaml(path.join(dir, 'task.yaml'));
  return { id, dir, meta, prompt: fs.readFileSync(path.join(dir, 'task.md'), 'utf8') };
}
export function loadArm(name) {
  const dir = path.join(BENCH, 'arms', name);
  const f = path.join(dir, 'arm.yaml');
  return { name, dir, exists: fs.existsSync(dir), meta: fs.existsSync(f) ? loadYaml(f) : {} };
}
export const runDir = (arm, task, rep, person) => path.join(BENCH, 'runs', arm, task, `${rep}-${person}`);
export const runFile = (arm, task, rep, person) => runDir(arm, task, rep, person) + '.json';
