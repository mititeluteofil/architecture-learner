// Blind human review: anonymised diff bundles, grade collection, merge into run records.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { BENCH, loadTask, runDir } from './config.mjs';
import { readJson, writeJson } from './util.mjs';
import { loadRuns } from './report.mjs';

export const CRITERIA = ['correctness', 'fit', 'readability', 'scope'];
const REVIEW = () => path.join(BENCH, 'review');
const blindId = r => crypto.createHash('sha1').update(`${r.arm}/${r.task}/${r.rep}-${r.person}`).digest('hex').slice(0, 6);

export function buildBundles() {
  const key = {};
  const rubric = fs.existsSync(path.join(BENCH, 'RUBRIC.md')) ? fs.readFileSync(path.join(BENCH, 'RUBRIC.md'), 'utf8') : '';
  for (const r of loadRuns().filter(r => r.env?.valid !== false)) {
    const diff = path.join(runDir(r.arm, r.task, r.rep, r.person), 'diff.patch');
    if (!fs.existsSync(diff)) continue;
    const id = blindId(r);
    key[id] = `${r.arm}/${r.task}/${r.rep}-${r.person}`;
    const body = `# Review ${id} — task ${r.task}\n\n## Task prompt\n\n${loadTask(r.task).prompt}\n\n## Rubric\n\n${rubric}\n\n## Diff\n\n\`\`\`diff\n${fs.readFileSync(diff, 'utf8')}\n\`\`\`\n`;
    fs.mkdirSync(path.join(REVIEW(), 'bundles', r.task), { recursive: true });
    fs.writeFileSync(path.join(REVIEW(), 'bundles', r.task, `${id}.md`), body);
  }
  writeJson(path.join(REVIEW(), '.key.json'), key); // do not open while reviewing
  return Object.keys(key).length;
}

export function recordGrade({ id, by, scores }) {
  const s = String(scores).split(',').map(Number);
  if (s.length !== CRITERIA.length || s.some(x => !(x >= 1 && x <= 5))) throw new Error(`--scores needs ${CRITERIA.length} numbers 1–5: ${CRITERIA.join(',')}`);
  writeJson(path.join(REVIEW(), 'grades', `${id}__${by}.json`), { id, by, ...Object.fromEntries(CRITERIA.map((c, i) => [c, s[i]])) });
}

export function applyGrades() {
  const keyFile = path.join(REVIEW(), '.key.json');
  const gradesDir = path.join(REVIEW(), 'grades');
  if (!fs.existsSync(keyFile) || !fs.existsSync(gradesDir)) return 0;
  const key = readJson(keyFile);
  const grades = fs.readdirSync(gradesDir).map(f => readJson(path.join(gradesDir, f)));
  let n = 0;
  for (const [id, ref] of Object.entries(key)) {
    const mine = grades.filter(g => g.id === id);
    if (!mine.length) continue;
    const [arm, task, rp] = ref.split('/');
    const file = path.join(BENCH, 'runs', arm, task, `${rp}.json`);
    const rec = readJson(file);
    rec.quality = { ...rec.quality, blind: mine };
    writeJson(file, rec); n++;
  }
  return n;
}
