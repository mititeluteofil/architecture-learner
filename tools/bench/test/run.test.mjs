// Plan saving, .NET test reports and diff validity: the parts of a run that do not need claude.
import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { savePlan, mainTurnId } from '../src/runner.mjs';
import { trxSummary, applyDiffValidity } from '../src/grade.mjs';

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'bench-run-'));
const w = (f, s) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, s); return f; };
const dir = n => { const d = path.join(tmp, n); fs.mkdirSync(d, { recursive: true }); return d; };

test('plan.md is the plan file, not the chat reply; subagent plans are ignored', () => {
  const ws = dir('ws1'), out = dir('out1');
  w(path.join(ws, '.bench/plans/main.md'), '# full plan');
  const agent = w(path.join(ws, '.bench/plans/main-agent-a1.md'), 'agent plan');
  fs.utimesSync(agent, new Date(), new Date(Date.now() + 60_000));
  assert.deepEqual(savePlan(ws, out, 'summary'), { plan: '# full plan', source: 'plan-file' });
  assert.equal(fs.readFileSync(path.join(out, 'plan.md'), 'utf8'), '# full plan');
  assert.equal(fs.readFileSync(path.join(out, 'plan-reply.md'), 'utf8'), 'summary');
});

test('without a plan file the reply is used and labelled', () => {
  assert.deepEqual(savePlan(dir('ws2'), dir('out2'), 'summary'), { plan: 'summary', source: 'reply' });
});

test('trx summary counts tests, skips and architecture failures; no trx is null, not zero', () => {
  const ws = dir('ws3');
  assert.equal(trxSummary(ws), null);
  const r = (name, outcome) => `<UnitTestResult executionId="1" testName="${name}" outcome="${outcome}" />`;
  w(path.join(ws, 'a.trx'), r('X.LoanTests.A', 'Passed') + r('X.LoanTests.B', 'NotExecuted') + r('X.LoanArchitectureTests.C', 'Failed'));
  assert.deepEqual(trxSummary(ws), { total: 3, passed: 1, failed: 1, skipped: 1, arch_total: 1, arch_failed: 1 });
  assert.equal(trxSummary(ws, Date.now() + 60_000), null);
});

test('an implement phase that changed no files makes the run invalid', () => {
  const d = dir('run'); w(path.join(d, 'impl.jsonl'), '');
  const rec = files => ({ env: { valid: true, problems: [] }, quality: { diff: { files } } });
  const empty = rec(0), full = rec(3);
  applyDiffValidity(empty, d); applyDiffValidity(empty, d); applyDiffValidity(full, d);
  assert.equal(empty.env.valid, false); assert.equal(empty.env.problems.length, 1);
  assert.equal(full.env.valid, true);
  const planOnly = rec(0); applyDiffValidity(planOnly, dir('plan-only'));
  assert.equal(planOnly.env.valid, true);
});

test('only the main agent\'s messages count toward the turn cap', () => {
  const msg = (id, parent = null) => ({ type: 'assistant', parent_tool_use_id: parent, message: { id } });
  assert.equal(mainTurnId(msg('m1')), 'm1');
  assert.equal(mainTurnId(msg('s1', 'toolu_1')), null);
  assert.equal(mainTurnId({ type: 'user', message: { id: 'u1' } }), null);
});

test.after(() => fs.rmSync(tmp, { recursive: true, force: true }));
