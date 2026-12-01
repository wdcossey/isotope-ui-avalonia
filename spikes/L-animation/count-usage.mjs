// Spike L (#234): how often upstream's samples call each animation API, to rank them.
// Run from the repository's root: node spikes/L-animation/count-usage.mjs [upstream folder, default upstream]
// Reads every .cs file under <upstream>/samples, blanks comments and string literals (the gallery pages show their
// code again as text, in raw or verbatim strings), and counts the calls `.Name(` per API, and the files that make one.
// It writes nothing.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

const upstream = process.argv[2] ?? 'upstream';
const root = join(upstream, 'samples');

const apis = [
  'Opacity', 'OpacityTransition', 'Scale', 'ScaleTransition', 'Rotation', 'RotationTransition', 'Translation',
  'TranslationTransition', 'TransformOrigin', 'CenterPoint', 'BackgroundTransition', 'Animate', 'Transition',
  'LayoutAnimation', 'SpringLayoutAnimation', 'InteractionStates', 'Keyframes', 'Stagger', 'ScrollLinked',
  'ConnectedAnimation', 'WithTransitions', 'ItemContainerTransitions',
];
// Calls by qualified name: the ambient scopes and the curves.
const qualified = [
  'AnimationScope.WithAnimation', 'AnimationScope.WithAnimationAsync', 'Animations.Animate', 'Curve.Spring',
  'Curve.Ease', 'Curve.Linear', 'Transition.Fade', 'Transition.Slide', 'Transition.Scale',
];

function* files(dir) {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) {
      if (name === 'bin' || name === 'obj') continue;
      yield* files(path);
    } else if (name.endsWith('.cs')) yield path;
  }
}

// Blanks comments and string literals (regular, verbatim, interpolated and raw), keeping the code around them and the
// code in an interpolated string's holes.
function code(text) {
  return scan(text, 0, false).out;
}

// Scans code from i. In a hole (inHole), stops at the brace that closes it and returns the index after it.
function scan(text, i, inHole) {
  let out = '';
  let depth = 0;
  while (i < text.length) {
    const c = text[i];
    const next = text[i + 1];
    if (inHole) {
      if (c === '{') depth++;
      else if (c === '}' && depth-- === 0) return { out, end: i + 1 };
    }
    if (c === '/' && next === '/') {
      while (i < text.length && text[i] !== '\n') i++;
      continue;
    }
    if (c === '/' && next === '*') {
      const end = text.indexOf('*/', i + 2);
      i = end < 0 ? text.length : end + 2;
      out += ' ';
      continue;
    }
    if (c === '\'') {
      // A char literal: '\'' or 'x'.
      const end = text[i + 1] === '\\' ? text.indexOf('\'', i + 3) : text.indexOf('\'', i + 2);
      i = end < 0 ? text.length : end + 1;
      out += ' ';
      continue;
    }
    const str = string(text, i);
    if (str) {
      out += ' ""' + str.holes;
      i = str.end;
      continue;
    }
    out += c;
    i++;
  }
  return { out, end: i };
}

// The string literal at i, if one starts there: its end, and the code of its holes (blanked in turn).
function string(text, i) {
  // A prefix: $, @, $@, @$, or $$ and more for raw interpolated strings. Only after a non-identifier character.
  if (i > 0 && /[A-Za-z0-9_]/.test(text[i - 1])) return null;
  let j = i;
  let verbatim = false;
  let interpolated = false;
  while (text[j] === '$' || text[j] === '@') {
    if (text[j] === '@') verbatim = true;
    else interpolated = true;
    j++;
  }
  if (text[j] !== '"') return null;
  let quotes = 0;
  while (text[j + quotes] === '"') quotes++;
  if (!verbatim && quotes >= 3) {
    // Raw: up to the same run of quotes. Its holes ({{ }} for $$) aren't scanned.
    const fence = '"'.repeat(quotes);
    const end = text.indexOf(fence, j + quotes);
    return { end: end < 0 ? text.length : end + quotes, holes: '' };
  }
  let holes = '';
  let k = j + 1;
  while (k < text.length) {
    const ch = text[k];
    if (verbatim && ch === '"' && text[k + 1] === '"') k += 2;
    else if (ch === '"') return { end: k + 1, holes };
    else if (!verbatim && ch === '\\') k += 2;
    else if (!verbatim && ch === '\n') return { end: k, holes };
    else if (interpolated && ch === '{' && text[k + 1] === '{') k += 2;
    else if (interpolated && ch === '{') {
      const hole = scan(text, k + 1, true);
      holes += ' ' + hole.out;
      k = hole.end;
    } else k++;
  }
  return { end: k, holes };
}

const counts = new Map([...apis, ...qualified].map(a => [a, { calls: 0, files: 0 }]));
let fileCount = 0;
for (const path of files(root)) {
  fileCount++;
  const source = code(readFileSync(path, 'utf8'));
  for (const api of apis) {
    // `.Name(` or `.Name<`, unless its qualifier is one counted separately (Animations.Animate, Transition.Scale).
    const re = new RegExp(`(?<!\\bAnimations|\\bTransition)\\.${api}\\s*[(<]`, 'g');
    const n = (source.match(re) ?? []).length;
    if (n > 0) {
      counts.get(api).calls += n;
      counts.get(api).files++;
    }
  }
  for (const name of qualified) {
    const re = new RegExp(`(?<![A-Za-z0-9_])${name.replace('.', '\\.')}\\b`, 'g');
    const n = (source.match(re) ?? []).length;
    if (n > 0) {
      counts.get(name).calls += n;
      counts.get(name).files++;
    }
  }
}

console.log(`${fileCount} sample files under ${root}; comments and strings blanked`);
console.log('api | calls | files');
for (const [api, { calls, files: f }] of counts) console.log(`${api} | ${calls} | ${f}`);
