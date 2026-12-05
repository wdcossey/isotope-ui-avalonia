import { after, test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { applyEdit, classify, normalize, runBreaks } from '../breaks.mjs';

const PASSED = 'Passed!  - Failed:     0, Passed:     2, Skipped:     0, Total:     2, Duration: 80 ms - Isotope.UI.Avalonia.Tests.dll (net10.0)';
const FAILED = 'Failed!  - Failed:     1, Passed:     1, Skipped:     0, Total:     2, Duration: 90 ms - Isotope.UI.Avalonia.Tests.dll (net10.0)';
const FAILED_TEST = '  Failed Isotope.UI.Avalonia.Tests.IconTests.A_font_icon [4 ms]';

const dirs = [];
after(() => { for (const d of dirs) fs.rmSync(d, { recursive: true, force: true }); });

function repo() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'breaks-'));
  dirs.push(dir);
  const git = (...a) => assert.equal(spawnSync('git', a, { cwd: dir }).status, 0, `git ${a.join(' ')}`);
  git('init', '-q');
  git('config', 'user.email', 'test@example.invalid');
  git('config', 'user.name', 'test');
  git('config', 'core.autocrlf', 'false'); // a Windows runner's checkout would otherwise restore the file with CRLF
  fs.mkdirSync(path.join(dir, 'src'));
  fs.writeFileSync(path.join(dir, 'src', 'a.cs'), 'x => modifier ?? member;\ny => modifier ?? member;\n');
  git('add', '.');
  git('commit', '-q', '-m', 'init');
  return dir;
}

const read = (dir) => fs.readFileSync(path.join(dir, 'src', 'a.cs'), 'utf8');

test('normalize fills the defaults and lists a single edit', () => {
  const [b] = normalize([{ name: 'B1', file: 'f.cs', find: 'a', replace: 'b', filter: 'X' }]);
  assert.equal(b.project, 'tests/Isotope.UI.Avalonia.Tests');
  assert.equal(b.framework, 'net10.0');
  assert.deepEqual(b.edits, [{ file: 'f.cs', find: 'a', replace: 'b', all: undefined }]);
});

test('normalize refuses a break with no filter, a repeated name, or an edit that changes nothing', () => {
  assert.throws(() => normalize([]), /non-empty/);
  assert.throws(() => normalize([{ name: 'B1', file: 'f', find: 'a', replace: 'b' }]), /filter/);
  assert.throws(() => normalize([{ name: 'B1', file: 'f', find: 'a', replace: 'a', filter: 'X' }]), /the same/);
  const b = { name: 'B1', file: 'f', find: 'a', replace: 'b', filter: 'X' };
  assert.throws(() => normalize([b, b]), /twice/);
});

test('applyEdit needs the text once, or "all"', () => {
  const text = 'a a b';
  assert.equal(applyEdit(text, { file: 'f', find: 'b', replace: 'c' }), 'a a c');
  assert.throws(() => applyEdit(text, { file: 'f', find: 'a', replace: 'c' }), /2 times/);
  assert.equal(applyEdit(text, { file: 'f', find: 'a', replace: 'c', all: true }), 'c c b');
  assert.throws(() => applyEdit(text, { file: 'f', find: 'z', replace: 'c' }), /is not in f/);
});

test('classify keeps the runner lines verbatim and catches only a failed run', () => {
  const caught = classify(`build output\n${FAILED_TEST}\n${FAILED}\n`, 1);
  assert.equal(caught.caught, true);
  assert.deepEqual(caught.lines, [FAILED_TEST, FAILED]);

  const passed = classify(`${PASSED}\n`, 0);
  assert.equal(passed.caught, false);
  assert.match(passed.verdict, /the tests passed/);
  assert.deepEqual(passed.lines, [PASSED]);

  const build = classify('src/a.cs(3,4): error CS1002: ; expected [x.csproj]\n', 1);
  assert.equal(build.caught, false);
  assert.equal(build.verdict, 'build error');
});

test('runBreaks applies each break, reports it, and restores the file', () => {
  const dir = repo();
  const seen = [];
  const breaks = normalize([
    { name: 'B1', why: 'member first', file: 'src/a.cs', find: 'modifier ?? member', replace: 'member ?? modifier', all: true, filter: 'X' },
    { name: 'B2', file: 'src/a.cs', find: 'y => ', replace: 'y => !', filter: 'Y' },
  ]);
  const log = [];
  const results = runBreaks(dir, breaks, {
    log: (l) => log.push(l),
    run: (root, b) => {
      seen.push(read(root));
      return b.name === 'B1' ? { output: `${FAILED_TEST}\n${FAILED}\n`, exitCode: 1 } : { output: `${PASSED}\n`, exitCode: 0 };
    },
  });
  assert.equal(seen[0], 'x => member ?? modifier;\ny => member ?? modifier;\n');
  assert.equal(seen[1], 'x => modifier ?? member;\ny => !modifier ?? member;\n');
  assert.deepEqual(results.map((r) => [r.name, r.caught]), [['B1', true], ['B2', false]]);
  assert.ok(log.includes(FAILED) && log.includes(PASSED) && log.includes(FAILED_TEST));
  assert.equal(log[0], '== B1: member first (src/a.cs)');
  assert.equal(read(dir), 'x => modifier ?? member;\ny => modifier ?? member;\n');
});

test('runBreaks restores the file when the run throws', () => {
  const dir = repo();
  const breaks = normalize([{ name: 'B1', file: 'src/a.cs', find: 'x', replace: 'z', filter: 'X' }]);
  assert.throws(() => runBreaks(dir, breaks, { log: () => {}, run: () => { throw new Error('boom'); } }), /boom/);
  assert.equal(read(dir), 'x => modifier ?? member;\ny => modifier ?? member;\n');
});

test('runBreaks refuses a tree with changes to tracked files', () => {
  const dir = repo();
  fs.writeFileSync(path.join(dir, 'src', 'a.cs'), 'work in progress\n');
  const breaks = normalize([{ name: 'B1', file: 'src/a.cs', find: 'work', replace: 'play', filter: 'X' }]);
  assert.throws(() => runBreaks(dir, breaks, { log: () => {}, run: () => assert.fail('ran') }), /commit or stash/);
  assert.equal(read(dir), 'work in progress\n');
});
