import test from 'node:test';
import assert from 'node:assert/strict';
import { phaseMetrics, combine } from '../src/metrics.mjs';

const pricing = { models: { 'claude-test': { input: 3, output: 15, cache_write: 3.75, cache_read: 0.3 } } };
const asst = (id, model, usage, content) => ({ type: 'assistant', message: { id, model, usage, content } });
const res = (id, content) => ({ type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: id, content }] } });
const jsonl = evs => evs.map(e => JSON.stringify(e)).join('\n');
const M = 'claude-test-20260101';

const transcript = jsonl([
  asst('m1', M, { input_tokens: 100, output_tokens: 10, cache_creation_input_tokens: 1000, cache_read_input_tokens: 0 },
    [{ type: 'tool_use', id: 't1', name: 'Read', input: { file_path: 'a/A.java' } }]),
  res('t1', 'x'.repeat(50)),
  asst('m2', M, { input_tokens: 10, output_tokens: 20, cache_creation_input_tokens: 0, cache_read_input_tokens: 1100 },
    [{ type: 'tool_use', id: 't2', name: 'Read', input: { file_path: 'b/B.java' } }]),
  res('t2', 'y'.repeat(30)),
  // same message id split across two stream events: must count once
  asst('m3', M, { input_tokens: 10, output_tokens: 5, cache_creation_input_tokens: 0, cache_read_input_tokens: 1200 },
    [{ type: 'tool_use', id: 't3', name: 'Edit', input: { file_path: 'a/A.java' } }]),
  asst('m3', M, { input_tokens: 10, output_tokens: 40, cache_creation_input_tokens: 0, cache_read_input_tokens: 1200 },
    [{ type: 'text', text: 'done, changed A.java' }]),
  { type: 'result', total_cost_usd: 1, duration_ms: 5000 },
]);
const run = (t = transcript, p = pricing) => phaseMetrics(t, { phase: 'impl', expectedModel: 'claude-test', pricing: p });

test('tokens, peak context and dedup of split messages', () => {
  const m = run();
  assert.equal(m.turns, 3);
  assert.deepEqual(m.tokens, { input: 120, output: 70, cache_write: 1000, cache_read: 2300 });
  assert.equal(m.context.peak, 1210);
  assert.equal(m.wall_s, 5);
});

test('tool profile: calls, bytes, wasted reads', () => {
  const m = run();
  assert.deepEqual(m.tools.calls, { Read: 2, Edit: 1 });
  assert.equal(m.tools.bytes_returned.Read, 80);
  assert.equal(m.tools.wasted_reads, 1); // B.java read, never edited or cited
});

test('cost buckets add up to the total and split out context carry', () => {
  const m = run();
  const expected = (120 * 3 + 70 * 15 + 1000 * 3.75 + 2300 * 0.3) / 1e6;
  assert.ok(Math.abs(m.cost - expected) < 1e-12);
  const total = Object.values(m.by_bucket).reduce((a, b) => a + b, 0);
  assert.ok(Math.abs(total - expected) < 1e-12);
  assert.ok(Math.abs(m.by_bucket.context_carry - 2300 * 0.3 / 1e6) < 1e-12);
  assert.ok(m.by_bucket.editing > 0 && m.by_bucket.navigation > 0);
});

test('a message from an unexpected model invalidates the run', () => {
  const m = run(transcript.replaceAll(M, 'claude-other'));
  assert.equal(m.wrong_model, true);
  assert.equal(combine([m], null, pricing).valid, false);
});

test('unpriced models give null cost instead of zero', () => {
  const m = run(transcript, { models: {} });
  assert.equal(m.cost, null);
  assert.equal(combine([m], null, { models: {} }).cost.api_equiv_usd, null);
});

test('index usage is priced into the index bucket', () => {
  const c = combine([run()], { usage: { model: 'claude-test', input: 1_000_000 }, wall_s: 10 }, pricing);
  assert.ok(Math.abs(c.cost.by_bucket.index - 3) < 1e-9);
  assert.equal(c.time.wall_s, 15);
});

test('context window comes from the transcript', () => {
  const t = transcript + '\n' + JSON.stringify({ type: 'result', modelUsage: { [M]: { contextWindow: 1_000_000 } } });
  assert.equal(run(t).context.window, 1_000_000);
  assert.equal(run().context.window, null);
});

test('a phase that ends with an API error invalidates the run', () => {
  const t = transcript + '\n' + JSON.stringify({ type: 'result', is_error: true, subtype: 'success', api_error: 'usage_limit_reached', result: "You've hit your 5-hour limit" });
  const c = combine([run(t)], null, pricing);
  assert.equal(c.valid, false);
  assert.match(c.problems.join(), /usage_limit_reached/);
});

test('a headless phase without a result event is invalid; a hand-made session is not', () => {
  const t = jsonl([asst('m1', M, { input_tokens: 1, output_tokens: 1 }, [{ type: 'text', text: 'hi' }])]);
  const p = o => phaseMetrics(t, { phase: 'impl', expectedModel: 'claude-test', pricing, ...o });
  assert.equal(combine([p({ requireResult: true })], null, pricing).valid, false);
  assert.equal(combine([p({})], null, pricing).valid, true);
});

test('touching ~/.claude/plans invalidates the run; workspace plan files do not', () => {
  const t = input => jsonl([asst('m1', M, { input_tokens: 1, output_tokens: 1 }, [{ type: 'tool_use', id: 't', name: 'Read', input }])]);
  const valid = input => combine([phaseMetrics(t(input), { phase: 'impl', expectedModel: 'claude-test', pricing })], null, pricing).valid;
  assert.equal(valid({ file_path: 'C:\\Users\\x\\.claude\\plans\\old.md' }), false);
  assert.equal(valid({ command: 'cat ~/.claude/plans/old.md' }), false);
  assert.equal(valid({ file_path: 'C:\\ws\\.bench\\plans\\new.md' }), true);
  assert.equal(valid({ file_path: 'notes.md', content: 'see ~/.claude/plans/old.md' }), true);
});
