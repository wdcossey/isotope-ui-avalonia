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
// replace, all}]. Paths are from the repo root, the one this script is in. For each break it applies the edits, runs
// `dotnet test` on the filter, prints the test runner's "Passed!"/"Failed!" lines and the failed tests verbatim, and
// writes the files back as they were, also when the run is interrupted (Ctrl+C, SIGTERM, SIGHUP).
// A break is caught when the run fails with a "Failed!" line; a build error, a passing run or a test host that aborted
// is not, and is reported as such.
//
// It refuses to start when a tracked file has changes, or when a break edits a file git doesn't track, so a break
// never mixes with work in progress. The last break's binaries stay in bin/: build before a `--no-build` run.
// Exit codes: 0 every break caught (or, with --dry-run, every break applies), 1 one or more not caught, 2 usage error or
// a refused tree, 130 interrupted.

import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const DEFAULTS = { project: 'tests/Isotope.UI.Avalonia.Tests', framework: 'net10.0' };
const SIGNALS = ['SIGINT', 'SIGTERM', 'SIGHUP'];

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
  else if (errors.length) verdict = 'NOT caught: a build error';
  else if (results.length && exitCode === 0) verdict = 'NOT caught: the tests passed';
  else if (results.length) verdict = `NOT caught: the test host aborted (exit ${exitCode}); rerun filtered to one test`;
  else verdict = `NOT caught: no test result (exit ${exitCode})`;
  return { caught, verdict, lines: [...failed, ...results, ...[...new Set(errors)].slice(0, 5)] };
}

function git(root, args) {
  const r = spawnSync('git', args, { cwd: root, encoding: 'utf8' });
  if (r.status !== 0) throw Object.assign(new Error(`git ${args.join(' ')}: ${(r.stderr ?? '').trim()}`), { code: 2 });
  return r.stdout;
}

/** The dotnet test run of a break: resolves to {output, exitCode, signal}; `abort` stops it. */
export function dotnetTest(root, b, abort) {
  return new Promise((resolve) => {
    const child = spawn('dotnet', ['test', b.project, '-f', b.framework, '--filter', b.filter], { cwd: root, signal: abort });
    let output = '';
    child.stdout.on('data', (d) => { output += d; });
    child.stderr.on('data', (d) => { output += d; });
    child.on('error', (e) => resolve({ output: `${output}\n${e.message}`, exitCode: 1, signal: null }));
    child.on('close', (code, signal) => resolve({ output, exitCode: code ?? 1, signal }));
  });
}

class Interrupted extends Error {
  constructor(signal) {
    super(`interrupted (${signal}); the files are restored`);
    this.code = 130;
  }
}

/**
 * Runs each break in `root`: applies its edits, runs it (`run(root, break, abortSignal)` gives {output, exitCode,
 * signal}, or a promise of it; an interrupt aborts it), writes the files back. Returns one result per break; `log` gets the lines to print. `signals` is
 * where interrupts are heard (the process; a test passes its own emitter).
 */
export async function runBreaks(root, breaks, { run = dotnetTest, log = console.log, dryRun = false, signals = process } = {}) {
  const dirty = git(root, ['status', '--porcelain', '--untracked-files=no']).trim();
  if (dirty) throw Object.assign(new Error(`tracked files have changes; commit or stash them first:\n${dirty}`), { code: 2 });
  for (const f of new Set(breaks.flatMap((b) => b.edits.map((e) => e.file)))) {
    if (spawnSync('git', ['ls-files', '--error-unmatch', '--', f], { cwd: root }).status !== 0)
      throw Object.assign(new Error(`${f} isn't a file git tracks: commit it before breaking it`), { code: 2 });
  }
  const results = [];
  for (const b of breaks) {
    const files = [...new Set(b.edits.map((e) => e.file))];
    const originals = new Map(files.map((f) => [f, fs.readFileSync(path.join(root, f), 'utf8')]));
    const texts = new Map(originals);
    for (const e of b.edits) texts.set(e.file, applyEdit(texts.get(e.file), e, b.name));
    // The files go back as they were read, whatever happens below.
    let restored = false;
    const restore = () => {
      if (restored) return;
      restored = true;
      for (const [f, t] of originals) fs.writeFileSync(path.join(root, f), t);
    };
    let interrupted = null;
    const abort = new AbortController();
    const onSignal = (signal) => { interrupted = signal; restore(); abort.abort(); };
    for (const s of SIGNALS) signals.on(s, onSignal);
    try {
      for (const [f, t] of texts) fs.writeFileSync(path.join(root, f), t);
      log(`== ${b.name}${b.why ? `: ${b.why}` : ''} (${files.join(', ')})`);
      if (dryRun) {
        log('   applies');
        results.push({ name: b.name, caught: false, applies: true, verdict: 'applies' });
        continue;
      }
      const r = await run(root, b, abort.signal);
      if (interrupted || SIGNALS.includes(r.signal)) throw new Interrupted(interrupted ?? r.signal);
      const c = classify(r.output, r.exitCode);
      for (const l of c.lines) log(l);
      log(`   ${c.verdict}`);
      results.push({ name: b.name, caught: c.caught, verdict: c.verdict });
    } finally {
      for (const s of SIGNALS) signals.removeListener(s, onSignal);
      restore();
    }
  }
  return results;
}

/** The command line's options: {file, only, dryRun}; throws on a bad one. */
export function parseArgs(argv) {
  const out = { file: null, only: null, dryRun: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--dry-run') out.dryRun = true;
    else if (a === '--only' || a.startsWith('--only=')) {
      const value = a === '--only' ? argv[++i] : a.slice('--only='.length);
      if (!value || value.startsWith('--')) throw new Error('--only takes break names: --only B1,B3');
      out.only = value.split(',');
    } else if (a.startsWith('--')) throw new Error(`unknown option: ${a}`);
    else if (out.file) throw new Error(`one breaks file only: ${out.file}, ${a}`);
    else out.file = a;
  }
  if (!out.file) throw new Error('usage: node tools/breaks/breaks.mjs <breaks.json> [--only B1,B3] [--dry-run]');
  return out;
}

async function main(argv) {
  let opts, breaks;
  // The repo this script is in, wherever it is run from (the shell may sit in upstream/).
  const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
  try {
    opts = parseArgs(argv);
    breaks = normalize(JSON.parse(fs.readFileSync(opts.file, 'utf8')));
    if (opts.only) {
      const unknown = opts.only.filter((n) => !breaks.some((b) => b.name === n));
      if (unknown.length) throw new Error(`--only names no break: ${unknown.join(', ')}`);
      breaks = breaks.filter((b) => opts.only.includes(b.name));
    }
  } catch (e) {
    console.error(e.message);
    return 2;
  }
  let results;
  try {
    results = await runBreaks(root, breaks, { dryRun: opts.dryRun });
  } catch (e) {
    console.error(e.message);
    return e.code ?? 2;
  }
  if (opts.dryRun) {
    console.log(`all ${results.length} apply; no test ran`);
    return 0;
  }
  const missed = results.filter((r) => !r.caught);
  console.log(missed.length ? `${missed.length} of ${results.length} not caught: ${missed.map((r) => r.name).join(', ')}`
    : `all ${results.length} caught`);
  console.log("The last break's binaries are still in bin/: build before a --no-build run.");
  return missed.length ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = await main(process.argv.slice(2));
