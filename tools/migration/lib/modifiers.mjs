// Reads Reactor's modifiers from upstream's C# source (#173): each public extension method on an element, by name and the
// record it extends ("Element" for a modifier on any element). The migration analyzer reports one of these names past an
// unresolved link of a fluent chain, where nothing binds. Used by tools/migration/reactor-modifiers.mjs, and tested by
// test/modifiers.test.mjs.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { codeMask } from '../../sync/lib/csharp.mjs';

/** A file's text with comments, strings and char literals blanked (line breaks kept), so a pattern only sees code. */
function codeOnly(text) {
  const code = codeMask(text);
  let out = '';
  for (let i = 0; i < text.length; i++) out += code[i] || text[i] === '\n' || text[i] === '\r' ? text[i] : ' ';
  return out;
}

/** The index of the bracket that closes the one at `open` (same kind), or -1. */
function closing(text, open) {
  const pair = { '(': ')', '{': '}', '<': '>' }[text[open]];
  let depth = 0;
  for (let i = open; i < text.length; i++) {
    if (text[i] === text[open]) depth++;
    else if (text[i] === pair && --depth === 0) return i;
  }
  return -1;
}

/** A type's name without its namespace, type arguments, nullability or array brackets: Microsoft.X.ListViewElement<T>? is ListViewElement. */
function bare(type) {
  const t = type.trim().replace(/<[\s\S]*$/, '').replace(/[?\[\]\s]+$/g, '');
  return t.slice(t.lastIndexOf('.') + 1);
}

/** The first constraint of a type parameter in a where clause text (`where T : ButtonElement, new()`), or null. */
function constraint(clauses, parameter) {
  const m = new RegExp(`\\bwhere\\s+${parameter}\\s*:\\s*([^]*?)(?=\\bwhere\\b|$)`).exec(clauses);
  if (!m) return null;
  let depth = 0;
  let first = '';
  for (const c of m[1]) {
    if (c === '<') depth++;
    else if (c === '>') depth--;
    else if (c === ',' && depth === 0) break;
    first += c;
  }
  return bare(first);
}

/**
 * The modifiers a C# file declares, as { name, target }: a public static method of a public static class (not nested in
 * a non-public one) whose first parameter is `this` an element (a record named *Element, or Element), or a type
 * parameter constrained to one (`this T el where T : Element`).
 */
export function parseModifiers(text) {
  const src = codeOnly(text);
  // Classes and their bodies: a method is kept only when every class around it is public.
  const classes = [];
  for (const m of src.matchAll(/\b((?:(?:public|internal|private|protected|static|sealed|abstract|partial|file|unsafe|new)\s+)*)class\s+(\w+)[^{;]*\{/g)) {
    const open = m.index + m[0].length - 1;
    classes.push({ start: open, end: closing(src, open), isPublic: /\bpublic\b/.test(m[1]) });
  }
  const found = [];
  const method = /\bpublic\s+static\s+(?:[\w.?\[\]]+(?:\s*<[^;{}()=]*?>)?\??\s+)+?(\w+)\s*(<[^;{}()=]*?>)?\s*\(\s*(?:\[[^\]]*\]\s*)*this\s+((?:[\w.]+)(?:\s*<[^()]*?>)?\??)\s+@?\w+/g;
  for (const m of src.matchAll(method)) {
    const [, name, typeParameters, receiver] = m;
    const around = classes.filter(c => c.start < m.index && m.index < c.end);
    if (around.length === 0 || around.some(c => !c.isPublic)) continue;
    const open = src.indexOf('(', m.index + m[0].indexOf(name) + name.length);
    const close = closing(src, open);
    if (close < 0) continue;
    // The where clauses: from the parameter list's end to the body or the arrow.
    const rest = src.slice(close + 1);
    const clauses = rest.slice(0, rest.search(/\{|=>|;/));
    const receiverName = bare(receiver);
    const parameters = typeParameters ? typeParameters.slice(1, -1).split(',').map(p => p.trim().replace(/^(in|out)\s+/, '')) : [];
    const target = parameters.includes(receiverName) ? constraint(clauses, receiverName) : receiverName;
    if (target && (target === 'Element' || target.endsWith('Element'))) found.push({ name, target });
  }
  return found;
}

/** The modifiers of every .cs file under a folder, as [{ name, targets }] sorted by name, each target once, sorted. */
export function readModifiers(folder) {
  const byName = new Map();
  const files = fs.readdirSync(folder, { recursive: true }).filter(f => f.endsWith('.cs')).sort();
  for (const file of files) {
    if (file.split(path.sep).some(part => part === 'obj' || part === 'bin')) continue;
    for (const { name, target } of parseModifiers(fs.readFileSync(path.join(folder, file), 'utf8'))) {
      if (!byName.has(name)) byName.set(name, new Set());
      byName.get(name).add(target);
    }
  }
  return [...byName.keys()].sort(ordinal).map(name => ({ name, targets: [...byName.get(name)].sort(ordinal) }));
}

const ordinal = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** The table file's text: its other keys as they are, in their order, and the modifiers one per line in their place. */
export function writeModifierTable(existing, modifiers) {
  const marker = '\u0000modifiers\u0000';
  const text = JSON.stringify({ ...existing, modifiers: marker }, null, 2);
  const lines = modifiers.map(m => `    {"name": ${JSON.stringify(m.name)}, "targets": ${JSON.stringify(m.targets).replace(/,/g, ', ')}}`);
  const list = lines.length === 0 ? '[]' : `[\n${lines.join(',\n')}\n  ]`;
  return text.replace(JSON.stringify(marker), () => list) + '\n';
}

/** Why upstream/ can't be read for the table (missing, at another commit, changed), or null. Read-only git. */
export function upstreamProblem(root) {
  const lock = fs.readFileSync(path.join(root, 'UPSTREAM.lock'), 'utf8').match(/^baseline=([0-9a-f]{40})(?![0-9a-f])/m)?.[1];
  if (!lock) return "UPSTREAM.lock has no valid 'baseline=<40 hex>' line";
  const git = (...a) => spawnSync('git', ['-C', path.join(root, 'upstream'), ...a], { encoding: 'utf8' });
  const head = git('rev-parse', 'HEAD');
  if (head.status !== 0) return 'no upstream/ checkout';
  if (head.stdout.trim() !== lock) return `upstream/ is at ${head.stdout.trim().slice(0, 8)}, and UPSTREAM.lock is ${lock.slice(0, 8)}: check out the lock commit in upstream/`;
  const status = git('status', '--porcelain', '--', 'src/Reactor');
  if (status.status !== 0 || status.stdout.trim()) return 'upstream/src/Reactor has changes in its working tree';
  return null;
}
