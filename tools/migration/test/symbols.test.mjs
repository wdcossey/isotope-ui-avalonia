// Tests of the WinUI symbol table's reader (#150): node --test tools/migration/test/. Made-up rows in the shape of the
// documentation page's Fields table, then the table in the repo against its own writer.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseSymbolPage, writeSymbolTable } from '../lib/symbols.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');

const row = (id, name, value, description) => `
  <tr>
    <td id="microsoft-ui-xaml-controls-symbol-${id}">
        ${name}
    </td>
    <td>${value}</td>
    <td><p>${description}</p>
</td>
  </tr>`;
const icon = glyph => `${glyph} &nbsp;&nbsp;<img alt="icon" src="images/${glyph.toLowerCase()}.png" data-linktype="relative-path">`;

test('each row gives its name, value and glyph, in the page order', () => {
  const html = '<table><tbody>' + row('add', 'Add', 57609, icon('E710')) + row('viewall', 'ViewAll', 57656, icon('E8A9') + 'F') + '</tbody></table>';
  assert.deepEqual(parseSymbolPage(html), [
    { name: 'Add', value: 57609, glyph: 'E710' },
    { name: 'ViewAll', value: 57656, glyph: 'E8A9' },
  ]);
});

test('a row that cannot be read fails, as does a page with none or a name listed twice', () => {
  assert.throws(() => parseSymbolPage(row('add', 'Add', 57609, 'The enum member value is 57609.')), /a glyph that isn't a code point/);
  assert.throws(() => parseSymbolPage(row('add', 'Add', 'x', icon('E710'))), /a value that isn't a number/);
  assert.throws(() => parseSymbolPage('<p>moved</p>'), /no Symbol fields/);
  assert.throws(() => parseSymbolPage(row('add', 'Add', 1, icon('E710')) + row('cut', '<code>Cut</code>', 2, icon('E8C6'))), /2 Symbol fields on the page, 1 read/);
  assert.throws(() => parseSymbolPage(row('add', 'Add', 1, icon('E710')) + row('add2', 'ADD', 2, icon('E711'))), /listed twice/);
});

test('the table keeps its other keys and lists one symbol per line', () => {
  const text = writeSymbolTable({ about: 'a', members: ['X.Icon'], symbols: [] }, [{ name: 'Add', value: 57609, glyph: 'E710' }]);
  assert.equal(text, '{\n  "about": "a",\n  "members": [\n    "X.Icon"\n  ],\n  "symbols": [\n    {"name": "Add", "value": 57609, "glyph": "E710"}\n  ]\n}\n');
  assert.deepEqual(JSON.parse(text).symbols, [{ name: 'Add', value: 57609, glyph: 'E710' }]);
  // With no other key, and with the symbols before another key, it is still the same JSON.
  assert.equal(writeSymbolTable({ symbols: [] }, []), '{\n  "symbols": []\n}\n');
  const ordered = writeSymbolTable({ symbols: [], after: 1 }, [{ name: 'Add', value: 57609, glyph: 'E710' }]);
  assert.deepEqual(Object.keys(JSON.parse(ordered)), ['symbols', 'after']);
});

test("the repo's table is as its writer writes it", () => {
  const file = path.join(repo, 'src', 'Isotope.UI.Migration', 'Tables', 'winui-symbols.json');
  const text = fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n');
  const table = JSON.parse(text);
  assert.equal(writeSymbolTable(table, table.symbols), text);
  assert.ok(table.symbols.length > 0);
});
