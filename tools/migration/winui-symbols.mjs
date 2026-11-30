#!/usr/bin/env node
// Writes the symbols of the migration's WinUI symbol table (src/Isotope.UI.Migration/Tables/winui-symbols.json, #150) from
// Microsoft's documentation of WinUI's Symbol enum, the page in the table's "source". The table's other keys are kept.
//
//   node tools/migration/winui-symbols.mjs [--from <saved copy of the page>] [--check]
//
// With no --from it downloads the page. --check writes nothing and fails when the table differs from the page.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseSymbolPage, writeSymbolTable } from './lib/symbols.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const tableFile = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'winui-symbols.json');

const argv = process.argv.slice(2);
let from = null;
let check = false;
for (let i = 0; i < argv.length; i++) {
  if (argv[i] === '--from' && i + 1 < argv.length) from = argv[++i];
  else if (argv[i] === '--check') check = true;
  else fail('usage: winui-symbols.mjs [--from <saved copy of the page>] [--check]');
}

const text = fs.readFileSync(tableFile, 'utf8');
const existing = JSON.parse(text);
if (typeof existing.source !== 'string' || !existing.source.startsWith('https://learn.microsoft.com/'))
  fail('the table has no "source" page on learn.microsoft.com');
const html = from ? fs.readFileSync(from, 'utf8') : await download(existing.source);
const rows = parseSymbolPage(html);
const written = writeSymbolTable(existing, rows);
const remapped = rows.filter(r => parseInt(r.glyph, 16) !== r.value).length;
console.log(`${rows.length} symbols; ${remapped} drawn with another code point than their value`);
if (check) {
  if (written !== text.replace(/\r\n/g, '\n')) fail('the table differs from the page: run without --check and review the diff');
  console.log('the table matches the page');
} else {
  fs.writeFileSync(tableFile, written);
  console.log('wrote src/Isotope.UI.Migration/Tables/winui-symbols.json');
}

async function download(url) {
  const response = await fetch(url, { headers: { 'User-Agent': 'Mozilla/5.0 (compatible; table-update script)' } });
  if (!response.ok) fail(`the page answered ${response.status}`);
  return await response.text();
}

function fail(message) {
  console.error('winui-symbols: ' + message);
  process.exit(1);
}
