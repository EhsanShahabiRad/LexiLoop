import fs from 'node:fs/promises';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

export const version = 'lexiloop-thesis-source-v1';
export const canonical = ['AGENTS.md', ...[
  '01_LexiLoop_Product_Vision.md', '02_LexiLoop_Technical_Architecture.md',
  '03_LexiLoop_Development_Workflow.md', '04_LexiLoop_Active_Development_Log.md',
  '05_LexiLoop_Database_Schema.dbml', '06_LexiLoop_AI_Dictionary_Specification.md'
].map(name => 'Documents/' + name)];

export function selected(file) {
  return !/(^|\/)(?:node_modules|bin|obj|dist|artifacts|TestResults|\.git|\.cache)\//i.test(file)
    && !/^research\/(?:freezes|results)\//.test(file)
    && !/\/observations\//.test(file) && !/^Documents\/Reports\//.test(file)
    && !/(^|\/)\.env(?!\.example$)/.test(file)
    && !/(?:appsettings.*\.Local|secrets|credentials|serviceAccount).*\.json$/i.test(file)
    && (file.endsWith('.env.example') || /\.(?:cs|csproj|slnx|json|mjs|js|ts|tsx|html|css|md|dbml|props|targets|config|svg|png|ico|woff2?|ttf)$/.test(file)
      || file === '.gitignore');
}

function resolve(root, file) {
  if (typeof file !== 'string' || path.isAbsolute(file) || file.includes('\\')
    || file.split('/').some(part => part === '..' || part === '' || part === '.'))
    throw new Error('Invalid snapshot path');
  const resolved = path.resolve(root, file);
  if (!resolved.startsWith(path.resolve(root) + path.sep)) throw new Error('Invalid snapshot path');
  return resolved;
}

export async function collect(root, inventory) {
  const files = [];
  for (const file of [...new Set(inventory)].filter(selected).sort()) {
    const source = resolve(root, file);
    let bytes;
    try {
      if (!(await fs.lstat(source)).isFile()) throw new Error('Snapshot accepts regular files only: ' + file);
      bytes = await fs.readFile(source);
    } catch (error) { if (error.code === 'ENOENT') continue; throw error; }
    const text = bytes.toString('utf8');
    if (/\bsk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{32,}|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|\b(?:ghp_|github_pat_)[A-Za-z0-9_]{30,}/.test(text))
      throw new Error('Possible credential in snapshot input: ' + file);
    files.push({ path: file, bytes: bytes.length, contentBase64: bytes.toString('base64') });
  }
  return files;
}

export async function create(root, inventory, output) {
  const files = await collect(root, inventory);
  if (!files.length) throw new Error('Empty implementation snapshot');
  const snapshot = { version, implementation: 'thesis-stabilization-2026-12-13-v1',
    createdAtUtc: new Date().toISOString(), qualityStatus: 'not_linguistically_certified',
    paidRunAuthorized: false, comparison: 'Same frozen pilot plan/profiles/rubric; preserve the first run.',
    exclusions: 'Credentials, environment files, build/dependency output, databases, measurements and task reports.',
    files };
  await fs.writeFile(output, JSON.stringify(snapshot, null, 2) + '\n', { flag: 'wx' });
  return { files: files.length, sourceBytes: files.reduce((total, file) => total + file.bytes, 0) };
}

export async function verify(root, inventory, output) {
  const snapshot = JSON.parse(await fs.readFile(output, 'utf8'));
  if (snapshot.version !== version || !Array.isArray(snapshot.files) || !snapshot.files.length)
    throw new Error('Invalid implementation snapshot');
  const current = await collect(root, inventory);
  const stored = new Map();
  for (const file of snapshot.files) {
    resolve(root, file.path);
    if (!selected(file.path) || stored.has(file.path) || typeof file.contentBase64 !== 'string')
      throw new Error('Invalid snapshot file');
    const bytes = Buffer.from(file.contentBase64, 'base64');
    if (bytes.length !== file.bytes || bytes.toString('base64') !== file.contentBase64)
      throw new Error('Invalid snapshot bytes');
    stored.set(file.path, bytes);
  }
  const changed = [];
  for (const file of current) {
    const original = stored.get(file.path);
    if (!original || !original.equals(Buffer.from(file.contentBase64, 'base64'))) changed.push(file.path);
    stored.delete(file.path);
  }
  changed.push(...stored.keys());
  if (changed.length) throw new Error('Implementation differs from freeze: ' + changed.sort().join(', '));
  return { files: current.length, matched: true };
}

async function main() {
  const [action, output] = process.argv.slice(2);
  if (!['create', 'verify'].includes(action) || !output)
    throw new Error('Usage: node research/tools/freeze-implementation.mjs create|verify <new-source.json>');
  const root = fileURLToPath(new URL('../../', import.meta.url));
  const inventory = execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '-z'],
    { cwd: root, encoding: 'utf8', maxBuffer: 16_000_000 }).split('\0').filter(Boolean).concat(canonical);
  console.log(JSON.stringify(await (action === 'create' ? create : verify)(root, inventory, path.resolve(output))));
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url))
  main().catch(error => { console.error(error.message); process.exitCode = 1; });
