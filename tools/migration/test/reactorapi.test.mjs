// Tests of the Reactor API table's reader (#191, #194): node --test tools/migration/test/. Made-up C# in the shape of
// upstream's, then the table in the repo against its own writer and, where upstream/ is at UPSTREAM.lock's baseline (CI's
// samples job), against upstream's source.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { upstreamProblem } from '../lib/modifiers.mjs';
import { parseFactories, parseHooks, parseTypes, readReactorApi, writeApiTable } from '../lib/reactorapi.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const tableFile = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'reactor-api.json');

test('the public types declared outside another type are found, in either kind of namespace', () => {
  const fileScoped = `
    namespace Microsoft.UI.Reactor.Core;
    /// <summary>public class InComment {}</summary>
    public static class StandardCommand { public sealed class Nested { } }
    public sealed record SymbolIconData(string Symbol) : IconData;
    public enum Kind : byte { A, B }
    internal class Hidden { }
    public readonly record struct Point(double X, double Y);
    public interface IThing { }
    public abstract partial record Element { }
    partial record Element { }
    public class Generic<T> where T : class, new() { void M() { var s = "public class InString {}"; Action a = delegate (int x) { }; } }
    public delegate Element RenderErrorHandler(Exception e);
    internal delegate void Hidden2<T>(T value);`;
  const names = parseTypes(fileScoped).filter(t => t.topLevel).map(t => [t.name, t.isPublic]);
  assert.deepEqual(names, [
    ['StandardCommand', true], ['SymbolIconData', true], ['Kind', true], ['Hidden', false], ['Point', true],
    ['IThing', true], ['Element', true], ['Element', false], ['Generic', true], ['RenderErrorHandler', true], ['Hidden2', false],
  ]);
  const block = `
    namespace Microsoft.UI.Reactor { namespace Inner { public class Deep { public class Nested { } } } }`;
  assert.deepEqual(parseTypes(block).map(t => [t.name, t.topLevel]), [['Deep', true], ['Nested', false]]);
});

test("the hooks are RenderContext's public Use* methods, Component's public or protected ones, and extensions on RenderContext", () => {
  const source = `
    namespace Microsoft.UI.Reactor.Core;
    public sealed class RenderContext
    {
        public (T Value, Action<T> Set) UseState<T>(T initial) => default;
        public bool UseIsDarkTheme() => UseColorScheme() == ColorScheme.Dark;
        public bool UseWrapper() => UseCalledOnly();
        public ColorScheme UseColorScheme()
        {
            var x = UseNotDeclared();
            return default;
        }
        internal void UseInternal() { }
        private void UsePrivate() { }
        public void NotAHook() { }
    }
    public abstract class Component
    {
        protected bool UseReducedMotion() => Context.UseReducedMotion();
        [Obsolete] public void UseAttributed() { }
        [Obsolete(DiagnosticId = "R1")] public bool UseNamedArgument() => true;
    }
    public static class Hooks
    {
        public static bool UseDevtools(this RenderContext ctx) => false;
        public static bool UseOther(this Window w) => false;
    }
    public sealed class Service { public void UseSomething() { } }`;
  assert.deepEqual(parseHooks(source).sort(), ['UseAttributed', 'UseColorScheme', 'UseDevtools', 'UseIsDarkTheme', 'UseNamedArgument', 'UseReducedMotion', 'UseState', 'UseWrapper']);
});

test("the factories are the public static methods of a top-level class named Factories, by name", () => {
  const source = `
    namespace Microsoft.UI.Reactor;
    public static partial class Factories
    {
        public static TextBlockElement TextBlock(string text) => new(text);
        public static ItemsRepeaterElement<T> ItemsRepeater<T>(IReadOnlyList<T> items, Func<T, Element> view)
        {
            Func<int, Element> local = i => Other(i); // a call in a body: no factory
            return new(items, view);
        }
        [Obsolete("use B")] public static ComponentElement<Dictionary<string, int>> Generic<TKey, TValue>() where TKey : notnull => default!;
        public static readonly int NotAMethod = 1;
        internal static Element Hidden() => default!;
        private static Element AlsoHidden() => default!;
        public static class Nested { public static Element NestedFactory() => default!; }
        public static Element Twice(int a) => default!;
        public static Element Twice(string b) => default!;
        #region More
        static public Element AfterRegion() => default!;
        #endregion
    }
    public static class Other { public static Element NotFactories() => default!; }`;
  assert.deepEqual(parseFactories(source).sort(), ['AfterRegion', 'Generic', 'ItemsRepeater', 'TextBlock', 'Twice']);
});

test('a partial type is public when one of its parts is', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'reactorapi-'));
  try {
    fs.writeFileSync(path.join(dir, 'a.cs'), 'namespace N; public partial class Shared { }\ninternal class Hidden { }');
    fs.writeFileSync(path.join(dir, 'b.cs'), 'namespace N; partial class Shared { }\npartial class OnlyHere { }');
    assert.deepEqual(readReactorApi(dir).types, ['Shared']);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test("the table is its own writer's output, and its notes name listed hooks and types", () => {
  const text = fs.readFileSync(tableFile, 'utf8').replace(/\r\n/g, '\n');
  const table = JSON.parse(text);
  assert.equal(writeApiTable(table, { hooks: table.hooks, types: table.types, factories: table.factories }), text);
  for (const name of Object.keys(table.notes.hooks)) assert.ok(table.hooks.includes(name), name);
  for (const name of Object.keys(table.notes.types)) assert.ok(table.types.includes(name), name);
});

test("the table's hooks, types and factories are upstream's", { skip: upstreamProblem(repo) ?? false }, () => {
  const table = JSON.parse(fs.readFileSync(tableFile, 'utf8'));
  const api = readReactorApi(path.join(repo, 'upstream', 'src', 'Reactor'));
  assert.deepEqual(table.hooks, api.hooks);
  assert.deepEqual(table.types, api.types);
  assert.deepEqual(table.factories, api.factories);
});
