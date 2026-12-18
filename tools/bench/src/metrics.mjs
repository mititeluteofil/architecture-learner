// Parses a Claude Code transcript (session JSONL or `--output-format stream-json`) into the numbers of PLAN §1.1–1.2.
import path from 'node:path';
import { readJsonl } from './util.mjs';
import { priceFor, modelMatches } from './config.mjs';

const EDIT_TOOLS = new Set(['Edit', 'Write', 'MultiEdit', 'NotebookEdit']);
const VERIFY_RE = /\b(mvn|mvnw|gradle|gradlew|npm (run )?test|pytest|dotnet (build|test)|go test|cargo test|make test)\b/;
const USAGE_KEYS = ['input_tokens', 'output_tokens', 'cache_creation_input_tokens', 'cache_read_input_tokens'];

// Stream events repeat the same message id once per content block; merge them.
export function assistantMessages(events) {
  const byId = new Map();
  for (const e of events) {
    if (e.type !== 'assistant' || !e.message) continue;
    const m = e.message;
    const id = m.id ?? e.uuid ?? `anon-${byId.size}`;
    const cur = byId.get(id) ?? { id, model: m.model, usage: {}, content: [] };
    cur.model = m.model ?? cur.model;
    for (const k of USAGE_KEYS) cur.usage[k] = Math.max(cur.usage[k] ?? 0, m.usage?.[k] ?? 0);
    cur.content.push(...(Array.isArray(m.content) ? m.content : []));
    byId.set(id, cur);
  }
  return [...byId.values()].filter(m => m.model !== '<synthetic>');
}

const resultSize = c => (typeof c === 'string' ? c : Array.isArray(c) ? c.map(b => b.text ?? '').join('') : JSON.stringify(c ?? '')).length;
const isNavTool = n => ['Grep', 'Glob', 'Read', 'LS'].includes(n) || n.startsWith('mcp__');

export function classifyTurn(msg) {
  const uses = msg.content.filter(b => b.type === 'tool_use');
  if (uses.some(u => EDIT_TOOLS.has(u.name))) return 'editing';
  if (uses.some(u => u.name === 'Bash' && VERIFY_RE.test(u.input?.command ?? ''))) return 'verification';
  if (uses.some(u => isNavTool(u.name) || u.name === 'Bash')) return 'navigation';
  return 'other';
}

export function costOf(usage, rate) {
  if (!rate) return null;
  const M = 1e6;
  return {
    plain: (usage.input_tokens * rate.input + usage.output_tokens * rate.output + usage.cache_creation_input_tokens * rate.cache_write) / M,
    carry: (usage.cache_read_input_tokens * rate.cache_read) / M,
  };
}

// An agent must not see another run's plan: plan files now live in the workspace (.bench/plans), so any
// tool call that names the user-level folder is a leak.
const PLANS_RE = /\.claude(\\\\|\\|\/)+plans\b/;

/**
 * Metrics for one phase transcript. `expectedModel` (from models.yaml) drives validity.
 * `requireResult`: a headless phase must end with a result event; without one the process died.
 */
export function phaseMetrics(text, { phase, expectedModel, pricing, requireResult = false }) {
  const events = readJsonl(text);
  const msgs = assistantMessages(events);
  const tokens = { input: 0, output: 0, cache_write: 0, cache_read: 0 };
  const calls = {}, bytes = {};
  const byBucket = { index: 0, navigation: 0, editing: 0, verification: 0, context_carry: 0, other: 0 };
  const perTurn = [];
  const readFiles = new Set(), touched = new Set();
  const wrongModels = new Set(), unpriced = new Set();
  const toolName = new Map();
  let cost = 0, priced = true, readsUserPlans = false;

  for (const m of msgs) {
    const u = { input_tokens: 0, output_tokens: 0, cache_creation_input_tokens: 0, cache_read_input_tokens: 0, ...m.usage };
    tokens.input += u.input_tokens; tokens.output += u.output_tokens;
    tokens.cache_write += u.cache_creation_input_tokens; tokens.cache_read += u.cache_read_input_tokens;
    perTurn.push(u.input_tokens + u.cache_creation_input_tokens + u.cache_read_input_tokens);
    if (expectedModel && !modelMatches(m.model ?? '', expectedModel)) wrongModels.add(m.model);
    const c = costOf(u, priceFor(pricing, m.model));
    if (!c) priced = false, unpriced.add(m.model);
    else { byBucket[classifyTurn(m)] += c.plain; byBucket.context_carry += c.carry; cost += c.plain + c.carry; }
    for (const b of m.content) {
      if (b.type !== 'tool_use') continue;
      calls[b.name] = (calls[b.name] ?? 0) + 1;
      toolName.set(b.id, b.name);
      const { content, new_string, old_string, ...target } = b.input ?? {}; // paths and commands, not file text
      if (PLANS_RE.test(JSON.stringify(target))) readsUserPlans = true;
      const f = b.input?.file_path ?? b.input?.notebook_path;
      if (f && b.name === 'Read') readFiles.add(f);
      if (f && EDIT_TOOLS.has(b.name)) touched.add(f);
    }
  }
  for (const e of events) {
    if (e.type !== 'user' || !Array.isArray(e.message?.content)) continue;
    for (const b of e.message.content) {
      if (b.type !== 'tool_result') continue;
      const n = toolName.get(b.tool_use_id) ?? 'unknown';
      bytes[n] = (bytes[n] ?? 0) + resultSize(b.content);
    }
  }
  const lastText = [...msgs].reverse().find(m => m.content.some(b => b.type === 'text'));
  const finalText = lastText ? lastText.content.filter(b => b.type === 'text').map(b => b.text).join('\n') : '';
  const norm = p => p.replace(/\\/g, '/');
  const wasted = [...readFiles].filter(f => ![...touched].some(t => norm(t) === norm(f)) && !finalText.includes(path.basename(f)));

  const compactions = events.filter(e => (e.type === 'system' && e.subtype === 'compact_boundary') || e.isCompactSummary).length;
  const result = [...events].reverse().find(e => e.type === 'result');
  // Usage limit, outage, or a process that died: the phase did not finish its work.
  const phaseError = result?.is_error ? `ended with an API error: ${String(result.api_error ?? result.subtype ?? '')} ${String(result.result ?? '').slice(0, 160)}`.trim()
    : requireResult && !result ? 'ended without a result event' : null;
  const usageKey = Object.keys(result?.modelUsage ?? {}).find(k => !expectedModel || modelMatches(k, expectedModel));
  // A phase that hit a usage limit is resumed after the reset; the harness writes a bench_segment marker before each
  // new segment. Wall time and CLI cost add up per segment; the wait between segments is reported, not counted.
  const segments = splitSegments(events);
  const wall_s = segments.reduce((a, seg) => a + segmentWall(seg), 0);
  const segResults = segments.map(seg => [...seg].reverse().find(e => e.type === 'result')).filter(Boolean);
  const cliUsd = segResults.length ? segResults.reduce((a, x) => a + (x.total_cost_usd ?? 0), 0) : null;
  const paused_s = events.filter(e => e.type === 'bench_segment').reduce((a, e) => a + (e.waited_s ?? 0), 0);

  return {
    phase, tokens, turns: msgs.length, compactions, wall_s, segments: segments.length, paused_s,
    context: { peak: Math.max(0, ...perTurn), per_turn: perTurn, window: usageKey ? result.modelUsage[usageKey].contextWindow ?? null : null },
    tools: { calls, bytes_returned: bytes, wasted_reads: wasted.length, wasted_files: wasted },
    cost: priced ? cost : null, cli_usd: cliUsd, by_bucket: byBucket,
    models: [...new Set(msgs.map(m => m.model))],
    problems: [
      ...[...wrongModels].map(w => `phase ${phase}: message answered by "${w}", expected "${expectedModel}"`),
      ...[...unpriced].map(w => `no price for model "${w}" (fill benchmark/pricing.yaml)`),
      ...(phaseError ? [`phase ${phase}: ${phaseError}`] : []),
      ...(readsUserPlans ? [`phase ${phase}: a tool call touched ~/.claude/plans`] : []),
    ],
    wrong_model: wrongModels.size > 0,
    failed: phaseError != null,
    plan_leak: readsUserPlans,
    final_text: finalText,
  };
}

const add = (a, b) => { for (const [k, v] of Object.entries(b)) a[k] = (a[k] ?? 0) + v; return a; };

/** Events of one phase, cut at the harness's bench_segment markers (one entry when the phase was never resumed). */
export function splitSegments(events) {
  const out = [[]];
  for (const e of events) { if (e.type === 'bench_segment') out.push([]); else out.at(-1).push(e); }
  return out.filter((seg, i) => i === 0 || seg.length);
}
function segmentWall(seg) {
  const results = seg.filter(e => e.type === 'result');
  // One result: its duration. Several (background tasks queue extra turns, each with its own short duration): the
  // last one covers only its own turn, so use the span of the segment's timestamps instead.
  if (results.length === 1 && results[0].duration_ms != null) return results[0].duration_ms / 1000;
  const stamps = seg.map(e => Date.parse(e.timestamp)).filter(Number.isFinite);
  return stamps.length > 1 ? (Math.max(...stamps) - Math.min(...stamps)) / 1000 : 0;
}

/** Folds phase metrics (+ optional index usage) into the run-record sections. */
export function combine(phases, index = null, pricing = null) {
  const tokens = { input: 0, output: 0, cache_write: 0, cache_read: 0 };
  const calls = {}, bytes = {};
  const by_bucket = { index: 0, navigation: 0, editing: 0, verification: 0, context_carry: 0, other: 0 };
  const by_phase = { index: 0, plan: 0, impl: 0, fix: 0 };
  const per_turn = [];
  let wasted = 0, compactions = 0, wall = 0, turns = 0, api = 0, cli = 0, anyCli = false, priced = true;
  const problems = [];
  for (const p of phases) {
    add(tokens, p.tokens); add(calls, p.tools.calls); add(bytes, p.tools.bytes_returned); add(by_bucket, p.by_bucket);
    per_turn.push(...p.context.per_turn);
    wasted += p.tools.wasted_reads; compactions += p.compactions; wall += p.wall_s; turns += p.turns;
    if (p.cost == null) priced = false;
    else { api += p.cost; by_phase[p.phase] = (by_phase[p.phase] ?? 0) + p.cost; }
    if (p.cli_usd != null) { cli += p.cli_usd; anyCli = true; }
    problems.push(...p.problems);
  }
  if (index?.usage) {
    const rate = priceFor(pricing, index.usage.model);
    const c = rate ? costOf({ input_tokens: index.usage.input ?? 0, output_tokens: index.usage.output ?? 0, cache_creation_input_tokens: index.usage.cache_write ?? 0, cache_read_input_tokens: index.usage.cache_read ?? 0 }, rate) : null;
    if (c) { by_bucket.index += c.plain + c.carry; by_phase.index = c.plain + c.carry; api += c.plain + c.carry; }
    else { priced = false; problems.push(`index usage model "${index.usage.model}" has no price`); }
  }
  return {
    tokens,
    context: { peak: Math.max(0, ...phases.map(p => p.context.peak)), per_turn, compactions },
    tools: { calls, bytes_returned: bytes, wasted_reads: wasted },
    cost: { api_equiv_usd: priced ? api : null, cli_usd: anyCli ? cli : null, by_phase, by_bucket },
    time: { wall_s: wall + (index?.wall_s ?? 0), turns },
    problems,
    valid: !phases.some(p => p.wrong_model || p.failed || p.plan_leak),
  };
}
