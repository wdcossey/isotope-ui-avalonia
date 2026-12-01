#!/usr/bin/env node
// Writes the hooks, types and factories of the migration's Reactor API table (src/Isotope.UI.Migration/Tables/reactor-api.json,
// #191, #194) from upstream's src/Reactor, in the upstream/ cache at the commit in UPSTREAM.lock. The table's other keys
// (its notes) are kept.
//
//   node tools/migration/reactor-api.mjs [--check]
//
// --check writes nothing and fails when the table differs from upstream's source. Either way it fails when upstream/
// isn't at UPSTREAM.lock's baseline, or has changes in its working tree.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { upstreamProblem } from './lib/modifiers.mjs';
import { readReactorApi, writeApiTable } from './lib/reactorapi.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const tableFile = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'reactor-api.json');

const argv = process.argv.slice(2);
const check = argv.includes('--check');
if (argv.some(a => a !== '--check')) fail('usage: reactor-api.mjs [--check]');

const problem = upstreamProblem(repo);
if (problem) fail(problem);
const api = readReactorApi(path.join(repo, 'upstream', 'src', 'Reactor'));
const text = fs.readFileSync(tableFile, 'utf8');
const written = writeApiTable(JSON.parse(text), api);
console.log(`${api.hooks.length} hooks, ${api.types.length} public types, ${api.factories.length} factories`);
if (check) {
  if (written !== text.replace(/\r\n/g, '\n')) fail('the table differs from upstream: run without --check and review the diff');
  console.log('the table matches upstream');
} else {
  fs.writeFileSync(tableFile, written);
  console.log('wrote src/Isotope.UI.Migration/Tables/reactor-api.json');
}

function fail(message) {
  console.error('reactor-api: ' + message);
  process.exit(1);
}
