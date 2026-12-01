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

// Blanks comments and string literals (regular, verbatim, interpolated and raw), keeping the code around them.
function code(text) {
  let out = '';
  let i = 0;
  while (i < text.length) {
    const c = text[i];
    const next = text[i + 1];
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
    // A string's prefix: $, @, $@, @$, or $$ and more for raw interpolated strings.
    let j = i;
    let verbatim = false;
    while (text[j] === '$' || text[j] === '@') {
      if (text[j] === '@') verbatim = true;
      j++;
    }
    if (text[j] === '"' && (j > i || c === '"')) {
      let quotes = 0;
      while (text[j + quotes] === '"') quotes++;
      if (quotes >= 3) {
        const fence = '"'.repeat(quotes);
        const end = text.indexOf(fence, j + quotes);
        i = end < 0 ? text.length : end + quotes;
      } else if (quotes === 2) {
        i = j + 2; // the empty string ""
      } else if (verbatim) {
        let k = j + 1;
        while (k < text.length) {
          if (text[k] === '"' && text[k + 1] === '"') k += 2;
          else if (text[k] === '"') break;
          else k++;
        }
        i = k + 1;
      } else {
        let k = j + 1;
        while (k < text.length && text[k] !== '"' && text[k] !== '\n') k += text[k] === '\\' ? 2 : 1;
        i = k + 1;
      }
      out += ' ""';
      continue;
    }
    out += c;
    i++;
  }
  return out;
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
