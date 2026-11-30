// Reads WinUI's Symbol enum from Microsoft's documentation page (#150): each field's name, its value, and the glyph the
// page gives for it. The page's Fields table has a row per member: the name, the value, and the glyph's code point with
// a picture of it. Used by tools/migration/winui-symbols.mjs, and tested by test/symbols.test.mjs.

/** The page's rows as { name, value, glyph }, in the page's order; throws when a row can't be read. */
export function parseSymbolPage(html) {
  const rows = [];
  const row = /<td id="[^"]*-symbol-[^"]*">\s*([^<]*?)\s*<\/td>\s*<td>\s*([^<]*?)\s*<\/td>\s*<td>([\s\S]*?)<\/td>/g;
  for (const m of html.matchAll(row)) {
    const [, name, value, description] = m;
    // The code point is the description's first word (one row has a stray letter after its picture).
    const glyph = description.replace(/<[^>]*>/g, ' ').replace(/&nbsp;/g, ' ').trim().split(/\s+/)[0];
    if (!/^[A-Za-z][A-Za-z0-9]*$/.test(name)) throw new Error(`a symbol name that isn't one: ${JSON.stringify(name)}`);
    if (!/^\d+$/.test(value)) throw new Error(`${name}: a value that isn't a number: ${JSON.stringify(value)}`);
    if (!/^[0-9A-F]{4}$/.test(glyph)) throw new Error(`${name}: a glyph that isn't a code point: ${JSON.stringify(glyph)}`);
    rows.push({ name, value: Number(value), glyph });
  }
  if (rows.length === 0) throw new Error('no Symbol fields found on the page');
  // A row the pattern can't read (markup in a cell) would be left out: every field's cell must have been read.
  const cells = html.match(/<td id="[^"]*-symbol-[^"]*">/g).length;
  if (cells !== rows.length) throw new Error(`${cells} Symbol fields on the page, ${rows.length} read`);
  const seen = new Set();
  for (const r of rows) {
    // Upstream matches names without regard to case (Enum.TryParse(..., ignoreCase: true)), so none may differ by case only.
    const key = r.name.toLowerCase();
    if (seen.has(key)) throw new Error(`${r.name} is listed twice`);
    seen.add(key);
  }
  return rows;
}

/** The table file's text: its other keys as they are, in their order, and the symbols one per line in their place. */
export function writeSymbolTable(existing, rows) {
  const marker = '\u0000symbols\u0000';
  const text = JSON.stringify({ ...existing, symbols: marker }, null, 2);
  const lines = rows.map(r => `    {"name": ${JSON.stringify(r.name)}, "value": ${r.value}, "glyph": "${r.glyph}"}`);
  const list = lines.length === 0 ? '[]' : `[\n${lines.join(',\n')}\n  ]`;
  return text.replace(JSON.stringify(marker), () => list) + '\n';
}
