// Tests of the release configuration (#240): which packages a release publishes, and the version an untagged build
// gets. node --test tools/packaging/test/. Reads the repo's files; no dotnet needed.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { PACKAGES, PUBLISHED } from '../lib/checks.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const read = (file) => readFileSync(path.join(REPO, file), 'utf8');

// SemVer 2.0.0 precedence of two versions (no build metadata), as NuGet orders them (labels case-insensitively): -1, 0
// or 1.
function compareVersions(a, b) {
  const split = (v) => { const i = v.indexOf('-'); return i < 0 ? [v, null] : [v.slice(0, i), v.slice(i + 1)]; };
  const [coreA, preA] = split(a), [coreB, preB] = split(b);
  const nums = (c) => c.split('.').map(Number);
  for (const [x, y] of nums(coreA).map((n, i) => [n, nums(coreB)[i]])) if (x !== y) return x < y ? -1 : 1;
  if (preA === null || preB === null) return preA === preB ? 0 : preA === null ? 1 : -1;
  const idsA = preA.toLowerCase().split('.'), idsB = preB.toLowerCase().split('.');
  for (let i = 0; i < Math.min(idsA.length, idsB.length); i++) {
    const x = idsA[i], y = idsB[i], nx = /^\d+$/.test(x), ny = /^\d+$/.test(y);
    if (x === y) continue;
    if (nx && ny) return Number(x) < Number(y) ? -1 : 1;
    if (nx !== ny) return nx ? -1 : 1;
    return x < y ? -1 : 1;
  }
  return Math.sign(idsA.length - idsB.length);
}

test('a release publishes the library, the desktop startup and the devtools only (#240)', () => {
  assert.deepEqual(PUBLISHED, ['Isotope.UI.Avalonia', 'Isotope.UI.Avalonia.Desktop', 'Isotope.UI.Devtools']);
  // The other two are still packed and checked on every push.
  assert.deepEqual(PACKAGES.filter((s) => !s.publish).map((s) => s.id), ['Isotope.UI.Migration', 'Isotope.UI.Mcp']);
});

test("release.yml publishes exactly the packages marked publish, each with its symbols", () => {
  const workflow = read('.github/workflows/release.yml').replace(/\r\n/g, '\n');
  const lists = [...workflow.matchAll(/^\s*PUBLISHED_PACKAGES:\s*(.+)$/gm)].map((m) => m[1].trim().split(/\s+/));
  assert.equal(lists.length, 1, 'release.yml sets PUBLISHED_PACKAGES once');
  assert.deepEqual(lists[0], PUBLISHED);
  // The workflow pushes each package's .snupkg with it (checkPackages fails a pack whose spec has symbols and no
  // .snupkg), and a published package's dependencies must be published too.
  for (const spec of PACKAGES.filter((s) => s.publish)) {
    assert.ok(spec.symbols, spec.id + ' has a symbols package');
    for (const dep of spec.dependsOn) assert.ok(PUBLISHED.includes(dep), spec.id + ' depends on ' + dep + ', which is not published');
  }
});

test('the version comparison orders pre-releases as SemVer does', () => {
  assert.equal(compareVersions('0.1.0-alpha.1', '0.1.0-alpha.1'), 0);
  assert.equal(compareVersions('0.1.0-alpha.1', '0.1.0-alpha.2'), -1);
  assert.equal(compareVersions('0.1.0-alpha.2', '0.1.0-alpha.10'), -1);
  assert.equal(compareVersions('0.1.0-alpha.1', '0.1.0-alpha.1.3'), -1);
  assert.equal(compareVersions('0.1.0-alpha.9', '0.1.0-preview.1'), -1);
  assert.equal(compareVersions('0.1.0-preview.0.12', '0.1.0-alpha.1'), 1); // the default before #240
  assert.equal(compareVersions('0.1.0-rc.1', '0.1.0'), -1);
  assert.equal(compareVersions('0.1.0-Alpha.1', '0.1.0-alpha.0.5'), 1);
  assert.equal(compareVersions('0.1.0', '0.1.1-alpha.0.1'), -1);
});

test('an untagged build orders below the first alpha, and a build after a tag below the next one (#240)', () => {
  const props = read('src/Directory.Build.props');
  const ids = props.match(/<MinVerDefaultPreReleaseIdentifiers>([^<]*)<\/MinVerDefaultPreReleaseIdentifiers>/)?.[1];
  const minimum = props.match(/<MinVerMinimumMajorMinor>([^<]*)<\/MinVerMinimumMajorMinor>/)?.[1];
  assert.equal(ids, 'alpha.0');
  assert.equal(minimum, '0.1');
  // MinVer: before any tag, <minimum>.0-<ids>.<height>; after a pre-release tag, <tag>.<height>.
  for (const height of [0, 1, 250]) {
    assert.equal(compareVersions(minimum + '.0-' + ids + '.' + height, '0.1.0-alpha.1'), -1, 'untagged at height ' + height);
    assert.equal(compareVersions('0.1.0-alpha.1.' + height, '0.1.0-alpha.2'), -1, 'after alpha.1 at height ' + height);
  }
});
