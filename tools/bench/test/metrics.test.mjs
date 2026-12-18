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

test('a session that ended in an API error invalidates the run', () => {
  const m = run(transcript.replace('"type":"result"', '"type":"result","is_error":true,"api_error":"usage_limit_reached"'));
  assert.equal(m.errored, true);
  assert.match(m.problems.join(), /usage_limit_reached/);
  assert.equal(combine([m], null, pricing).valid, false);
});

test('index usage is priced into the index bucket', () => {
  const c = combine([run()], { usage: { model: 'claude-test', input: 1_000_000 }, wall_s: 10 }, pricing);
  assert.ok(Math.abs(c.cost.by_bucket.index - 3) < 1e-9);
  assert.equal(c.time.wall_s, 15);
});

test('partial stream output counts are corrected from the result event, and 1h cache writes use their own rate', () => {
  const P = { models: { 'claude-test': { input: 3, output: 15, cache_write: 3.75, cache_write_1h: 6, cache_read: 0.3 } } };
  const u = { input_tokens: 10, output_tokens: 2, cache_creation_input_tokens: 1000, cache_read_input_tokens: 500, cache_creation: { ephemeral_1h_input_tokens: 1000 } };
  const t = jsonl([
    asst('m1', M, u, [{ type: 'tool_use', id: 't1', name: 'Edit', input: { file_path: 'A.java' } }]),
    asst('m2', M, u, [{ type: 'text', text: 'done' }]),
    { type: 'result', duration_ms: 1, modelUsage: {
      [M]: { inputTokens: 20, outputTokens: 900, cacheCreationInputTokens: 2000, cacheCreationEphemeral1hInputTokens: 2000, cacheReadInputTokens: 1500 } } },
  ]);
  const m = run(t, P);
  // 500 cache-read tokens belong to no message (e.g. a compaction call): still counted
  assert.deepEqual(m.tokens, { input: 20, output: 900, cache_write: 2000, cache_read: 1500 });
  const expected = (20 * 3 + 900 * 15 + 2000 * 6 + 1500 * 0.3) / 1e6;
  assert.ok(Math.abs(m.cost - expected) < 1e-12);
  assert.ok(Math.abs(Object.values(m.by_bucket).reduce((a, b) => a + b, 0) - expected) < 1e-12);
});
