import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { loadTransforms, applyTransforms, checkTransformTargets, transformFile, rulesFor } from '../lib/transforms.mjs';
import { makeFixture, SAMPLE } from './fixture.mjs';

test('a transform rewrites with its groups and counts hits', () => {
  const [rule] = loadTransforms(SAMPLE.transforms);
  const r = applyTransforms([rule], 'f.cs', 'a Microsoft.UI.Xaml.UIElement b Microsoft.UI.Xaml.UIElement');
  assert.equal(r.text, 'a UIElement b UIElement');
  assert.deepEqual(r.hits, { 'drop-ns': 2 });
  assert.deepEqual(r.errors, []);
});

test('a transform that no longer matches a listed file is an error', () => {
  const [rule] = loadTransforms(SAMPLE.transforms);
  const r = applyTransforms([rule], 'src/Lib/Core/Engine.cs', 'class Engine { UIElement e; }');
  assert.equal(r.errors.length, 1);
  assert.match(r.errors[0], /transform drop-ns no longer matches src\/Lib\/Core\/Engine\.cs/);
});

test('transform targets must exist and be tier 2; bad rules are rejected', () => {
  const rules = loadTransforms({ rules: [{ id: 'x', find: 'a', replace: 'b', files: ['one.cs', 'two.cs'] }] });
  const errors = checkTransformTargets(rules, new Map([['one.cs', { tier: 1 }]]), new Set(['one.cs']));
  assert.equal(errors.length, 2);
  assert.match(errors[0], /one\.cs, which is tier 1/);
  assert.match(errors[1], /two\.cs, which is not in upstream/);
  assert.match(checkTransformTargets(rules, new Map(), new Set(['one.cs']))[0], /one\.cs, which matches no tier map rule/);
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', find: '(', replace: '', files: ['a'] }] }), /bad regex/);
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', find: 'a', replace: '', files: [] }] }), /must list/);
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', Find: 'a', replace: '', files: ['a'] }] }), /exactly one of "find" or "drop"/);
});

test('replacements: $$ is a literal $, and $0 or a group "find" lacks is rejected', () => {
  const [r] = loadTransforms({ rules: [{ id: 'x', find: '(a)', replace: '$$$1', files: ['f'] }] });
  assert.equal(applyTransforms([r], 'f', 'bab').text, 'b$ab');
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', find: '(a)', replace: '$0', files: ['f'] }] }), /uses \$0/);
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', find: '(a)', replace: '$2', files: ['f'] }] }), /uses \$2, but "find" has 1 groups/);
  assert.throws(() => loadTransforms({ rules: [{ id: 'x', find: '(a)', replace: '$10', files: ['f'] }] }), /uses \$10/);
});

test('the tracked notice transform keeps Yoga and drops the WinUIEx section', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const rule = rules.find((r) => r.id === 'drop-winuiex-notice');
  const dash = '-'.repeat(54);
  const text = 'Head\n\n\n--- Yoga ---\nMIT\nCopyright (c) Meta\n' + dash + '\n\n\n------------------- WinUIEx -------------------------\nMIT\nCopyright (c) A Person\n' + dash;
  const r = applyTransforms([rule], 'n.txt', text);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, 'Head\n\n\n--- Yoga ---\nMIT\nCopyright (c) Meta\n' + dash);
});

test('sync fails when a rule now matches a vendored file it does not list', () => {
  const f = makeFixture(SAMPLE);
  try {
    const next = f.commit({ 'src/Lib/Core/Plain.cs': 'class Plain { Microsoft.UI.Xaml.UIElement e; }\n' }, 'Use UIElement (#5)');
    const r = f.sync(next);
    assert.equal(r.code, 1);
    assert.match(r.err, /transform drop-ns matches src\/Lib\/Core\/Plain\.cs, which it does not list/);
  } finally { f.cleanup(); }
});

test('a transform that matches an empty string is an error, not a silent rewrite', () => {
  const rules = loadTransforms({ rules: [{ id: 'x', find: 'z*', replace: 'Q', files: ['f.cs'] }] });
  const r = applyTransforms(rules, 'f.cs', 'abc');
  assert.match(r.errors[0], /transform x matches an empty string in f\.cs/);
});

test('sync applies transforms to tier 2 files and names them in the header', () => {
  const f = makeFixture(SAMPLE);
  try {
    assert.equal(f.sync(f.base).code, 0);
    const text = f.read('src/Upstream/src/Lib/Core/Engine.cs');
    assert.match(text, /; transforms: drop-ns\. Do not edit/);
    assert.match(text, /\nclass Engine \{ UIElement e; \}\n$/);
  } finally { f.cleanup(); }
});

test('sync fails loudly, writing nothing, when upstream changes so a transform stops matching', () => {
  const f = makeFixture(SAMPLE);
  try {
    assert.equal(f.sync(f.base).code, 0);
    const before = f.read('src/Upstream/src/Lib/Core/Engine.cs');
    const next = f.commit({ 'src/Lib/Core/Engine.cs': 'class Engine { Avalonia.Controls.Control e; }\n' }, 'Rework the engine (#2)');
    const r = f.sync(next);
    assert.equal(r.code, 1);
    assert.match(r.err, /transform drop-ns no longer matches src\/Lib\/Core\/Engine\.cs: fix the rule/);
    assert.equal(f.read('src/Upstream/src/Lib/Core/Engine.cs'), before, 'the vendored file is untouched');
    assert.match(f.read('UPSTREAM.lock'), new RegExp('baseline=' + f.base), 'the lock is not bumped');
  } finally { f.cleanup(); }
});

test('a drop rule blanks one member of a listed file, and fails unless it finds exactly one', () => {
  const rules = loadTransforms({ rules: [{ id: 'd', drop: 'public void Gone\\(', files: ['a.cs'] }] });
  const src = 'class C\r\n{\r\n    /// doc\r\n    public void Gone() { }\r\n    int Kept;\r\n}\r\n';
  const r = applyTransforms(rules, 'a.cs', src);
  assert.deepEqual(r.errors, []);
  assert.deepEqual(r.hits, { d: 1 });
  assert.equal(r.text, 'class C\r\n{\r\n\r\n\r\n    int Kept;\r\n}\r\n');
  const none = applyTransforms(rules, 'a.cs', 'class C { }');
  assert.match(none.errors[0], /transform d \(drop\) matched 0 times in code, expected 1 in a\.cs/);
  assert.equal(none.text, 'class C { }');
  const twice = applyTransforms(rules, 'a.cs', 'class C\n{\n    public void Gone() { }\n    public void Gone(int a) { }\n}\n');
  assert.match(twice.errors[0], /matched 2 times/);
});

test('rule shapes are checked: "find" or "drop", "files" or "glob", and "flags"', () => {
  const bad = (rule, re) => assert.throws(() => loadTransforms({ rules: [{ id: 'x', ...rule }] }), re);
  bad({ find: 'a', drop: 'b', files: ['f'] }, /exactly one of "find" or "drop"/);
  bad({ drop: 'a', replace: '', files: ['f'] }, /"drop" rule takes no "replace"/);
  bad({ drop: 'a', glob: '**/*.cs' }, /"drop" rule lists its files/);
  bad({ find: 'a', replace: '', files: ['f'], glob: '**' }, /exactly one of "files" or "glob"/);
  bad({ find: 'a', replace: '' }, /exactly one of "files" or "glob"/);
  bad({ find: 'a', replace: '', glob: 'a**' }, /"\*\*" must be a whole path segment/);
  bad({ find: 'a', replace: '', flags: 'g', files: ['f'] }, /"flags" may hold i, m, s and u/);
  bad({ find: 'a', replace: '', flags: 'mm', files: ['f'] }, /"flags" may hold i, m, s and u, each once/);
});

test('"flags" reach the regex: with "m", ^ and $ anchor at each line', () => {
  const rule = { id: 'u', find: '^using X;\\r?$', replace: '', files: ['f.cs'] };
  const [m] = loadTransforms({ rules: [{ ...rule, flags: 'm' }] });
  assert.equal(applyTransforms([m], 'f.cs', 'class A;\r\nusing X;\r\nclass C {}').text, 'class A;\r\n\nclass C {}');
  const [plain] = loadTransforms({ rules: [rule] });
  assert.match(applyTransforms([plain], 'f.cs', 'class A;\r\nusing X;\r\nclass C {}').errors[0], /no longer matches f\.cs/);
});

test('the unlisted-file guard sees the text as transformed so far, so a more specific earlier rule satisfies it', () => {
  const rules = loadTransforms({ rules: [
    { id: 'specific', find: 'A\\.B\\.C', replace: 'X', files: ['f.cs'] },
    { id: 'general', find: 'A\\.B', replace: 'Y', files: ['other.cs'] },
  ] });
  assert.deepEqual(transformFile(rules, 'f.cs', 2, 'A.B.C').errors, []);
  assert.equal(transformFile(rules, 'f.cs', 2, 'A.B.C').text, 'X');
  assert.match(transformFile(rules, 'f.cs', 2, 'A.B.C A.B').errors[0], /transform general matches f\.cs, which it does not list/);
  // Listed rules apply to tier 2 files only; glob rules to any vendored tier.
  const g = loadTransforms({ rules: [{ id: 'l', find: 'a', replace: 'b', files: ['f.cs'] }, { id: 'g', find: 'a', replace: 'b', glob: '*.cs' }] });
  assert.deepEqual(rulesFor(g, 'f.cs', 1).map((r) => r.id), ['g']);
  assert.deepEqual(rulesFor(g, 'f.cs', 2).map((r) => r.id), ['l', 'g']);
});

test('a glob rule changes tier 1 and 2 files wherever it matches, and only they name it in their header', () => {
  const transforms = { rules: [...SAMPLE.transforms.rules, { id: 'ns', find: '\\bnamespace Y\\b', replace: 'namespace Z', glob: 'src/Lib/**/*.cs' }] };
  const f = makeFixture({ ...SAMPLE, transforms });
  try {
    const r = f.sync(f.base);
    assert.equal(r.code, 0, r.err);
    const node = f.read('src/Upstream/src/Lib/Yoga/Node.cs');
    assert.match(node, /; transforms: ns\. Do not edit/);
    assert.match(node, /\nnamespace Z;\nclass Node \{\}\n$/);
    assert.doesNotMatch(f.read('src/Upstream/src/Lib/Core/Plain.cs'), /transforms:/);
    assert.match(f.read('src/Upstream/src/Lib/Core/Engine.cs'), /; transforms: drop-ns\. Do not edit/);
    const manifest = JSON.parse(f.read('src/Upstream/vendored.json'));
    assert.deepEqual(manifest.files.find((x) => x.path === 'src/Lib/Yoga/Node.cs').transforms, ['ns']);
    assert.deepEqual(manifest.files.find((x) => x.path === 'src/Lib/Core/Plain.cs').transforms, []);
  } finally { f.cleanup(); }
});

test('a glob rule that changes no vendored file fails the sync, even if it matches files that are not vendored', () => {
  const transforms = { rules: [...SAMPLE.transforms.rules, { id: 'idle', find: 'class Button', replace: 'class B', glob: 'src/Lib/**/*.cs' }] };
  const f = makeFixture({ ...SAMPLE, transforms });
  try {
    const r = f.sync(f.base);
    assert.equal(r.code, 1);
    assert.match(r.err, /transform idle \(glob src\/Lib\/\*\*\/\*\.cs\) changes no vendored file/);
  } finally { f.cleanup(); }
});

test('the tracked namespace and partial rules rename Microsoft.UI.Reactor and make RenderContext partial, nothing else', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const ns = rules.find((r) => r.id === 'namespace-isotope');
  const partial = rules.find((r) => r.id === 'partial-render-context');
  assert.equal(rules.at(-1), ns, 'the rename runs last, so every other rule is written against upstream text');
  const src = 'using Microsoft.UI.Reactor.Core;\nnamespace Microsoft.UI.Reactor.Hooks;\n/// <see cref="Microsoft.UI.Reactor.ReactorWindow"/>\n' +
    'public sealed class RenderContext { global::Microsoft.UI.Reactor.X x; Microsoft.UI.Xaml.Window w; Microsoft.UI.ReactorX y; Microsoft.UI.Reactor z; }';
  const r = applyTransforms([partial, ns], 'src/Reactor/Core/RenderContext.cs', src);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, 'using Isotope.UI.Core;\nnamespace Isotope.UI.Hooks;\n/// <see cref="Isotope.UI.ReactorWindow"/>\n' +
    'public sealed partial class RenderContext { global::Isotope.UI.X x; Microsoft.UI.Xaml.Window w; Microsoft.UI.ReactorX y; Isotope.UI z; }');
  for (const p of ['src/Reactor/Core/RenderContext.cs', 'tests/Reactor.Tests/YogaCacheTests.cs']) assert.ok(ns.globRe.test(p), p);
  for (const p of ['LICENSE', 'src/Reactor/ThirdPartyNoticeText.txt']) assert.ok(!ns.globRe.test(p), p);
});

test('the tracked event-provider rule renames Microsoft-UI-Reactor(-Perf) and nothing else, before the namespace rename', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const ev = rules.find((r) => r.id === 'event-provider-isotope');
  assert.ok(ev, 'rule exists');
  assert.ok(rules.indexOf(ev) < rules.findIndex((r) => r.id === 'namespace-isotope'), 'runs before the namespace rename');
  const src = '[EventSource(Name = "Microsoft-UI-Reactor")]\nconst string P = "Microsoft-UI-Reactor-Perf";\n// Microsoft.UI.Reactor is left to the namespace rule; Microsoft-UI-Xaml is not ours';
  const r = applyTransforms([ev], 'src/Reactor/Core/Diagnostics/ReactorEventSource.cs', src);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, '[EventSource(Name = "Isotope-UI")]\nconst string P = "Isotope-UI-Perf";\n// Microsoft.UI.Reactor is left to the namespace rule; Microsoft-UI-Xaml is not ours');
});

test('the tracked type-name rules rename the Reactor-named types and the source-map switch, not members or other names (#161)', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const ids = ['type-name-isotope-window', 'type-names-isotope', 'source-map-switch-isotope'];
  const own = ids.map((id) => rules.find((r) => r.id === id));
  own.forEach((r, i) => assert.ok(r, ids[i] + ' exists'));
  const at = own.map((r) => rules.indexOf(r));
  assert.deepEqual(at, [...at].sort((a, b) => a - b), 'in the order listed');
  assert.ok(at.at(-1) < rules.findIndex((r) => r.id === 'event-provider-isotope'), 'they run before the event-provider and namespace renames');
  const types = ['App', 'HostControl', 'Diagnostics', 'Binding', 'HostKind', 'HostInfo', 'SourceMap', 'SourceTransparentAttribute',
    'SourceTransparent', 'StaticInfoBuilder'];
  const src = [
    ...types.map((t) => 'Reactor' + t + ' x' + t + ';'),
    'Microsoft.UI.Reactor.ReactorApp.Run(); new ReactorBinding<T>(c); [ReactorSourceTransparent] global::Microsoft.UI.Reactor.Hosting.ReactorHostControl h;',
    'Microsoft.UI.Reactor.ReactorWindow? w; ReactorWindow? ReactorWindow { get; } public ReactorWindow? ReactorWindow { get; }',
    'ReactorWindow = reactorWindow; _owner?.ReactorWindow; <see cref="ReactorHostInfo.ReactorWindow"/> ReactorWindow.Mount; typeof(ReactorWindow)',
    'info.ReactorWindow is null; entry.ReactorWindow?.Target; <see cref="IContentOwner.ReactorWindow"/> global::Microsoft.UI.Reactor.ReactorWindow.X',
    'new ReactorWindow { Title = t }; sealed class ReactorWindow\n{ } ReactorWindow? Owner => null; w is ReactorWindow { IsOpen: true }; info is { ReactorWindow: { } x }; F(ReactorWindow: w);',
    'ReactorApplication ReactorHost ReactorEventSource ReactorSourceMapMetadataName OwningReactorWindow ReactorAppX MyReactorApp',
    'TryGetValue("build_property.ReactorSourceMap"); GetEnvironmentVariable("REACTOR_SOURCEMAP"); REACTOR_SOURCEMAP_001 REACTOR_DIAGNOSTICS',
  ].join('\n');
  const r = applyTransforms(own, 'src/Reactor/Core/Diagnostics/ReactorDiagnostics.Hosts.cs', src);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, [
    ...types.map((t) => 'Isotope' + t + ' x' + t + ';'),
    'Microsoft.UI.Reactor.IsotopeApp.Run(); new IsotopeBinding<T>(c); [IsotopeSourceTransparent] global::Microsoft.UI.Reactor.Hosting.IsotopeHostControl h;',
    'Microsoft.UI.Reactor.IsotopeWindow? w; IsotopeWindow? ReactorWindow { get; } public IsotopeWindow? ReactorWindow { get; }',
    'ReactorWindow = reactorWindow; _owner?.ReactorWindow; <see cref="IsotopeHostInfo.ReactorWindow"/> IsotopeWindow.Mount; typeof(IsotopeWindow)',
    'info.ReactorWindow is null; entry.ReactorWindow?.Target; <see cref="IContentOwner.ReactorWindow"/> global::Microsoft.UI.Reactor.IsotopeWindow.X',
    'new IsotopeWindow { Title = t }; sealed class IsotopeWindow\n{ } IsotopeWindow? Owner => null; w is IsotopeWindow { IsOpen: true }; info is { ReactorWindow: { } x }; F(ReactorWindow: w);',
    'ReactorApplication ReactorHost ReactorEventSource ReactorSourceMapMetadataName OwningReactorWindow ReactorAppX MyReactorApp',
    'TryGetValue("build_property.IsotopeSourceMap"); GetEnvironmentVariable("ISOTOPE_SOURCEMAP"); REACTOR_SOURCEMAP_001 REACTOR_DIAGNOSTICS',
  ].join('\n'));
});

test('the tracked keyed, wrapper-attribute and generator rules rename those names only (#167)', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const ids = ['keyed-name-isotope', 'wrapper-attributes-isotope', 'generator-ids-isotope', 'generator-category-isotope'];
  const own = ids.map((id) => rules.find((r) => r.id === id));
  own.forEach((r, i) => assert.ok(r, ids[i] + ' exists'));
  const src = [
    'public interface IReactorKeyed { string Key { get; } } record R(string Key) : IReactorKeyed; string IReactorKeyed.Key => Id;',
    '<see cref="IReactorKeyed.Key"/> where T : Microsoft.UI.Reactor.Core.IReactorKeyed; IReactorKeyedList IReactorKeyedX MyIReactorKeyed',
    'public sealed class GenerateReactorWrapperAttribute : Attribute; public GenerateReactorDescriptorAttribute(Type t) { }',
    '[GenerateReactorWrapper(typeof(C))] [GenerateReactorDescriptor(typeof(C))] "Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptorAttribute"',
    '"GenerateReactorWrapper control \'{0}\'" GenerateReactorWrapperX GenerateReactorProps GenerateReactorElement',
    'id: "REACTORGEN001", id: "REACTORGEN016", /// REACTORGEN003 — ok; <b>REACTORGEN015</b> REACTORGEN123',
    'ISOTOPEGEN1001 REACTORGEN0017 REACTORGEN1 REACTOR_SOURCEMAP_001 XREACTORGEN005',
    'category: "Reactor.Wrappers", category: "Reactor.Wrappers.X" "Reactor.Wrappers" namespace Reactor.Wrappers.Generator;',
  ].join('\n');
  const r = applyTransforms(own, 'src/Reactor.Wrappers.Generator/WrapperGenerator.cs', src);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, [
    'public interface IIsotopeKeyed { string Key { get; } } record R(string Key) : IIsotopeKeyed; string IIsotopeKeyed.Key => Id;',
    '<see cref="IIsotopeKeyed.Key"/> where T : Microsoft.UI.Reactor.Core.IIsotopeKeyed; IReactorKeyedList IReactorKeyedX MyIReactorKeyed',
    'public sealed class GenerateIsotopeWrapperAttribute : Attribute; public GenerateIsotopeDescriptorAttribute(Type t) { }',
    '[GenerateIsotopeWrapper(typeof(C))] [GenerateIsotopeDescriptor(typeof(C))] "Microsoft.UI.Reactor.Wrappers.GenerateIsotopeDescriptorAttribute"',
    '"GenerateIsotopeWrapper control \'{0}\'" GenerateReactorWrapperX GenerateReactorProps GenerateReactorElement',
    'id: "ISOTOPEGEN001", id: "ISOTOPEGEN016", /// ISOTOPEGEN003 — ok; <b>ISOTOPEGEN015</b> ISOTOPEGEN123',
    'ISOTOPEGEN1001 REACTORGEN0017 REACTORGEN1 REACTOR_SOURCEMAP_001 XREACTORGEN005',
    'category: "Isotope.Wrappers", category: "Reactor.Wrappers.X" "Reactor.Wrappers" namespace Reactor.Wrappers.Generator;',
  ].join('\n'));
});

test('no vendored file has the wrappers generator\'s Reactor IDs or category, IReactorKeyed or the Reactor wrapper attributes (#167)', () => {
  // An ID or a name the rules above miss (a four-digit REACTORGEN1000, say) fails here.
  const here = path.dirname(fileURLToPath(import.meta.url));
  const root = path.join(here, '..', '..', '..', 'src', 'Upstream', 'src');
  const left = [];
  for (const entry of readdirSync(root, { recursive: true, withFileTypes: true })) {
    if (!entry.isFile() || !entry.name.endsWith('.cs')) continue;
    const file = path.join(entry.parentPath ?? entry.path, entry.name);
    readFileSync(file, 'utf8').split('\n').forEach((line, i) => {
      // The header names the upstream path, which keeps upstream's file name (Core/IReactorKeyed.cs).
      if (!line.startsWith('// Vendored by tools/sync') && /REACTORGEN|\bIReactorKeyed\b|\bGenerateReactor(Wrapper|Descriptor)(Attribute)?\b|category: "Reactor\./.test(line))
        left.push(path.relative(root, file).replaceAll('\\', '/') + ':' + (i + 1));
    });
  }
  assert.ok(readdirSync(root).length > 0, 'the vendored files are there');
  assert.deepEqual(left, []);
});

test('the source-map generator\'s diagnostic ID and category take Isotope\'s prefix, and only those (#155)', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const rules = loadTransforms(JSON.parse(readFileSync(path.join(here, '..', 'transforms.json'), 'utf8')));
  const ids = ['sourcemap-ids-isotope', 'sourcemap-category-isotope', 'sourcemap-generated-names-isotope', 'sourcemap-generated-headers-isotope'];
  const own = ids.map((id) => rules.find((r) => r.id === id));
  own.forEach((r, i) => assert.ok(r, ids[i] + ' exists'));
  const src = [
    '"REACTOR_SOURCEMAP_001", /// <c>REACTOR_SOURCEMAP_001</c> #pragma warning disable REACTOR_SOURCEMAP_002',
    'REACTOR_SOURCEMAP REACTOR_SOURCEMAP_1 REACTOR_SOURCEMAP_0001 XREACTOR_SOURCEMAP_001 REACTORGEN001',
    '"Reactor.SourceMap", "Reactor.SourceMap.Generator" namespace Microsoft.UI.Reactor.SourceMap.Generator; "Reactor.Wrappers"',
    'file static class ReactorSourceMapInterceptors; $"__Reactor_{m}_{i}"; $"__ReactorRoot_{m}"; __ReactorWrapper_X; __ReactorStampArgument(',
    'ReactorSourceMapRootMountInterceptors ReactorWrapperSourceMapInterceptors ReactorSourceMapStaticInfo "ReactorWrappers.SourceMap.Interceptors.g.cs"',
    '// Reactor source map — x; // Spec 010 Route B — Reactor source-map interceptors. AcceptsReactorInterceptors ReactorSourceMapX Reactor source mapping',
  ].join('\n');
  const r = applyTransforms(own, 'src/Reactor.SourceMap.Generator/SourceMapInterceptorGenerator.cs', src);
  assert.deepEqual(r.errors, []);
  assert.equal(r.text, [
    '"ISOTOPE_SOURCEMAP_001", /// <c>ISOTOPE_SOURCEMAP_001</c> #pragma warning disable ISOTOPE_SOURCEMAP_002',
    'REACTOR_SOURCEMAP REACTOR_SOURCEMAP_1 REACTOR_SOURCEMAP_0001 XREACTOR_SOURCEMAP_001 REACTORGEN001',
    '"Isotope.SourceMap", "Reactor.SourceMap.Generator" namespace Microsoft.UI.Reactor.SourceMap.Generator; "Reactor.Wrappers"',
    'file static class IsotopeSourceMapInterceptors; $"__Isotope_{m}_{i}"; $"__IsotopeRoot_{m}"; __IsotopeWrapper_X; __IsotopeStampArgument(',
    'IsotopeSourceMapRootMountInterceptors IsotopeWrapperSourceMapInterceptors IsotopeSourceMapStaticInfo "IsotopeWrappers.SourceMap.Interceptors.g.cs"',
    '// Isotope source map — x; // Spec 010 Route B — Isotope source-map interceptors. AcceptsReactorInterceptors ReactorSourceMapX Reactor source mapping',
  ].join('\n'));
});

test('no vendored file has the source-map generator\'s Reactor ID or category, or Reactor names in the code it writes (#155)', () => {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const root = path.join(here, '..', '..', '..', 'src', 'Upstream', 'src');
  const left = [];
  for (const entry of readdirSync(root, { recursive: true, withFileTypes: true })) {
    if (!entry.isFile() || !entry.name.endsWith('.cs')) continue;
    const file = path.join(entry.parentPath ?? entry.path, entry.name);
    readFileSync(file, 'utf8').split('\n').forEach((line, i) => {
      if (/REACTOR_SOURCEMAP_\d|"Reactor\.SourceMap"|__Reactor|\bReactor\w*Interceptors\b|Reactor source.map\b/.test(line)) left.push(path.relative(root, file).replaceAll('\\', '/') + ':' + (i + 1));
    });
  }
  assert.ok(existsSync(path.join(root, 'Reactor.SourceMap.Generator', 'SourceMapInterceptorGenerator.cs')), 'the generator is vendored');
  assert.deepEqual(left, []);
});

test('Isotope\'s own generator diagnostics are ISOTOPEGEN1001 and on, above every upstream ID (#167)', () => {
  // Upstream's REACTORGENnnn keep their number (ISOTOPEGENnnn, three digits), so Isotope's own stay at 1001 or above.
  const here = path.dirname(fileURLToPath(import.meta.url));
  const repo = path.join(here, '..', '..', '..');
  const ids = (dir) => readdirSync(dir).filter((f) => f.endsWith('.cs'))
    .flatMap((f) => [...readFileSync(path.join(dir, f), 'utf8').matchAll(/"ISOTOPEGEN(\d+)"/g)].map((m) => Number(m[1])));
  const own = ids(path.join(repo, 'src', 'Isotope.UI.Avalonia.Generators'));
  const upstream = ids(path.join(repo, 'src', 'Upstream', 'src', 'Reactor.Wrappers.Generator'));
  assert.ok(own.length > 0 && upstream.length > 0, 'both generators declare IDs');
  assert.deepEqual(own.filter((n) => n < 1001), [], 'Isotope\'s own IDs start at ISOTOPEGEN1001');
  assert.deepEqual(upstream.filter((n) => n >= 1000), [], 'upstream\'s IDs stay below 1000');
});

test('glob rules come after every listed rule, so none can hide new upstream code from the unlisted-file guard', () => {
  const listed = { id: 'l', find: 'a', replace: 'b', files: ['f.cs'] };
  const glob = { id: 'g', find: 'c', replace: 'd', glob: '**/*.cs' };
  assert.throws(() => loadTransforms({ rules: [glob, listed] }), /transform g: glob rules come after every listed rule \(l follows it\)/);
  assert.deepEqual(loadTransforms({ rules: [listed, glob] }).map((r) => r.id), ['l', 'g']);
});

test('a rule whose replacement equals its match changes nothing, so it is not named as applied', () => {
  const rules = loadTransforms({ rules: [{ id: 'same', find: 'Isotope\\.UI', replace: 'Isotope.UI', glob: '*.cs' }, { id: 'real', find: 'x', replace: 'y', glob: '*.cs' }] });
  const r = transformFile(rules, 'f.cs', 1, 'Isotope.UI x');
  assert.equal(r.text, 'Isotope.UI y');
  assert.deepEqual(r.applied.map((x) => x.id), ['real']);
});
