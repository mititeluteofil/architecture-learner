// Parses a Claude Code transcript (session JSONL or `--output-format stream-json`) into the numbers of PLAN §1.1–1.2.
import path from 'node:path';
import { readJsonl } from './util.mjs';
import { priceFor, modelMatches } from './config.mjs';

const EDIT_TOOLS = new Set(['Edit', 'Write', 'MultiEdit', 'NotebookEdit']);
const VERIFY_RE = /\b(mvn|mvnw|gradle|gradlew|npm (run )?test|pytest|dotnet (test|build)|go test|cargo test|make test)\b/;
// A shell command that writes a source file: heredoc, tee, in-place sed, PowerShell writers, or a redirect into a source file.
const SHELL_WRITE_RE = /<<-?\s*['"]?[A-Za-z_]+|\btee\b|\bsed -i\b|\b(Set-Content|Add-Content|Out-File)\b|>\s*['"]?[^\s&|;'"]+\.(cs|java|kt|ts|js|py|rb|json|xml|ya?ml|md|sql|csproj|props|targets|slnx?|properties|http)\b/;
const SHELLS = new Set(['Bash', 'PowerShell']);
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
    cur.usage.cache_creation_1h = Math.max(cur.usage.cache_creation_1h ?? 0, m.usage?.cache_creation?.ephemeral_1h_input_tokens ?? 0);
    cur.content.push(...(Array.isArray(m.content) ? m.content : []));
    byId.set(id, cur);
  }
  return [...byId.values()].filter(m => m.model !== '<synthetic>');
}

// Stream-json assistant events carry the usage known when the message started, so their output_tokens are partial.
// The final `result` event has the true totals per model. Missing output is spread over that model's messages by content
// size (an estimate that only affects the buckets, never the total); other missing usage (e.g. compaction calls, models
// that never show up as a message) is returned as extra entries. Session JSONL has no `result` event and needs none.
export function reconcileUsage(msgs, result) {
  const extra = [];
  for (const [model, t] of Object.entries(result?.modelUsage ?? {})) {
    const own = msgs.filter(m => m.model === model || m.model === t.canonicalModel);
    const gap = (total, key) => Math.max(0, (total ?? 0) - own.reduce((a, m) => a + (m.usage[key] ?? 0), 0));
    const usage = {
      input_tokens: gap(t.inputTokens, 'input_tokens'), output_tokens: gap(t.outputTokens, 'output_tokens'),
      cache_creation_input_tokens: gap(t.cacheCreationInputTokens, 'cache_creation_input_tokens'),
      cache_creation_1h: gap(t.cacheCreationEphemeral1hInputTokens, 'cache_creation_1h'),
      cache_read_input_tokens: gap(t.cacheReadInputTokens, 'cache_read_input_tokens'),
    };
    const sizes = own.map(m => JSON.stringify(m.content).length);
    const total = sizes.reduce((a, b) => a + b, 0);
    if (total) {
      own.forEach((m, i) => { m.usage.output_tokens = (m.usage.output_tokens ?? 0) + usage.output_tokens * sizes[i] / total; });
      usage.output_tokens = 0;
    }
    if (Object.values(usage).some(v => v > 0)) extra.push({ model: t.canonicalModel ?? model, usage });
  }
  return extra;
}

const resultSize = c => (typeof c === 'string' ? c : Array.isArray(c) ? c.map(b => b.text ?? '').join('') : JSON.stringify(c ?? '')).length;
const isNavTool = n => ['Grep', 'Glob', 'Read', 'LS'].includes(n) || n.startsWith('mcp__');

export function classifyTurn(msg) {
  const uses = msg.content.filter(b => b.type === 'tool_use');
  const cmd = u => (SHELLS.has(u.name) ? u.input?.command ?? '' : null);
  if (uses.some(u => EDIT_TOOLS.has(u.name) || SHELL_WRITE_RE.test(cmd(u) ?? '\0'))) return 'editing';
  if (uses.some(u => cmd(u) != null && VERIFY_RE.test(cmd(u)))) return 'verification';
  if (uses.some(u => isNavTool(u.name) || SHELLS.has(u.name))) return 'navigation';
  return 'other';
}

export function costOf(usage, rate) {
  if (!rate) return null;
  const M = 1e6;
  const w1h = Math.min(usage.cache_creation_1h ?? 0, usage.cache_creation_input_tokens);
  const write = (usage.cache_creation_input_tokens - w1h) * rate.cache_write + w1h * (rate.cache_write_1h ?? 2 * rate.input);
  return {
    plain: (usage.input_tokens * rate.input + usage.output_tokens * rate.output + write) / M,
    carry: (usage.cache_read_input_tokens * rate.cache_read) / M,
  };
}

/** Metrics for one phase transcript. `expectedModel` (from models.yaml) drives validity. */
export function phaseMetrics(text, { phase, expectedModel, pricing }) {
  const events = readJsonl(text);
  const msgs = assistantMessages(events);
  const result = [...events].reverse().find(e => e.type === 'result');
  const extra = reconcileUsage(msgs, result);
  const tokens = { input: 0, output: 0, cache_write: 0, cache_read: 0 };
  const calls = {}, bytes = {};
  const byBucket = { index: 0, navigation: 0, editing: 0, verification: 0, context_carry: 0, other: 0 };
  const perTurn = [];
  const readFiles = new Set(), touched = new Set();
  const wrongModels = new Set(), unpriced = new Set();
  const toolName = new Map();
  let cost = 0, priced = true;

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
      const f = b.input?.file_path ?? b.input?.notebook_path;
      if (f && b.name === 'Read') readFiles.add(f);
      if (f && EDIT_TOOLS.has(b.name)) touched.add(f);
    }
  }
  for (const { model, usage: u } of extra) {
    tokens.input += u.input_tokens; tokens.output += u.output_tokens;
    tokens.cache_write += u.cache_creation_input_tokens; tokens.cache_read += u.cache_read_input_tokens;
    const c = costOf(u, priceFor(pricing, model));
    if (!c) priced = false, unpriced.add(model);
    else { byBucket.other += c.plain; byBucket.context_carry += c.carry; cost += c.plain + c.carry; }
  }
  tokens.output = Math.round(tokens.output); // undo float noise from spreading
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
  const stamps = events.map(e => Date.parse(e.timestamp)).filter(Number.isFinite);
  // A session that waits on background subagents emits a `result` per resumed segment, each timing only that
  // segment: then the elapsed time is the span of the transcript.
  const resumed = events.filter(e => e.type === 'result').length > 1 && stamps.length > 1;
  const wall_s = !resumed && result?.duration_ms != null ? result.duration_ms / 1000
    : stamps.length > 1 ? (Math.max(...stamps) - Math.min(...stamps)) / 1000 : 0;

  return {
    phase, tokens, turns: msgs.length, compactions, wall_s,
    context: { peak: Math.max(0, ...perTurn), per_turn: perTurn },
    tools: { calls, bytes_returned: bytes, wasted_reads: wasted.length, wasted_files: wasted },
    cost: priced ? cost : null, cli_usd: result?.total_cost_usd ?? null, by_bucket: byBucket,
    models: [...new Set(msgs.map(m => m.model))],
    problems: [
      ...[...wrongModels].map(w => `phase ${phase}: message answered by "${w}", expected "${expectedModel}"`),
      ...[...unpriced].map(w => `no price for model "${w}" (fill benchmark/pricing.yaml)`),
      ...(result?.is_error ? [`phase ${phase}: session ended with an API error (${result.api_error ?? result.api_error_type ?? result.terminal_reason ?? 'unknown'})`] : []),
    ],
    errored: !!result?.is_error,
    // Context window the CLI ran each model with (e.g. 1000000), from the result event.
    context_window: Object.fromEntries(Object.entries(result?.modelUsage ?? {}).filter(([, u]) => u?.contextWindow).map(([m, u]) => [m, u.contextWindow])),
    wrong_model: wrongModels.size > 0,
    final_text: finalText,
  };
}

const add = (a, b) => { for (const [k, v] of Object.entries(b)) a[k] = (a[k] ?? 0) + v; return a; };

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
    valid: !phases.some(p => p.wrong_model || p.errored),
  };
}
