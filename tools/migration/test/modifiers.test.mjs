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
    { name: 'Padding', target: 'Element' },
    { name: 'Grid', target: 'Element' },
    { name: 'Click', target: 'ButtonElement' },
    { name: 'ItemClick', target: 'TemplatedListViewElement' },
    { name: 'Bold', target: 'TextBlockElement' },
    { name: 'Key', target: 'Element' },
    { name: 'Nullable', target: 'Element' },
  ]);
});

test('a folder gives each name once, with its targets sorted, the names sorted', () => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'modifiers-'));
  try {
    fs.mkdirSync(path.join(folder, 'Elements'));
    fs.mkdirSync(path.join(folder, 'obj'));
    fs.writeFileSync(path.join(folder, 'Elements', 'A.cs'), 'public static class A { public static SliderElement Header(this SliderElement el, string h) => el; public static T Width<T>(this T el, double w) where T : Element => el; }');
    fs.writeFileSync(path.join(folder, 'B.cs'), 'public static class B { public static ComboBoxElement Header(this ComboBoxElement el, string h) => el; }');
    fs.writeFileSync(path.join(folder, 'obj', 'C.cs'), 'public static class C { public static T Built<T>(this T el) where T : Element => el; }');
    assert.deepEqual(readModifiers(folder), [
      { name: 'Header', targets: ['ComboBoxElement', 'SliderElement'] },
      { name: 'Width', targets: ['Element'] },
    ]);
  } finally {
    fs.rmSync(folder, { recursive: true, force: true });
  }
});

test('the table keeps its other keys and lists one modifier per line', () => {
  const text = writeModifierTable({ about: 'a', version: 1, modifiers: [] }, [{ name: 'Header', targets: ['ComboBoxElement', 'SliderElement'] }]);
  assert.equal(text, '{\n  "about": "a",\n  "version": 1,\n  "modifiers": [\n    {"name": "Header", "targets": ["ComboBoxElement", "SliderElement"]}\n  ]\n}\n');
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
