// End-to-end without calling claude: prepare → (simulated work) → ingest → grade → review → report.
import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const BENCH_JS = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'bench.mjs');
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'bench-e2e-'));
const env = { ...process.env, BENCH_DIR: path.join(tmp, 'benchmark'), BENCH_WORK: path.join(tmp, 'work') };
const bench = (...args) => { const r = spawnSync('node', [BENCH_JS, ...args], { env, encoding: 'utf8' }); return { code: r.status, out: r.stdout + r.stderr }; };
const w = (f, s) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, s); };
const B = p => path.join(tmp, 'benchmark', p);

w(B('pricing.yaml'), 'as_of: test\nmodels:\n  claude-test: { input: 3, output: 15, cache_write: 3.75, cache_read: 0.3 }\n');
w(B('models.yaml'), 'plan:\n  model: claude-test\n  effort: high\n  max_turns: 5\nimpl:\n  model: claude-test\n  effort: low\n  max_turns: 5\n');
w(B('arms/baseline/arm.yaml'), 'description: plain\n');
w(B('tasks/T1/task.md'), 'Say hi.\n');
w(B('tasks/T1/task.yaml'), "category: locate\nepoch: empty\nphases: [plan]\nanswer_must_contain: [hello]\ngrade:\n  regression: node -e \"process.exit(0)\"\n");

const msg = (id, text) => JSON.stringify({ type: 'assistant', message: { id, model: 'claude-test-1', usage: { input_tokens: 100, output_tokens: 50, cache_creation_input_tokens: 0, cache_read_input_tokens: 0 }, content: [{ type: 'text', text }] } });
const transcript = path.join(tmp, 'plan.jsonl');
w(transcript, msg('m1', 'ok') + '\n' + JSON.stringify({ type: 'result', result: 'Hello there', duration_ms: 1000 }) + '\n');

test('check passes with a valid config', () => {
  const r = bench('check');
  assert.equal(r.code, 0, r.out);
});

test('prepare → ingest → grade → report', () => {
  const p = bench('prepare', '--arm', 'baseline', '--task', 'T1');
  assert.equal(p.code, 0, p.out);
  const ws = path.join(tmp, 'work', 'baseline__T1__1-a');
  assert.ok(fs.existsSync(path.join(ws, '.git')));
  w(path.join(ws, 'src', 'A.java'), 'class A {}\n'); // simulated agent edit

  // locate task: the answer lives in plan.md next to the transcript
  const i = bench('ingest', '--arm', 'baseline', '--task', 'T1', '--plan', transcript, '--workspace', ws, '--human-min', '5');
  assert.equal(i.code, 0, i.out);
  const runDirPath = B('runs/baseline/T1/1-a');
  fs.writeFileSync(path.join(runDirPath, 'plan.md'), 'Hello there');
  const g = bench('grade', B('runs/baseline/T1/1-a.json'));
  assert.equal(g.code, 0, g.out);

  const rec = JSON.parse(fs.readFileSync(B('runs/baseline/T1/1-a.json'), 'utf8'));
  assert.equal(rec.quality.acceptance, true);
  assert.equal(rec.quality.regression, true);
  assert.equal(rec.quality.diff.files, 1, fs.readFileSync(path.join(runDirPath, 'diff.patch'), 'utf8'));
  assert.ok(Math.abs(rec.cost.api_equiv_usd - (100 * 3 + 50 * 15) / 1e6) < 1e-12);

  const r = bench('report');
  assert.equal(r.code, 0, r.out);
  assert.match(fs.readFileSync(B('RESULTS.md'), 'utf8'), /\| baseline \| 1 \(0\)/);
  assert.ok(fs.existsSync(B('RESULTS.html')));
});

test('review bundles hide the arm and grades merge back', () => {
  assert.equal(bench('review', '--build').code, 0);
  const bundles = fs.readdirSync(B('review/bundles/T1'));
  assert.equal(bundles.length, 1);
  const id = bundles[0].replace('.md', '');
  assert.ok(!/baseline/.test(fs.readFileSync(B(`review/bundles/T1/${bundles[0]}`), 'utf8')));
  assert.equal(bench('review', '--grade', id, '--by', 'a', '--scores', '4,3,5,4').code, 0);
  assert.equal(bench('review', '--apply').code, 0);
  assert.equal(JSON.parse(fs.readFileSync(B('runs/baseline/T1/1-a.json'), 'utf8')).quality.blind.length, 1);
});

test('a wrong model marks the run invalid', () => {
  const bad = path.join(tmp, 'bad.jsonl');
  w(bad, msg('x', 'hi').replace('claude-test-1', 'claude-other'));
  const i = bench('ingest', '--arm', 'baseline', '--task', 'T1', '--rep', '2', '--plan', bad);
  assert.match(i.out, /INVALID/);
});

test.after(() => fs.rmSync(tmp, { recursive: true, force: true }));
