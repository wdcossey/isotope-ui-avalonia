// The sample app's ring (#98) is what tools/samples/draw-ring.mjs draws: a changed script must be run again, and the
// bitmap isn't edited by hand. The pixels are compared, not the file's bytes, which depend on the zlib Node was built with.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { inflateSync } from 'node:zlib';
import { ringPixels } from '../draw-ring.mjs';

// The RGBA pixels of a PNG as draw-ring.mjs writes one: 8-bit RGBA, not interlaced, every row with filter 0.
function pixelsOf(png) {
  assert.equal(png.toString('latin1', 1, 4), 'PNG');
  let at = 8, width = 0, height = 0;
  const data = [];
  while (at < png.length) {
    const length = png.readUInt32BE(at), type = png.toString('latin1', at + 4, at + 8), body = png.subarray(at + 8, at + 8 + length);
    if (type === 'IHDR') {
      width = body.readUInt32BE(0); height = body.readUInt32BE(4);
      assert.deepEqual([body[8], body[9], body[12]], [8, 6, 0], '8-bit RGBA, not interlaced');
    }
    if (type === 'IDAT') data.push(body);
    at += 12 + length;
  }
  const raw = inflateSync(Buffer.concat(data));
  const rows = [];
  for (let y = 0; y < height; y++) {
    const start = y * (width * 4 + 1);
    assert.equal(raw[start], 0, `row ${y} has filter 0`);
    rows.push(raw.subarray(start + 1, start + 1 + width * 4));
  }
  return { width, height, rgba: Buffer.concat(rows) };
}

test('the committed ring.png has the pixels draw-ring.mjs draws', () => {
  const committed = pixelsOf(readFileSync(new URL('../../../samples/Isotope.UI.Samples/Assets/ring.png', import.meta.url)));
  assert.deepEqual([committed.width, committed.height], [48, 48]);
  assert.ok(ringPixels().equals(committed.rgba), 'run node tools/samples/draw-ring.mjs and commit the bitmap');
});
