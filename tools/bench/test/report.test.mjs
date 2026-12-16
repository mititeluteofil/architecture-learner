import test from 'node:test';
import assert from 'node:assert/strict';
import { cumulative, breakEven, summarise } from '../src/report.mjs';

const run = (arm, task, cost, setup = 0, extra = {}) => ({
  arm, task, rep: 1, person: 'a', env: { valid: true, subject_epoch: 'subject-p5' },
  tokens: { input: 1, output: 1, cache_write: 0, cache_read: 0 }, context: { peak: 1, per_turn: [1], compactions: 0 },
  tools: { calls: { Read: 1 }, bytes_returned: {}, wasted_reads: 0 }, time: { turns: 1 }, overhead: { setup_usd: setup },
  cost: { api_equiv_usd: cost + setup, by_bucket: {} }, quality: { acceptance: true, regression: true }, ...extra,
});

test('setup is charged once and break-even is the first task where the arm is cheaper in total', () => {
  const runs = [];
  for (const t of ['T1', 'T2', 'T3']) { runs.push(run('baseline', t, 1.0)); runs.push(run('graphify', t, 0.6, 0.9)); }
  const tasks = ['T1', 'T2', 'T3'];
  const base = cumulative('baseline', runs, [], tasks);
  const g = cumulative('graphify', runs, [], tasks);
  assert.deepEqual(base.med.map(x => +x.toFixed(2)), [1, 2, 3]);
  assert.deepEqual(g.med.map(x => +x.toFixed(2)), [1.5, 2.1, 2.7]); // 0.9 setup + 0.6 per task
  assert.equal(breakEven(g, base), 3);
});

test('refresh cost is charged when the epoch changes; measured overhead wins over the assumption', () => {
  const runs = [run('graphify', 'T1', 1, 0.5), run('graphify', 'T2', 1, 0.5, { env: { valid: true, subject_epoch: 'subject-p6' } })];
  const assumed = cumulative('graphify', runs, [], ['T1', 'T2']);
  assert.equal(assumed.assumed, true);
  const measured = cumulative('graphify', runs, [{ arm: 'graphify', from: 'subject-p5', to: 'subject-p6', refresh: { usd: 0.1 } }], ['T1', 'T2']);
  assert.equal(measured.assumed, false);
  assert.ok(Math.abs(measured.med[1] - (0.5 + 1 + 0.1 + 1)) < 1e-9);
});

test('invalid runs are excluded and counted; cost per success ignores failures', () => {
  const runs = [run('baseline', 'T1', 1), run('baseline', 'T2', 1, 0, { quality: { acceptance: false, regression: true } }), run('baseline', 'T3', 9, 0, { env: { valid: false } })];
  const s = summarise(runs);
  const a = s.perArm[0];
  assert.equal(a.runs, 2); assert.equal(a.invalid, 1);
  assert.equal(a.cost_per_success, 2); // $2 spent, 1 passing task
});
