// Tests of the Reactor modifier table's reader (#173): node --test tools/migration/test/. Made-up C# in the shape of
// upstream's extension classes, then the table in the repo against its own writer and, where upstream/ is at
// UPSTREAM.lock's baseline (CI's samples job), against upstream's source.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseModifiers, readModifiers, upstreamProblem, writeModifierTable } from '../lib/modifiers.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const tableFile = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'reactor-modifiers.json');

test('an extension method on an element, or on a type parameter constrained to one, is a modifier', () => {
  const source = `
    namespace Microsoft.UI.Reactor;
    public static partial class ElementExtensions
    {
        /// <summary>Not public static T Commented<T>(this T el) where T : Element.</summary>
        public static T Padding<T>(this T el, double uniform) where T : Element => el with { };
        public static T Grid<T>(
            this T el,
            int row = 0) where T : Element
        {
            var s = "public static T InString<T>(this T el) where T : Element";
            return el;
        }
        public static ButtonElement Click(this ButtonElement el, Action a) => el;
        public static TemplatedListViewElement<T> ItemClick<T>(this TemplatedListViewElement<T> el, Action<T> a) => el;
        public static TB Bold<TB>(this TB el) where TB : TextBlockElement, new() => el;
        public static Core.Element Key(this Core.Element el, string key) => el;
        public static T? Nullable<T>(this T? el) where T : Element => el;
        public static int Count(this string s) => 0;
        public static RenderContext Hook(this RenderContext ctx) => ctx;
        internal static T Hidden<T>(this T el) where T : Element => el;
        static T Private<T>(this T el) where T : Element => el;
        public static T NotExtension<T>(T el) where T : Element => el;
    }
    internal static class Helper
    {
        public static T Internal<T>(this T el) where T : Element => el;
    }`;
  assert.deepEqual(parseModifiers(source), [
    { name: 'Padding', target: 'Element', chains: true },
    { name: 'Grid', target: 'Element', chains: true },
    { name: 'Click', target: 'ButtonElement', chains: true },
    { name: 'ItemClick', target: 'TemplatedListViewElement', chains: true },
    { name: 'Bold', target: 'TextBlockElement', chains: true },
    { name: 'Key', target: 'Element', chains: true },
    { name: 'Nullable', target: 'Element', chains: true },
  ]);
});

test("a method that returns another type than its receiver's doesn't chain", () => {
  const source = `
    public static class S
    {
        public static SemanticElement Semantics(this Element el, string role) => new(el);
        public static Task<bool> ValidateAsync<T>(this T el) where T : Element => Task.FromResult(true);
        public static void Focus(this TextBoxElement el) { }
        public static async Task<TextBoxElement> Later(this TextBoxElement el) => el;
    }`;
  assert.deepEqual(parseModifiers(source), [
    { name: 'Semantics', target: 'Element', chains: false },
    { name: 'ValidateAsync', target: 'Element', chains: false },
    { name: 'Focus', target: 'TextBoxElement', chains: false },
    { name: 'Later', target: 'TextBoxElement', chains: false },
  ]);
});

test("a constraint's class keyword at a line end is no class declaration", () => {
  const source = `
    public static class S
    {
        public static T Ref<T>(this T el, object o) where T : Element where TOther : class
        {
            return el;
        }
        public static T Next<T>(this T el) where T : Element => el;
    }`;
  assert.deepEqual(parseModifiers(source).map(m => m.name), ['Ref', 'Next']);
});

test('a partial class part with no access modifier is public when another part is', () => {
  const part = 'static partial class ElementExtensions { public static T Foo<T>(this T el) where T : Element => el; }';
  assert.deepEqual(parseModifiers(part), []);
  assert.deepEqual(parseModifiers(part, new Set(['ElementExtensions'])), [{ name: 'Foo', target: 'Element', chains: true }]);
  // An explicit internal part stays internal.
  assert.deepEqual(parseModifiers('internal ' + part, new Set(['ElementExtensions'])), []);
});

test('a folder gives each name once, with its targets sorted, the names sorted', () => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'modifiers-'));
  try {
    fs.mkdirSync(path.join(folder, 'Elements'));
    fs.mkdirSync(path.join(folder, 'obj'));
    fs.writeFileSync(path.join(folder, 'Elements', 'A.cs'), 'public static class A { public static SliderElement Header(this SliderElement el, string h) => el; public static T Width<T>(this T el, double w) where T : Element => el; }');
    fs.writeFileSync(path.join(folder, 'B.cs'), 'public static class B { public static ComboBoxElement Header(this ComboBoxElement el, string h) => el; public static Element Wrap(this ComboBoxElement el) => el; }');
    fs.writeFileSync(path.join(folder, 'D1.cs'), 'public static partial class D { public static Element Wrap(this SliderElement el) => el; }');
    fs.writeFileSync(path.join(folder, 'D2.cs'), 'static partial class D { public static T Size<T>(this T el) where T : Element => el; }');
    fs.writeFileSync(path.join(folder, 'obj', 'C.cs'), 'public static class C { public static T Built<T>(this T el) where T : Element => el; }');
    assert.deepEqual(readModifiers(folder), [
      { name: 'Header', targets: ['ComboBoxElement', 'SliderElement'] },
      { name: 'Size', targets: ['Element'] },
      { name: 'Width', targets: ['Element'] },
      { name: 'Wrap', targets: ['ComboBoxElement', 'SliderElement'], chains: false },
    ]);
  } finally {
    fs.rmSync(folder, { recursive: true, force: true });
  }
});

test('the table keeps its other keys and lists one modifier per line', () => {
  const text = writeModifierTable({ about: 'a', version: 1, modifiers: [] }, [{ name: 'Header', targets: ['ComboBoxElement', 'SliderElement'] }]);
  assert.equal(text, '{\n  "about": "a",\n  "version": 1,\n  "modifiers": [\n    {"name": "Header", "targets": ["ComboBoxElement", "SliderElement"]}\n  ]\n}\n');
  assert.equal(writeModifierTable({ modifiers: [] }, [{ name: 'GetFocus', targets: ['Element'], chains: false }]),
    '{\n  "modifiers": [\n    {"name": "GetFocus", "targets": ["Element"], "chains": false}\n  ]\n}\n');
  assert.equal(writeModifierTable({ modifiers: [] }, []), '{\n  "modifiers": []\n}\n');
});

test("the repo's table is as its writer writes it", () => {
  const text = fs.readFileSync(tableFile, 'utf8').replace(/\r\n/g, '\n');
  const table = JSON.parse(text);
  assert.equal(writeModifierTable(table, table.modifiers), text);
  assert.ok(table.modifiers.length > 0);
});

test("the repo's table is upstream's modifiers, where upstream/ is at the baseline", t => {
  const problem = upstreamProblem(repo);
  if (problem) {
    t.skip(problem);
    return;
  }
  const table = JSON.parse(fs.readFileSync(tableFile, 'utf8'));
  assert.deepEqual(table.modifiers, readModifiers(path.join(repo, 'upstream', 'src', 'Reactor')),
    'run node tools/migration/reactor-modifiers.mjs and review the diff');
});
