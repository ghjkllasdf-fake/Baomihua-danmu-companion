import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import test from 'node:test';

test('actual Inno watcher lifecycle detects and releases the guardian mutex', async () => {
  const root = resolve(import.meta.dirname, '..');
  const folder = await mkdtemp(join(tmpdir(), 'DanmuWatcherLifecycle-'));
  const report = join(folder, 'result.txt');
  try {
    const compile = spawnSync(join(root, '.deps', 'inno', 'ISCC.exe'),
      ['--quiet', `/DReleaseDir=${folder}`, 'tests/inno/WatcherLifecycle.Tests.iss'],
      { cwd: root, windowsHide: true, encoding: 'utf8', timeout: 30000 });
    assert.equal(compile.status, 0, compile.stdout + compile.stderr);
    const run = spawnSync(join(folder, 'WatcherLifecycle.Tests.exe'),
      ['/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', `/REPORT=${report}`],
      { cwd: root, windowsHide: true, encoding: 'utf8', timeout: 30000 });
    assert.equal(run.status, 1, 'InitializeSetup exits before installation; its report is the test result.');
    const cases = (await readFile(report, 'utf8')).trim().split(/\r?\n/);
    assert.equal(cases.length, 4);
    assert.ok(cases.every(line => line.endsWith('=pass')), cases.join('\n'));
  } finally { await rm(folder, { recursive: true, force: true }); }
});
