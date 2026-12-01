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

// Not the `class` of a constraint (`where T : class`, or after a comma), which may end its line.
const classDeclaration = /(?<![:,]\s*)\b((?:(?:public|internal|private|protected|static|sealed|abstract|partial|file|unsafe|new)\s+)*)class\s+(\w+)[^{;]*\{/g;

/** The names of the classes a file declares public: a partial part with no access modifier is public when another part is. */
function publicClasses(src) {
  return [...src.matchAll(classDeclaration)].filter(m => /\bpublic\b/.test(m[1])).map(m => m[2]);
}

/**
 * The modifiers a C# file declares, as { name, target, chains }: a public static method of a public static class (not
 * nested in a non-public one) whose first parameter is `this` an element (a record named *Element, or Element), or a type
 * parameter constrained to one (`this T el where T : Element`). `chains`: it returns the type it is called on, so a
 * fluent chain goes on on the same record. A partial class part with no access modifier counts as public when its name
 * is in `publicNames` (another part is declared public).
 */
export function parseModifiers(text, publicNames = new Set()) {
  const src = codeOnly(text);
  // Classes and their bodies: a method is kept only when every class around it is public.
  const classes = [];
  for (const m of src.matchAll(classDeclaration)) {
    const open = m.index + m[0].length - 1;
    const access = /\b(public|internal|private|protected|file)\b/.exec(m[1])?.[1];
    const isPublic = access === 'public' || (access === undefined && /\bpartial\b/.test(m[1]) && publicNames.has(m[2]));
    classes.push({ start: open, end: closing(src, open), isPublic });
  }
  const found = [];
  const method = /\bpublic\s+static\s+((?:[\w.?\[\]]+(?:\s*<[^;{}()=]*?>)?\??\s+)+?)(\w+)\s*(<[^;{}()=]*?>)?\s*\(\s*(?:\[[^\]]*\]\s*)*this\s+((?:[\w.]+)(?:\s*<[^()]*?>)?\??)\s+@?\w+/g;
  for (const m of src.matchAll(method)) {
    const [, returns, name, typeParameters, receiver] = m;
    const around = classes.filter(c => c.start < m.index && m.index < c.end);
    if (around.length === 0 || around.some(c => !c.isPublic)) continue;
    const open = m.index + m[0].search(/\(\s*(?:\[[^\]]*\]\s*)*this\s/);
    const close = closing(src, open);
    if (close < 0) continue;
    // The where clauses: from the parameter list's end to the body or the arrow.
    const rest = src.slice(close + 1);
    const clauses = rest.slice(0, rest.search(/\{|=>|;/));
    const receiverName = bare(receiver);
    const parameters = typeParameters ? typeParameters.slice(1, -1).split(',').map(p => p.trim().replace(/^(in|out)\s+/, '')) : [];
    const target = parameters.includes(receiverName) ? constraint(clauses, receiverName) : receiverName;
    const returnType = bare(returns.trim().replace(/^(?:(?:async|extern|unsafe|new|partial|readonly)\s+)+/, ''));
    if (target && (target === 'Element' || target.endsWith('Element'))) found.push({ name, target, chains: returnType === receiverName });
  }
  return found;
}

/**
 * The modifiers of every .cs file under a folder, as [{ name, targets, chains? }] sorted by name, each target once,
 * sorted; `chains: false` when some declaration of the name doesn't return the type it is called on.
 */
export function readModifiers(folder) {
  const files = fs.readdirSync(folder, { recursive: true }).filter(f => f.endsWith('.cs'))
    .filter(f => !f.split(path.sep).some(part => part === 'obj' || part === 'bin')).sort()
    .map(f => fs.readFileSync(path.join(folder, f), 'utf8'));
  const publicNames = new Set(files.flatMap(text => publicClasses(codeOnly(text))));
  const byName = new Map();
  for (const text of files) {
    for (const { name, target, chains } of parseModifiers(text, publicNames)) {
      if (!byName.has(name)) byName.set(name, { targets: new Set(), chains: true });
      const entry = byName.get(name);
      entry.targets.add(target);
      entry.chains &&= chains;
    }
  }
  return [...byName.keys()].sort(ordinal).map(name => {
    const { targets, chains } = byName.get(name);
    return chains ? { name, targets: [...targets].sort(ordinal) } : { name, targets: [...targets].sort(ordinal), chains: false };
  });
}

const ordinal = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** The table file's text: its other keys as they are, in their order, and the modifiers one per line in their place. */
export function writeModifierTable(existing, modifiers) {
  const marker = '\u0000modifiers\u0000';
  const text = JSON.stringify({ ...existing, modifiers: marker }, null, 2);
  const lines = modifiers.map(m => `    {"name": ${JSON.stringify(m.name)}, "targets": ${JSON.stringify(m.targets).replace(/,/g, ', ')}${m.chains === false ? ', "chains": false' : ''}}`);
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
