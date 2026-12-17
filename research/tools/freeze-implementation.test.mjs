import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { collect, create, verify } from './freeze-implementation.mjs';

test('Source freeze preserves exact bytes, excludes private/output files, refuses overwrite and detects drift', async () => {
  const root = await fs.mkdtemp(path.join(os.tmpdir(), 'lexiloop-freeze-test-'));
  try {
    await fs.writeFile(path.join(root, 'README.md'), 'Source\r\n');
    await fs.writeFile(path.join(root, '.env'), 'PRIVATE_VALUE=synthetic');
    const output = path.join(root, 'snapshot.json');
    const inventory = ['README.md', '.env', 'node_modules/package.json', 'research/freezes/old.json'];
    assert.equal((await create(root, inventory, output)).files, 1);
    assert.deepEqual(await verify(root, inventory, output), { files: 1, matched: true });
    const frozen = JSON.parse(await fs.readFile(output, 'utf8'));
    assert.equal(Buffer.from(frozen.files[0].contentBase64, 'base64').toString(), 'Source\r\n');
    await assert.rejects(create(root, inventory, output), { code: 'EEXIST' });
    await fs.writeFile(path.join(root, 'README.md'), 'Changed\n');
    await assert.rejects(verify(root, inventory, output), /differs/);
    await fs.writeFile(path.join(root, 'README.md'), 'Source\r\n');
    await fs.writeFile(path.join(root, 'extra.cs'), '// new source\n');
    await assert.rejects(verify(root, [...inventory, 'extra.cs'], output), /differs/);
    await assert.rejects(collect(root, ['../escape.cs']), /Invalid snapshot path/);
    await fs.writeFile(path.join(root, 'unsafe.cs'), 'const string key = "sk-proj-' + 'A'.repeat(40) + '";');
    await assert.rejects(collect(root, ['unsafe.cs']), /Possible credential/);
  } finally {
    assert.equal(path.dirname(root), os.tmpdir());
    assert.match(path.basename(root), /^lexiloop-freeze-test-/);
    await fs.rm(root, { recursive: true });
  }
});
