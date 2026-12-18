import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { phaseMetrics } from '../src/metrics.mjs';
import { archViolations } from '../src/grade.mjs';

test('context window per model comes from the result event', () => {
  const t = [
    { type: 'assistant', message: { id: 'm1', model: 'claude-test', usage: { input_tokens: 1, output_tokens: 1 }, content: [{ type: 'text', text: 'hi' }] } },
    { type: 'result', duration_ms: 1, modelUsage: { 'claude-test': { inputTokens: 1, outputTokens: 1, contextWindow: 1000000 } } },
  ].map(e => JSON.stringify(e)).join('\n');
  const m = phaseMetrics(t, { phase: 'plan', expectedModel: 'claude-test', pricing: { models: {} } });
  assert.deepEqual(m.context_window, { 'claude-test': 1000000 });
});

test('failed architecture tests are counted from .NET TRX results', () => {
  const ws = fs.mkdtempSync(path.join(os.tmpdir(), 'trx-'));
  fs.mkdirSync(path.join(ws, '.bench', 'trx'), { recursive: true });
  fs.writeFileSync(path.join(ws, '.bench', 'trx', 'r.trx'), `<TestRun><Results>
    <UnitTestResult testId="1" testName="Loan.Tests.ArchitectureTests.domain_has_no_infra_refs" outcome="Failed" />
    <UnitTestResult testId="2" testName="Loan.Tests.ArchitectureTests.adapters_depend_inward" outcome="Passed" />
    <UnitTestResult testId="3" testName="Loan.Tests.MoneyTests.rounds" outcome="Failed" />
  </Results></TestRun>`);
  assert.equal(archViolations(ws), 1);
  fs.rmSync(ws, { recursive: true, force: true });
});

test('subagent messages do not count toward the turn cap', async () => {
  const { isMainTurn } = await import('../src/runner.mjs');
  assert.equal(isMainTurn({ type: 'assistant', message: { id: 'm1' } }), true);
  assert.equal(isMainTurn({ type: 'assistant', message: { id: 'm2' }, parent_tool_use_id: 'toolu_1' }), false);
  assert.equal(isMainTurn({ type: 'user', message: { id: 'm3' } }), false);
});

test('shell writes count as editing, dotnet build/test as verification, PowerShell like Bash', async () => {
  const { classifyTurn } = await import('../src/metrics.mjs');
  const turn = (name, command) => ({ content: [{ type: 'tool_use', name, input: { command } }] });
  assert.equal(classifyTurn(turn('Bash', "cat > src/A.cs <<'EOF'\nclass A {}\nEOF")), 'editing');
  assert.equal(classifyTurn(turn('PowerShell', 'Set-Content -Path a.json -Value x')), 'editing');
  assert.equal(classifyTurn(turn('Bash', 'dotnet build --nologo 2>&1 | tail -5')), 'verification');
  assert.equal(classifyTurn(turn('PowerShell', 'dotnet test --nologo')), 'verification');
  assert.equal(classifyTurn(turn('PowerShell', 'Get-ChildItem src')), 'navigation');
  assert.equal(classifyTurn(turn('Bash', 'ls src > /dev/null')), 'navigation');
});

test('a graded run with an empty diff is invalid', async () => {
  const { computeMetrics } = await import('../src/runner.mjs');
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'run-'));
  const rec = computeMetrics(dir, { env: { valid: true }, quality: { diff: { files: 0, lines: 0 } } }, { models: {}, pricing: { models: {} } });
  assert.equal(rec.env.valid, false);
  assert.match(rec.env.problems.join(), /empty diff/);
  const ok = computeMetrics(dir, { env: { valid: true }, quality: { diff: { files: 3, lines: 10 } } }, { models: {}, pricing: { models: {} } });
  assert.equal(ok.env.valid, true);
  fs.rmSync(dir, { recursive: true, force: true });
});

test('architecture tests with a display name are found by class, once per test id', async () => {
  const { trxArchTests } = await import('../src/grade.mjs');
  const ws = fs.mkdtempSync(path.join(os.tmpdir(), 'trx-'));
  const trx = `<TestRun><Results>
    <UnitTestResult testId="a" testName="domain has no infra refs" outcome="Failed" />
    <UnitTestResult testId="b" testName="money rounds" outcome="Passed" />
  </Results><TestDefinitions>
    <UnitTest name="x" id="a"><TestMethod className="Loan.Tests.LoanArchitectureTest" name="x" /></UnitTest>
    <UnitTest name="y" id="b"><TestMethod className="Loan.Tests.MoneyTest" name="y" /></UnitTest>
  </TestDefinitions></TestRun>`;
  for (const d of ['trx', 'trx-regression']) { fs.mkdirSync(path.join(ws, d)); fs.writeFileSync(path.join(ws, d, 'r.trx'), trx); }
  assert.deepEqual(trxArchTests(ws), { total: 1, failed: 1 });
  fs.rmSync(ws, { recursive: true, force: true });
});

test('a session resumed by background subagents is timed by its transcript span, not its last result', () => {
  const t = [
    { type: 'assistant', timestamp: '2026-01-01T10:00:00Z', message: { id: 'm1', model: 'claude-test', usage: { input_tokens: 1, output_tokens: 1 }, content: [] } },
    { type: 'result', timestamp: '2026-01-01T10:05:00Z', duration_ms: 300_000 },
    { type: 'assistant', timestamp: '2026-01-01T10:20:00Z', message: { id: 'm2', model: 'claude-test', usage: { input_tokens: 1, output_tokens: 1 }, content: [] } },
    { type: 'result', timestamp: '2026-01-01T10:20:10Z', duration_ms: 10_000 },
  ].map(e => JSON.stringify(e)).join('\n');
  assert.equal(phaseMetrics(t, { phase: 'impl', expectedModel: 'claude-test', pricing: { models: {} } }).wall_s, 1210);
});
