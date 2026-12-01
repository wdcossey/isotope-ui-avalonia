#!/usr/bin/env node
// Writes the modifiers of the migration's Reactor modifier table (src/Isotope.UI.Migration/Tables/reactor-modifiers.json,
// #173) from upstream's src/Reactor, in the upstream/ cache at the commit in UPSTREAM.lock. The table's other keys are
// kept.
//
//   node tools/migration/reactor-modifiers.mjs [--check]
//
// --check writes nothing and fails when the table differs from upstream's source. Either way it fails when upstream/
// isn't at UPSTREAM.lock's baseline, or has changes in its working tree.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { readModifiers, upstreamProblem, writeModifierTable } from './lib/modifiers.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const tableFile = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'reactor-modifiers.json');

const argv = process.argv.slice(2);
const check = argv.includes('--check');
if (argv.some(a => a !== '--check')) fail('usage: reactor-modifiers.mjs [--check]');

const problem = upstreamProblem(repo);
if (problem) fail(problem);
const modifiers = readModifiers(path.join(repo, 'upstream', 'src', 'Reactor'));
const text = fs.readFileSync(tableFile, 'utf8');
const written = writeModifierTable(JSON.parse(text), modifiers);
console.log(`${modifiers.length} modifier names, ${modifiers.filter(m => m.targets.includes('Element')).length} of them on any element`);
if (check) {
  if (written !== text.replace(/\r\n/g, '\n')) fail('the table differs from upstream: run without --check and review the diff');
  console.log('the table matches upstream');
} else {
  fs.writeFileSync(tableFile, written);
  console.log('wrote src/Isotope.UI.Migration/Tables/reactor-modifiers.json');
}

function fail(message) {
  console.error('reactor-modifiers: ' + message);
  process.exit(1);
}
