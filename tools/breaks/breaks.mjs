#!/usr/bin/env node
// Breaks: proves each new test fails with its behaviour broken (docs/PROCESS.md), on committed work (#311).
//
//   node tools/breaks/breaks.mjs <breaks.json> [--only B1,B3] [--dry-run]
//
// breaks.json is a list of breaks:
//
//   [{ "name": "B1", "why": "the member first again",
//      "file": "src/Isotope.UI.Avalonia/Seam/Reconciler.Sources.cs",
//      "find": "=> modifier ?? member;", "replace": "=> member ?? modifier;", "all": true,
//      "filter": "FullyQualifiedName~TextStylingTests|FullyQualifiedName~IconTests",
//      "project": "tests/Isotope.UI.Avalonia.Tests", "framework": "net10.0" }]
//
// "find" must occur exactly once in "file" (any number of times, at least once, with "all": true); "project" and
// "framework" default to the library tests on net10.0. A break may list several edits as "edits": [{file, find,
// replace, all}]. For each break it applies the edits, runs `dotnet test` on the filter, prints the test runner's
// "Passed!"/"Failed!" lines and the failed tests verbatim, and restores the files (git checkout), even when interrupted.
// A break is caught when the run fails with a "Failed!" line; a build error or a passing run is not.
//
// It refuses to start when a tracked file has changes, so a break never mixes with work in progress, and restoring
// can't lose any. Exit codes: 0 every break caught, 1 one or more not caught, 2 usage error or a dirty tree.

import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const DEFAULTS = { project: 'tests/Isotope.UI.Avalonia.Tests', framework: 'net10.0' };

/** The breaks in a parsed breaks.json, each with its edits listed and its defaults filled in; throws on a bad one. */
export function normalize(list) {
  if (!Array.isArray(list) || list.length === 0) throw new Error('breaks.json must be a non-empty list of breaks');
  const names = new Set();
  return list.map((b, i) => {
    const label = b?.name ?? `break ${i + 1}`;
    if (!b || typeof b !== 'object') throw new Error(`${label}: not an object`);
    if (typeof b.name !== 'string' || !b.name) throw new Error(`${label}: needs a "name"`);
    if (names.has(b.name)) throw new Error(`${label}: the name is used twice`);
    names.add(b.name);
    if (typeof b.filter !== 'string' || !b.filter) throw new Error(`${label}: needs a "filter" for dotnet test`);
    const edits = b.edits ?? [{ file: b.file, find: b.find, replace: b.replace, all: b.all }];
    if (!Array.isArray(edits) || edits.length === 0) throw new Error(`${label}: needs an edit`);
    for (const e of edits) {
      if (typeof e?.file !== 'string' || !e.file) throw new Error(`${label}: an edit needs a "file"`);
      if (typeof e.find !== 'string' || !e.find) throw new Error(`${label}: an edit needs a "find"`);
      if (typeof e.replace !== 'string') throw new Error(`${label}: an edit needs a "replace"`);
      if (e.find === e.replace) throw new Error(`${label}: "find" and "replace" are the same`);
    }
    return { ...DEFAULTS, ...b, edits };
  });
}

/** The text with one edit applied; throws when "find" isn't there, or is there more than once without "all". */
export function applyEdit(text, edit, label = 'break') {
  const count = text.split(edit.find).length - 1;
  if (count === 0) throw new Error(`${label}: "${edit.find}" is not in ${edit.file}`);
  if (count > 1 && !edit.all) throw new Error(`${label}: "${edit.find}" is in ${edit.file} ${count} times (add "all": true)`);
  return text.split(edit.find).join(edit.replace);
}

/** What a test run's output says: the runner's result lines and failed tests, verbatim, and whether the break is caught. */
export function classify(output, exitCode) {
  const lines = output.split(/\r?\n/);
  const results = lines.filter((l) => /^\s*(Passed|Failed)!/.test(l));
  const failed = lines.filter((l) => /^\s+Failed \S/.test(l));
  const errors = lines.filter((l) => /: error [A-Z]+\d+:/.test(l));
  const caught = exitCode !== 0 && results.some((l) => /^\s*Failed!/.test(l));
  let verdict;
  if (caught) verdict = 'caught';
  else if (errors.length) verdict = 'build error';
  else if (results.length && exitCode === 0) verdict = 'NOT caught: the tests passed';
  else verdict = `NOT caught: no test result (exit ${exitCode})`;
  return { caught, verdict, lines: [...failed, ...results, ...[...new Set(errors)].slice(0, 5)] };
}

function git(root, args) {
  const r = spawnSync('git', args, { cwd: root, encoding: 'utf8' });
  if (r.status !== 0) throw new Error(`git ${args.join(' ')}: ${r.stderr.trim()}`);
  return r.stdout;
}

/** The dotnet test run of a break. */
export function dotnetTest(root, b) {
  const r = spawnSync('dotnet', ['test', b.project, '-f', b.framework, '--filter', b.filter], {
    cwd: root, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024,
  });
  return { output: (r.stdout ?? '') + (r.stderr ?? ''), exitCode: r.status ?? 1 };
}

/**
 * Runs each break in `root`: applies its edits, runs it (`run(root, break)` gives {output, exitCode}), restores the
 * files. Returns one result per break; `log` gets the lines to print.
 */
export function runBreaks(root, breaks, { run = dotnetTest, log = console.log, dryRun = false } = {}) {
  const dirty = git(root, ['status', '--porcelain', '--untracked-files=no']).trim();
  if (dirty) throw Object.assign(new Error(`tracked files have changes; commit or stash them first:\n${dirty}`), { code: 2 });
  const results = [];
  for (const b of breaks) {
    const files = [...new Set(b.edits.map((e) => e.file))];
    const restore = () => git(root, ['checkout', '--', ...files]);
    const onSignal = () => { restore(); process.exit(130); };
    process.once('SIGINT', onSignal);
    try {
      const texts = new Map(files.map((f) => [f, fs.readFileSync(path.join(root, f), 'utf8')]));
      for (const e of b.edits) texts.set(e.file, applyEdit(texts.get(e.file), e, b.name));
      for (const [f, t] of texts) fs.writeFileSync(path.join(root, f), t);
      log(`== ${b.name}${b.why ? `: ${b.why}` : ''} (${files.join(', ')})`);
      if (dryRun) {
        log('   applies');
        results.push({ name: b.name, caught: true, verdict: 'applies' });
        continue;
      }
      const { output, exitCode } = run(root, b);
      const c = classify(output, exitCode);
      for (const l of c.lines) log(l);
      log(`   ${c.verdict}`);
      results.push({ name: b.name, caught: c.caught, verdict: c.verdict });
    } finally {
      restore();
      process.removeListener('SIGINT', onSignal);
    }
  }
  return results;
}

function main(argv) {
  const args = argv.filter((a) => !a.startsWith('--'));
  const only = argv.includes('--only') ? argv[argv.indexOf('--only') + 1]?.split(',') : null;
  const file = args.find((a) => a !== only?.join(','));
  if (!file) {
    console.error('usage: node tools/breaks/breaks.mjs <breaks.json> [--only B1,B3] [--dry-run]');
    return 2;
  }
  const root = git(process.cwd(), ['rev-parse', '--show-toplevel']).trim();
  let breaks;
  try {
    breaks = normalize(JSON.parse(fs.readFileSync(file, 'utf8')));
    if (only) {
      const unknown = only.filter((n) => !breaks.some((b) => b.name === n));
      if (unknown.length) throw new Error(`--only names no break: ${unknown.join(', ')}`);
      breaks = breaks.filter((b) => only.includes(b.name));
    }
  } catch (e) {
    console.error(e.message);
    return 2;
  }
  let results;
  try {
    results = runBreaks(root, breaks, { dryRun: argv.includes('--dry-run') });
  } catch (e) {
    console.error(e.message);
    return e.code ?? 2;
  }
  const missed = results.filter((r) => !r.caught);
  console.log(missed.length ? `${missed.length} of ${results.length} not caught: ${missed.map((r) => r.name).join(', ')}`
    : `all ${results.length} caught`);
  return missed.length ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2));
