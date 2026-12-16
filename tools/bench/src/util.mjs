import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

export function quantile(xs, p) {
  const a = xs.filter(x => typeof x === 'number' && !Number.isNaN(x)).sort((x, y) => x - y);
  if (!a.length) return null;
  const i = (a.length - 1) * p, lo = Math.floor(i), hi = Math.ceil(i);
  return a[lo] + (a[hi] - a[lo]) * (i - lo);
}
export const median = xs => quantile(xs, 0.5);
export const iqr = xs => [quantile(xs, 0.25), quantile(xs, 0.75)];
export const sum = xs => xs.reduce((a, b) => a + (b ?? 0), 0);

export function globToRegExp(glob) {
  let re = '';
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i];
    if (c === '*' && glob[i + 1] === '*') { re += '.*'; i++; if (glob[i + 1] === '/') i++; }
    else if (c === '*') re += '[^/]*';
    else re += c.replace(/[.+?^${}()|[\]\\]/g, '\\$&');
  }
  return new RegExp(`^${re}$`);
}
export const matchesAny = (file, globs) => globs.some(g => globToRegExp(g).test(file));

export function readJsonl(text) {
  return text.split(/\r?\n/).filter(l => l.trim()).flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } });
}
export const readJson = f => JSON.parse(fs.readFileSync(f, 'utf8'));
export function writeJson(f, v) { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, JSON.stringify(v, null, 2) + '\n'); }

// Runs a shell command string; never throws. Returns { code, out, ms }.
export function sh(cmd, { cwd, env, timeoutMs = 3_600_000 } = {}) {
  const t = Date.now();
  const r = spawnSync(cmd, { cwd, shell: true, encoding: 'utf8', env: { ...process.env, ...env }, timeout: timeoutMs, maxBuffer: 256 * 1024 * 1024 });
  return { code: r.status ?? 1, out: (r.stdout ?? '') + (r.stderr ?? ''), ms: Date.now() - t };
}
export const git = (args, cwd) => sh(`git ${args}`, { cwd });
export const usd = x => (x == null ? 'n/a' : `$${x.toFixed(x < 1 ? 3 : 2)}`);
export const fmt = x => (x == null ? 'n/a' : Math.round(x).toLocaleString('en-US'));
