// Reads Reactor's hooks, public types and factories from upstream's C# source (#191, #194, #215), for the migration's
// Reactor API table (src/Isotope.UI.Migration/Tables/reactor-api.json). The analyzer reports an unbound hook or type that
// is one of them and that Isotope doesn't have; the factories are for RenameTableTests (a Reactor factory that keeps its
// name in Isotope, #215). Used by tools/migration/reactor-api.mjs, and tested by test/reactorapi.test.mjs.
import fs from 'node:fs';
import path from 'node:path';
import { codeMask } from '../../sync/lib/csharp.mjs';

/** A file's text with comments, strings and char literals blanked (line breaks kept), so a pattern only sees code. */
function codeOnly(text) {
  const code = codeMask(text);
  let out = '';
  for (let i = 0; i < text.length; i++) out += code[i] || text[i] === '\n' || text[i] === '\r' ? text[i] : ' ';
  return out;
}

const modifierWords = '(?:(?:public|internal|private|protected|static|sealed|abstract|partial|file|unsafe|new|readonly|ref)\\s+)*';
// One of: a namespace (block or file-scoped), a type declaration (not `class` in a constraint, `where T : class`), a brace.
const token = new RegExp(
  `\\bnamespace\\s+[\\w.]+\\s*(?<nsEnd>[;{])`
  + `|(?<![:,]\\s*)(?<mods>\\b${modifierWords})(?<kind>class|struct|interface|enum|record(?:\\s+(?:class|struct))?)\\s+(?<name>[A-Za-z_]\\w*)`
  + `|(?<dmods>\\b${modifierWords})delegate\\s+[^;(){}]*?\\b(?<dname>[A-Za-z_]\\w*)\\s*(?:<[^;(){}]*>)?\\s*\\(`
  + `|(?<brace>[{}])`, 'g');

/**
 * The types a C# file declares (delegates included) and where their bodies are: [{ name, isPublic, partial, topLevel, start, end }]. `topLevel`:
 * declared in a namespace (or none), not inside another type. `start`/`end`: the body's braces (-1 for a body-less
 * `record R(int A);`).
 */
export function parseTypes(text) {
  const src = codeOnly(text);
  const stack = []; // 'ns', 'other', or a type
  const types = [];
  token.lastIndex = 0;
  for (let m; (m = token.exec(src));) {
    const g = m.groups;
    if (g.nsEnd !== undefined) {
      if (g.nsEnd === '{') stack.push('ns');
    } else if (g.name !== undefined) {
      const after = src.slice(token.lastIndex);
      const next = after.search(/[{;]/);
      const type = {
        name: g.name,
        isPublic: /\bpublic\b/.test(g.mods),
        partial: /\bpartial\b/.test(g.mods),
        topLevel: stack.every(s => s === 'ns'),
        start: -1,
        end: -1,
      };
      types.push(type);
      if (next >= 0 && after[next] === '{') {
        type.start = token.lastIndex + next;
        stack.push(type);
        token.lastIndex = type.start + 1;
      }
    } else if (g.dname !== undefined) {
      // A delegate type (not an anonymous method, `delegate (int x) { }`, which has no name before its parameters).
      types.push({ name: g.dname, isPublic: /\bpublic\b/.test(g.dmods), partial: false, topLevel: stack.every(s => s === 'ns'), start: -1, end: -1 });
    } else if (g.brace === '{') stack.push('other');
    else {
      const top = stack.pop();
      if (top && typeof top === 'object') top.end = m.index;
    }
  }
  return types;
}

/**
 * The hooks a C# file declares: a method named Use + a capital, declared public in a class named RenderContext, public or
 * protected in a class named Component (Component and Component&lt;TProps&gt;), or a public static extension method on
 * RenderContext (`this RenderContext ctx`).
 */
export function parseHooks(text) {
  const src = codeOnly(text);
  const types = parseTypes(text).filter(t => t.start >= 0);
  const found = new Set();
  for (const m of src.matchAll(/\b(Use[A-Z]\w*)\s*(?:<[^;{}=]*?>)?\s*\(/g)) {
    if (src[m.index - 1] === '.') continue; // a call: x.UseState(
    // The declaration before the name, from the last statement or brace: a call has none with an access modifier, or
    // follows an `=`/`=>` (an expression-bodied member's body).
    const before = src.slice(0, m.index);
    const from = Math.max(before.lastIndexOf(';'), before.lastIndexOf('{'), before.lastIndexOf('}'));
    // Its attributes first: an attribute's named argument ([Obsolete(DiagnosticId = "X")]) is no body.
    const declaration = before.slice(from + 1).replace(/^\s*(?:\[[^\]]*\]\s*)*/, '');
    if (declaration.includes('=')) continue;
    const access = /^(public|protected)\b/.exec(declaration)?.[1];
    if (!access) continue;
    const around = types.filter(t => t.start < m.index && m.index < t.end).sort((a, b) => b.start - a.start)[0];
    if (!around) continue;
    const open = m.index + m[0].length - 1;
    const parameters = src.slice(open + 1, open + 200);
    const isExtension = /^\s*this\s+(?:[\w.]+\.)?RenderContext\s/.test(parameters) && /\bstatic\b/.test(declaration);
    if ((around.name === 'RenderContext' && access === 'public') || around.name === 'Component' || (isExtension && access === 'public'))
      found.add(m[1]);
  }
  return [...found];
}

/**
 * The factories a C# file declares: the public static methods of a top-level class named Factories (upstream's
 * `public static partial class Factories`, in Dsl.cs and beside the controls), by name.
 */
export function parseFactories(text) {
  const src = codeOnly(text);
  const classes = parseTypes(text).filter(t => t.name === 'Factories' && t.topLevel && t.start >= 0);
  const found = new Set();
  for (const c of classes) {
    // Members directly in the class body: brace depth 0 within it, so a lambda's or a nested type's methods aren't counted.
    let depth = 0;
    let statement = '';
    for (let i = c.start + 1; i < c.end; i++) {
      const ch = src[i];
      if (ch === '{' || ch === '}' || ch === ';' || (ch === '=' && src[i + 1] === '>')) {
        if (depth === 0) {
          // A method declaration ends at its body or its expression body: public static <type> Name<...>(...). Its name
          // is the last word before the parameters once the type arguments are gone (ItemsRepeaterElement<T> ItemsRepeater<T>(...)).
          // Preprocessor lines (#region, #if) before it aren't part of it; the modifiers come in either order.
          const declaration = statement.replace(/^[ \t]*#.*$/gm, '');
          const head = /^\s*(?:\[[^\]]*\]\s*)*(?:public\s+static|static\s+public)\s+(?!class\b|partial\b)([^(]*)\(/.exec(declaration)?.[1];
          let plain = head ?? '';
          for (let before = ''; before !== plain;) { before = plain; plain = plain.replace(/<[^<>]*>/g, ''); }
          const name = /\b([A-Z]\w*)\s*$/.exec(plain)?.[1];
          if (name && (ch === '{' || ch === '=')) found.add(name);
          statement = '';
        }
        if (ch === '{') depth++;
        else if (ch === '}') depth--;
        else if (ch === '=') i++;
        continue;
      }
      if (depth === 0) statement += ch;
    }
  }
  return [...found];
}

const ordinal = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** Reactor's hooks, public top-level types and factories in every .cs file under a folder, each sorted, each name once. */
export function readReactorApi(folder) {
  const files = fs.readdirSync(folder, { recursive: true }).filter(f => f.endsWith('.cs'))
    .filter(f => !f.split(path.sep).some(part => part === 'obj' || part === 'bin')).sort()
    .map(f => fs.readFileSync(path.join(folder, f), 'utf8'));
  // A partial type is public when one of its parts says so (a part with no access modifier takes it from the others).
  const types = new Set(files.flatMap(text => parseTypes(text).filter(t => t.topLevel && t.isPublic)).map(t => t.name));
  const hooks = new Set(files.flatMap(parseHooks));
  const factories = new Set(files.flatMap(parseFactories));
  return { hooks: [...hooks].sort(ordinal), types: [...types].sort(ordinal), factories: [...factories].sort(ordinal) };
}

/** The table file's text: its other keys as they are, in their order, and the hooks, types and factories lists in their place. */
export function writeApiTable(existing, api) {
  const list = names => {
    if (names.length === 0) return '[]';
    // Several names to a line, at most 120 characters, so the file stays readable.
    const lines = [];
    let line = '';
    for (const n of names.map(x => JSON.stringify(x))) {
      if (line && line.length + n.length + 2 > 115) {
        lines.push(line + ',');
        line = '';
      }
      line += (line ? ', ' : '') + n;
    }
    lines.push(line);
    return `[\n${lines.map(l => '    ' + l).join('\n')}\n  ]`;
  };
  const markers = { hooks: '\u0000hooks\u0000', types: '\u0000types\u0000', factories: '\u0000factories\u0000' };
  const text = JSON.stringify({ ...existing, hooks: markers.hooks, types: markers.types, factories: markers.factories }, null, 2);
  return text.replace(JSON.stringify(markers.hooks), () => list(api.hooks)).replace(JSON.stringify(markers.types), () => list(api.types))
    .replace(JSON.stringify(markers.factories), () => list(api.factories)) + '\n';
}
